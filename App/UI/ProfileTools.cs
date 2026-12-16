using System.Windows;
using System.Windows.Controls;
using static DiscordViewer.Ui;

namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private UIElement ProfileTools(Lookup entry)
    {
        var tools=new WrapPanel();
        if(entry.KnownId is {} id)
        {
            var person=_store.GetPerson(id);
            tools.Children.Add(Btn(H(Graphic.Icon(Glyph.At,Soft,14),T("Карточка",12.5,Peach).M(6)),()=>ShowPersonCard(id),29).M(r:6));
            tools.Children.Add(Btn(H(Graphic.Icon(Glyph.Edit,Soft,14),T(person.Note.Length>0?"Заметка · есть":"Заметка",12.5,Muted).M(6)),
                ()=>EditNote(id),29).M(r:6));
            tools.Children.Add(Btn(H(Graphic.Icon(Glyph.Pin,person.Watching?Coral:Soft,14),T(person.Watching?"В наблюдении":"Наблюдать",12.5,person.Watching?Peach:Muted).M(6)),
                ()=>{var p=_store.GetPerson(id);p.Watching=!p.Watching;_store.Save(p);RefreshEntry(entry);Notify(p.Watching?"Добавлен в наблюдение":"Убран из наблюдения");},29).M(r:6));
        }
        tools.Children.Add(Btn(T("Сравнить источники",12.5,Muted),()=>Compare(entry),29).M(r:6));
        tools.Children.Add(Btn(T("История",12.5,Muted),()=>Changes(entry),29));
        return tools.M(t:3,b:5);
    }
    private void EditNote(string id)
    {
        var person=_store.GetPerson(id);
        var input=Entry("Личная заметка",14,12000);
        input.AcceptsReturn=true;input.TextWrapping=TextWrapping.Wrap;input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        input.Height=160;input.VerticalContentAlignment=VerticalAlignment.Top;input.Text=person.Note;
        Prompt("Заметка к профилю",V(T(id,13,Soft).M(b:12),Box(Side,8,input,Edge,12)),
            ()=>{person.Note=input.Text.Trim();_store.Save(person);CloseDialog();if(_watchView)RenderWatch();else foreach(var e in _loaded.ToArray())RefreshEntry(e);},
            "Сохранить",focus:input,width:515);
    }
    private void Compare(Lookup entry)
    {
        var data=entry.Results.Where(r=>r.HasFields).ToList();
        var body=V();
        if(entry.Conflict)body.Children.Add(Para("Источники вернули разные ID. Значения относятся к разным аккаунтам.",14,Peach).M(b:12));
        foreach(var name in data.SelectMany(r=>r.Data!).Select(f=>f.Name).Distinct())
        {
            var vals=data.Select(r=>(Report:r,Value:r.Data!.FirstOrDefault(f=>f.Name==name)?.Value)).Where(v=>v.Value!=null).ToList();
            bool same=vals.Count>1 && vals.Select(v=>v.Value).Distinct().Count()==1 && !entry.Conflict;
            body.Children.Add(T(name,13,Muted,true).M(t:10,b:4));
            if(same)body.Children.Add(Para(vals[0].Value!,15,Text));
            foreach(var value in vals)
                body.Children.Add(Para(value.Report.Site.Name()+(same?"  ·  совпадает":"  ·  "+value.Value),12.5,same?Soft:Peach).M(t:3));
        }
        foreach(var r in entry.Results.Where(r=>!r.HasFields))
            body.Children.Add(Para(r.Site.Name()+"  ·  "+r.Status,14,Muted).M(t:10));
        Prompt("Сравнение источников",body,null,cancel:null,width:520);
    }
    private void Changes(Lookup entry)
    {
        var body=V();
        var history=_store.Related(entry);
        var previous=history.FirstOrDefault(e=>e.Time<entry.Time && e.Results.Any(r=>r.HasFields));
        if(previous==null)body.Children.Add(Para("Для сравнения изменений нужен ещё один сохранённый ответ этого профиля.").M(b:12));
        else
        {
            body.Children.Add(T("С предыдущего запроса",14,Text,true).M(b:8));
            var changes=0;
            foreach(var now in entry.Results.Where(r=>r.HasFields))
            {
                var old=previous.Results.FirstOrDefault(r=>r.Site==now.Site && r.HasFields);
                if(old==null)continue;
                foreach(var field in now.Data!)
                {
                    var before=old.Data!.FirstOrDefault(f=>f.Name==field.Name)?.Value;
                    if(before==field.Value)continue;
                    changes++;
                    body.Children.Add(Para(now.Site.Name()+"  ·  "+field.Name,12.5,Soft).M(t:8));
                    body.Children.Add(Para((before??"Нет данных")+"  →  "+field.Value,14,Peach));
                }
            }
            if(changes==0)body.Children.Add(Para("В доступных полях изменений нет.",14,Mint));
        }
        body.Children.Add(LineH().M(t:16,b:12));
        foreach(var e in history.Prepend(entry).OrderByDescending(e=>e.Time).Take(100))
        {
            body.Children.Add(T(e.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),13.5,Text,true).M(t:10));
            foreach(var r in e.Results)body.Children.Add(Para(r.Site.Name()+"  ·  "+r.Status,12.5,Soft));
            body.Children.Add(Btn(T("Копировать снимок",12.5,Peach),()=>Copy(Transcript.Answer(e)),29).Left());
        }
        Prompt("История профиля",body,null,cancel:null,width:540);
    }
}
