using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ChaosChess.Chess;

internal sealed class Review
{
    private static readonly SemaphoreSlim Slot = new(1,1);
    private static readonly Dictionary<string,ChessGameReport> Cache = new();
    private static readonly Queue<string> Keys = new();
    private static readonly object Gate = new();
    public volatile int Progress = -1;
    public string Failure;

    private static ChessGameReport Cached(string key)
    {
        lock (Gate) return Cache.TryGetValue(key,out var result) ? result : null;
    }

    public async Task<ChessGameReport> Run(List<string> moves,string path,int ms,CancellationToken token)
    {
        ms = Math.Max(100,Math.Min(3000,ms));
        bool deep = File.Exists(path);
        string key = (deep ? path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + ms : "local") + "|" + string.Join(" ",moves);
        token.ThrowIfCancellationRequested();
        var result = Cached(key);
        if (result != null) return result;
        await Slot.WaitAsync(token).ConfigureAwait(false);
        try
        {
            result = Cached(key);
            if (result != null) return result;
            Progress = 0;
            result = await Task.Run(() =>
            {
                if (deep)
                {
                    try { return Deep(moves,path,ms,token); }
                    catch (Exception ex)
                    {
                        token.ThrowIfCancellationRequested();
                        Failure = ex.Message;
                    }
                }
                return new ChessBoard().AnalyzeMoves(moves,token);
            },token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (Failure == null)
            {
                lock (Gate)
                {
                    if (Keys.Count >= 32) Cache.Remove(Keys.Dequeue());
                    Cache[key] = result;
                    Keys.Enqueue(key);
                }
            }
            return result;
        }
        finally { Slot.Release(); }
    }

    private static string Variation(ChessBoard position,string[] moves,out string best)
    {
        var b = position.Clone();
        var line = new List<string>();
        foreach (var uci in moves)
        {
            if (!b.TryFindMoveByUci(uci,out var move)) break;
            b.PlayMove(move,out _,out _);
            line.Add(b.SanHistory[b.SanHistory.Count-1]);
        }
        if (line.Count == 0) throw new InvalidDataException("Illegal principal variation");
        best = line[0];
        return string.Join(" ",line);
    }

    private static double Chance(int cp) => 1/(1+Math.Exp(-cp/260.0));

    private ChessGameReport Deep(List<string> moves,string path,int ms,CancellationToken token)
    {
        using var engine = new EngineSession(path,token,true);
        var report = new ChessGameReport { Deep=true };
        var board = new ChessBoard();
        var current = engine.Evaluate(board.UciHistory,ms,out var second);
        report.InitialCp = current.Score;
        double[] sum = new double[2];
        int[] counts = new int[2];
        int[] values = {0,1,3,3,5,9,0};
        for (int i=0;i<moves.Count;i++)
        {
            token.ThrowIfCancellationRequested();
            if (!board.TryFindMoveByUci(moves[i],out var move)) throw new InvalidDataException("Invalid game");
            int side = board.WhiteToMove ? 0 : 1;
            int sign = side==0 ? 1 : -1;
            int value = values[Math.Abs(board.Squares[move.From])];
            int taken = values[Math.Abs(board.Squares[move.To])];
            string pv = Variation(board,current.Pv,out string best);
            bool exact = current.Pv[0] == moves[i];
            bool onlyGood = second != null && Chance(current.Score)-Chance(second.Score) > .18;
            int depth = current.Depth;
            int before = current.Score;
            board.PlayMove(move,out _,out _);
            var status = board.GetStatus();
            // The score after a move is expressed from the other side's perspective.
            if (status == ChessStatus.Playing)
                current = engine.Evaluate(board.UciHistory,ms,out second);
            else
                current = new EngineSession.Line { Score = status == ChessStatus.WhiteWinsCheckmate ||
                    status == ChessStatus.BlackWinsCheckmate ? -30000 : 0 };
            int played = -current.Score;
            double loss = exact ? 0 : Math.Max(0,Chance(before)-Chance(played));
            bool sacrifice = value>=3 && taken+1<value && board.IsSquareAttacked(move.To,board.WhiteToMove)
                && !board.IsSquareAttacked(move.To,!board.WhiteToMove) && played>=-40;
            MoveQuality quality = exact && sacrifice ? MoveQuality.Brilliant :
                exact && onlyGood ? MoveQuality.Great : exact ? MoveQuality.Best :
                loss < .025 ? MoveQuality.Excellent : loss < .065 ? MoveQuality.Good :
                loss < .14 ? MoveQuality.Inaccuracy : loss < .28 ? MoveQuality.Mistake : MoveQuality.Blunder;
            if (quality == MoveQuality.Brilliant) report.BrilliantCount++;
            if (quality == MoveQuality.Great) report.GreatCount++;
            sum[side] += 100*Math.Exp(-4*loss);
            counts[side]++;
            report.Plies.Add(new AnalyzedPly {
                PlyIndex=i, IsWhite=side==0, From=move.From, To=move.To, San=board.SanHistory[i],
                BestSan=best, Variation=pv, Depth=depth, Quality=quality,
                CpLoss=exact ? 0 : Math.Max(0,before-played), EvalWhiteCp=sign*played,
                MateWhite=-sign*current.Mate
            });
            Progress = i+1;
        }
        report.WhiteAccuracyPct=(int)Math.Round(sum[0]/Math.Max(1,counts[0]));
        report.BlackAccuracyPct=(int)Math.Round(sum[1]/Math.Max(1,counts[1]));
        return report;
    }
}