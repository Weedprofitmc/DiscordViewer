using Microsoft.Win32;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private readonly DispatcherTimer _draftTimer=new(){Interval=TimeSpan.FromMilliseconds(500)};
    private readonly Border _packetBar=Box(Blank);
    private CancellationTokenSource? _packetCancel;
    private readonly TextBlock _packetLabel=T("",12.5,Muted);
    private int _matchIndex=-1;
    private void InitializeConversationTools()
    {
        _input.Text=_current?.Draft??"";
        _draftTimer.Tick+=(_,_)=>{_draftTimer.Stop();FlushDraft();};
        _input.TextChanged+=(_,_)=>{_draftTimer.Stop();_draftTimer.Start();};
    }
    private void FlushDraft()
    {
        _draftTimer.Stop();
        if(_closed || _watchView || _eventsView || _archive)return;
        if(_current==null && _input.Text.Length>0)
        {
            var chat=new Chat();_store.Create(chat);_chats.Insert(0,chat);_current=chat;
            _prefs.LastChat=chat.Key;_store.Save(_prefs);RefreshList();
        }
        if(_current!=null && _chats.Contains(_current) && _current.Draft!=_input.Text)
        {_current.Draft=_input.Text;_store.Save(_current);}
    }
    private void FindInChat()
    {
        if(_current==null)return;
        var query=Entry("Найти в чате",15,200);query.Text=_resultTerm;
        var hint=Para("Введите от трёх символов. Поиск включает сохранённые ответы и заметки.",13,Muted);
        Prompt("Поиск в чате",V(Field(query,"ID, имя или текст ответа"),hint.M(t:10)),()=>{
            string text=query.Text.Trim();
            if(text.Length<3){hint.Text="Для поиска нужно хотя бы три символа.";return;}
            _resultTerm=text;CloseDialog();ShowSelection();
        },"Найти",focus:query);
    }
    private void NavigateMatch(int direction)
    {
        if(_loaded.Count==0)return;
        _matchIndex=(_matchIndex+direction+_loaded.Count)%_loaded.Count;
        foreach(var row in _rows.Values){row.BorderBrush=Blank;row.BorderThickness=new(0);}
        if(_rows.TryGetValue(_loaded[_matchIndex].Key,out var selected))
        {
            selected.BorderBrush=Coral;selected.BorderThickness=new(1);selected.CornerRadius=new(8);
            selected.BringIntoView();
        }
    }
    private async void SubmitPacket()
    {
        string input=_input.Text;
        var rows=Batch.Parse(input);
        if(rows.Count==0){Error(Query.Help);return;}
        var valid=rows.Where(r=>r.Query!=null).Select(r=>r.Query!).Distinct().ToList();
        if(valid.Count==0){Error(rows[0].Error??Query.Help);return;}
        var errors=rows.Where(r=>r.Error!=null).ToList();
        if(valid.Count==1 && errors.Count==0){Send(valid[0]);return;}
        if(_packetCancel!=null){Notify("Пакет уже выполняется. Дождитесь завершения или отмените его.");return;}
        if(errors.Count>0)
        {
            Prompt("Проверьте строки",V(Para("Будут отправлены корректные запросы  ·  "+valid.Count,14,Text),
                Para(string.Join("\n",errors.Select(r=>"Строка "+r.Line+" · "+r.Error)),13,Peach).M(t:12)),()=>{
                    CloseDialog();_=RunPacket(valid);
                },"Отправить корректные",width:540);
            return;
        }
        await RunPacket(valid);
    }
    private async Task RunPacket(List<Query> queries)
    {
        if(_packetCancel!=null || _closed)return;
        if(_current==null)NewChat();
        var chat=_current!;
        _resultTerm="";
        using var cancel=new CancellationTokenSource();_packetCancel=cancel;
        var row=Grid("* a");
        row.Put(_packetLabel);
        row.Put(IconBtn(Glyph.Stop,"Отменить оставшиеся запросы",cancel.Cancel,28,15,Red),1);
        _packetBar.Child=row;_packetBar.Visibility=queries.Count>1?Visibility.Visible:Visibility.Collapsed;
        try
        {
            for(int i=0;i<queries.Count;i++)
            {
                if(cancel.IsCancellationRequested || _closed || !_chats.Contains(chat))break;
                _packetLabel.Text="Запрос "+(i+1)+" из "+queries.Count+"  ·  "+queries[i].Label;
                await SendToChat(queries[i],chat,cancel.Token,i==0);
            }
        }
        catch(OperationCanceledException){}
        catch(Exception){if(!_closed)Notify("Пакет не завершён. Сохранённые ответы доступны в чате.",true);}
        finally
        {
            _packetCancel=null;_packetBar.Visibility=Visibility.Collapsed;
            if(!_closed)Notify(cancel.IsCancellationRequested?"Оставшиеся запросы отменены":"Пакет завершён");
        }
    }
    private void SaveJson(Chat chat)
    {
        var dialog=new SaveFileDialog{Filter="JSON (*.json)|*.json",DefaultExt=".json",AddExtension=true,OverwritePrompt=true,
            FileName="DiscordViewer-"+chat.Key.ToString("N")[..8]+".json"};
        if(dialog.ShowDialog(this)!=true)return;
        try
        {
            var entries=_store.Entries(chat.Key);
            var people=entries.Select(e=>e.KnownId).OfType<string>().Distinct().Select(_store.GetPerson).ToList();
            var export=new{format="DiscordViewer",version=2,exportedAt=DateTimeOffset.Now,chat,entries,people};
            File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(export,new JsonSerializerOptions{WriteIndented=true,IgnoreReadOnlyProperties=true}),new UTF8Encoding(false));
            Notify("JSON сохранён");
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){Notify("Не удалось записать JSON.",true);}
    }
}
