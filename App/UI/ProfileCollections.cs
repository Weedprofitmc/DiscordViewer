using System.Windows;
using System.Windows.Controls;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private void SourceHistory(Report report)
    {
        var list=V();
        if(report.History.Count==0)list.Children.Add(Para("В доступных вкладках история не получена.",14,Muted));
        foreach(var item in report.History.Take(100))
        {
            var row=Grid("* a");
            row.Put(Para(item.Kind+"  ·  "+(item.Date??"Дата не указана"),13,Soft));
            row.Put(Btn(T(item.Kind is "Аватар" or "Баннер"?"Посмотреть":"Копировать",12.5,Peach),()=>{
                if(item.Kind is "Аватар" or "Баннер")
                {
                    var media=ProfileMedia.Collect([report]);
                    int at=media.FindIndex(m=>m.Kind==item.Kind && MediaIdentity.Of(m.Url)==MediaIdentity.Of(item.Value));
                    if(at>=0)OpenMedia(media,at);
                }
                else Copy(item.Value);
            },29),1);
            list.Children.Add(row.M(t:8));
            if(item.Kind is not ("Аватар" or "Баннер"))list.Children.Add(Para(item.Value,14,Text).M(t:4,b:9));
        }
        foreach(var section in report.Sections)list.Children.Add(Para(section.Name+"  ·  "+section.Status,12.5,Muted).M(t:7));
        Prompt("История из "+report.Site.Name(),list,null,cancel:null,width:550);
    }
    private void RelatedPeople(Report report)
    {
        var people=report.RelatedPeople.Count>0?report.RelatedPeople:
            (report.Data?.FirstOrDefault(f=>f.Name=="Знакомые")?.Value??"").Split('\n',StringSplitOptions.RemoveEmptyEntries)
                .Where(Query.IsId).Select(id=>new RelatedPerson(id,"")).ToList();
        var body=V();
        body.Children.Add(Para((report.RelationLabel??"Знакомые")+"  ·  "+report.Site.Name(),14,Text).M(b:6));
        body.Children.Add(Para(report.RelationsComplete?"Источник предоставил полный список.":"Показана доступная часть списка. Порядок и состав выдачи могут меняться.",12.5,Soft).M(b:12));
        if(people.Count==0)body.Children.Add(Para("В прочитанном разделе список пуст.",14,Muted));
        foreach(var person in people.Take(100))
        {
            var row=Grid("* a a");
            row.Put(V(T(person.Name.Length>0?person.Name:person.Id,14,Text,true),T(person.Id,12,Soft).M(t:2)));
            row.Put(IconBtn(Glyph.Search,"Открыть профиль",()=>{CloseDialog();_archive=false;NewChat();Send(new(person.Id,true));}),1);
            row.Put(IconBtn(Glyph.Pin,"Добавить в наблюдение",()=>{
                var saved=_store.GetPerson(person.Id);saved.Watching=true;
                if(saved.Name.Length==0)saved.Name=person.Name;_store.Save(saved);Notify("Добавлен в наблюдение");
            }),2);
            body.Children.Add(row.M(t:7,b:7));
        }
        Prompt("Знакомые по данным источника",body,null,cancel:null,width:550);
    }
    private void CurrentImage(Report report,Field field)
    {
        OpenProfileMedia(report.Id!=null?_store.ProfileReports(report.Id,[report]):[report],field);
    }
}
