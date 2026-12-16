using System;
using System.Collections.Generic;
using System.Linq;
using ChaosChess.Audio;
using LabApi.Features.Wrappers;

namespace ChaosChess.Chess;

// Table state belongs to the server thread. Background searches receive a separate board.
internal sealed partial class Table
{
    private static readonly List<Table> Waiting = new();
    private static int nextId;
    public string Recipient;
    public readonly string Ticket = Guid.NewGuid().ToString("N");
    public static IEnumerable<Table> Open => Waiting.Where(t => t.Recipient == null);
    public static Table Offered(string ticket) => Waiting.FirstOrDefault(t => t.Ticket == ticket);
    public static void Reset()
    {
        Waiting.Clear();
        nextId = 0;
    }

    public readonly int Id;
    public ChessBoard Board { get; private set; }
    public readonly int Level;
    public readonly Player Host;
    public bool HostWhite { get; private set; }
    public Player Guest { get; private set; }
    public string White { get; private set; }
    public string Black { get; private set; }
    public string Result { get; private set; }
    public string Score { get; private set; }
    public bool IsWaiting => Level == 0 && Guest == null && Result == null;
    public int Revision { get; private set; }
    public ArcadeSfx Sound { get; private set; } = ArcadeSfx.Click;
    public bool BotTurn => Result == null && Level > 0 && Board.WhiteToMove != HostWhite;
    public bool IsWhite(Player p) => (p == Host) == HostWhite;
    public bool CanPlay(Player p) => Result == null && !IsWaiting && p != null &&
        (p == Host || p == Guest) && Board.WhiteToMove == IsWhite(p);

    public static string Clean(string name)
    {
        string safe = (name ?? "?").Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", " ").Trim();
        return safe.Length <= 18 ? safe : safe.Substring(0, 17) + "…";
    }

    public Table(Player host, int level, bool white, string control = "off", Func<double> clock = null)
    {
        if (!Controls.Contains(control)) throw new ArgumentException(nameof(control));
        Control = control;
        now = clock ?? Timestamp;
        StartClock();
        Board = new ChessBoard();
        Host = host;
        HostWhite = white;
        Level = level;
        string opponent = level == 0 ? "Свободно" : level == 5 ? "Stockfish" : "Бот  /  " + level;
        White = white ? Clean(host.Nickname) : opponent;
        Black = white ? opponent : Clean(host.Nickname);
        if (level == 0)
        {
            Id = ++nextId;
            Waiting.Add(this);
        }
    }

    public Table(ArchivedChessGame archive)
    {
        Level = -1;
        Board = ChessBoard.BuildPositionAtPly(archive.UciMoves, archive.UciMoves.Count);
        White = Clean(archive.WhiteName);
        Black = Clean(archive.BlackName);
        Result = archive.ResultText;
    }

    public static Table Join(Player guest, int id, string ticket = null)
    {
        var table = Waiting.FirstOrDefault(t => t.Id == id && t.Host != guest && (t.Recipient == null || (ticket == t.Ticket && guest.UserId == t.Recipient)));
        if (table == null) return null;
        Waiting.Remove(table);
        table.Guest = guest;
        if (table.HostWhite) table.Black = Clean(guest.Nickname);
        else table.White = Clean(guest.Nickname);
        table.StartClock();
        table.Revision++;
        return table;
    }

    public bool Move(Player player, string uci)
    {
        TickClock();
        if (player == null ? !BotTurn : !CanPlay(player)) return false;
        if (!Board.TryFindMoveByUci(uci, out var move)) return false;
        if (DrawOffer != null && DrawOffer != player) DrawOffer = null;
        if (Board.WhiteToMove) whiteSeconds += increment;
        else blackSeconds += increment;
        Board.PlayMove(move, out bool capture, out bool check);
        Sound = check ? ArcadeSfx.ChessCheck : capture ? ArcadeSfx.ChessCapture : ArcadeSfx.ChessMove;
        Revision++;
        switch (Board.GetStatus())
        {
            case ChessStatus.Playing: break;
            case ChessStatus.WhiteWinsCheckmate: Finish("Мат", 1); break;
            case ChessStatus.BlackWinsCheckmate: Finish("Мат", 0); break;
            case ChessStatus.DrawStalemate: Finish("Пат", .5); break;
            case ChessStatus.DrawFiftyMove: Finish("50 ходов", .5); break;
            case ChessStatus.DrawRepetition: Finish("Повтор позиции", .5); break;
            default: Finish("Мало материала", .5); break;
        }
        if (Pending != null)
        {
            var next = Pending;
            var owner = pendingPlayer;
            Cancel();
            Move(owner,next);
        }
        return true;
    }

    public void Leave(Player player, bool interrupted)
    {
        if (!Member(player)) return;
        Resign(player, interrupted);
        RematchOffer = null;
        CanRematch = false;
        Notice++;
    }

    public void Resign(Player player, bool interrupted)
    {
        TickClock();
        if (Result != null || !Member(player)) return;
        Waiting.Remove(this);
        if (IsWaiting || interrupted || Board.UciHistory.Count < 2)
        {
            Cancel();
            DrawOffer = null;
            Result = "Партия отменена";
            Revision++;
            return;
        }
        Finish("Сдача", IsWhite(player) ? 0 : 1);
    }

    private void Finish(string reason, double whiteScore)
    {
        if (Result != null) return;
        DrawOffer = null;
        Cancel();
        CanRematch = true;
        Score = whiteScore == 1 ? "1-0" : whiteScore == 0 ? "0-1" : "1/2-1/2";
        Result = reason + "   " + Score;
        Revision++;
        if (Level == 0 && Board.UciHistory.Count >= 2)
            ChessStorage.RecordPvpMatchElo(HostWhite ? Host : Guest, HostWhite ? Guest : Host, whiteScore);
        ChessStorage.SaveArchivedGame(White, Black, Result, null, Board.UciHistory);
    }
}
