using ChaosChess.Chess;
using ChaosChess.UI;
using ChaosChess.Input;
using DisplayKit.Elements;
using LabApi.Features.Wrappers;

internal static class DashboardChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var seen=new HashSet<string>();
        for(int i=0;i<Daily.Count;i++)
        {
            var game=new Daily(i);
            if(!seen.Add(string.Join(",",game.Board.Squares)) || game.Line.Length!=3)throw new Exception("Duplicate "+i);
            foreach(string move in game.Line)
                if (game.Board.GetStatus()!=ChessStatus.Playing || !game.Move(move)) throw new Exception("Invalid "+i);
            if(game.Board.GetStatus()!=(game.Black?ChessStatus.BlackWinsCheckmate:ChessStatus.WhiteWinsCheckmate)) throw new Exception("No mate "+i);
        }
        check(seen.Count==366,"366 distinct mates in two");
        var p=new Player("Кира");
        var self=new ChessEloRecord{UserId=p.UserId,Name=p.Nickname,Elo=1215,Games=26,Wins=16,Losses=8,Draws=2};
        ChessStorage.Players.AddRange(new[]{self,new ChessEloRecord{UserId="2",Name="Vega",Elo=1340,Games=45,Wins=29},
            new ChessEloRecord{UserId="3",Name="Artem",Elo=1215,Games=29,Wins=15},
            new ChessEloRecord{UserId="4",Name="No games",Elo=1550},
            new ChessEloRecord{UserId="5",Name="Gambit",Elo=1120,Games=15,Wins=8},
            new ChessEloRecord{UserId="6",Name="Мира",Elo=1060,Games=20,Wins=11},
            new ChessEloRecord{UserId="7",Name="Knight",Elo=1040,Games=11,Wins=5}});
        check(ChessStorage.Rankings().Count==6 && ChessStorage.Rankings()[1]==self,"rating order and unranked exclusion");
        var root=new DisplayCanvas();
        var screen=new ChessScreen(new ArcadeSessionManager.PlayerSession(p),root);
        float x=53,y=50,speed=1.2f;
        void Hit(float h,float v)
        {
            screen.Tick(.016f,new ArcadeInputState{VirtualCursorEnabled=true,MouseDeltaYaw=(h-x)/speed,MouseDeltaPitch=(y-v)/speed*9/16,ActionPressed=true});
            x=h;y=v;
        }
        Hit(77,5);
        check(root.Html().Contains("Таблица лидеров"),"open leaderboard");
        root.Save("leaders");
        Hit(90,77);
        check(root.Html().Contains("Knight"),"second page");
        Hit(59,77); Hit(71,45);
        check(root.Html().Contains("1215   ELO"),"profile from leaderboard");
        root.Save("profile");
        screen.Back();
        check(root.Html().Contains("Таблица лидеров"),"profile back");
        screen.Back();
        Hit(89,5);
        Hit(84,50); speed=8;
        root.Save("mouse");
        check(new Personal(p.UserId).Speed==8,"mouse preset persisted");
        Hit(69,69);speed=1.2f;
        check(new Personal(p.UserId).Speed==0,"reset to server default");
        screen.Back();
        Hit(63,85);
        check(root.Html().Contains("ЗАДАЧА ДНЯ"),"daily tile");
        root.Save("daily");
        var daily=new Daily(Daily.Today);
        bool Cmd(string op,string param="")=>screen.Command(op,param,true,out _);
        var bad=daily.Board.GenerateLegalMoves().First(m=>m.ToUci()!=daily.Line[0]).ToUci();
        check(!Cmd(bad),"retry after wrong move");
        void Square(string uci,int start)
        {
            int f=uci[start]-'a', r=uci[start+1]-'1';
            Hit(6+(daily.Black?7-f:f)*5.625f+2.8125f,15+(daily.Black?r:7-r)*10);
        }
        Square(daily.Line[0],0);Square(daily.Line[0],2);
        check(root.Html().Contains("Ответ соперника") && !Cmd(daily.Line[2]),"mouse puzzle and delayed reply");
        screen.Tick(.7f,default);
        check(Cmd(daily.Line[2]) && root.Html().Contains("Задача решена"),"daily solved");
        var data=new Personal(p.UserId);
        check(data.Total==1 && data.Solved(Daily.Today) && data.Total==1 && data.Solved(Daily.Today+1) && data.Streak==2 && data.Solved(Daily.Today+3) && data.Streak==1,"one credit per day and streak");
        check(Cmd("sens","10,5") && Cmd("invert") && !Cmd("sens","13"),"sensitivity range");
        var reopened=new ChessScreen(new ArcadeSessionManager.PlayerSession(p),new DisplayCanvas());
        check(reopened.Command("sens","",true,out var value) && value.Contains("10.5") && new Personal(p.UserId).Invert,"reopen persisted preferences");
        check(new Personal("other").Speed==0,"personal settings isolated");
    }
}