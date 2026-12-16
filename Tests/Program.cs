using ChaosChess.Chess;
using ChaosChess.World;
using ChaosChess.UI;
using ChaosChess.Input;
using DisplayKit.Elements;
using LabApi.Features.Wrappers;

static void Check(bool success,string label)
{
    if (!success) throw new Exception(label);
    Console.WriteLine("OK   "+label);
}
static ChessBoard Line(string moves) => ChessBoard.BuildPositionAtPly(moves.Split(' ').ToList(),999);
static int Count(ChessBoard b,int depth)
{
    var moves = b.GenerateLegalMoves();
    if (depth == 1) return moves.Count;
    int count = 0;
    foreach (var m in moves)
    {
        var c=b.Clone();
        c.PlayMove(m,out _,out _);
        count += Count(c,depth-1);
    }
    return count;
}
var start = new ChessBoard();
Check(Count(start,4)==197281,"perft 4 = 197281");
Check(!start.TryFindMoveByUci("e2e4x",out _) && !start.TryFindMoveByUci("m1e4",out _),"strict UCI parsing");
Check(Line("f2f3 e7e5 g2g4 d8h4").GetStatus()==ChessStatus.BlackWinsCheckmate,"mate");
Check(Line("g1f3 g8f6 f3g1 f6g8 g1f3 g8f6 f3g1 f6g8").GetStatus()==ChessStatus.DrawRepetition,"repetition");
Check(Line("e2e4 a7a6 e4e5 d7d5 e5d6").Squares[35]==0,"en passant");
Check(Line("e2e4 e7e5 g1f3 b8c6 f1c4 g8f6 e1g1").Squares[5]==4,"castling");
Check(Line("a2a4 h7h5 a4a5 h5h4 a5a6 h4h3 a6b7 h3g2 b7a8n").Squares[56]==2,"underpromotion");
Check(Line("g1f3 a7a6 d2d3 a6a5 b1d2").SanHistory.Last()=="Nbd2","SAN disambiguation");
var board = Line("e2e4 e7e5");
Check(board.TryFindMoveByUci(board.Clone().ChooseBotMove(2,"",board.UciHistory).ToUci(),out _),"legal bot reply");
Check(board.AnalyzeMoves(board.UciHistory).Plies.Count==2,"postgame analysis");
Player a=new Player("Carina"), b=new Player("Vega");
var t=new Table(a,0,false);
Check(!t.Move(a,"e2e4") && Table.Join(a,t.Id)==null && Table.Join(b,t.Id)==t,"join guard");
Check(!t.Move(a,"e2e4") && t.Move(b,"e2e4") && t.Move(a,"c7c5"),"turns, host plays black");
t.Leave(b,false);t.Leave(a,false);
Check(t.Score=="0-1" && ChessStorage.Settled==1,"resign settled once");
Club.Current=new Club(new ChaosChess.Config(),ChessStorage.FolderPath,"7777");
var canvas=new DisplayCanvas();
var screen=new ChessScreen(new ArcadeSessionManager.PlayerSession(a),canvas);
Check(screen.Command("time","3+2",true,out _),"time from console");
canvas.Save("lobby");
Check(screen.Command("host","",true,out _),"host via console");
var match=Table.Open.Single();
var other=new ChessScreen(new ArcadeSessionManager.PlayerSession(b){Spectator=true},new DisplayCanvas());
Check(other.Command("join",match.Id.ToString(),false,out _),"spectator joins");
screen.Tick(.02f,default);
float x=53,y=50;
void Click(float xx,float yy)
{
    screen.Tick(.016f,new ArcadeInputState { VirtualCursorEnabled=true, MouseDeltaYaw=(xx-x)/1.2f,
        MouseDeltaPitch=(y-yy)/1.2f*9/16, ActionPressed=true });
    x=xx;y=yy;
}
Click(31.3f,75);
Click(31.3f,55);
Check(match.Board.UciHistory.Single()=="e2e4","mouse selection and move");
Check(other.Command("c7c5","",false,out _) && !other.Command("d7d6","",false,out _),"spectator UCI and wrong turn");
screen.Tick(.02f,default);
Click(42.56f,85);
screen.Tick(.2f,default);
canvas.Save("board");
Click(36.94f,65);
Check(match.Board.UciHistory.Last()=="g1f3","mouse knight move");
Click(31.3f,55);
Click(31.3f,45);
Check(match.Premove(a)=="e4e5" && match.Premove(b)==null,"mouse premove hidden from opponent");
screen.Tick(.2f,default);
canvas.Save("premove");
Check(Cmd(other,"d7d6") && match.Board.UciHistory.Last()=="e4e5","mouse premove applied");
screen.Tick(.02f,default);
other.Leave(true);
Check(match.Result!=null && ChessStorage.Settled==1,"role change unrated");
screen.Leave(true);
var bv=new BoardView(new DisplayElement());
bv.Show(start,true,-1,new(),false);
Check(bv.Point(7,11,true)==7 && bv.Point(50,89,true)==56 && bv.Point(51,90,true)==-1,"flipped board and bounds");

var gameCanvas = new DisplayCanvas();
var botScreen = new ChessScreen(new ArcadeSessionManager.PlayerSession(a),gameCanvas);
Check(botScreen.Command("bot","2",false,out _) && !botScreen.Command("e2e4","",false,out _),"black waits for bot");
botScreen.Tick(.01f,default);
botScreen.Back();
botScreen.Command("resign","",true,out _);
Check(botScreen.Command("bot","1",true,out _) && botScreen.Command("d2d4","",true,out _),"new game ignores stale search");
botScreen.Leave(true);
var table = new Table(a,0,true);
Table.Join(b,table.Id);
Check(table.Move(a,"f2f3") && table.Move(b,"e7e5") && table.Move(a,"g2g4") && table.Move(b,"d8h4")
   && !table.Move(a,"d2d4") && table.Score=="0-1" && ChessStorage.Settled==2,"mate finalizes once");

double now = 0;
var timed = new Table(a,0,true,"3+2",()=>now);
now=240;
timed.TickClock();
Check(timed.Seconds(true)==180 && timed.Result==null,"no lobby time charged");
Table.Join(b,timed.Id);
now+=5;
timed.TickClock();
timed.TickClock();
Check(timed.Seconds(true)==175 && timed.Seconds(false)==180,"shared clock is not charged twice");
Check(timed.Move(a,"e2e4") && timed.Seconds(true)==177,"increment after legal move");
Check(timed.Queue(a,"g1f3") && timed.Premove(b)==null && !timed.Queue(b,"c7c5"),"private premove");
now+=2;
Check(timed.Move(b,"e7e5") && timed.Board.UciHistory.Last()=="g1f3" && timed.Seconds(true)==179,"premove executes once");
Check(timed.Queue(a,"e4d5") && timed.Move(b,"b8c6") && timed.Pending==null && timed.Board.UciHistory.Count==4,"illegal premove discarded");
Check(timed.Draw(a,"draw") && !timed.Draw(a,"accept") && timed.Draw(b,"decline"),"draw cannot be self-accepted");
Check(timed.Draw(b,"draw") && timed.Move(a,"f1c4") && timed.DrawOffer==null,"move declines draw");
Check(timed.Draw(a,"draw") && timed.Draw(b,"accept") && timed.Score=="1/2-1/2","draw agreement");
Check(timed.Rematch(a) && !timed.Rematch(a) && timed.Round==0 && timed.Rematch(b) && timed.Round==1
  && timed.IsWhite(b) && timed.Board.UciHistory.Count==0 && timed.Seconds(true)==180,"mutual rematch swaps colors and resets time");
timed.Move(b,"e2e4");
timed.Move(a,"d7d5");
timed.Move(b,"e4d5");
Check(Table.Material(timed.Board)==1,"material after capture");
now+=183;
Check(!timed.Move(a,"d8d5") && timed.Score=="1-0" && timed.Seconds(false)==0,"late move rejected");
timed.Leave(a,true);
Check(!timed.Rematch(b),"cannot replay absent opponent");
var game=new Table(a,2,true,"1+0",()=>now);
now+=61;
game.TickClock();
Check(game.Score=="0-1" && game.Rematch(a) && game.BotTurn,"bot rematch");
var one = new ChessScreen(new ArcadeSessionManager.PlayerSession(a),new DisplayCanvas());
var two = new ChessScreen(new ArcadeSessionManager.PlayerSession(b),new DisplayCanvas());
static bool Cmd(ChessScreen ui,string op,string param="") => ui.Command(op,param,true,out _);
Check(Cmd(one,"host") && Cmd(two,"join",Table.Open.Single().Id.ToString()) && Cmd(one,"e2e4")
    && Cmd(one,"pre","g1f3") && Cmd(one,"cancel") && Cmd(two,"e7e5") && Cmd(one,"g1f3"),"cancel premove from console");
Check(Cmd(one,"draw") && Cmd(two,"accept") && Cmd(one,"rematch") && Cmd(two,"rematch") &&
    Cmd(two,"d2d4") && Cmd(one,"d7d5"),"both screens sync after rematch");
one.Leave(true);
two.Leave(true);

var insufficient = new Table(a,1,true,"1+0",()=>now);
Array.Clear(insufficient.Board.Squares);
insufficient.Board.Squares[4]=6;
insufficient.Board.Squares[60]=-6;
insufficient.Board.Squares[3]=5;
now+=62;
insufficient.TickClock();
Check(insufficient.Score=="1/2-1/2","timeout against bare king");
var activeBot = new Table(a,1,true,"off",()=>now);
now+=99999;
activeBot.TickClock();
Check(activeBot.Result==null,"untimed game");

var classic = new BoardView(new DisplayElement(),4f/3);
Check(Math.Abs(classic.W*1440-classic.H*1080)<.1f && classic.Point(5,19,true)==56 &&
    classic.Point(51,81,true)==7 && classic.Point(50,85,true)==-1,"4:3 geometry and hit boxes");
var wide = new BoardView(new DisplayElement(),21f/9);
Check(Math.Abs(wide.W*2520-wide.H*1080)<.1f,"ultrawide square cells");
var captures=Line("e2e4 d7d5 e4d5 d8d5");
Check(captures.CapturedCounts[1]==1 && captures.Clone().CapturedCounts[7]==1 &&
    ChessBoard.BuildPositionAtPly(captures.UciHistory,3).CapturedCounts[1]==0,"capture counts follow history");
Check(Line("e2e4 a7a6 e4e5 d7d5 e5d6").CapturedCounts[7]==1,"en passant capture counted");
var reviewCanvas = new DisplayCanvas();
var left = new ChessScreen(new ArcadeSessionManager.PlayerSession(a){Aspect=4f/3},reviewCanvas);
var right = new ChessScreen(new ArcadeSessionManager.PlayerSession(b),new DisplayCanvas());
reviewCanvas.Save("classic");
Cmd(left,"host");
Cmd(right,"join",Table.Open.Single().Id.ToString());
foreach (var pair in new[]{("e2e4","d7d5"),("e4d5","d8d5"),("b1c3","d5e5")})
    Check(Cmd(left,pair.Item1) && Cmd(right,pair.Item2),"review moves "+pair);
Cmd(left,"resign");
Check(Cmd(left,"analyze") && reviewCanvas.Html().Contains("0 / 6"),"review starts at initial position");
for (int i=0;i<500 && !reviewCanvas.Html().Contains("Первый ход");i++)
{
    Thread.Sleep(5);
    left.Tick(.02f,default);
}
Check(reviewCanvas.Html().Contains("Первый ход"),"report ready on starting position");
Cmd(left,"next"); Cmd(left,"next"); Cmd(left,"next"); Cmd(left,"next");
left.Tick(.35f,default);
reviewCanvas.Save("review");
Check(reviewCanvas.Html().Contains("Выбор движка") && reviewCanvas.Html().Contains("4 / 6"),"review annotation synchronized");
Cmd(left,"flip"); Cmd(left,"prev");
Check(reviewCanvas.Html().Contains("3 / 6"),"flipped review backwards");
left.Leave(true);
right.Leave(true);

var marksCanvas = new DisplayCanvas();
var marksBoard = new BoardView(marksCanvas);
var markedPosition = Line("e2e4");
foreach (MoveQuality quality in Enum.GetValues<MoveQuality>())
{
    marksBoard.Show(markedPosition,false,-1,new(),false,null,new AnalyzedPly {Quality=quality,To=28});
    var badge=marksCanvas.children[1].children.Last();
    Check(badge.visible && badge.x==57.5f && badge.y==50 && badge.children[1].visible==(quality==MoveQuality.Best),"badge "+quality);
}
marksBoard.Show(markedPosition,true,-1,new(),false,null,new AnalyzedPly{Quality=MoveQuality.Blunder,To=28});
var flippedBadge=marksCanvas.children[1].children.Last();
Check(flippedBadge.x==45 && flippedBadge.y==37.5f && flippedBadge.children[0].Content=="??","badge follows flip");
marksBoard.Show(start,false,-1,new(),false);
Check(!flippedBadge.visible,"clear badge");

if (Environment.GetEnvironmentVariable("CHESS_TEST_ENGINE") is string path)
{
    var moves = Line("e2e4 d7d5 e4d5 d8d5 b1c3 d5e5").UciHistory;
    var sw=System.Diagnostics.Stopwatch.StartNew();
    var run=new Review();
    var task1=run.Run(moves,path,450,default);
    var task2=new Review().Run(moves,path,450,default);
    var deep=task1.GetAwaiter().GetResult();
    Console.WriteLine($"Engine {sw.ElapsedMilliseconds} ms  {run.Failure}");
    Check(deep.Deep && deep.Plies.Count==6 && deep.Plies.All(x=>x.Depth>0 && x.Variation.Length>0),"real Stockfish PV");
    Check(ReferenceEquals(deep,task2.GetAwaiter().GetResult()),"same-game cache");
    for (int repeat=0;repeat<4;repeat++)
    {
    var mateRunner = new Review();
    var mate=mateRunner.Run(Line("f2f3 e7e5 g2g4 d8h4").UciHistory,path,150+repeat,default).GetAwaiter().GetResult();
    Console.WriteLine($"mate {mateRunner.Failure} {mate.Plies.Last().BestSan} {mate.Plies.Last().EvalWhiteCp}");
    Check(mate.Deep && mate.Plies.Last().EvalWhiteCp==-30000 && mate.Plies.Last().BestSan=="Qh4#","forced mate");
    }
    Check(start.TryFindMoveByUci(start.ChooseBotMove(5,path,new()).ToUci(),out _),"Stockfish bot");
    using var cancel = new CancellationTokenSource(100);
    try { new Review().Run(moves,path,800,cancel.Token).GetAwaiter().GetResult(); throw new Exception("cancel failed"); }
    catch(OperationCanceledException) { Check(true,"cancel UCI process"); }
}

var enRoot=new DisplayCanvas();
var enSession=new ArcadeSessionManager.PlayerSession(a);
var englishScreen = new ChessScreen(enSession,enRoot);
englishScreen.Tick(.02f,new ArcadeInputState {VirtualCursorEnabled=true,MouseDeltaYaw=(88f-53f)/1.2f,MouseDeltaPitch=(50-14f)/1.2f*9/16,ActionPressed=true});
Check(enRoot.Html().Contains("Choose an opponent") && !Language.English(b),"language button scoped to player");
englishScreen.Tick(.02f,new ArcadeInputState{VirtualCursorEnabled=true,MouseDeltaYaw=-26});
enRoot.Save("english");
englishScreen.Leave(true);
enRoot=new DisplayCanvas();
enSession.Config.StockfishPath=Environment.GetEnvironmentVariable("CHESS_TEST_ENGINE")??"";
englishScreen=new ChessScreen(enSession,enRoot);
Check(enRoot.Html().Contains("Play a bot"),"language persisted across sessions");
right = new ChessScreen(new ArcadeSessionManager.PlayerSession(b),new DisplayCanvas());
Cmd(englishScreen,"host");
Cmd(right,"join",Table.Open.Single().Id.ToString());
foreach(var pair in new[]{("e2e4","d7d5"),("e4d5","d8d5"),("b1c3","d5e5")})
{
    Cmd(englishScreen,pair.Item1);
    Cmd(right,pair.Item2);
}
Cmd(englishScreen,"resign");
Check(enRoot.Html().Contains("Resigned"),"English result");
Cmd(englishScreen,"analyze");
for(int i=0;i<1500 && !enRoot.Html().Contains("First move");i++)
{
    Thread.Sleep(10);
    englishScreen.Tick(.02f,default);
}
Cmd(englishScreen,"next");
Check(enRoot.Html().Contains("Accuracy") && enRoot.Html().Contains("Best"),"English analysis");
if (File.Exists(enSession.Config.StockfishPath))
{
    Check(enRoot.Html().Contains("STOCKFISH"),"deep report on screen");
    englishScreen.Tick(.02f,new ArcadeInputState{VirtualCursorEnabled=true,MouseDeltaYaw=(81-53)/1.2f,MouseDeltaPitch=(50-40)/1.2f*9/16,ActionPressed=true});
    Check(enRoot.Html().Contains("4 / 6"),"click seeks through graph");
    englishScreen.Tick(.35f,default);
    enRoot.Save("deep");
    Cmd(englishScreen,"lang","ru");
    enRoot.Save("deep-ru");
}
Check(Cmd(englishScreen,"lang","ru") && enRoot.Html().Contains("Точность"),"language switches mid-review");
englishScreen.Leave(true);
right.Leave(true);

var finishLine=Line("f2f3 e7e5 g2g4");
Check(finishLine.ChooseBotMove(2,"",finishLine.UciHistory).ToUci()=="d8h4","local bot finds mate");
var invalidBinary=Path.Combine(AppContext.BaseDirectory,"invalid-engine.bin");
File.WriteAllText(invalidBinary,"Not an executable");
var fallbackRun=new Review();
var fallbackReport=fallbackRun.Run(Line("f2f3 e7e5 g2g4 d8h4").UciHistory,
    invalidBinary,150,default).GetAwaiter().GetResult();
Check(!fallbackReport.Deep && fallbackRun.Failure!=null && fallbackReport.Plies.Last().BestSan=="Qh4#","failed engine fallback with mate");

var motionCanvas=new DisplayCanvas();
var motion=new BoardView(motionCanvas,4f/3);
var bar=motionCanvas.children.Last();
var fill=bar.children.First();
Check(!bar.visible && bar.x>0 && bar.x+bar.w<motion.X-2.7f,"scale hidden in live play, clear of rank labels");
motion.SetEvaluation(400,false);
motion.Tick(.14f);
Check(bar.visible && fill.h>50 && fill.h<85 && fill.h+fill.y==100,"scale halfway through transition");
float mid=fill.h;
motion.SetEvaluation(-200,false);
Check(fill.h==mid,"retarget without jumps");
motion.Tick(.4f);
Check(fill.h<50 && fill.h+fill.y==100,"black advantage");
motion.SetEvaluation(-200,true);
Check(fill.h<50 && fill.y==0,"scale flips with board");
motion.SetEvaluation(30000,true);
motion.Tick(.4f);
Check(fill.h==100,"forced mate endpoint");
motion.SetEvaluation(null,false);
Check(!bar.visible,"scale removed on leaving review");
motion.Show(start,false,-1,new(),false);
var roots=motionCanvas.children[1].children.Skip(64).Take(32).ToList();
var queen=roots.Single(p=>p.x==37.5f && p.y==87.5f);
Check(queen.children.Take(11).All(c=>c.visible && c.Background.Color.R<.1f)
    && queen.children[7].y<6 && queen.children[7].w>14,"white queen has full outer contour");
Check(roots.Where(p=>p.y<25).All(p=>p.children[0].Background.Color.R>.9f),"black pieces have light contour");
var pawn=roots.Single(p=>p.x==50 && p.y==75);
motion.Show(markedPosition,false,-1,new(),true);
motion.Tick(.07f);
Check(pawn.y>50 && pawn.y<75,"mid-slide pawn");
motion.Show(markedPosition,false,-1,new(),false);
Check(pawn.y>50 && pawn.y<75,"rerender preserves motion");
motion.Tick(.2f);
Check(pawn.y==50,"piece arrives");
motion.Show(start,false,-1,new(),true);
motion.Tick(.07f);
Check(pawn.y>50 && pawn.y<75,"reverse replay");
motion.Tick(.2f);
var beforeCastle=Line("e2e4 e7e5 g1f3 b8c6 f1c4 g8f6");
var afterCastle=Line("e2e4 e7e5 g1f3 b8c6 f1c4 g8f6 e1g1");
motion.Show(beforeCastle,false,-1,new(),false);
var rook=roots.Single(p=>p.x==87.5f && p.y==87.5f);
var king=roots.Single(p=>p.x==50 && p.y==87.5f);
motion.Show(afterCastle,false,-1,new(),true);
motion.Tick(.06f);
Check(king.x>50 && king.x<75 && rook.x<87.5f && rook.x>62.5f,"castling in sync");
motion.Tick(.2f);
motion.Show(beforeCastle,false,-1,new(),true);
motion.Tick(.2f);
Check(king.x==50 && rook.x==87.5f,"reverse castling");
motion.Show(captures,false,-1,new(),false);
motion.Show(ChessBoard.BuildPositionAtPly(captures.UciHistory,3),false,-1,new(),true);
motion.Tick(.3f);
Check(roots.Count(p=>p.visible)==31 && roots.Count(p=>p.visible && p.x==37.5f && p.y==37.5f)==1,"reverse capture restores pawn");

ClubChecks.Run(Check);
DashboardChecks.Run(Check);
var gateConfig=new ChaosChess.Config();
Check(!gateConfig.AllowChessCommandAnywhere && gateConfig.EnableChessPoints && !new ChessPointsConfig().Points.Any(),"command off without points");
Check(EntryRules.AllowsScp(gateConfig,true),"SCP computers default");
gateConfig.AllowScpComputers=false;
Check(!EntryRules.AllowsScp(gateConfig,true) && EntryRules.AllowsScp(gateConfig,false),"SCP PC and command switch");
Check(EntryRules.NeedsSlot(8,8,false) && !EntryRules.NeedsSlot(8,8,true) && !EntryRules.NeedsSlot(7,8,false),"inventory entry guard");
var point=new ChessPoint{Room="LczComputerRoom",Zone="LightContainment",Shape="Endroom",Id=1};
Check(point.Valid() && point.Allows(true,4) && point.Allows(false,4) && !point.Allows(false,4.01f),"both modes and radius boundary");
Check(point.Matches(point.Room,point.Zone,point.Shape) && !point.Matches(point.Room,"other",point.Shape),"room match");
point.Mode="e";
Check(point.Allows(true,0) && !point.Allows(false,0),"E only");
point.Mode="command";
Check(!point.Allows(true,0) && point.Allows(false,0),"command only");
Check(ChessPoint.Parse("e","1,5",out float rad) && rad==1.5f && !ChessPoint.Parse("all","2",out _) && !ChessPoint.Parse("command","-2",out _),"point input validation");
Check(!new ChessPointsConfig{Points=new(){point,point}}.Valid(),"duplicate point IDs");
point.X=float.NaN;
Check(!point.Valid(),"invalid point position");
