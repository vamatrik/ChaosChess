using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace ChaosChess.Chess;

public struct ChessMove
{
    public int From;
    public int To;
    public int Promo; // 0=none, 2=N, 3=B, 4=R, 5=Q
    public bool IsEnPassant;
    public bool IsCastle;

    public string ToUci()
    {
        string s = SqToStr(From) + SqToStr(To);
        if (Promo > 0)
        {
            s += Promo switch
            {
                2 => "n",
                3 => "b",
                4 => "r",
                5 => "q",
                _ => ""
            };
        }
        return s;
    }

    public static string SqToStr(int sq)
    {
        int file = sq & 7;
        int rank = sq >> 3;
        return $"{(char)('a' + file)}{(char)('1' + rank)}";
    }
}

public enum ChessStatus
{
    Playing,
    WhiteWinsCheckmate,
    BlackWinsCheckmate,
    DrawStalemate,
    DrawFiftyMove,
    DrawRepetition,
    DrawInsufficient
}

public sealed class ChessBoard
{
    // Индексы: rank * 8 + file, rank 0 = 1-я горизонталь (белые), rank 7 = 8-я горизонталь (чёрные)
    // Коды фигур: 0=пусто, +1=WP, +2=WN, +3=WB, +4=WR, +5=WQ, +6=WK; отрицательные = чёрные
    // Indexed by captured colour (white first) and piece type. Search moves do not touch these counters.
    public readonly int[] CapturedCounts = new int[12];
    public readonly int[] Squares = new int[64];
    public bool WhiteToMove = true;
    public int Castling = 15; // 1=WK, 2=WQ, 4=BK, 8=BQ
    public int EnPassant = -1;
    public int HalfMoveClock;
    public int FullMove = 1;
    public readonly List<string> UciHistory = new List<string>();
    public readonly List<string> SanHistory = new List<string>();
    public int LastMoveFrom = -1;
    public int LastMoveTo = -1;

    private readonly Dictionary<string, int> _positions = new();
    private int _repeated;

    private void CountPosition()
    {
        int ep = EnPassant >= 0 && GenerateLegalMoves().Exists(m => m.IsEnPassant) ? EnPassant : -1;
        var key = new StringBuilder(70);
        foreach (int piece in Squares) key.Append((char)('G' + piece));
        key.Append(WhiteToMove ? 'w' : 'b').Append(Castling).Append('/').Append(ep);
        string position = key.ToString();
        _positions.TryGetValue(position, out int seen);
        _repeated = _positions[position] = seen + 1;
    }

    private struct UndoState
    {
        public int Captured;
        public int Castling;
        public int EnPassant;
        public int HalfMoveClock;
        public int MovedPiece;
    }

    public ChessBoard()
    {
        SetupStart();
    }

    public ChessBoard Clone()
    {
        var c = new ChessBoard();
        Array.Copy(Squares, c.Squares, 64);
        Array.Copy(CapturedCounts,c.CapturedCounts,12);
        c.WhiteToMove = WhiteToMove;
        c.Castling = Castling;
        c.EnPassant = EnPassant;
        c.HalfMoveClock = HalfMoveClock;
        c.FullMove = FullMove;
        c.LastMoveFrom = LastMoveFrom;
        c.LastMoveTo = LastMoveTo;
        c._positions.Clear();
        foreach (var pair in _positions) c._positions.Add(pair.Key, pair.Value);
        c._repeated = _repeated;
        c.UciHistory.AddRange(UciHistory);
        c.SanHistory.AddRange(SanHistory);
        return c;
    }

    public void SetupStart()
    {
        Array.Clear(Squares, 0, 64);
        Array.Clear(CapturedCounts,0,12);
        int[] back = { 4, 2, 3, 5, 6, 3, 2, 4 };
        for (int f = 0; f < 8; f++)
        {
            Squares[f] = back[f];
            Squares[8 + f] = 1;
            Squares[48 + f] = -1;
            Squares[56 + f] = -back[f];
        }
        WhiteToMove = true;
        Castling = 15;
        EnPassant = -1;
        HalfMoveClock = 0;
        FullMove = 1;
        LastMoveFrom = -1;
        LastMoveTo = -1;
        UciHistory.Clear();
        SanHistory.Clear();
        _positions.Clear();
        CountPosition();
    }

    public int FindKing(bool white)
    {
        int target = white ? 6 : -6;
        for (int i = 0; i < 64; i++)
            if (Squares[i] == target) return i;
        return -1;
    }

    public bool IsInCheck(bool white)
    {
        int kingSq = FindKing(white);
        return kingSq >= 0 && IsSquareAttacked(kingSq, !white);
    }

    private static readonly int[] ndr = { -2, -2, -1, -1, 1, 1, 2, 2 };
    private static readonly int[] ndf = { -1, 1, -2, 2, -2, 2, -1, 1 };
    private static readonly int[] odr = { -1, 1, 0, 0 };
    private static readonly int[] odf = { 0, 0, -1, 1 };
    private static readonly int[] ddr = { -1, -1, 1, 1 };
    private static readonly int[] ddf = { -1, 1, -1, 1 };

    public bool IsSquareAttacked(int sq, bool byWhite)
    {
        int r = sq >> 3;
        int f = sq & 7;

        // Пешки
        int pDir = byWhite ? -1 : 1;
        int pr = r + pDir;
        if (pr >= 0 && pr < 8)
        {
            int pawn = byWhite ? 1 : -1;
            if (f > 0 && Squares[(pr << 3) | (f - 1)] == pawn) return true;
            if (f < 7 && Squares[(pr << 3) | (f + 1)] == pawn) return true;
        }

        // Кони
        int knight = byWhite ? 2 : -2;
        for (int i = 0; i < 8; i++)
        {
            int nr = r + ndr[i], nf = f + ndf[i];
            if ((uint)nr < 8 && (uint)nf < 8 && Squares[(nr << 3) | nf] == knight)
                return true;
        }

        // Король
        int king = byWhite ? 6 : -6;
        for (int dr = -1; dr <= 1; dr++)
        {
            for (int df = -1; df <= 1; df++)
            {
                if (dr == 0 && df == 0) continue;
                int nr = r + dr, nf = f + df;
                if ((uint)nr < 8 && (uint)nf < 8 && Squares[(nr << 3) | nf] == king)
                    return true;
            }
        }

        // Ортогональные (Ладья / Ферзь)
        int rook = byWhite ? 4 : -4;
        int queen = byWhite ? 5 : -5;
        for (int d = 0; d < 4; d++)
        {
            int nr = r + odr[d], nf = f + odf[d];
            while ((uint)nr < 8 && (uint)nf < 8)
            {
                int p = Squares[(nr << 3) | nf];
                if (p != 0)
                {
                    if (p == rook || p == queen) return true;
                    break;
                }
                nr += odr[d];
                nf += odf[d];
            }
        }

        // Диагонали (Слон / Ферзь)
        int bishop = byWhite ? 3 : -3;
        for (int d = 0; d < 4; d++)
        {
            int nr = r + ddr[d], nf = f + ddf[d];
            while ((uint)nr < 8 && (uint)nf < 8)
            {
                int p = Squares[(nr << 3) | nf];
                if (p != 0)
                {
                    if (p == bishop || p == queen) return true;
                    break;
                }
                nr += ddr[d];
                nf += ddf[d];
            }
        }

        return false;
    }

    public List<ChessMove> GenerateLegalMoves(bool capturesOnly = false)
    {
        var pseudo = new List<ChessMove>(48);
        bool white = WhiteToMove;

        for (int sq = 0; sq < 64; sq++)
        {
            int p = Squares[sq];
            if (p == 0 || (p > 0) != white)
                continue;

            int type = Math.Abs(p);
            int r = sq >> 3;
            int f = sq & 7;

            if (type == 1) // Пешка
            {
                int dir = white ? 1 : -1;
                int startRank = white ? 1 : 6;
                int promoRank = white ? 7 : 0;
                int fwdR = r + dir;

                if (!capturesOnly && (uint)fwdR < 8)
                {
                    int fwd1 = (fwdR << 3) | f;
                    if (Squares[fwd1] == 0)
                    {
                        if (fwdR == promoRank) AddPromos(pseudo, sq, fwd1);
                        else
                        {
                            pseudo.Add(new ChessMove { From = sq, To = fwd1 });
                            if (r == startRank)
                            {
                                int fwd2 = ((r + dir * 2) << 3) | f;
                                if (Squares[fwd2] == 0)
                                    pseudo.Add(new ChessMove { From = sq, To = fwd2 });
                            }
                        }
                    }
                }

                if ((uint)fwdR < 8)
                {
                    for (int df = -1; df <= 1; df += 2)
                    {
                        int nf = f + df;
                        if ((uint)nf >= 8) continue;
                        int capSq = (fwdR << 3) | nf;
                        int target = Squares[capSq];
                        if (target != 0 && (target > 0) != white)
                        {
                            if (fwdR == promoRank) AddPromos(pseudo, sq, capSq);
                            else pseudo.Add(new ChessMove { From = sq, To = capSq });
                        }
                        else if (capSq == EnPassant)
                        {
                            pseudo.Add(new ChessMove { From = sq, To = capSq, IsEnPassant = true });
                        }
                    }
                }
            }
            else if (type == 2) // Конь
            {
                for (int i = 0; i < 8; i++)
                {
                    int nr = r + ndr[i], nf = f + ndf[i];
                    if ((uint)nr >= 8 || (uint)nf >= 8) continue;
                    int to = (nr << 3) | nf;
                    int target = Squares[to];
                    if (target == 0 ? !capturesOnly : (target > 0) != white)
                        pseudo.Add(new ChessMove { From = sq, To = to });
                }
            }
            else if (type == 3 || type == 4 || type == 5) // Слон, Ладья, Ферзь
            {
                if (type == 3 || type == 5) AddSliderMoves(pseudo, sq, r, f, white, capturesOnly, true);
                if (type == 4 || type == 5) AddSliderMoves(pseudo, sq, r, f, white, capturesOnly, false);
            }
            else if (type == 6) // Король
            {
                for (int dr = -1; dr <= 1; dr++)
                {
                    for (int df = -1; df <= 1; df++)
                    {
                        if (dr == 0 && df == 0) continue;
                        int nr = r + dr, nf = f + df;
                        if ((uint)nr >= 8 || (uint)nf >= 8) continue;
                        int to = (nr << 3) | nf;
                        int target = Squares[to];
                        if (target == 0 ? !capturesOnly : (target > 0) != white)
                            pseudo.Add(new ChessMove { From = sq, To = to });
                    }
                }

                if (!capturesOnly && !IsInCheck(white))
                {
                    if (white && sq == 4)
                    {
                        if ((Castling & 1) != 0 && Squares[5] == 0 && Squares[6] == 0 && Squares[7] == 4 &&
                            !IsSquareAttacked(5, false) && !IsSquareAttacked(6, false))
                            pseudo.Add(new ChessMove { From = 4, To = 6, IsCastle = true });
                        if ((Castling & 2) != 0 && Squares[3] == 0 && Squares[2] == 0 && Squares[1] == 0 && Squares[0] == 4 &&
                            !IsSquareAttacked(3, false) && !IsSquareAttacked(2, false))
                            pseudo.Add(new ChessMove { From = 4, To = 2, IsCastle = true });
                    }
                    else if (!white && sq == 60)
                    {
                        if ((Castling & 4) != 0 && Squares[61] == 0 && Squares[62] == 0 && Squares[63] == -4 &&
                            !IsSquareAttacked(61, true) && !IsSquareAttacked(62, true))
                            pseudo.Add(new ChessMove { From = 60, To = 62, IsCastle = true });
                        if ((Castling & 8) != 0 && Squares[59] == 0 && Squares[58] == 0 && Squares[57] == 0 && Squares[56] == -4 &&
                            !IsSquareAttacked(59, true) && !IsSquareAttacked(58, true))
                            pseudo.Add(new ChessMove { From = 60, To = 58, IsCastle = true });
                    }
                }
            }
        }

        int count = 0;
        for (int i = 0; i < pseudo.Count; i++)
        {
            var m = pseudo[i];
            var undo = MakeMoveInternal(m);
            bool inCheck = IsInCheck(white);
            UnmakeMoveInternal(m, undo);
            if (!inCheck)
                pseudo[count++] = m;
        }
        pseudo.RemoveRange(count,pseudo.Count-count);
        return pseudo;
    }

    private void AddPromos(List<ChessMove> list, int from, int to)
    {
        list.Add(new ChessMove { From = from, To = to, Promo = 5 });
        list.Add(new ChessMove { From = from, To = to, Promo = 4 });
        list.Add(new ChessMove { From = from, To = to, Promo = 3 });
        list.Add(new ChessMove { From = from, To = to, Promo = 2 });
    }

    private void AddSliderMoves(List<ChessMove> list, int sq, int r, int f, bool white, bool capturesOnly, bool diag)
    {
        int[] drs = diag ? ddr : odr;
        int[] dfs = diag ? ddf : odf;
        for (int d = 0; d < 4; d++)
        {
            int nr = r + drs[d], nf = f + dfs[d];
            while ((uint)nr < 8 && (uint)nf < 8)
            {
                int to = (nr << 3) | nf;
                int target = Squares[to];
                if (target == 0)
                {
                    if (!capturesOnly)
                        list.Add(new ChessMove { From = sq, To = to });
                }
                else
                {
                    if ((target > 0) != white)
                        list.Add(new ChessMove { From = sq, To = to });
                    break;
                }
                nr += drs[d];
                nf += dfs[d];
            }
        }
    }

    private UndoState MakeMoveInternal(ChessMove m)
    {
        int piece = Squares[m.From];
        var undo = new UndoState
        {
            Captured = Squares[m.To],
            Castling = Castling,
            EnPassant = EnPassant,
            HalfMoveClock = HalfMoveClock,
            MovedPiece = piece
        };

        if (m.IsEnPassant)
        {
            int capSq = WhiteToMove ? (m.To - 8) : (m.To + 8);
            undo.Captured = Squares[capSq];
            Squares[capSq] = 0;
        }

        Squares[m.To] = m.Promo > 0 ? (WhiteToMove ? m.Promo : -m.Promo) : piece;
        Squares[m.From] = 0;

        if (m.IsCastle)
        {
            if (m.To == 6) { Squares[5] = Squares[7]; Squares[7] = 0; }
            else if (m.To == 2) { Squares[3] = Squares[0]; Squares[0] = 0; }
            else if (m.To == 62) { Squares[61] = Squares[63]; Squares[63] = 0; }
            else if (m.To == 58) { Squares[59] = Squares[56]; Squares[56] = 0; }
        }

        if (m.From == 4 || m.To == 4) Castling &= ~3;
        if (m.From == 60 || m.To == 60) Castling &= ~12;
        if (m.From == 7 || m.To == 7) Castling &= ~1;
        if (m.From == 0 || m.To == 0) Castling &= ~2;
        if (m.From == 63 || m.To == 63) Castling &= ~4;
        if (m.From == 56 || m.To == 56) Castling &= ~8;

        EnPassant = -1;
        if (Math.Abs(piece) == 1 && Math.Abs(m.To - m.From) == 16)
            EnPassant = (m.From + m.To) >> 1;

        if (Math.Abs(piece) == 1 || undo.Captured != 0) HalfMoveClock = 0;
        else HalfMoveClock++;

        WhiteToMove = !WhiteToMove;
        if (WhiteToMove) FullMove++;
        return undo;
    }

    private void UnmakeMoveInternal(ChessMove m, UndoState undo)
    {
        if (WhiteToMove) FullMove--;
        WhiteToMove = !WhiteToMove;

        Castling = undo.Castling;
        EnPassant = undo.EnPassant;
        HalfMoveClock = undo.HalfMoveClock;

        Squares[m.From] = undo.MovedPiece;
        if (m.IsEnPassant)
        {
            Squares[m.To] = 0;
            int capSq = WhiteToMove ? (m.To - 8) : (m.To + 8);
            Squares[capSq] = undo.Captured;
        }
        else
        {
            Squares[m.To] = undo.Captured;
        }

        if (m.IsCastle)
        {
            if (m.To == 6) { Squares[7] = Squares[5]; Squares[5] = 0; }
            else if (m.To == 2) { Squares[0] = Squares[3]; Squares[3] = 0; }
            else if (m.To == 62) { Squares[63] = Squares[61]; Squares[61] = 0; }
            else if (m.To == 58) { Squares[56] = Squares[59]; Squares[59] = 0; }
        }
    }

    public bool PlayMove(ChessMove m, out bool isCapture, out bool gaveCheck)
    {
        int piece = Squares[m.From];
        int cap = Squares[m.To];
        isCapture = cap != 0 || m.IsEnPassant;
        string san = FormatSan(m, piece, isCapture);

        int taken = MakeMoveInternal(m).Captured;
        if (taken != 0) CapturedCounts[(taken < 0 ? 6 : 0) + Math.Abs(taken)]++;
        LastMoveFrom = m.From;
        LastMoveTo = m.To;
        UciHistory.Add(m.ToUci());

        gaveCheck = IsInCheck(WhiteToMove);
        if (gaveCheck)
        {
            var nextMoves = GenerateLegalMoves();
            san += nextMoves.Count == 0 ? "#" : "+";
        }
        SanHistory.Add(san);
        CountPosition();
        return true;
    }

    public ChessStatus GetStatus()
    {
        var legal = GenerateLegalMoves();
        if (legal.Count == 0)
        {
            if (IsInCheck(WhiteToMove))
                return WhiteToMove ? ChessStatus.BlackWinsCheckmate : ChessStatus.WhiteWinsCheckmate;
            return ChessStatus.DrawStalemate;
        }
        if (_repeated >= 3) return ChessStatus.DrawRepetition;
        if (HalfMoveClock >= 100)
            return ChessStatus.DrawFiftyMove;

        if (HasInsufficientMaterial())
            return ChessStatus.DrawInsufficient;

        return ChessStatus.Playing;
    }

    private bool HasInsufficientMaterial()
    {
        int minor = 0, bishops = 0, colors = 0;
        for (int i = 0; i < 64; i++)
        {
            int t = Math.Abs(Squares[i]);
            if (t == 1 || t == 4 || t == 5) return false;
            if (t == 2 || t == 3) minor++;
            if (t == 3) { bishops++; colors |= 1 << (((i >> 3) + i) & 1); }
        }
        return minor <= 1 || (minor == bishops && colors != 3);
    }

    private string FormatSan(ChessMove m, int piece, bool capture)
    {
        if (m.IsCastle)
            return (m.To & 7) == 6 ? "O-O" : "O-O-O";

        int t = Math.Abs(piece);
        string prefix = t switch
        {
            2 => "N",
            3 => "B",
            4 => "R",
            5 => "Q",
            6 => "K",
            _ => ""
        };
        if (t == 1 && capture)
            prefix = $"{(char)('a' + (m.From & 7))}";

        if (t >= 2 && t <= 5)
        {
            var others = GenerateLegalMoves().FindAll(x => x.To == m.To && x.From != m.From && Squares[x.From] == piece);
            if (others.Count > 0)
            {
                string origin = ChessMove.SqToStr(m.From);
                prefix += !others.Exists(x => (x.From & 7) == (m.From & 7)) ? origin.Substring(0, 1)
                    : !others.Exists(x => (x.From >> 3) == (m.From >> 3)) ? origin.Substring(1) : origin;
            }
        }
        string mid = capture ? "x" : "";
        string dst = ChessMove.SqToStr(m.To);
        string promo = m.Promo switch
        {
            2 => "=N",
            3 => "=B",
            4 => "=R",
            5 => "=Q",
            _ => ""
        };
        return prefix + mid + dst + promo;
    }

    // --- Оценка позиции и Alpha-Beta бот (+ поддержка Stockfish UCI!) ---
    private static readonly int[] PieceVal = { 0, 100, 320, 330, 500, 900, 20000 };

    private static readonly int[] PawnPst =
    {
         0,  0,  0,  0,  0,  0,  0,  0,
         5, 10, 10,-20,-20, 10, 10,  5,
         5, -5,-10,  0,  0,-10, -5,  5,
         0,  0,  0, 20, 20,  0,  0,  0,
         5,  5, 10, 25, 25, 10,  5,  5,
        10, 10, 20, 30, 30, 20, 10, 10,
        50, 50, 50, 50, 50, 50, 50, 50,
         0,  0,  0,  0,  0,  0,  0,  0
    };

    private static readonly int[] KnightPst =
    {
        -50,-40,-30,-30,-30,-30,-40,-50,
        -40,-20,  0,  5,  5,  0,-20,-40,
        -30,  5, 10, 15, 15, 10,  5,-30,
        -30,  0, 15, 20, 20, 15,  0,-30,
        -30,  5, 15, 20, 20, 15,  5,-30,
        -30,  0, 10, 15, 15, 10,  0,-30,
        -40,-20,  0,  0,  0,  0,-20,-40,
        -50,-40,-30,-30,-30,-30,-40,-50
    };

    public int EvaluateForSideToMove()
    {
        int score = 0;
        for (int sq = 0; sq < 64; sq++)
        {
            int p = Squares[sq];
            if (p == 0) continue;
            bool w = p > 0;
            int t = Math.Abs(p);
            int val = PieceVal[t];
            int pstSq = w ? sq : (sq ^ 56);
            if (t == 1) val += PawnPst[pstSq];
            else if (t == 2) val += KnightPst[pstSq];
            else if (t == 3 || t == 5)
            {
                int r = pstSq >> 3, f = pstSq & 7;
                if (r >= 2 && r <= 5 && f >= 2 && f <= 5) val += 10;
            }
            score += w ? val : -val;
        }
        return WhiteToMove ? score : -score;
    }

    private CancellationToken _token;
    public ChessMove ChooseBotMove(int botLevel, string stockfishPath, List<string> uciMoves, CancellationToken token = default)
    {
        _token = token;
        if (botLevel == 5 && !string.IsNullOrWhiteSpace(stockfishPath) && File.Exists(stockfishPath))
        {
            if (TryGetStockfishMove(stockfishPath, uciMoves, out var sfMove))
                return sfMove;
        }

        var legal = GenerateLegalMoves();
        if (legal.Count == 0)
            return default;

        if (botLevel <= 1)
        {
            // Уровень 1 (Новичок): берет очевидные фигуры в 50% случаев, иначе случайный ход
            var caps = new List<ChessMove>();
            foreach (var m in legal) if (Squares[m.To] != 0) caps.Add(m);
            var rng = new Random();
            if (caps.Count > 0 && rng.NextDouble() < 0.65)
                return caps[rng.Next(caps.Count)];
            return legal[rng.Next(legal.Count)];
        }

        int depth = botLevel switch
        {
            2 => 2,
            3 => 3,
            _ => 4
        };

        OrderMoves(legal);
        ChessMove best = legal[0];
        int bestScore = -999999;
        int alpha = -999999;
        int beta = 999999;

        foreach (var m in legal)
        {
            var u = MakeMoveInternal(m);
            int score = -Negamax(depth - 1, -beta, -alpha, botLevel >= 3);
            UnmakeMoveInternal(m, u);

            if (score > bestScore)
            {
                bestScore = score;
                best = m;
            }
            if (score > alpha) alpha = score;
        }
        return best;
    }

    private int Negamax(int depth, int alpha, int beta, bool useQuiescence)
    {
        _token.ThrowIfCancellationRequested();
        if (depth <= 0 && useQuiescence)
            return Quiescence(alpha, beta, 3);

        var moves = GenerateLegalMoves();
        if (moves.Count == 0)
        {
            if (IsInCheck(WhiteToMove))
                return -50000 - depth;
            return 0;
        }

        if (HalfMoveClock >= 100 || HasInsufficientMaterial()) return 0;
        if (depth <= 0) return EvaluateForSideToMove();
        OrderMoves(moves);
        int best = -999999;
        foreach (var m in moves)
        {
            var u = MakeMoveInternal(m);
            int score = -Negamax(depth - 1, -beta, -alpha, useQuiescence);
            UnmakeMoveInternal(m, u);

            if (score > best) best = score;
            if (score > alpha) alpha = score;
            if (alpha >= beta) break;
        }
        return best;
    }

    private int Quiescence(int alpha, int beta, int maxDepth)
    {
        _token.ThrowIfCancellationRequested();
        bool check = IsInCheck(WhiteToMove);
        // In check the side to move cannot stand pat. Include quiet king moves and blocks.
        var caps = GenerateLegalMoves();
        if (caps.Count == 0) return check ? -50000 - maxDepth : 0;
        if (HalfMoveClock >= 100 || HasInsufficientMaterial()) return 0;
        int standPat = EvaluateForSideToMove();
        if (!check)
        {
            if (standPat >= beta) return beta;
            if (alpha < standPat) alpha = standPat;
            if (maxDepth <= 0) return alpha;
            caps.RemoveAll(m => Squares[m.To] == 0 && !m.IsEnPassant && m.Promo == 0);
        }
        else if (maxDepth < 0) return standPat;

        OrderMoves(caps);
        foreach (var m in caps)
        {
            var u = MakeMoveInternal(m);
            int score = -Quiescence(-beta, -alpha, maxDepth - 1);
            UnmakeMoveInternal(m, u);

            if (score >= beta) return beta;
            if (score > alpha) alpha = score;
        }
        return alpha;
    }

    private void OrderMoves(List<ChessMove> moves)
    {
        moves.Sort((a, b) =>
        {
            int sa = MoveOrderScore(a);
            int sb = MoveOrderScore(b);
            return sb.CompareTo(sa);
        });
    }

    private int MoveOrderScore(ChessMove m)
    {
        int s = m.IsEnPassant ? 900 : 0;
        if (Squares[m.To] != 0)
            s += 10 * PieceVal[Math.Abs(Squares[m.To])] - PieceVal[Math.Abs(Squares[m.From])];
        if (m.Promo > 0)
            s += PieceVal[m.Promo];
        return s;
    }

    private bool TryGetStockfishMove(string exePath, List<string> uciHistory, out ChessMove move)
    {
        move = default;
        try
        {
            using var engine = new EngineSession(exePath,_token,false);
            var result = engine.Evaluate(uciHistory,650,out _);
            return TryFindMoveByUci(result.Pv[0],out move);
        }
        catch (Exception)
        {
            _token.ThrowIfCancellationRequested();
            return false;
        }
    }

    public bool TryFindMoveByUci(string uci, out ChessMove move)
    {
        move = default;
        if (uci == null || (uci.Length != 4 && uci.Length != 5)
            || uci[0] < 'a' || uci[0] > 'h' || uci[1] < '1' || uci[1] > '8'
            || uci[2] < 'a' || uci[2] > 'h' || uci[3] < '1' || uci[3] > '8'
            || (uci.Length == 5 && !"qrbn".Contains(uci[4].ToString())))
            return false;

        int from = (uci[0] - 'a') + (uci[1] - '1') * 8;
        int to = (uci[2] - 'a') + (uci[3] - '1') * 8;
        int promo = uci.Length >= 5 ? uci[4] switch { 'q' => 5, 'r' => 4, 'b' => 3, 'n' => 2, _ => 0 } : 0;

        foreach (var legal in GenerateLegalMoves())
        {
            if (legal.From == from && legal.To == to && legal.Promo == promo)
            {
                move = legal;
                return true;
            }
        }
        return false;
    }

    public static ChessBoard BuildPositionAtPly(List<string> uciMoves, int plyCount)
    {
        var board = new ChessBoard();
        if (uciMoves == null)
            return board;

        int limit = Math.Min(plyCount, uciMoves.Count);
        for (int i = 0; i < limit; i++)
        {
            if (!board.TryFindMoveByUci(uciMoves[i], out var mv))
                break;
            board.PlayMove(mv, out _, out _);
        }
        return board;
    }

    public ChessGameReport AnalyzeMoves(List<string> uciMoves, CancellationToken token = default)
    {
        var report = new ChessGameReport();
        if (uciMoves == null || uciMoves.Count == 0)
            return report;

        var b = new ChessBoard { _token = token };
        double wLossSum = 0;
        double bLossSum = 0;
        int wCount = 0;
        int bCount = 0;

        for (int i = 0; i < uciMoves.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!b.TryFindMoveByUci(uciMoves[i], out var played))
                break;

            bool isWhite = b.WhiteToMove;
            var legal = b.GenerateLegalMoves();
            b.OrderMoves(legal);

            int bestScore = -999999;
            int secondScore = -999999;
            ChessMove bestMove = played;
            int playedScore = -999999;

            foreach (var cand in legal)
            {
                var u = b.MakeMoveInternal(cand);
                int sc = -b.Negamax(1, -999999, 999999, useQuiescence: true);
                b.UnmakeMoveInternal(cand, u);

                if (cand.From == played.From && cand.To == played.To && cand.Promo == played.Promo)
                    playedScore = sc;

                if (sc > bestScore)
                {
                    secondScore = bestScore;
                    bestScore = sc;
                    bestMove = cand;
                }
                else if (sc > secondScore)
                {
                    secondScore = sc;
                }
            }

            if (playedScore < -900000)
                playedScore = bestScore;

            int cpLoss = Math.Max(0, bestScore - playedScore);
            var alternative = b.Clone();
            alternative.PlayMove(bestMove, out _, out _);
            string bestSan = alternative.SanHistory[i];

            int movedValBefore = PieceVal[Math.Abs(b.Squares[played.From])];
            int capturedVal = played.IsEnPassant ? 100 : PieceVal[Math.Abs(b.Squares[played.To])];

            b.PlayMove(played, out _, out bool gaveCheck);
            string san = b.SanHistory[b.SanHistory.Count - 1];

            bool destAttacked = b.IsSquareAttacked(played.To, b.WhiteToMove);
            bool looksLikeSacrifice = movedValBefore >= 300 && movedValBefore < 20000 && movedValBefore > capturedVal + 100 && destAttacked;

            MoveQuality quality;
            if (cpLoss <= 22 && looksLikeSacrifice && playedScore >= -40)
            {
                quality = MoveQuality.Brilliant;
                report.BrilliantCount++;
            }
            else if (cpLoss <= 18 && legal.Count > 1 && (bestScore - secondScore) >= 130)
            {
                quality = MoveQuality.Great;
                report.GreatCount++;
            }
            else if (cpLoss <= 18)
            {
                quality = MoveQuality.Best;
            }
            else if (cpLoss <= 48)
            {
                quality = MoveQuality.Excellent;
            }
            else if (cpLoss <= 95)
            {
                quality = MoveQuality.Good;
            }
            else if (cpLoss <= 190)
            {
                quality = MoveQuality.Inaccuracy;
            }
            else if (cpLoss <= 340)
            {
                quality = MoveQuality.Mistake;
            }
            else
            {
                quality = MoveQuality.Blunder;
            }

            if (isWhite) { wLossSum += Math.Min(450, cpLoss); wCount++; }
            else { bLossSum += Math.Min(450, cpLoss); bCount++; }

            report.Plies.Add(new AnalyzedPly
            {
                PlyIndex = i,
                IsWhite = isWhite,
                From = played.From,
                To = played.To,
                San = san,
                BestSan = bestSan,
                Quality = quality,
                CpLoss = cpLoss,
                EvalWhiteCp = b.GetStatus() switch
                {
                    ChessStatus.WhiteWinsCheckmate => 30000,
                    ChessStatus.BlackWinsCheckmate => -30000,
                    ChessStatus.Playing => isWhite ? -b.EvaluateForSideToMove() : b.EvaluateForSideToMove(),
                    _ => 0
                }
            });
        }

        double wAcc = wCount > 0 ? 103.17 * Math.Exp(-0.0085 * (wLossSum / wCount)) : 100.0;
        double bAcc = bCount > 0 ? 103.17 * Math.Exp(-0.0085 * (bLossSum / bCount)) : 100.0;
        report.WhiteAccuracyPct = Math.Max(10, Math.Min(99, (int)Math.Round(wAcc)));
        report.BlackAccuracyPct = Math.Max(10, Math.Min(99, (int)Math.Round(bAcc)));
        return report;
    }
}

public enum MoveQuality
{
    Brilliant = 0,
    Great = 1,
    Best = 2,
    Excellent = 3,
    Good = 4,
    Inaccuracy = 5,
    Mistake = 6,
    Blunder = 7
}

public sealed class AnalyzedPly
{
    public int PlyIndex;
    public bool IsWhite;
    public int From;
    public int To;
    public string San;
    public string BestSan;
    public MoveQuality Quality;
    public string Variation;
    public int Depth, MateWhite;
    public int CpLoss;
    public int EvalWhiteCp;
}

public sealed class ChessGameReport
{
    public readonly List<AnalyzedPly> Plies = new List<AnalyzedPly>();
    public bool Deep;
    public int InitialCp;
    public int WhiteAccuracyPct;
    public int BlackAccuracyPct;
    public int BrilliantCount;
    public int GreatCount;
}
