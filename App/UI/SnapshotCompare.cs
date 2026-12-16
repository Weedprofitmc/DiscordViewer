using System.Windows;
using System.Windows.Controls;
using static DiscordViewer.Ui;
namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private void ShowSnapshotComparison(string id,List<Report> reports,Source source,Action back,Report? selected=null)
    {
        var snapshots=reports.Where(r=>r.Site==source && r.Id==id).OrderByDescending(r=>r.Checked).ToList();
        if(snapshots.Count<2)
        {
            CloseDialog();
            Prompt("Сравнение снимков",V(Para("Нужны два сохранённых снимка этого источника. Повторите запрос или обновите наблюдение.",14),
                LabelBtn("К карточке",back,Glyph.Back).Left().M(t:15)),null,cancel:null,width:540);return;
        }
        var before=selected??snapshots[1];var after=snapshots[0];
        if(ReferenceEquals(before,after))before=snapshots[1];
        bool all=false;
        void Pick(bool first)
        {
            int limit=40;
            void List()
            {
                CloseDialog();var body=V(Para(source.Name()+" · "+id,13,Muted).M(b:10));
                foreach(var item in snapshots.Take(limit))
                {
                    var chosen=item;
                    body.Children.Add(Btn(V(T(Stamp(item),14,Text,true),T((item.Kind==ResultKind.Manual?"Ручная вставка":"Снимок")+
                        " · "+item.Data!.Count+" полей",12,Soft).M(t:3)),()=>{
                            if(first)before=chosen;else after=chosen;Render();
                        },48,Blank,Hover,pad:9).M(b:4));
                }
                if(snapshots.Count>limit)body.Children.Add(LabelBtn("Ещё снимки",()=>{limit+=40;List();}).Left().M(t:10));
                body.Children.Add(LabelBtn("Назад",Render,Glyph.Back).Left().M(t:12));
                Prompt("Выберите снимок",body,null,"Закрыть",null,width:600);
            }
            List();
        }
        void Render()
        {
            CloseDialog();
            var cancel=new CancellationTokenSource();
            if(before.Checked>after.Checked)(before,after)=(after,before);
            var body=V(Para(source.Name()+" · "+id,13,Soft).M(b:12));
            var dates=Grid("* *");
            dates.Put(V(T("Раньше",12.5,Muted),Btn(T(Stamp(before),13.5,Text,true),()=>Pick(true),36,Side,Hover).M(t:5,r:5)));
            dates.Put(V(T("Позже",12.5,Muted),Btn(T(Stamp(after),13.5,Text,true),()=>Pick(false),36,Side,Hover).M(t:5,l:5)),1);
            body.Children.Add(dates);
            if(before.Kind==ResultKind.Manual || after.Kind==ResultKind.Manual)
                body.Children.Add(Para("Один из снимков добавлен вручную из текста.",12.5,Peach).M(t:9));
            body.Children.Add(Btn(T(all?"Показать только различия":"Показать все поля",12.5,Peach),()=>{all=!all;Render();},32).Left().M(t:9,b:10));
            var deltas=SnapshotComparison.Compare(before,after);
            var visible=deltas.Where(d=>all || !d.Same).ToList();
            if(visible.Count==0)body.Children.Add(Para("Доступные значения совпадают.",15,Mint).M(t:12,b:12));
            foreach(var delta in visible)
            {
                body.Children.Add(LineH().M(t:7,b:12));
                body.Children.Add(Para(delta.Name+" · "+delta.State,13,delta.Same?Muted:Peach).M(b:8));
                var pair=Grid("* *");
                if(delta.Name is "Аватар" or "Баннер")
                {
                    var links=new[]{(Field:delta.Before,Report:before),(Field:delta.After,Report:after)}
                        .Where(v=>v.Field is {Availability:FieldAvailability.Available} && Uri.TryCreate(v.Field.Value,UriKind.Absolute,out var uri) && MediaIdentity.Allowed(uri))
                        .Select(v=>new ProfileMedia(source,delta.Name,v.Field!.Value,v.Report.Checked)).ToList();
                    for(int i=0;i<2;i++)
                    {
                        var field=i==0?delta.Before:delta.After;
                        string value=FieldText(field);
                        int at=field==null?-1:links.FindIndex(l=>l.Url==field.Value);
                        pair.Put<FrameworkElement>(at>=0?
                            ImagePreview(i==0?"До":"После",field!.Value,field.Availability,cancel.Token,()=>OpenMedia(links,at)).M(l:i==0?0:6,r:i==0?6:0):
                            Para(value,13,Soft),i);
                    }
                }
                else
                {
                    string a=delta.Before?.Availability==FieldAvailability.Removed?"Удалено источником":delta.Before?.Value??"Не получено";
                    string b=delta.After?.Availability==FieldAvailability.Removed?"Удалено источником":delta.After?.Value??"Не получено";
                    pair.Put(ChangedText(a,b,false).M(r:9));
                    pair.Put(ChangedText(b,a,true).M(l:9),1);
                }
                body.Children.Add(pair);
                if(delta.Name=="Знакомые" && delta.Before!=null && delta.After!=null)
                    body.Children.Add(Para(RelationDelta(new(source,after.Checked,"Знакомые",delta.Before.Value,delta.After.Value){
                        OldField=delta.Before,NewField=delta.After}),12.5,Muted).M(t:8));
            }
            body.Children.Add(LabelBtn("К карточке",back,Glyph.Back).Left().M(t:18));
            Prompt("Сравнение снимков",body,null,"Закрыть",null,width:800);
            _dismiss=()=>{cancel.Cancel();cancel.Dispose();};
        }
        Render();
    }
}
