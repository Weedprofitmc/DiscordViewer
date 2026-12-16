using Microsoft.Win32;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using static DiscordViewer.Ui;

namespace DiscordViewer;
internal sealed partial class ViewerWindow
{
    private void BackupMenu()
    {
        var body=V(Para("Копия содержит чаты, заметки и список наблюдения. Для переноса на другой компьютер задайте пароль. Сеансы входа на сайты в копию не входят.",14).M(b:18));
        body.Children.Add(LabelBtn("Создать копию",()=>BackupPassword(false),Glyph.Save).Left().M(b:10));
        body.Children.Add(LabelBtn("Восстановить из файла",()=>BackupPassword(true),Glyph.Archive).Left());
        Prompt("Резервные копии",body,null,cancel:null,width:495);
    }
    private void BackupPassword(bool restore)
    {
        CloseDialog();
        string? path=null;
        if(restore)
        {
            var dialog=new OpenFileDialog{Filter="Резервная копия DiscordViewer (*.dvb)|*.dvb",Title="Открыть резервную копию"};
            if(dialog.ShowDialog(this)!=true)return;
            path=dialog.FileName;
        }
        var pass=new PasswordBox{FontFamily=Ui.Font,FontSize=16,Background=Side,Foreground=Text,
            BorderBrush=Edge,Padding=new(10),MaxLength=128};
        var repeat=new PasswordBox{FontFamily=Ui.Font,FontSize=16,Background=Side,Foreground=Text,
            BorderBrush=Edge,Padding=new(10),MaxLength=128};
        var error=Para("",13,Red);
        var body=V(Para(restore?"Введите пароль резервной копии. Чаты будут добавлены к текущей истории. Существующие заметки сохранятся.":"Придумайте пароль от 8 символов. Он понадобится для восстановления копии.",14).M(b:12),pass);
        if(!restore){body.Children.Add(T("Повторите пароль",13,Muted).M(t:12,b:6));body.Children.Add(repeat);}
        body.Children.Add(error.M(t:8));
        Prompt(restore?"Восстановление":"Создать резервную копию",body,()=>{
            if(!restore && (pass.Password.Length<8 || pass.Password!=repeat.Password))
            {error.Text="Пароли должны совпадать и содержать от 8 символов.";return;}
            if(_active.Count!=0 || _watchBusy){error.Text="Дождитесь завершения запросов и наблюдения.";return;}
            if(!restore)
            {
                var dlg=new SaveFileDialog{Filter="Резервная копия (*.dvb)|*.dvb",DefaultExt=".dvb",AddExtension=true,
                    FileName="DiscordViewer-"+DateTime.Now.ToString("yyyy-MM-dd")+".dvb",OverwritePrompt=true};
                if(dlg.ShowDialog(this)!=true)return;
                path=dlg.FileName;
            }
            try
            {
                if(restore)
                {
                    int count=_store.Restore(Backup.Read(path!,pass.Password));
                    _chats.Clear();_chats.AddRange(_store.ListChats());
                    _bot?.Watch(_store.People().Where(p=>p.Watching && !p.Paused).Select(p=>p.Id));
                    CloseDialog();ShowSelection();Notify("Восстановлено чатов  ·  "+count);
                }
                else
                {
                    Backup.Write(path!,_store.Snapshot(),pass.Password);CloseDialog();Notify("Резервная копия сохранена");
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException)
            {error.Text="Не удалось "+(restore?"прочитать копию. Проверьте файл и пароль.":"сохранить копию. Проверьте путь и свободное место.");}
        },restore?"Восстановить":"Сохранить",focus:pass,width:510);
    }
}
