using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ChaosChess.Audio;
using ChaosChess.Chess;
using ChaosChess.Input;
using DisplayKit.Elements;
using DisplayKit.Enums;
using LabApi.Features.Extensions.DisplayKit;
using UnityEngine;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

internal sealed partial class ChessScreen
{
    private readonly ArcadeSessionManager.PlayerSession session;
    private readonly BoardView board;
    private readonly float aspect;
    private readonly ChessBoard initial = new();
    private readonly List<ChessMove> targets = new();
    private readonly bool hasStockfish;
    private Table table;
    private int revision, selected = -1, promotion = -1, view = -1;
    private bool flip, white = true, archive, confirm;
    private string control = "off";
    private int round, notice;
    private bool CanPoint => table != null && table.Result == null && !table.IsWaiting && view < 0 && !confirm;
    private int level = 2, page;
    private float refreshIn, botDelay;
    private string waitingIds = "";
    private Task<string> bot;
    private Review review;
    private int shownProgress;
    private Task<ChessGameReport> analysis;
    private ChessGameReport report;
    private CancellationTokenSource lifetime = new();
    private static readonly SemaphoreSlim Engines = new(2);
    private string error;
    private bool AtLiveBoard => table != null && view < 0 && !confirm && table.CanPlay(session.Player);

    public ChessScreen(ArcadeSessionManager.PlayerSession session, DisplayCanvas canvas)
    {
        this.session = session;
        en = Language.English(session.Player);
        personal=new Personal(Me);
        sensitivity=personal.Speed>=.25f && personal.Speed<=12 ? personal.Speed : DefaultSpeed;
        invert=personal.Invert;
        hasStockfish = File.Exists(session.Config.StockfishPath);
        var root = Box(canvas,0,0,100,100,Background);
        float ratio = session.Aspect;
        aspect = ratio >= 1.1f && ratio <= 4 ? ratio : 16f/9;
        board = new BoardView(root,aspect);
        Build(root);
        Render();
    }

    private void Enter(Table next)
    {
        if (next == null) { Render(); return; }
        chat=false;
        pane=Pane.Lobby;
        puzzle=null;
        ClearSelection();
        table = next;
        round = table.Round;
        notice = table.Notice;
        archive = false;
        revision = next.Revision;
        flip = next.Level >= 0 && !next.IsWhite(session.Player);
        page = 0;
        error = null;
        session.Sound(ArcadeSfx.Click);
        Render();
    }

    public void Leave(bool interrupted)
    {
        lifetime.Cancel();
        lifetime.Dispose();
        table?.Leave(session.Player, interrupted);
        table = null;
        analysis = null;
        bot = null;
        report = null;
        view = -1;
        flip = archive = confirm = false;
        error = null;
        ClearSelection();
    }

    private void Lobby()
    {
        Leave(false);
        lifetime = new CancellationTokenSource();
        page = 0;
        Render();
    }

    public void Back()
    {
        if (chat) { CloseClub(); return; }
        if (promotion >= 0 || selected >= 0) { ClearSelection(); Render(); return; }
        if (table?.Premove(session.Player) != null && !confirm) { table.Cancel(); Render(); return; }
        if (pane!=Pane.Lobby) { Navigate(fromLeaders?Pane.Leaders:Pane.Lobby); return; }
        if (archive) { archive = false; page = 0; Render(); return; }
        if (table == null) { session.Close(); return; }
        if (table.Result != null || table.IsWaiting) { Lobby(); return; }
        confirm = !confirm;
        Render();
    }

    private void ClearSelection()
    {
        selected = promotion = -1;
        targets.Clear();
    }

    private void Select(int square)
    {
        if (PuzzleTurn && square>=0)
        {
            foreach (var m in targets)
                if (m.To==square) { PuzzleMove(m.ToUci()); return; }
            bool clear=selected==square;
            ClearSelection();
            if (!clear)
            {
                targets.AddRange(puzzle.Board.GenerateLegalMoves().Where(m=>m.From==square));
                if (targets.Count>0) selected=square;
            }
            Render();
            return;
        }
        if (!CanPoint || square < 0 || promotion >= 0) return;
        var b = table.Board;
        foreach (var m in targets)
        {
            if (m.To != square) continue;
            if (m.Promo != 0) { promotion = square; Render(); }
            else Play(m.ToUci());
            return;
        }
        bool deselect = selected == square;
        ClearSelection();
        if (!deselect)
        {
            if (AtLiveBoard)
            {
                foreach (var m in b.GenerateLegalMoves()) if (m.From == square) targets.Add(m);
            }
            else
            {
                for (int to = 0; to < 64; to++)
                    if (table.Candidate(session.Player,square,to))
                        targets.Add(new ChessMove { From=square, To=to,
                            Promo=Math.Abs(b.Squares[square]) == 1 && (to/8 == 0 || to/8 == 7) ? 5 : 0 });
            }
            if (targets.Count > 0) selected = square;
        }
        board.Show(b,flip,selected,targets,false,table.Premove(session.Player));
    }

    private bool Play(string move)
    {
        if (CanPoint && !AtLiveBoard)
        {
            if (!table.Queue(session.Player,move)) return false;
            ClearSelection();
            Render();
            return true;
        }
        if (!AtLiveBoard || !table.Move(session.Player, move)) return false;
        Sync();
        return true;
    }

    private void Sync()
    {
        if (table == null) return;
        table.TickClock();
        if (round != table.Round)
        {
            lifetime.Cancel();
            lifetime.Dispose();
            lifetime = new CancellationTokenSource();
            analysis = null;
            bot = null;
            report = null;
            round = table.Round;
            flip = !table.IsWhite(session.Player);
        }
        bool notify = notice != table.Notice;
        notice = table.Notice;
        if (revision == table.Revision)
        {
            if (notify) Render();
            return;
        }
        if (table.Result != null && bot != null)
        {
            lifetime.Cancel();
            lifetime.Dispose();
            lifetime = new CancellationTokenSource();
            bot = null;
        }
        revision = table.Revision;
        ClearSelection();
        confirm = false;
        view = -1;
        error = null;
        session.Sound(table.Result == null ? table.Sound : ArcadeSfx.Finish);
        Render(true);
    }

    private void Step(int delta)
    {
        if (table == null || promotion >= 0 || confirm) return;
        int n = table.Board.UciHistory.Count;
        view = Mathf.Clamp((view < 0 ? n : view) + delta, 0, n);
        if (view == n) view = -1;
        ClearSelection();
        Render(true);
    }

    private static async Task<T> Search<T>(Func<T> compute, CancellationToken token)
    {
        await Engines.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(compute, token).ConfigureAwait(false); }
        finally { Engines.Release(); }
    }

    private void Analyze()
    {
        if (table?.Result == null || table.Board.UciHistory.Count == 0) return;
        if (analysis != null || report != null) { Step(-100000); return; }
        var moves = new List<string>(table.Board.UciHistory);
        var token = lifetime.Token;
        view = 0;
        ClearSelection();
        error = null;
        review = new Review();
        shownProgress = -2;
        analysis = review.Run(moves,session.Config.StockfishPath,session.Config.ReviewMilliseconds,token);
        Render();
    }

    private void PollEngines(float dt)
    {
        if (table.BotTurn && bot == null && error == null)
        {
            var copy = table.Board.Clone();
            int strength = table.Level;
            string path = session.Config.StockfishPath;
            var token = lifetime.Token;
            bot = Search(() => copy.ChooseBotMove(strength,path,copy.UciHistory,token).ToUci(),token);
            botDelay = .30f;
        }
        botDelay -= dt;
        if (bot != null && bot.IsCompleted && botDelay <= 0)
        {
            var result = bot;
            bot = null;
            if (result.Status != TaskStatus.RanToCompletion || !table.Move(null,result.Result))
            {
                error = T("Бот недоступен. Вернитесь в меню.","Bot unavailable. Return to the lobby.");
                Render();
            }
            Sync();
        }
        if (analysis != null && !analysis.IsCompleted && shownProgress != review.Progress)
        {
            shownProgress = review.Progress;
            hint.Content = ProgressText();
        }
        if (analysis != null && analysis.IsCompleted)
        {
            if (analysis.Status == TaskStatus.RanToCompletion) report = analysis.Result;
            else error = T("Не удалось выполнить разбор","Review failed");
            analysis = null;
            Render();
        }
    }

    public void Tick(float dt, ArcadeInputState input)
    {
        if (toastTime>0 && (toastTime-=dt)<=0) SetVisible(toast,false);
        if (input.ExitPressed) { Sync(); Back(); return; }
        if (table != null)
        {
            Sync();
            PollEngines(dt);
            UpdateTime();
        }
        else if (puzzle?.Ply==1 && (replyDelay-=dt)<=0)
        {
            puzzle.Move(puzzle.Line[1]);
            session.Sound(ArcadeSfx.ChessMove);
            Render(true);
        }
        else if (pane==Pane.Lobby && !archive && (refreshIn -= dt) <= 0)
        {
            refreshIn = .5f;
            if (chat ? composing==null && (Club.Current.Version!=clubVersion || waitingIds!=WaitingIds()) : waitingIds!=WaitingIds()) Render();
        }
        board.Tick(dt);
        if (!session.Spectator) Pointer(input,dt);
    }

    public bool Command(string op, string param, bool asWhite, out string response)
    {
        Sync();
        if (op == "lang")
        {
            response = ".chess lang ru / .chess lang en";
            if ((param != "ru" && param != "en") || !SetLanguage(param=="en")) return false;
            response = T("Язык — русский","Language set to English");
            return true;
        }
        if (op == "sens")
        {
            if (float.TryParse(param.Replace(',', '.'), System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var value) && value >= .25f && value <= 12f)
            {
                bool saved=ChangeSpeed(value,invert);
                response=saved?T("Скорость курсора   ","Cursor speed   ")+sensitivity:T("Не удалось сохранить","Could not save");
                return saved;
            }
            response=$"{sensitivity:0.##}    /    .chess sens 0.25–12";
            return string.IsNullOrEmpty(param);
        }
        if (op == "invert")
        {
            if (!ChangeSpeed(personal.Speed,!invert)) { response=T("Не удалось сохранить","Could not save"); return false; }
            response = invert ? T("Инверсия Y включена.","Inverted Y enabled.") : T("Инверсия Y выключена.","Inverted Y disabled.");
            return true;
        }
        response = T("Команда недоступна. Подсказка — .chess help","Command unavailable. Type .chess help");
        if (table == null)
        {
            if (op=="daily") Navigate(Pane.Puzzle);
            else if (op=="profile") Navigate(Pane.Profile);
            else if (op=="leaders")
            {
                rankPage=int.TryParse(param,out int numberPage) ? Math.Max(0,numberPage-1) : 0;
                Navigate(Pane.Leaders);
            }
            else if (PuzzleTurn && puzzle.Board.TryFindMoveByUci(op,out _))
            {
                if (!PuzzleMove(op)) {response=T("Попробуйте ещё","Try again");return false;}
            }
            else if (op == "time" && Table.Controls.Contains(param))
            {
                control = param;
                Render();
            }
            else if (op == "bot" && int.TryParse(param, out int difficulty) && difficulty >= 1 && difficulty <= (hasStockfish ? 5 : 4))
                Enter(new Table(session.Player,difficulty,asWhite,control));
            else if (op == "host") Enter(new Table(session.Player,0,asWhite,control));
            else if (op == "join" && int.TryParse(param, out int id)) Enter(Table.Join(session.Player,id) ?? Club.Current?.Accept(session.Player,id));
            else if (op == "archive")
            {
                if (int.TryParse(param,out int number))
                {
                    var game = ChessStorage.GetBestArchiveSnapshot().FirstOrDefault(g => g.ArchiveId == number);
                    if (game == null) return false;
                    Enter(new Table(game));
                }
                else { ClearSelection(); puzzle=null; pane=Pane.Lobby; chat=false; archive = true; page = 0; Render(); }
            }
            else return false;
            if (table == null && op == "join") { response = T("Стол уже занят или закрыт.","Table full or closed."); return false; }
        }
        else if (op == "prev") Step(-1);
        else if (op == "next") Step(1);
        else if (op == "live") Step(100000);
        else if (op == "flip") { flip = !flip; Render(); }
        else if (op == "analyze" && table.Result != null) Analyze();
        else if (op == "resign")
        {
            if (table.Result != null || table.IsWaiting || table.Board.UciHistory.Count < 2) Lobby();
            else { table.Resign(session.Player,false); Sync(); }
        }
        else if (op == "draw" || op == "accept" || op == "decline")
        {
            if (!table.Draw(session.Player,op)) return false;
            Sync();
        }
        else if (op == "rematch")
        {
            if (!table.Rematch(session.Player)) return false;
            Sync();
        }
        else if (op == "cancel" && table.Premove(session.Player) != null) { table.Cancel(); Render(); }
        else if (op == "pre" && CanPoint && !AtLiveBoard)
        {
            if (!Play(param)) return false;
            response = T("Премув ","Premove ") + param;
            return true;
        }
        else if (!AtLiveBoard && op.Length >= 4)
        {
            response = T("Для премувов — .chess pre e2e4","To premove use .chess pre e2e4");
            return false;
        }
        else if (!AtLiveBoard || !Play(op))
        {
            response = T("Невозможный ход. Проверьте очередь хода и запись, например e2e4 или a7a8q.","Illegal move. Check turn and notation, e.g. e2e4 or a7a8q.");
            return false;
        }
        response = table?.IsWaiting == true ? T("Создан стол #","Created table #") + table.Id : T("Готово","Done");
        return true;
    }
}
