using ChaosChess.Chess;
using ChaosChess.UI;
using ChaosChess.Input;
using DisplayKit.Elements;
using LabApi.Features.Wrappers;
internal static class ClubChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var c=Club.Current;
        var cfg=c.C;
        var other=new Club(cfg,ChessStorage.FolderPath,"7778");
        string a="A",b="B",z="Z";
        check(c.Change(d=>{
            c.Touch(d,a,"Кира",true);c.Touch(d,b,"Vega",true);c.Touch(d,z,"Ферзь",false);
            return true;
        }),"club store");
        check(other.Refresh() && other.Data.Users.Count==3,"second port");
        check(other.Send(b,"all",null,"Кто сыграет блиц?"),"general");
        check(c.Refresh() && c.Data.Posts.Count==1 && !c.Data.Notify(cfg,a,c.Data.Posts[0]),"global notifications off");
        check(c.Send(z,"all",null,"Я за! Давай 3+2"),"public reply");
        check(!c.Send(z,"all",null,"spam"),"cooldown");
        check(c.Follow(a,b) && !c.Data.Mutual(a,b),"one-way follow");
        var p=new Player(a){Nickname="Кира"};
        var t=new Table(p,0,true){Recipient=b};
        check(!Table.Open.Contains(t) && Table.Join(new Player(b),t.Id)==null && Table.Join(new Player(z),t.Id,t.Ticket)==null,"reserved table");
        check(!c.Send(a,"dm",b,"match",t),"reject unilateral invite");
        check(other.Follow(b,a) && c.Refresh() && c.Data.Mutual(a,b),"mutual across ports");
        check(c.Send(a,"dm",b,"match",t) && c.Data.Notify(cfg,b,c.Data.Posts.Last()),"invite alert");
        check(other.Accept(new Player(b),t.Id)==null && c.Accept(new Player(z),t.Id)==null && c.Accept(new Player(b),t.Id)==t && Table.Offered(t.Ticket)==null,"single use");
        check(c.Change(d=>{foreach(var m in d.Posts)m.When-=30;return true;}),"advance fixture");
        check(other.Send(b,"dm",a,"Привет") && c.Refresh(),"persistent DM");
        var msg=c.Data.Posts.Last();
        check(c.Data.Notify(cfg,a,msg) && !c.Data.Visible(cfg,z,msg) && !c.Vote(z,msg.Id,"+"),"private delivery");
        check(c.Vote(a,msg.Id,"!") && c.Vote(a,msg.Id,"!") && msg.Votes.Count==0,"toggle reaction");
        var group=c.Create(a,"Дебюты",false);
        var channel=c.Create(a,"Новости",true);
        check(c.Member(a,group,b) && !c.Member(b,group,z) && !c.Data.Access(cfg,z,group),"closed membership");
        check(c.Data.Access(cfg,b,channel) && !c.Data.Access(cfg,b,channel,true) && c.Data.Access(cfg,a,channel,true),"channel rights");
        check(c.Member(b,group,b) && !c.Data.Access(cfg,b,group),"group leave");
        check(c.Follow(a,b,true) && !c.Data.Visible(cfg,a,msg) && !c.Data.Mutual(a,b) && c.Follow(a,b,true),"block");
        cfg.ChatDirect=false;
        check(!c.Data.Visible(cfg,a,msg),"disable direct");
        cfg.ChatDirect=true;
        var root=new DisplayCanvas();
        var screen=new ChessScreen(new ArcadeSessionManager.PlayerSession(p){Config=cfg},root);
        float x=53,y=50;
        void Hit(float h,float v)
        {
            screen.Tick(.016f,new ArcadeInputState{VirtualCursorEnabled=true,MouseDeltaYaw=(h-x)/1.2f,MouseDeltaPitch=(y-v)/1.2f*9/16,ActionPressed=true});
            x=h;y=v;
        }
        Hit(61,77);
        check(root.Html().Contains("Кто сыграет"),"open chat");
        root.Save("chat");
        Hit(39,81);
        Hit(34,40); Hit(44,40);
        for(int i=0;i<70;i++) Hit(34,40);
        check(root.Html().Contains("йййййй"),"long draft");
        for(int i=0;i<70;i++) Hit(88,69);
        root.Save("keys");
        Hit(45,82);
        check(c.Data.Posts.Last().Text=="йу","virtual keyboard");
        Hit(14,36); Hit(47,27);
        check(root.Html().Contains("Привет"),"open private thread");
        check(other.Follow(b,a,true),"block on second port");
        c.Refresh();
        screen.Tick(.6f,default);
        check(!root.Html().Contains("Привет"),"close blocked conversation");
        Hit(14,61); Hit(82,29);
        check(!new Club(cfg,ChessStorage.FolderPath,"7777").Data.Users[a].NotifyDirect,"persistent settings");
        Hit(14,73);
        check(root.Html().Contains("С кем сыграем"),"return lobby");
        cfg.EnableChat=false;
        check(!c.Send(a,"all",null,"disabled"),"kill switch");
    }
}
