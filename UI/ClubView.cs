using System;
using System.Linq;
using ChaosChess.Audio;
using ChaosChess.Chess;
using DisplayKit.Elements;
using DisplayKit.Enums;
using LabApi.Features.Extensions.DisplayKit;
using UnityEngine;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

internal sealed partial class ChessScreen
{
    private bool chat, latin, caps, digits;
    private DisplayElement clubPanel;
    private DisplayText toast, draftLabel;
    private float toastTime;
    private int clubVersion, newPosts, offset, reacting;
    private string tab="room", room="all", peer, draft="", composing;
    private string Me => session.Player.UserId;
    private Club Hub => Club.Current;
    private Config Options => session.Config;
    private bool CanChat => Options.EnableChat && !session.Spectator && !string.IsNullOrWhiteSpace(Me);

    private void BuildClub(DisplayElement root)
    {
        clubPanel=Box(root,0,0,100,100,Background);
        Box(clubPanel,5,9,23,82,Panel).WithBorderRadius(16);
        Box(clubPanel,29,9,66,82,Panel).WithBorderRadius(16);
        Box(clubPanel,32,21,60,.18f,Slate);
        Box(clubPanel,7,21,19,.18f,Slate);
        var knight=Box(clubPanel,7,11,4,7,Color.clear);
        Piece.Miniature(knight,2);
        Label(clubPanel,12,10,15,9,"CHESS CLUB",Mint,24,TextAnchor.MiddleLeft,FontType.RobotoMonoBold);
        for (int i=0;i<8;i++) Box(clubPanel,7+i%4*1.1f,81+i/4*2,1,1.8f,i%2==i/4 ? Mint : Slate);
    }

    public void Alert(string text,ArcadeSfx sound,ClubPost post)
    {
        if (chat && tab=="room" && post.Room==room && (room!="dm" || peer==post.From) && offset==0 && composing==null) return;
        newPosts++;
        if (table==null && !archive && !chat) Render();
        toast.Content=text;
        toastTime=4;
        SetVisible(toast,true);
        session.Sound(sound);
    }

    private void OpenClub()
    {
        if (!CanChat || Hub==null || !Hub.Change(d=>{ Hub.Touch(d,Me,session.Player.Nickname,true); return true; }))
        { toast.Content=T("Чат временно недоступен","Chat temporarily unavailable"); toastTime=3; SetVisible(toast,true); return; }
        chat=true; latin=en; newPosts=0;
        Go(Options.ChatGlobal ? "room" : "people","all");
    }
    private void CloseClub()
    {
        if (composing!=null) composing=null;
        else if (reacting!=0) reacting=0;
        else chat=false;
        Render();
    }
    private void Go(string next,string key=null,string user=null)
    {
        composing=null; draft=""; reacting=offset=0;
        tab=next;
        if (key!=null) { room=key; peer=user; }
        Render();
    }
    private void Note(string label,float left,float y,float width,Color color,int size=20)
    {
        Btn(left,y,width,6,label,null,Color.clear);
        var b=actions[used-1];
        b.Label.Text.Color=color;
        b.Label.Text.FontSize=size;
    }
    private void Row(float left,float y,float w,string text,Action click,Color? tint=null)
    {
        Btn(left,y,w,7,text,click,tint);
        var b=actions[used-1];
        SetRect(b.Label,4,0,92,100);
        b.Label.Text.Align=TextAnchor.MiddleLeft;
    }
    private void Done(bool ok)
    {
        if (!ok)
        {
            toast.Content=T("Не удалось. Проверьте доступ или повторите позже","Unavailable. Check permissions or try again later");
            toastTime=3;
            SetVisible(toast,true);
        }
        Render();
    }
    private void Pages(int total,int size,float y)
    {
        if (offset>0) Btn(32,y,7,6,"<",()=>{offset--;Render();});
        Note($"{offset+1}   /   {Math.Max(1,(total+size-1)/size)}",40,y,12,Muted);
        if ((offset+1)*size<total) Btn(53,y,7,6,">",()=>{offset++;Render();});
    }
    private string Status(ClubMember u)
    {
        if (!Options.ChatPresence || u.Seen==0) return "";
        long delta=Math.Max(0,Club.Now-u.Seen);
        if (delta<=22) return (u.Online ? T("В сети","Online") : T("На сервере","On server"))+"  /  "+u.Port;
        return T("Офлайн  ·  ","Offline  ·  ")+DateTimeOffset.FromUnixTimeSeconds(u.Seen).ToLocalTime().ToString("dd.MM HH:mm");
    }
    private void DrawClub()
    {
        var d=Hub.Data;
        clubVersion=Hub.Version;
        waitingIds=WaitingIds();
        if (!d.Users.TryGetValue(Me,out var self)) {chat=false;Render();return;}
        if (room=="dm" && tab=="room" && (peer==null || !d.Users.ContainsKey(peer) || d.Blocked(Me,peer)))
        {
            Go("inbox","all");
            return;
        }
        float y=24;
        void Nav(string name,string code,string key=null)
        {
            bool active=tab==code && (key==null || room==key);
            Row(7,y,19,name,()=>Go(code,key),active?Mint:code=="clubs"?Amber:Slate);
            y+=8.5f;
        }
        if (Options.ChatGlobal) Nav(T("Общий чат","General"),"room","all");
        if (Options.ChatDirect) Nav(T("Сообщения","Messages"),"inbox");
        Nav(T("Игроки","Players"),"people");
        if (Options.ChatGroups || Options.ChatChannels) Nav(T("Клубы и каналы","Clubs & channels"),"clubs");
        if (Options.ChatNotifications) Nav(T("Уведомления","Notifications"),"settings");
        Btn(7,70,19,7,T("‹    В лобби","‹    Lobby"),()=>{chat=false;Render();});
        Note(self.Name,12,80,14,Paper);
        if (composing!=null) { Keyboard();return; }
        if (tab=="settings")
        {
            Note(T("Уведомления","Notifications"),32,12,25,Mint,26);
            void Toggle(int i,string title,Func<ClubMember,bool> get,Action<ClubMember,bool> set)
            {
                bool on=get(self);
                Row(32,26+10*i,44,title,()=>Switch());
                Btn(77,26+10*i,15,7,on?T("Вкл","On"):T("Выкл","Off"),Switch,on?Mint:Slate);
                void Switch()=>Done(Hub.Change(state=>{set(state.Users[Me],!on);return true;}));
            }
            Toggle(0,T("Личные сообщения","Direct messages"),u=>u.NotifyDirect,(u,v)=>u.NotifyDirect=v);
            Toggle(1,T("Общий чат и клубы","General and clubs"),u=>u.NotifyPublic,(u,v)=>u.NotifyPublic=v);
            Toggle(2,T("Приглашения на матч","Match invitations"),u=>u.NotifyInvite,(u,v)=>u.NotifyInvite=v);
            Note(T("Подсказки приходят и вне шахмат","Alerts also appear outside chess"),32,60,55,Muted);
            return;
        }
        if (tab=="people" || tab=="members" || tab=="inbox")
        {
            bool members=tab=="members", inbox=tab=="inbox";
            Note(members?T("Состав группы","Group members"):inbox?T("Личные сообщения","Messages"):T("Игроки","Players"),32,12,25,Mint,26);
            if (members) Btn(76,12,16,6,T("К группе","Back to group"),()=>Go("room"));
            else Note(T("Две звезды — друзья","Two stars make friends"),60,12,32,Muted);
            ClubRoom group=members?d.Rooms[room]:null;
            var ids=inbox ? d.Posts.Where(p=>p.Room=="dm" && d.Visible(Options,Me,p)).Reverse()
                .Select(p=>p.From==Me?p.To:p.From).Distinct().ToArray() :
                d.Users.Keys.Where(id=>id!=Me && (!members || group.Members.Contains(id) || d.Mutual(Me,id)))
                .OrderByDescending(id=>self.Stars.Contains(id)).ThenByDescending(id=>d.Users[id].Seen).ToArray();
            if (ids.Length==0) Note(T("Пока пусто","Nothing here yet"),32,37,60,Muted,24);
            int i=0;
            foreach (var id in ids.Skip(offset*6).Take(6))
            {
                var u=d.Users[id]; float t=24+9*i++;
                bool friend=d.Mutual(Me,id), blocked=self.Blocked.Contains(id);
                Btn(32,t,5,7,friend?"★★":self.Stars.Contains(id)?"★":"☆",()=>Done(Hub.Follow(Me,id)),friend?Amber:Slate);
                Row(38,t,39,u.Name+"     "+Status(u),()=>{if (Options.ChatDirect && !blocked) Go("room","dm",id);});
                if (members) Btn(78,t,14,7,group.Members.Contains(id)?T("Убрать","Remove"):T("Добавить","Add"),()=>Done(Hub.Member(Me,room,id)));
                else Btn(78,t,14,7,blocked?T("Разблок.","Unblock"):T("Блок","Block"),()=>Done(Hub.Follow(Me,id,true)),blocked?Danger:Slate);
            }
            Pages(ids.Length,6,81); return;
        }
        if (tab=="clubs")
        {
            Note(T("Клубы","Clubs"),32,12,17,Mint,26);
            if (Options.ChatGroups) Btn(56,12,17,6,T("+ Группа","+ Group"),()=>Compose("group"),Mint);
            if (Options.ChatChannels) Btn(74,12,18,6,T("+ Канал","+ Channel"),()=>Compose("channel"),Amber);
            var keys=d.Rooms.Keys.Where(k=>d.Access(Options,Me,k)).ToArray();
            int i=0;
            foreach (string key in keys.Skip(offset*6).Take(6))
            {
                var r=d.Rooms[key];
                Row(32,24+9*i++,60,(r.Channel?T("КАНАЛ","CHANNEL"):T("ГРУППА","GROUP"))+"    /    "+r.Name+"    ·    "+d.Users[r.Owner].Name,()=>Go("room",key));
            }
            if (keys.Length==0) Note(T("Создайте первый клуб","Create the first club"),32,37,60,Muted,24);
            Pages(keys.Length,6,81); return;
        }
        if (!d.Access(Options,Me,room)) {Go("clubs");return;}
        bool dm=room=="dm";
        d.Rooms.TryGetValue(room,out var current);
        Note(dm?d.Users[peer].Name:current?.Name??T("Общий чат","General"),32,12,23,Mint,25);
        if (dm)
        {
            Note(Status(d.Users[peer]),55,12,28,Muted,18);
            Btn(84,12,8,6,d.Mutual(Me,peer)?"★★":self.Stars.Contains(peer)?"★":"☆",()=>Done(Hub.Follow(Me,peer)),Amber);
        }
        else if (current!=null && !current.Channel)
        {
            if (current.Owner==Me) Btn(73,12,19,6,T("Участники","Members"),()=>Go("members"));
            else Btn(73,12,19,6,T("Покинуть","Leave"),()=>{if(Hub.Member(Me,room,Me)) Go("clubs");});
        }
        else Note(current==null && Options.ChatPresence ? T("На сервере   ","On server   ")+d.Users.Values.Count(u=>Club.Now-u.Seen<=22 && u.Port==Hub.Port)
            : current==null?T("Все игроки","Everyone"):d.Users[current.Owner].Name,64,12,28,Muted);
        var posts=d.Posts.Where(p=>p.Room==room && d.Visible(Options,Me,p) && (!dm || p.To==peer || p.From==peer)).ToArray();
        if (offset*5>=posts.Length) offset=Math.Max(0,(posts.Length-1)/5);
        int row=0;
        foreach (var p in posts.AsEnumerable().Reverse().Skip(offset*5).Take(5).Reverse())
        {
            float t=23+9.4f*row++;
            bool own=p.From==Me;
            string name=own ? T("Вы","You") : d.Users[p.From].Name;
            Btn(32,t,11,7.9f,name+"\n"+DateTimeOffset.FromUnixTimeSeconds(p.When).ToLocalTime().ToString("HH:mm"),()=>{
                if (!own && Options.ChatDirect) Go("room","dm",p.From);
            },own?Mint:Slate);
            actions[used-1].Label.Text.FontSize=name.Length>11 ? 15 : 17;
            if (p.Ticket!=null)
            {
                var offered=Table.Offered(p.Ticket);
                string status=p.Port!=Hub.Port ? T("Сервер ","Server ")+p.Port : offered==null?T("Закрыт","Closed"):T("Играть","Play");
                Btn(44,t,48,7.9f,T("Матч","Match")+"   /   "+p.Text+"    ·    "+status,()=>{
                    if (p.Port==Hub.Port && offered!=null && !own)
                        Enter(Hub.Accept(session.Player,offered.Id,p.Ticket));
                },offered!=null?Amber:Slate);
            }
            else
            {
                Row(44,t,reacting==p.Id ? 35 : Options.ChatReactions?40:48,WrapPost(p.Text,aspect<1.65f?28:37),()=>{if (Options.ChatReactions){ reacting=p.Id;Render(); }},own?new Color(.14f,.29f,.28f):Slate);
                if (Options.ChatReactions)
                {
                    if (reacting==p.Id)
                    {
                        int k=0;
                        foreach (var v in new[]{"+","!","?"})
                            Btn(80+4*k++,t,3.8f,7,v,()=>{reacting=0;Done(Hub.Vote(Me,p.Id,v));},Amber);
                    }
                    else Btn(85,t,7,7,p.Votes.Count==0?"+":string.Join(" ",p.Votes.Values.GroupBy(v=>v).Select(g=>g.Key+g.Count())),()=>{reacting=p.Id;Render();});
                }
            }
        }
        if (posts.Length==0) Note(T("Здесь пока нет сообщений","No messages yet"),32,41,60,Muted,24);
        Pages(posts.Length,5,70);
        if (d.Access(Options,Me,room,true))
        {
            bool invite=Options.ChatInvites && (room=="all" || dm && d.Mutual(Me,peer));
            Row(32,79,invite?38:60,T("Написать сообщение…","Write a message…"),()=>Compose("post"));
            if (invite) Btn(71,79,21,7,T("+   Позвать на матч","+   Invite to play"),Invite,Mint);
        }
        else Note(T("Публикует владелец канала","Only the channel owner can post"),32,79,60,Muted);
    }

    private void Invite()
    {
        var offer=new Table(session.Player,0,white,control){Recipient=room=="dm"?peer:null};
        if (Hub.Send(Me,room,peer,"#"+offer.Id+"   /   "+(control=="off"?"∞":control),offer)) Enter(offer);
        else {offer.Leave(session.Player,false);Done(false);}
    }
    private void Compose(string mode)
    {
        composing=mode; draft=""; digits=caps=false; Render();
    }
    // DisplayKit does not reliably wrap long tokens.
    private static string WrapPost(string text,int width)
    {
        string result="";
        while (text.Length>width)
        {
            int end=text.LastIndexOf(' ',width);
            if (end<width*3/4) end=width;
            result+=text.Substring(0,end)+"\n";
            text=text.Substring(end).TrimStart();
        }
        return result+text;
    }

    private void Keyboard()
    {
        int max=composing=="post"?72:18;
        Note(composing=="post"?T("Сообщение","Message"):T("Название","Name"),32,12,24,Mint,26);
        Btn(75,12,17,6,T("Отмена","Cancel"),CloseClub);
        Row(32,25,60,"",()=>{});
        draftLabel=actions[used-1].Label;
        draftLabel.Text.FontSize=19;
        void Show()=>draftLabel.Content=WrapPost(draft+"|",aspect<1.65f?38:54);
        Show();
        string[] lines=digits ? new[]{"1234567890","-+!?,.:;()","@#%&*/_=\""} :
            latin?new[]{"qwertyuiop","asdfghjkl","zxcvbnm,."}:new[]{"йцукенгшщзхъ","фывапролджэ","ячсмитьбюё"};
        for (int i=0;i<3;i++)
        {
            float w=60f/lines[i].Length;
            int k=0;
            foreach (char ch in lines[i])
            {
                string key=(caps?char.ToUpperInvariant(ch):ch).ToString();
                Btn(32+w*k++,37+i*9,w-.35f,8,key,()=>{if(draft.Length<max) draft+=key;Show();});
            }
        }
        Btn(32,65,10,8,latin?"RU":"EN",()=>{latin=!latin;digits=false;Render();});
        Btn(43,65,9,8,digits?"ABC":"123",()=>{digits=!digits;Render();});
        Btn(53,65,9,8,"Aa",()=>{caps=!caps;Render();},caps?Amber:Slate);
        Btn(63,65,18,8,T("Пробел","Space"),()=>{if(draft.Length<max) draft+=" ";Show();});
        Btn(82,65,10,8,"<–",()=>{if(draft.Length>0) draft=draft.Substring(0,draft.Length-1);Show();});
        Btn(32,78,60,8,composing=="post"?T("Отправить","Send"):T("Создать","Create"),()=>{
            if (composing=="post")
            {
                if (!Hub.Send(Me,room,peer,draft)) {Done(false);return;}
                Go("room");
            }
            else
            {
                var key=Hub.Create(Me,draft,composing=="channel");
                if (key==null) Done(false); else Go("room",key);
            }
        },Mint);
    }
}
