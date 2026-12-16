using DiscordViewer;
internal static partial class Program
{
    static Task MediaTests()
    {
        const string id="159985870458322944";
        var first=Profiles.Parse(Source.Sensor,new(id,true),id,new("profile",["username: test"],
            Avatar:"https://cdn.discordapp.com/avatars/"+id+"/old.png?size=128",
            Banner:"https://cdn.discordapp.com/banners/"+id+"/old.png?size=1024",
            DisplayName:"Тест",About:"Описание",Acquaintances:["234567890123456789","345678901234567890"],RelationsComplete:true));
        Check(first?.Data?.Count==6,"Аватар, баннер, имя, описание и знакомые добавлены к профилю");
        Check(first!.Data!.Single(f=>f.Name=="Аватар").Value.Contains('?') &&
            MediaIdentity.Of(first.Data!.Single(f=>f.Name=="Аватар").Value)==MediaIdentity.Of(first.Data!.Single(f=>f.Name=="Аватар").Value.Replace("128","512")),
            "Оригинальная ссылка сохранена, размер не меняет идентификатор");
        var p=new Person{Id=id,Watching=true,Notifications=true,NotifyAbout=true,NotifyAcquaintances=true};
        Check(p.Record([first]).Count==0,"Первый снимок новых полей без уведомления");
        var data=first.Data!.Select(f=>f.Name switch{
            "Аватар"=>new Field(f.Name,f.Value.Replace("old","new")),
            "Баннер"=>new Field(f.Name,f.Value.Replace("old","new")),
            "Имя пользователя"=>new Field(f.Name,"changed"),
            "О себе"=>new Field(f.Name,"Новое описание"),
            "Знакомые"=>new Field(f.Name,"234567890123456789"){Complete=true},
            _=>f
        }).ToList();
        var changes=p.Record([first with{Data=data}]);
        Check(changes.Count==5,"Уведомления о пяти изменившихся полях");
        p.NotifyAvatar=false;p.NotifyBanner=false;p.NotifyName=false;p.NotifyAbout=false;p.NotifyAcquaintances=false;
        Check(p.Record([first]).Count==0,"Каждое новое событие отключается отдельно");
        p.NotifyAvatar=true;
        Check(p.Record([first with{Data=data}]).Single().Field=="Аватар","Разрешено только изменение аватара");
        return Task.CompletedTask;
    }
}
