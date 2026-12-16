using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Xml;

namespace ChaosChess.Chess;

public sealed class ClubMember
{
    public string Name, Port;
    public long Seen;
    public bool Online, NotifyDirect=true, NotifyPublic, NotifyInvite=true;
    public List<string> Stars=new(), Blocked=new();
}
public sealed class ClubRoom
{
    public string Name, Owner;
    public bool Channel;
    public List<string> Members=new();
}
public sealed class ClubPost
{
    public int Id;
    public long When;
    public string From, To, Room, Text, Ticket, Port;
    public Dictionary<string,string> Votes=new();
}
public sealed class ClubData
{
    public Dictionary<string,ClubMember> Users=new();
    public Dictionary<string,ClubRoom> Rooms=new();
    public List<ClubPost> Posts=new();
    public int Sequence;

    public bool Mutual(string a,string b) => Users.TryGetValue(a,out var x) && Users.TryGetValue(b,out var y)
        && x.Stars.Contains(b) && y.Stars.Contains(a) && !Blocked(a,b);
    public bool Blocked(string a,string b) => Users[a].Blocked.Contains(b) || Users[b].Blocked.Contains(a);
    public bool Access(Config c,string me,string room,bool write=false)
    {
        if (!c.EnableChat || !Users.ContainsKey(me)) return false;
        if (room=="all") return c.ChatGlobal;
        if (room=="dm") return c.ChatDirect;
        return Rooms.TryGetValue(room,out var r) && (r.Channel ? c.ChatChannels && (!write || r.Owner==me)
            : c.ChatGroups && r.Members.Contains(me));
    }
    public bool Visible(Config c,string me,ClubPost p) => Access(c,me,p.Room) &&
        (p.Room!="dm" || p.From==me || p.To==me) && !Blocked(me,p.From) && (p.Ticket==null || c.ChatInvites);
    public bool Notify(Config c,string me,ClubPost p)
    {
        if (!c.ChatNotifications || p.From==me || !Visible(c,me,p)) return false;
        var u=Users[me];
        return p.Ticket!=null ? u.NotifyInvite : p.Room=="dm" ? u.NotifyDirect : u.NotifyPublic;
    }
}

// One snapshot per installation or trusted group of ports. Never keep a writer lock between frames.
internal sealed class Club
{
    internal static Club Current;
    internal readonly Config C;
    internal readonly string Port;
    private readonly string file;
    private readonly DataContractSerializer codec=new(typeof(ClubData),new DataContractSerializerSettings { MaxItemsInObjectGraph=int.MaxValue });
    private long stamp=-1;
    public ClubData Data { get; private set; }=new();
    public int Version { get; private set; }
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public Club(Config c,string folder,string port)
    {
        C=c; Port=port; file=Path.Combine(folder,"club.bin");
        Refresh();
    }
    private void Read()
    {
        if (!File.Exists(file)) return;
        long changed=File.GetLastWriteTimeUtc(file).Ticks;
        if (stamp==changed) return;
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        using var reader=XmlDictionaryReader.CreateBinaryReader(stream,XmlDictionaryReaderQuotas.Max);
        Data=(ClubData)codec.ReadObject(reader);
        stamp=changed;
        Version++;
    }
    public bool Refresh()
    {
        try { Read(); return true; } catch(Exception) { return false; }
    }
    public bool Change(Func<ClubData,bool> update)
    {
        if (!C.EnableChat) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using var guard=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
            if (C.ChatSharePorts) stamp=-1;
            Read();
            if (!update(Data)) return false;
            using (var stream=File.Create(file+".tmp"))
            using (var writer=XmlDictionaryWriter.CreateBinaryWriter(stream))
                codec.WriteObject(writer,Data);
            if (File.Exists(file)) File.Replace(file+".tmp",file,null);
            else File.Move(file+".tmp",file);
            stamp=File.GetLastWriteTimeUtc(file).Ticks;
            Version++;
            return true;
        }
        catch (Exception)
        {
            stamp=-1;
            Data=new();
            Refresh();
            return false;
        }
    }
    public static string Clean(string text,int limit) => new string((text??"").Where(ch=>!char.IsControl(ch) &&
        !char.IsSurrogate(ch) && ch!='<' && ch!='>' && char.GetUnicodeCategory(ch)!=System.Globalization.UnicodeCategory.Format)
        .Take(limit).ToArray()).Trim();
    public void Touch(ClubData d,string id,string name,bool active)
    {
        if (!d.Users.TryGetValue(id,out var u)) d.Users[id]=u=new();
        u.Name=Clean(name,16);
        if (u.Name.Length==0) u.Name="?";
        if (C.ChatPresence) { u.Seen=Now; u.Online=active; u.Port=Port; }
    }
    public bool Follow(string me,string id,bool block=false) => Change(d=>{
        if (me==id || !d.Users.ContainsKey(me) || !d.Users.ContainsKey(id)) return false;
        var u=d.Users[me];
        if (!block && d.Blocked(me,id)) return false;
        var list=block ? u.Blocked : u.Stars;
        if (!list.Remove(id)) list.Add(id);
        if (block) { u.Stars.Remove(id); d.Users[id].Stars.Remove(me); }
        return true;
    });
    public string Create(string me,string name,bool channel)
    {
        string key=Guid.NewGuid().ToString("N");
        name=Clean(name,18);
        return Change(d=>{
            if (!(channel ? C.ChatChannels : C.ChatGroups) || !d.Users.ContainsKey(me) || name.Length==0 ||
                d.Rooms.Values.Count(r=>r.Owner==me)>=5 || d.Rooms.Values.Any(r=>string.Equals(r.Name,name,StringComparison.OrdinalIgnoreCase))) return false;
            d.Rooms[key]=new ClubRoom{Name=name,Owner=me,Channel=channel,Members=new(){me}};
            return true;
        }) ? key : null;
    }
    public bool Member(string me,string room,string id) => Change(d=>{
        if (!d.Access(C,me,room) || !d.Rooms.TryGetValue(room,out var r) || r.Channel || id==r.Owner ||
            (me!=r.Owner && me!=id)) return false;
        if (r.Members.Remove(id)) return true;
        if (me!=r.Owner || !d.Mutual(me,id)) return false;
        r.Members.Add(id); return true;
    });
    public bool Vote(string me,int id,string symbol) => Change(d=>{
        var post=d.Posts.Find(p=>p.Id==id);
        if (!C.ChatReactions || post==null || !d.Visible(C,me,post) || !(symbol=="!" || symbol=="+" || symbol=="?")) return false;
        if (post.Votes.TryGetValue(me,out var prior) && prior==symbol) post.Votes.Remove(me);
        else post.Votes[me]=symbol;
        return true;
    });
    public Table Accept(LabApi.Features.Wrappers.Player player,int number,string ticket=null)
    {
        if (!C.ChatInvites || !Refresh()) return null;
        string me=player.UserId;
        foreach (var post in Data.Posts.AsEnumerable().Reverse())
        {
            if (post.Ticket==null || post.Port!=Port || (ticket!=null && post.Ticket!=ticket) ||
                !Data.Visible(C,me,post) || (post.Room=="dm" && !Data.Mutual(me,post.From))) continue;
            var table=Table.Offered(post.Ticket);
            if (table?.Id==number && table.Host.UserId==post.From)
                return Table.Join(player,number,post.Ticket);
        }
        return null;
    }
    public bool Send(string me,string room,string peer,string text,Table offer=null) => Change(d=>{
        text=Clean(text,72);
        if (!d.Access(C,me,room,true) || text.Length==0) return false;
        if (room=="dm" && (peer==null || peer==me || !d.Users.ContainsKey(peer) || d.Blocked(me,peer))) return false;
        if (offer!=null && (!C.ChatInvites || offer.Host.UserId!=me || !offer.IsWaiting ||
            !(room=="all" && offer.Recipient==null || room=="dm" && offer.Recipient==peer && d.Mutual(me,peer)))) return false;
        long now=Now;
        if (d.Posts.Any(p=>p.From==me && now-p.When<(offer==null ? 2 : 15) && (offer==null || p.Ticket!=null))) return false;
        d.Posts.Add(new ClubPost{Id=++d.Sequence,From=me,Room=room,To=room=="dm"?peer:null,Text=text,When=now,Port=Port,Ticket=offer?.Ticket});
        if (d.Posts.Count>1200) d.Posts.RemoveAt(0);
        return true;
    });
}
