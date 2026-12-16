using System.Windows;
using System.Windows.Controls;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private void ShowPersonCard(string id)
    {
        if(!Query.IsId(id))return;
        CloseDialog();
        var reports=_store.ProfileReports(id);
        var source=reports.FirstOrDefault()?.Site??Source.Tracker;
        string tab="Профиль";
        int limit=40;
        void Render()
        {
            CloseDialog();
            var cancel=new CancellationTokenSource();
            var person=_store.GetPerson(id);
            var available=reports.Where(r=>r.Site==source).ToList();
            var latest=available.FirstOrDefault();
            string name=latest?.Data?.FirstOrDefault(f=>f.Name=="Отображаемое имя")?.Value ??
                latest?.Data?.FirstOrDefault(f=>f.Name=="Имя пользователя")?.Value ??
                (person.Name.Length>0?person.Name:id);
            var body=V();
            body.Children.Add(T(name,20,Text,true,true).M(b:4));
            var identity=new WrapPanel();
            identity.Children.Add(Btn(T(id,12.5,Muted),()=>Copy(id),29).Tip("Копировать Discord ID").M(r:8));
            identity.Children.Add(LabelBtn(person.Watching?"В наблюдении":"Наблюдать",()=>{
                var current=_store.GetPerson(id);current.Watching=!current.Watching;_store.Save(current);
                if(_watchView)RenderWatch();Render();
            },Glyph.Pin,h:30).M(r:8));
            identity.Children.Add(Btn(T("Новый запрос",12.5,Peach),()=>{
                CloseDialog();_archive=false;NewChat();Send(new(id,true));
            },30));
            body.Children.Add(identity.M(b:12));
            var sources=new WrapPanel();
            foreach(var s in Site.All)
            {
                var choice=s;
                sources.Children.Add(Btn(T(s.Name(),13,s==source?Text:Muted,true),()=>{
                    source=choice;limit=40;Render();
                },33,s==source?Selected:Blank,Hover).M(r:6,b:4));
            }
            body.Children.Add(sources);
            var tabs=new WrapPanel();
            foreach(var title in new[]{"Профиль","Снимки","Имена","Медиа","Знакомые","Заметка"})
            {
                string choice=title;
                tabs.Children.Add(Btn(T(title,12.5,title==tab?Peach:Muted,title==tab),()=>{
                    tab=choice;limit=40;Render();
                },32,title==tab?Selected:Blank,Hover).M(r:4,b:3));
            }
            body.Children.Add(tabs.M(t:5,b:12));
            if(tab=="Заметка")
            {
                var note=Entry("Личная заметка",14,12000);note.AcceptsReturn=true;note.Height=125;
                note.TextWrapping=TextWrapping.Wrap;note.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;note.Text=person.Note;
                var tags=Entry("Метки через запятую",14,400);tags.Text=string.Join(", ",person.Tags);
                body.Children.Add(Box(Side,8,note,Edge,12));
                body.Children.Add(T("Метки через запятую",13,Muted).M(t:12,b:6));
                body.Children.Add(Field(tags,"Метки"));
                body.Children.Add(LabelBtn("Сохранить заметку",()=>{
                    var current=_store.GetPerson(id);current.Note=note.Text.Trim();
                    current.Tags=tags.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                        .Select(t=>t[..Math.Min(t.Length,32)]).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
                    _store.Save(current);if(_watchView)RenderWatch();
                    Notify("Заметка сохранена");
                },Glyph.Check).Left().M(t:12));
                body.Children.Add(Para("Заметка общая для всех чатов и источников. Перед переходом на другую вкладку сохраните изменения.",12.5,Soft).M(t:8));
            }
            else if(latest==null)
                body.Children.Add(Para("Сохранённых данных этого источника пока нет. Выполните новый запрос по ID.",14,Muted).M(t:10,b:12));
            else if(tab=="Профиль")
            {
                body.Children.Add(Para("Получено "+Stamp(latest)+(latest.Kind==ResultKind.Manual?" · ручная вставка":""),12.5,Soft).M(b:12));
                var attempt=person.Results.FirstOrDefault(r=>r.Site==source);
                if(attempt!=null && attempt.Kind!=ResultKind.Ready && attempt.Checked>=latest.Checked)
                    body.Children.Add(Para("Последняя попытка: "+attempt.Status+". Ниже сохранённый успешный ответ.",13,Peach).M(b:10));
                foreach(var field in latest.Data??[])
                {
                    var row=Grid("145 *");
                    row.Put(T(field.Name,13,Muted).M(r:10,t:6,b:6));
                    row.Put(Btn(Para(FieldText(field),14,Text).Left(),()=>{
                        if(field.Name is "Аватар" or "Баннер")OpenProfileMedia(available,field);
                        else if(field.Name=="Знакомые"){tab="Знакомые";Render();}
                        else Copy(field.Value);
                    },0,Blank,Hover,pad:5).M(b:2),1);
                    body.Children.Add(row);
                }
                if(person.Note.Length>0)body.Children.Add(V(LineH().M(t:12,b:12),T("Личная заметка",13,Soft,true),Para(person.Note,14,Muted).M(t:5)));
                foreach(var section in latest.Sections)body.Children.Add(Para(section.Name+" · "+section.Status,12,Soft).M(t:6));
            }
            else if(tab=="Снимки")
            {
                body.Children.Add(LabelBtn("Сравнить два снимка",()=>ShowSnapshotComparison(id,reports,source,Render),Glyph.Layer).Left().M(b:12));
                body.Children.Add(Para("Сохранённые ответы из чатов и наблюдения. Даты относятся к получению данных.",12.5,Soft).M(b:6));
                foreach(var report in available.Take(limit))
                {
                    var selected=report;
                    var row=Grid("* a a");
                    row.Put(V(T(Stamp(report),14,Text,true),T((report.Kind==ResultKind.Manual?"Ручная вставка":"Профиль")+
                        " · полей "+report.Data!.Count,12,Soft).M(t:3)));
                    row.Put(Btn(T("Смотреть",12.5,Peach),()=>ShowSavedSnapshot(selected,Render),30).M(r:6),1);
                    row.Put(Btn(T("Сравнить",12.5,Muted),()=>ShowSnapshotComparison(id,reports,source,Render,selected),30),2);
                    body.Children.Add(row.M(t:7,b:7));
                }
                if(available.Count>limit)body.Children.Add(LabelBtn("Ещё снимки",()=>{limit+=40;Render();}).Left().M(t:10));
            }
            else if(tab=="Имена")
            {
                var names=available.SelectMany(r=>(r.Data??[]).Where(f=>f.Name is "Имя пользователя" or "Отображаемое имя")
                    .Select(f=>(Kind:f.Name,Value:f.Value,When:Stamp(r)))
                    .Concat(r.History.Where(h=>h.Kind=="Имя").Select(h=>(Kind:"История источника",Value:h.Value,When:h.Date??"Дата не указана"))))
                    .GroupBy(n=>(n.Kind,n.Value)).Select(g=>g.First()).ToList();
                body.Children.Add(Para("Имена из сохранённых снимков и доступной истории "+source.Name()+". Дата снимка означает время получения.",12.5,Soft).M(b:12));
                if(names.Count==0)body.Children.Add(Para("История имён пока не получена."));
                foreach(var nameItem in names.Take(limit))
                {
                    var item=nameItem;
                    body.Children.Add(Btn(V(Para(item.Value,14,Text),Para(item.Kind+" · "+item.When,12,Soft).M(t:3)).Left(),
                        ()=>Copy(item.Value),0,Blank,Hover,pad:5).M(t:6,b:8));
                }
                if(names.Count>limit)body.Children.Add(LabelBtn("Ещё имена",()=>{limit+=40;Render();}).Left().M(t:10));
            }
            else if(tab=="Медиа")
            {
                var media=ProfileMedia.Collect(available);
                body.Children.Add(Para("Аватары и баннеры из сохранённых снимков и истории источника. Нажмите изображение для полноэкранного просмотра.",13,Muted).M(b:12));
                if(media.Count==0)body.Children.Add(Para("Доступных изображений в снимках пока нет."));
                var tiles=new WrapPanel();
                foreach(var item in media.Take(limit))
                {
                    var chosen=item;
                    var image=new Image{Height=100,Stretch=System.Windows.Media.Stretch.Uniform};
                    var hint=Para("Загрузка…",12,Soft).Center();
                    var viewport=Grid();viewport.Height=112;viewport.Put(image);viewport.Put(hint);
                    var tile=V(viewport,T(item.Kind,13,Text,true).M(t:9),
                        T(item.DateLabel??item.Observed.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),11.5,Soft).M(t:3));
                    var button=Btn(tile,()=>OpenMedia(media,media.IndexOf(chosen)),0,Side,Hover,pad:12).Name(item.Kind+" · На весь экран");
                    button.Width=160;tiles.Children.Add(button.M(r:8,b:9));
                    FillImage(image,hint,item.Url,cancel.Token);
                }
                body.Children.Add(tiles);
                if(media.Count>limit)body.Children.Add(LabelBtn("Ещё изображения",()=>{limit+=40;Render();}).Left().M(t:10));
            }
            else if(tab=="Знакомые")
            {
                body.Children.Add(Para((latest.RelationLabel??"Знакомые")+" · "+source.Name(),14,Text).M(b:5));
                body.Children.Add(Para(latest.RelationsComplete?"Источник предоставил полный список.":"Доступная часть списка. Отсутствие человека не доказывает прекращение знакомства.",12.5,Soft).M(b:9));
                var people=latest.RelatedPeople.Count>0?latest.RelatedPeople:
                    (latest.Data?.FirstOrDefault(f=>f.Name=="Знакомые")?.Value??"").Split('\n',StringSplitOptions.RemoveEmptyEntries)
                        .Where(Query.IsId).Select(value=>new RelatedPerson(value,"")).ToList();
                if(people.Count==0)body.Children.Add(Para("В этом снимке знакомые не получены или список пуст."));
                foreach(var related in people.Take(limit))
                {
                    var chosen=related;
                    var row=Grid("* a");
                    row.Put(V(T(related.Name.Length>0?related.Name:related.Id,14,Text,true),T(related.Id,12,Soft).M(t:2)));
                    row.Put(Btn(T("Карточка",12.5,Peach),()=>ShowPersonCard(chosen.Id),31),1);
                    body.Children.Add(row.M(t:5,b:5));
                }
                if(people.Count>limit)body.Children.Add(LabelBtn("Ещё знакомые",()=>{limit+=40;Render();}).Left().M(t:10));
            }
            Prompt("Карточка человека",body,null,"Закрыть",null,width:780);
            _dismiss=()=>{cancel.Cancel();cancel.Dispose();};
        }
        Render();
    }
    private static string Stamp(Report r)=>r.Checked.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");
    private static string FieldText(Field? field)=>field==null?"Не получено":
        field.Availability==FieldAvailability.Removed?"Удалено источником":
        field.Name is "Аватар" or "Баннер"?"Посмотреть изображение":
        field.Name=="Знакомые"?field.Value.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length+" человек"+(field.Complete?"":" · часть списка"):field.Value;
    private void ShowSavedSnapshot(Report report,Action back)
    {
        CloseDialog();
        var body=V(Para(report.Site.Name()+" · "+Stamp(report)+(report.Kind==ResultKind.Manual?" · ручная вставка":""),13,Soft).M(b:12));
        foreach(var field in report.Data??[])
        {
            var chosen=field;
            body.Children.Add(T(field.Name,13,Muted,true).M(t:8,b:4));
            if(field.Name is "Аватар" or "Баннер")
                body.Children.Add(Btn(T(FieldText(field),14,Peach),()=>OpenProfileMedia([report],chosen),32).Left());
            else body.Children.Add(Para(field.Value.Length>0?FieldText(field):"Пустое значение",14,Text));
        }
        body.Children.Add(LabelBtn("Вернуться к карточке",back,Glyph.Back).Left().M(t:18));
        Prompt("Сохранённый снимок",body,null,"Закрыть",null,width:700);
    }
    private void OpenProfileMedia(IEnumerable<Report> reports,Field selected)
    {
        var media=ProfileMedia.Collect(reports).Where(i=>i.Kind==selected.Name).ToList();
        int at=media.FindIndex(i=>MediaIdentity.Of(i.Url)==MediaIdentity.Of(selected.Value));
        if(at<0){Notify(selected.Availability==FieldAvailability.Removed?"Изображение удалено источником":"Нет доступного изображения",true);return;}
        OpenMedia(media,at);
    }
}
