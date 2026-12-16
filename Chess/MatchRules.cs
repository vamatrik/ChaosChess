using System;
using System.Diagnostics;
using LabApi.Features.Wrappers;

namespace ChaosChess.Chess;

internal sealed partial class Table
{
    internal static readonly string[] Controls = { "off", "1+0", "3+0", "3+2", "5+0", "10+0" };
    public string Control { get; } = "off";
    public string ControlLabel => Control == "off" ? "Без часов" : Control;
    private readonly Func<double> now;
    private double whiteSeconds, blackSeconds, last;
    private int increment;
    public Player DrawOffer { get; private set; }
    public Player RematchOffer { get; private set; }
    public bool CanRematch { get; private set; }
    public int Round { get; private set; }
    public int Notice { get; private set; }
    internal string Pending { get; private set; }
    private Player pendingPlayer;
    private int hostOfferAt = -1, guestOfferAt = -1;

    private static double Timestamp() => (double)Stopwatch.GetTimestamp()/Stopwatch.Frequency;
    private bool Member(Player p) => p != null && (p == Host || p == Guest);

    private void StartClock()
    {
        if (Control == "off") return;
        var parts = Control.Split('+');
        whiteSeconds = blackSeconds = int.Parse(parts[0]) * 60;
        increment = int.Parse(parts[1]);
        last = now();
    }

    public int Seconds(bool white) => (int)Math.Ceiling(white ? whiteSeconds : blackSeconds);

    public void TickClock()
    {
        if (Control == "off" || IsWaiting || Result != null) return;
        double stamp = now();
        double elapsed = Math.Max(0,stamp-last);
        last = stamp;
        bool moving = Board.WhiteToMove;
        if (moving) whiteSeconds = Math.Max(0,whiteSeconds-elapsed);
        else blackSeconds = Math.Max(0,blackSeconds-elapsed);
        if (Seconds(moving) != 0) return;
        // A bare king or lone minor against a bare king cannot win on time.
        int minors = 0, enemy = 0;
        foreach (int piece in Board.Squares)
        {
            int type = Math.Abs(piece);
            if (type == 0 || type == 6) continue;
            if ((piece > 0) == moving) enemy++;
            else minors += type == 2 || type == 3 ? 1 : 2;
        }
        if (minors == 0 || (minors == 1 && enemy == 0)) Finish("Нет мата",.5);
        else Finish("Время",moving ? 0 : 1);
    }

    public bool Draw(Player p, string action)
    {
        TickClock();
        if (Result != null || Level != 0 || IsWaiting || !Member(p)) return false;
        if (action == "draw")
        {
            int ply = Board.UciHistory.Count;
            if (ply < 2 || DrawOffer != null || (p == Host ? hostOfferAt : guestOfferAt) == ply) return false;
            if (p == Host) hostOfferAt = ply; else guestOfferAt = ply;
            DrawOffer = p;
        }
        else if (DrawOffer == null || DrawOffer == p) return false;
        else if (action == "accept") Finish("Ничья",.5);
        else if (action == "decline") DrawOffer = null;
        else return false;
        Notice++;
        return true;
    }

    public bool Rematch(Player p)
    {
        if (!CanRematch || !Member(p) || p == RematchOffer) return false;
        Notice++;
        if (Level == 0 && RematchOffer == null)
        {
            RematchOffer = p;
            return true;
        }
        HostWhite = !HostWhite;
        (White,Black) = (Black,White);
        Result = Score = null;
        CanRematch = false;
        RematchOffer = null;
        hostOfferAt = guestOfferAt = -1;
        Board = new ChessBoard();
        Round++;
        Revision++;
        StartClock();
        return true;
    }

    public static int Material(ChessBoard b)
    {
        int balance = 0;
        foreach (int piece in b.Squares)
            balance += Math.Sign(piece) * (Math.Abs(piece) switch { 1 => 1, 2 or 3 => 3, 4 => 5, 5 => 9, _ => 0 });
        return balance;
    }

    // Only geometry is known before the opponent moves. Legality is checked on the new board.
    public bool Candidate(Player p, int from, int to)
    {
        if (!Member(p) || IsWaiting || Result != null || CanPlay(p) || from == to ||
            (uint)from >= 64 || (uint)to >= 64) return false;
        int piece = Board.Squares[from];
        if (piece == 0 || (piece > 0) != IsWhite(p)) return false;
        int dx = Math.Abs(from%8-to%8), dy = (to/8-from/8)*Math.Sign(piece), h = Math.Abs(dy);
        // A friendly blocker along a ray cannot move away on the opponent’s turn.
        int kind = Math.Abs(piece);
        if (kind >= 3 && kind <= 5 && (dx == h || dx*h == 0))
        {
            int step = Math.Sign(to%8-from%8) + 8*Math.Sign(to/8-from/8);
            for (int sq=from+step; sq!=to; sq+=step)
                if (Board.Squares[sq] != 0) return false;
        }
        if (Board.Squares[to]*piece > 0) return false;
        return kind switch
        {
            1 => dy == 1 && dx <= 1 || dx == 0 && dy == 2 && from/8 == (piece > 0 ? 1 : 6),
            2 => dx*h == 2,
            3 => dx == h,
            4 => dx*h == 0,
            5 => dx == h || dx*h == 0,
            6 => Math.Max(dx,h) == 1 || dx == 2 && h == 0 && from == (piece > 0 ? 4 : 60),
            _ => false
        };
    }

    public bool Queue(Player p,string uci)
    {
        TickClock();
        if (uci == null || uci.Length < 4 || uci.Length > 5) return false;
        int from = uci[0]-'a'+8*(uci[1]-'1'), to = uci[2]-'a'+8*(uci[3]-'1');
        if (!Candidate(p,from,to) || ChessMove.SqToStr(from)+ChessMove.SqToStr(to) != uci.Substring(0,4)) return false;
        bool promote = Math.Abs(Board.Squares[from]) == 1 && (to/8 == 0 || to/8 == 7);
        if (promote ? uci.Length != 5 || "qrbn".IndexOf(uci[4]) < 0 : uci.Length != 4) return false;
        Pending = uci;
        pendingPlayer = p;
        return true;
    }

    public string Premove(Player p) => p == pendingPlayer ? Pending : null;
    public void Cancel() { Pending = null; pendingPlayer = null; }
}
