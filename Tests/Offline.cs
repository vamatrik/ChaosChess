// Headless test doubles for LabAPI and DisplayKit. No game installation, network or live data.
using UnityEngine;
using DisplayKit.Elements;
using DisplayKit.Enums;
using LabApi.Features.Wrappers;
using ChaosChess.Audio;
using System.Net;
using System.Globalization;

namespace LabApi.Features.Wrappers { public class Player(string nickname) { public string UserId = nickname; public string Nickname = nickname; } }
namespace ChaosChess.Audio { public enum ArcadeSfx { Click, ChessMove, ChessCapture, ChessCheck, Message, Invite, Finish } }
namespace ChaosChess.Input
{
    public struct ArcadeInputState
    {
        public bool VirtualCursorEnabled,UpHeld,DownHeld,LeftHeld,RightHeld,ActionPressed,JumpPressed,ExitPressed;
        public float MouseDeltaPitch,MouseDeltaYaw;
    }
}
namespace ChaosChess.Chess
{
    public class ChessEloRecord { public string UserId,Name; public int Elo=1000, Games,Wins,Draws,Losses; }
    public class ArchivedChessGame
    {
        public string WhiteName,BlackName,ResultText;
        public int ArchiveId;
        public List<string> UciMoves;
    }
    public static class ChessStorage
    {
        public static string FolderPath = Path.Combine(AppContext.BaseDirectory,Guid.NewGuid().ToString());
        public static int Settled;
        public static List<ChessEloRecord> Players=new();
        public static List<ChessEloRecord> Rankings()=>Ranking.Sort(Players);
        public static ChessEloRecord GetOrCreate(Player p) => Players.FirstOrDefault(r=>r.UserId==p.UserId) ?? new(){UserId=p.UserId,Name=p.Nickname};
        public static void RecordPvpMatchElo(Player w,Player b,double score) => Settled++;
        public static void SaveArchivedGame(string w,string b,string r,ChessGameReport report,List<string> moves) {}
        public static List<ArchivedChessGame> GetBestArchiveSnapshot() => new();
    }
}
namespace UnityEngine
{
    public enum TextAnchor { MiddleLeft, MiddleRight, MiddleCenter, UpperLeft }
    public readonly record struct Color(float R,float G,float B,float A=1)
    {
        public static Color white => new(1,1,1);
        public static Color clear => new(0,0,0,0);
        public Color value => this;
        public static Color Lerp(Color a,Color b,float t) => new(Mathf.Lerp(a.R,b.R,t),Mathf.Lerp(a.G,b.G,t),Mathf.Lerp(a.B,b.B,t));
        public override string ToString() => $"rgba({(int)(R*255)},{(int)(G*255)},{(int)(B*255)},{A})";
    }
    public static class Mathf
    {
        public static float Lerp(float a,float b,float t) => a+(b-a)*t;
        public static float Min(float a,float b) => Math.Min(a,b);
        public static int Clamp(int x,int a,int b) => Math.Clamp(x,a,b);
        public static float Clamp(float x,float a,float b) => Math.Clamp(x,a,b);
    }
}
namespace UnityEngine.UIElements { public enum AngleUnit { Degree } public record Angle(float degrees, AngleUnit unit); }
namespace DisplayKit.Enums { public enum FontType { RobotoMonoBold,RobotoMonoMedium,RobotoBold,RobotoRegular,RobotoMonoRegular } }
namespace LabApi.Features.Extensions.DisplayKit { static class Empty {} }
namespace DisplayKit.Elements
{
    public class Paint { public TextAnchor Align; public Color Color; public float FontSize; }
    public class DisplayCanvas : DisplayElement {}
    public class DisplayText : DisplayElement {}
    public class DisplayElement
    {
        public float x,y,w=100,h=100,angle,radius,stroke;
        public Color border;
        public bool visible=true;
        public Paint Background=new(), Text=new();
        public TextAnchor align;
        public FontType font;
        public string Content="";
        public List<DisplayElement> children=new();
        public DisplayElement WithBorder(float width,Color color) { border=color;stroke=width;return this; }
        public DisplayElement WithBorderRadius(float value) { radius=value;return this; }
        public void Rotate(UnityEngine.UIElements.Angle a) => angle=a.degrees;
        public string Html()
        {
            if (!visible) return "";
            string horizontal=(Text.Align==TextAnchor.MiddleLeft ? TextAnchor.MiddleLeft : align)==TextAnchor.MiddleCenter ? "center" : align==TextAnchor.MiddleRight ? "flex-end" : "flex-start";
            string vertical=align==TextAnchor.UpperLeft ? "flex-start" : "center";
            string family=font.ToString().Contains("Mono") ? "Consolas" : "Arial";
            string weight=font.ToString().EndsWith("Bold") ? "bold" : "normal";
            return $"<div style='left:{x}%;top:{y}%;width:{w}%;height:{h}%;background:{Background.Color};color:{Text.Color};border:{stroke}px solid {border};border-radius:{radius}px;transform:rotate({angle}deg);font:{weight} {Text.FontSize}px {family};align-items:{vertical};justify-content:{horizontal}'>" +
                   WebUtility.HtmlEncode(Content)+string.Concat(children.Select(c=>c.Html()))+"</div>";
        }
        public void Save(string name)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory,name+".html"),
                "<!doctype html><meta charset=utf-8><title>ChaosChess — preview</title><style>body{margin:0}div{display:flex;position:absolute;box-sizing:border-box;white-space:pre-wrap}</style>"+Html());
        }
    }
}
namespace ChaosChess.UI
{
    public class ArcadeSessionManager
    {
        public class Computer { public int Id=1; public void ShowProgress(string s) {} }
        public class PlayerSession(Player p)
        {
            public Player Player=p;
            public float Aspect=16f/9;
            public Config Config=new();
            public Computer Station=new();
            public bool FromPoint, Spectator, HasClickItem=true;
            public void Sound(ArcadeSfx s) {}
            public void Close() {}
        }
    }
    public static class ArcadeUiHelper
    {
        public static void SetPos(DisplayElement e,float x,float y) { e.x=x;e.y=y; }
        public static void SetVisible(DisplayElement e,bool v) => e.visible=v;
        public static void SetRect(DisplayElement e,float x,float y,float w,float h) { SetPos(e,x,y);e.w=w;e.h=h; }
        public static DisplayElement Box(DisplayElement p,float x,float y,float w,float h,Color c)
        {
            DisplayElement e=new(); p.children.Add(e);SetRect(e,x,y,w,h);e.Background.Color=c;return e;
        }
        public static DisplayText Label(DisplayElement p,float x,float y,float w,float h,string s,Color c,float px,
            TextAnchor align=TextAnchor.MiddleLeft,FontType font=FontType.RobotoMonoBold)
        {
            DisplayText e=new();p.children.Add(e);SetRect(e,x,y,w,h);e.Content=s;e.align=e.Text.Align=align;e.font=font;e.Text.Color=c;e.Text.FontSize=px;return e;
        }
    }
}