using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace DiscordViewer;

/// <summary>One isolated browsing surface per site. It is also the surface the user can open for login.</summary>
internal sealed partial class SiteSession : IProfileSource, IDisposable
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private static readonly string InspectCode = ReadScript("ReadPage.js");
    private static readonly string SearchCode = ReadScript("Search.js");
    private static readonly string SensorAuthCode = ReadScript("SensorAuth.js");
    private static string ReadScript(string file)
    {
        using var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("DiscordViewer.Services." + file)
            ?? throw new InvalidOperationException(file);
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    private readonly Source _site;
    private readonly IPageConnector _connector;
    private readonly string _profile;
    private readonly IntPtr _parent;
    private readonly SemaphoreSlim _queue = new(1,1);
    private CoreWebView2Controller? _controller;
    private CoreWebView2? Web => _controller?.CoreWebView2;
    private Task? _init;
    private bool _disposed;
    private bool _interactive;
    private Rectangle _bounds;
    private CancellationTokenSource? _active;
    private DateTimeOffset _cooldown;
    private int _rateFailures;
    private string? _preferredOrigin;
    private AuthPopup? _popup;
    private readonly Queue<string> _navigationLog=[];
    internal string Diagnostic => string.Join("\n",_navigationLog);
    internal bool AuthInProgress=>_popup!=null || Current is {} uri && (DiscordViewer.Site.IsDiscord(uri) ||
        uri.AbsolutePath.StartsWith("/auth/",StringComparison.Ordinal) || uri.AbsolutePath.StartsWith("/api/auth/",StringComparison.Ordinal));
    private void LogNavigation(string value)
    {
        _navigationLog.Enqueue(DateTime.Now.ToString("HH:mm:ss")+" "+value);
        while(_navigationLog.Count>40)_navigationLog.Dequeue();
    }
    private string OriginFile => Path.Combine(_profile,"origin-"+_site+".txt");
    public Action<string>? OriginChanged;
    public Action<string>? Notice;
    internal Action<CoreWebView2>? ConfigureForTest;
    internal Action<CoreWebView2>? ConfigurePopupForTest;
    internal Action<string>? Trace;

    public Source Site => _site;
    public SourceState State {get;private set;}=new(SourceAccess.Unknown,DateTimeOffset.MinValue);
    internal event Action<SourceState>? StateChanged;
    private void Access(SourceAccess state,string? detail=null)
    {
        State=new(state,DateTimeOffset.Now,detail);StateChanged?.Invoke(State);
    }
    internal Uri? Current => Uri.TryCreate(Web?.Source, UriKind.Absolute, out var u) ? u : null;
    internal bool IsShowing => _interactive;
    internal SiteSession(Source site, IntPtr windowHandle, string profile)
    {
        _site = site;
        _connector=site==Source.Sensor?new SensorConnector():new TrackerConnector();
        _profile = profile;
        _parent = windowHandle;
        try
        {
            if(File.Exists(OriginFile) && new FileInfo(OriginFile).Length<256)
            {
                var saved=File.ReadAllText(OriginFile);
                if(Uri.TryCreate(saved,UriKind.Absolute,out var uri) && site.IsPage(uri))_preferredOrigin=uri.GetLeftPart(UriPartial.Authority);
            }
        }
        catch(IOException){} catch(UnauthorizedAccessException){}
    }
    private async Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Trace?.Invoke("Creating WebView2");
        var environment = await WebEnvironmentPool.GetAsync(_profile);
        Trace?.Invoke("Created environment");
        if (_disposed) return;
        var controller = await environment.CreateCoreWebView2ControllerAsync(_parent);
        if (_disposed) { controller.Close(); return; }
        Trace?.Invoke("Created controller");
        _controller = controller;
        controller.IsVisible = false;
        Resize(_bounds);
        var web = controller.CoreWebView2;
        controller.DefaultBackgroundColor = Color.FromArgb(255,24,25,28);
        web.IsMuted = true;
        web.Settings.AreHostObjectsAllowed = false;
        web.Settings.IsWebMessageEnabled = false;
        web.Settings.IsPasswordAutosaveEnabled = false;
        web.Settings.IsGeneralAutofillEnabled = false;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.IsStatusBarEnabled = true;
        web.Settings.IsZoomControlEnabled = true;
        web.Settings.AreDefaultContextMenusEnabled = true;
        web.Settings.IsSwipeNavigationEnabled = false;
        web.PermissionRequested += (_, a) => a.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (_, a) => a.Cancel = true;
        web.NavigationStarting += (_, e) =>
        {
            if (!AllowNavigation(e.Uri))
            {
                e.Cancel = true;
                if (_interactive) Notice?.Invoke("Этот адрес не относится к выбранному сайту или Discord.");
            }
            if(Uri.TryCreate(e.Uri,UriKind.Absolute,out var uri))
                LogNavigation((e.Cancel?"BLOCK ":"OPEN ")+uri.IdnHost+
                    System.Text.RegularExpressions.Regex.Replace(uri.AbsolutePath,@"[0-9]{15,20}","{id}"));
        };
        web.NavigationCompleted+=(_,e)=>LogNavigation("HTTP "+e.HttpStatusCode+" "+e.WebErrorStatus);
        web.NavigationCompleted+=async(_,e)=>{
            if(_interactive && !_disposed && _site.IsPage(Current) && e.IsSuccess)
                await VerifySessionAsync();
        };
        web.SourceChanged += (_, _) =>
        {
            if (!_disposed && Current is { Scheme: "https" } current)
            {
                OriginChanged?.Invoke(current.IdnHost);
                if(_interactive && _site.IsPage(current))RememberOrigin(current);
            }
        };
        web.NewWindowRequested += async (_, e) =>
        {
            e.Handled = true;
            if (!_interactive || _disposed || (!AllowNavigation(e.Uri) && e.Uri!="about:blank")) return;
            using var defer=e.GetDeferral();
            try
            {
                _popup?.Close();
                var popup=new AuthPopup(_parent,_site,environment);
                _popup=popup;
                await popup.InitializeAsync();
                if(_disposed || !_interactive){popup.Close();return;}
                e.NewWindow=popup.Browser;
                ConfigurePopupForTest?.Invoke(popup.Browser);
                popup.Returned=RememberOrigin;
                popup.Closed+=async(_,_)=>{
                    if(ReferenceEquals(_popup,popup))_popup=null;
                    // Closing a child must not abort the parent's OAuth return or SPA refresh.
                    if(!_disposed && _interactive && _site.IsPage(Current))await VerifySessionAsync();
                };
                popup.Show();
            }
            catch(Exception){Notice?.Invoke("Не удалось открыть окно авторизации. Повторите вход.");}
        };
        web.ProcessFailed += (_,a) =>
        {
            if (_disposed) return;
            Trace?.Invoke("Browser: " + a.ProcessFailedKind);
            Notice?.Invoke("Сбой компонента WebView2. Закройте окно и повторите запрос.");
            if (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                _init = null;
                WebEnvironmentPool.Forget(_profile);
                _controller = null;
            }
        };
        ConfigureForTest?.Invoke(web);
        controller.IsVisible = _interactive;
    }

    internal bool AllowNavigation(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        (_site.IsPage(u) || _interactive && (DiscordViewer.Site.IsDiscord(u) || IsAuthHost(_site,u)));

    internal static bool IsAuthHost(Source site,Uri uri)=>uri is {Scheme:"https",IsDefaultPort:true,UserInfo:""} &&
        uri.IdnHost.EndsWith("."+site.Host(),StringComparison.Ordinal);

    internal async Task EnsureAsync()
    {
        try { await (_init ??= StartAsync()); }
        catch { _init = null; throw; }
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    internal void Resize(Rectangle bounds)
    {
        _bounds = bounds;
        if (_controller == null) return;
        var scale = Math.Max(1, _controller.RasterizationScale);
        _controller.Bounds = _interactive && bounds.Width > 0 && bounds.Height > 0
            ? bounds : new Rectangle(0,0,(int)(1344 * scale),(int)(860 * scale));
    }
    internal void Moved() => _controller?.NotifyParentWindowPositionChanged();
    internal void Back() { if (Web?.CanGoBack == true) Web.GoBack(); }
    internal void Refresh() => Web?.Reload();
    internal string ProfileUrl(string? id)=>_preferredOrigin is {} origin?origin+new Uri(_site.Profile(id)).PathAndQuery:_site.Profile(id);
    internal void Home() => Web?.Navigate(ProfileUrl(null));
    internal void SignIn()
    {
        Access(SourceAccess.SigningIn);
        if(_interactive && _site==Source.Sensor)Web?.Navigate(new Uri(new Uri(ProfileUrl(null)),"auth/discord").AbsoluteUri);
    }
    internal async Task<SourceState> VerifySessionAsync()
    {
        if(_disposed || _site!=Source.Sensor || !_site.IsPage(Current))return State;
        var uri=Current!;
        var origin=uri.GetLeftPart(UriPartial.Authority);
        try
        {
            string value="null";
            // ExecuteScript does not await a returned Promise. The result is delivered by
            // a page-local promise slot, without enabling a native host messaging bridge.
            if(value is "{}" or "null")
            {
                string key="__dvAuth_"+Guid.NewGuid().ToString("N");
                await Web!.ExecuteScriptAsync("window["+JsonSerializer.Serialize(key)+"]=null;("+SensorAuthCode+")("+JsonSerializer.Serialize(origin)+").then(v=>window["+JsonSerializer.Serialize(key)+"]=v)");
                for(int i=0;i<45;i++)
                {
                    await Task.Delay(250);
                    if(_disposed || Current?.GetLeftPart(UriPartial.Authority)!=origin)return State;
                    value=await Web.ExecuteScriptAsync("window["+JsonSerializer.Serialize(key)+"]");
                    if(value!="null")break;
                }
                if(!_disposed && _site.IsPage(Current))await Web.ExecuteScriptAsync("delete window["+JsonSerializer.Serialize(key)+"]");
            }
            if(_disposed || Current?.GetLeftPart(UriPartial.Authority)!=origin)return State;
            Access(value switch{"\"session\""=>SourceAccess.SessionConfirmed,"\"login\""=>SourceAccess.LoginRequired,
                "\"challenge\""=>SourceAccess.Challenge,_=>SourceAccess.Unknown});
            LogNavigation("AUTH "+State.Access);
        }
        catch(Exception){if(!_disposed)Access(SourceAccess.Unavailable);}
        return State;
    }
    private void RememberOrigin(Uri uri)
    {
        if(!_site.IsPage(uri))return;
        _preferredOrigin=uri.GetLeftPart(UriPartial.Authority);
        try{Directory.CreateDirectory(_profile);File.WriteAllText(OriginFile,_preferredOrigin);}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    internal async Task PresentAsync(string? id, bool keep)
    {
        _interactive = true;
        _active?.Cancel();
        await EnsureAsync();
        if (!_interactive) return;
        Resize(_bounds);
        _controller!.IsVisible = true;
        string target = ProfileUrl(id);
        var current = Current;
        if (!(keep && _site.IsPage(current)) && current?.AbsoluteUri != target)
            Web!.Navigate(target);
        else if (current != null) OriginChanged?.Invoke(current.IdnHost);
    }

    internal void Hide()
    {
        _interactive = false;
        _popup?.Close();_popup=null;
        if (_controller is null) return;
        _controller.IsVisible = false;
        Web?.Stop();
        // Stop the page before resuming native lookups. The Chromium profile retains the site login.
        Resize(default);
    }

    internal async Task ClearAsync()
    {
        if (_interactive || _active != null) throw new InvalidOperationException("Сначала завершите поиск и закройте окно сайта.");
        await EnsureAsync();
        await Web!.Profile.ClearBrowsingDataAsync();
        _preferredOrigin=null;
        try{if(File.Exists(OriginFile))File.Delete(OriginFile);}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    private async Task<int> LoadAsync(string url, CancellationToken token)
    {
        var complete = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        ulong? navigation = null;
        void Started(object? _, CoreWebView2NavigationStartingEventArgs a)
        {
            if (navigation == null && a.Uri.TrimEnd('/') == url.TrimEnd('/')) navigation = a.NavigationId;
        }
        void Finished(object? _, CoreWebView2NavigationCompletedEventArgs a)
        {
            if (navigation == null || a.NavigationId != navigation) return;
            complete.TrySetResult(a.HttpStatusCode != 0 ? a.HttpStatusCode : a.IsSuccess ? 200 : 0);
        }
        var web = Web!;
        web.Stop();
        web.NavigationStarting += Started;
        web.NavigationCompleted += Finished;
        try
        {
            web.Navigate(url);
            return await complete.Task.WaitAsync(token);
        }
        finally
        {
            if (!_disposed && Web != null)
            {
                web.NavigationStarting -= Started;
                web.NavigationCompleted -= Finished;
            }
        }
    }

    private async Task<string?> RunAsync(string script, string? name, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var before = Current;
        if (_interactive || !_site.IsPage(before)) return null;
        if (!_connector.Allows(before)) return null;
        var origin = before!.GetLeftPart(UriPartial.Authority);
        static string Arg(string val) => JsonSerializer.Serialize(val);
        var expression = "(" + script + ")(" + Arg(origin) + "," + Arg(_site.ToString()) +
                         (name == null ? "" : "," + Arg(name)) + ")";
        var output = await Web!.ExecuteScriptAsync(expression).WaitAsync(token);
        token.ThrowIfCancellationRequested();
        var after = Current;
        if (!_site.IsPage(after) || after!.AbsolutePath != before.AbsolutePath ||
            after.IdnHost != before.IdnHost || output == "null" || output.Length > 24000 || _interactive) return null;
        return output;
    }

    public async Task<Report> LookupAsync(Query q, CancellationToken cancel, Action? began = null)
    {
        var report=await LookupCoreAsync(q,cancel,began);
        switch(report.Kind)
        {
            case ResultKind.Ready:Access(SourceAccess.ProfileConfirmed);break;
            case ResultKind.Login:Access(SourceAccess.LoginRequired);break;
            case ResultKind.Challenge:Access(SourceAccess.Challenge);break;
            case ResultKind.Unavailable:
            case ResultKind.BrowserMissing:
                if(State.Access!=SourceAccess.Unavailable)Access(SourceAccess.Unavailable);
                break;
            case ResultKind.Throttled:Access(SourceAccess.Unavailable,"Источник ограничил частоту запросов.");break;
        }
        return report;
    }
    private async Task<Report> LookupCoreAsync(Query q, CancellationToken cancel, Action? began)
    {
        await _queue.WaitAsync(cancel);
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        try
        {
            if (_interactive) return new(_site, ResultKind.Changed);
            if (_cooldown > DateTimeOffset.UtcNow) return new(_site,ResultKind.Throttled);
            _active = session;
            began?.Invoke();
            session.CancelAfter(TimeSpan.FromSeconds(90));
            var token = session.Token;
            await EnsureAsync().WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if(_interactive)return new(_site,ResultKind.Cancelled);
            session.CancelAfter(TimeSpan.FromSeconds(36));
            // While a lookup is active let the page render its opening animation in
            // the site's own window. A suspended renderer pauses requestAnimationFrame.
            _controller!.IsVisible = true;
            string address=ProfileUrl(q.Id);
            if(_site==Source.Sensor)address+="?authorized=1";
            int http = await LoadAsync(address,token);
            if (http == 429) return RateLimited();
            if (http == 404) return new(_site,ResultKind.Missing);
            if (http == 401) return new(_site,ResultKind.Login);
            if (http == 0 || http >= 500) return new(_site,ResultKind.Unavailable);
            var sw = Stopwatch.StartNew();
            bool sent = false;
            TimeSpan? gating = null;
            Report? last = null;
            int stable = 0;
            string? lastState = null;
            string? found = null;
            bool sessionChecked=false,sessionConfirmed=false;
            while (sw.Elapsed < TimeSpan.FromSeconds(15))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(sw.Elapsed.TotalSeconds < 3 ? 230 : 450), token);
                var uri = Current;
                if (!_site.IsPage(uri)) continue;
                var id = _site.ReadId(uri);
                if (id != null && q.IsNumber && id != q.Id) return new(_site, ResultKind.Mismatch);
                if (id != null && !q.IsNumber && sent && Query.DateOf(id) != null) found = id;

                var raw = await RunAsync(InspectCode, null, token);
                if (raw == null) continue;
                var state = JsonSerializer.Deserialize<Snapshot>(raw,Options);
                if (state == null) continue;
                if (state.State != lastState) { Trace?.Invoke(state.State); lastState = state.State; }
                switch (state.State)
                {
                    case "verify":
                        gating ??= sw.Elapsed;
                        if (sw.Elapsed - gating > TimeSpan.FromSeconds(6)) return new(_site,ResultKind.Challenge);
                        break;
                    case "notice": return new(_site,ResultKind.Changed,found);
                    case "login":
                        if(_site==Source.Sensor && sw.ElapsedMilliseconds<2500)break;
                        if(_site==Source.Sensor && !sessionChecked)
                        {
                            var checkedState=await VerifySessionAsync().WaitAsync(token);
                            sessionChecked=true;sessionConfirmed=checkedState.Access==SourceAccess.SessionConfirmed;
                        }
                        if(sessionConfirmed && sw.ElapsedMilliseconds<12000)break;
                        if(sessionConfirmed)return new(_site,ResultKind.Restricted,found);
                        Access(SourceAccess.LoginRequired);
                        return new(_site,ResultKind.Login,found);
                    case "limit": return RateLimited();
                    case "missing": return new(_site,ResultKind.Missing);
                    case "choice": return new(_site,ResultKind.Ambiguous);
                    case "search":
                        gating = null;
                        if (q.IsNumber || sent || sw.ElapsedMilliseconds < 600) break;
                        sent = await RunAsync(SearchCode, q.Value, token) == "true";
                        Trace?.Invoke("Submitted " + sent);
                        break;
                    case "profile" when _connector.Allows(uri) && (q.IsNumber || sent):
                        var data = Profiles.Parse(_site, q, id, state);
                        if (data?.Kind == ResultKind.Mismatch) return data;
                        if (data != null)
                        {
                            if (last?.Data != null && data.Data != null && last.Id == data.Id &&
                                data.Data.Select(f=>f with{ObservedAt=null}).SequenceEqual(last.Data.Select(f=>f with{ObservedAt=null}))) stable++;
                            else stable = 0;
                            last = data;
                            if (stable >= 2 && sw.ElapsedMilliseconds > 950){
                                Access(SourceAccess.ProfileConfirmed);
                                _rateFailures=0;
                                try{return await CaptureSectionsAsync(data,token);}
                                catch(OperationCanceledException) when(!cancel.IsCancellationRequested)
                                {return data with{Sections=[new("Дополнительные вкладки","Проверка прервана, основной профиль сохранён")]};}
                            }
                        }
                        break;
                }
            }
            return last ?? new Report(_site,http == 403 ? ResultKind.Challenge : ResultKind.Changed,found);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            if (!_interactive && !_disposed) Web?.Stop();
            return new(_site,_interactive ? ResultKind.Cancelled : ResultKind.Unavailable);
        }
        catch (WebView2RuntimeNotFoundException) { return new(_site, ResultKind.BrowserMissing); }
        catch (DllNotFoundException) { return new(_site,ResultKind.BrowserMissing); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Access(SourceAccess.Unavailable,ex is System.Runtime.InteropServices.COMException && ex.HResult==unchecked((int)0x8007139F)
                ?"Профиль WebView2 занят другой версией приложения.":"Не удалось получить ответ источника.");
            LogNavigation("ERROR "+ex.GetType().Name+" "+ex.HResult);
            Trace?.Invoke(ex.GetType().Name + " " + ex.HResult);
            Debug.WriteLine("WebView2 " + _site + ": " + ex.GetType().Name);
            return new(_site,ResultKind.Unavailable);
        }
        finally
        {
            if (cancel.IsCancellationRequested && !_interactive && !_disposed) Web?.Stop();
            if (!_interactive && !_disposed && _controller != null) _controller.IsVisible = false;
            _active = null;
            _queue.Release();
        }
    }
    private Report RateLimited()
    {
        _rateFailures=Math.Min(_rateFailures+1,5);
        _cooldown = DateTimeOffset.UtcNow.AddSeconds(Math.Min(900,60*Math.Pow(2,_rateFailures-1)));
        return new(_site, ResultKind.Throttled);
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _popup?.Close();_popup=null;
        _active?.Cancel();
        _controller?.Close();
        _controller = null;
    }
}
