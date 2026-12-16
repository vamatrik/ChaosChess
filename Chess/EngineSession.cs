using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace ChaosChess.Chess;

// One UCI process per review. All blocking I/O runs on a worker.
internal sealed class EngineSession : IDisposable
{
    internal sealed class Line
    {
        public int Score, Depth, Mate;
        public string[] Pv;
    }

    private readonly Process process;
    private readonly bool reviewing;
    private readonly CancellationToken token;
    private readonly CancellationTokenRegistration cancellation;
    private readonly Timer timer;
    private int timedOut;

    public EngineSession(string path, CancellationToken token, bool review)
    {
        this.token = token;
        reviewing = review;
        token.ThrowIfCancellationRequested();
        process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.GetFullPath(path),
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(path)),
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        }) ?? throw new IOException("UCI start failed");
        timer = new Timer(_ => { Interlocked.Exchange(ref timedOut,1); Kill(); },null,15000,-1);
        cancellation = token.Register(Kill);
        try
        {
            try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            Send("uci");
            while (Read() != "uciok") { }
            Send("setoption name Threads value 1");
            Send("setoption name Hash value 32");
            Send("setoption name MultiPV value " + (review ? 2 : 1));
            Send("ucinewgame");
            Send("isready");
            while (Read() != "readyok") { }
            timer.Change(-1,-1);
        }
        catch { Dispose(); throw; }
    }

    private void Kill()
    {
        try { if (!process.HasExited) process.Kill(); } catch { }
    }

    private void Send(string command)
    {
        token.ThrowIfCancellationRequested();
        process.StandardInput.WriteLine(command);
        process.StandardInput.Flush();
    }

    private string Read()
    {
        string line = process.StandardOutput.ReadLine();
        token.ThrowIfCancellationRequested();
        if (Volatile.Read(ref timedOut) != 0) throw new TimeoutException("UCI");
        return line?.Trim() ?? throw new EndOfStreamException("UCI");
    }

    public Line Evaluate(List<string> history,int ms,out Line second)
    {
        timer.Change(ms+5000,-1);
        Send(history.Count == 0 ? "position startpos" : "position startpos moves " + string.Join(" ",history));
        Send("go movetime " + ms);
        Line first = null;
        second = null;
        while (true)
        {
            string s = Read();
            if (s.StartsWith("bestmove "))
            {
                timer.Change(-1,-1);
                string best = s.Split(' ')[1];
                // A time cutoff can change bestmove during an unfinished iteration.
                // For reports retain the last scored line, never attach its score to another move.
                if (!reviewing) return new Line { Pv = new[] { best } };
                if (first == null) throw new InvalidDataException("Missing UCI score");
                if (second != null && (second.Depth != first.Depth || second.Pv[0] == first.Pv[0])) second = null;
                return first;
            }
            if (!s.StartsWith("info depth ") || s.Contains("bound")) continue;
            var w = s.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            int i = Array.IndexOf(w,"score"), pv = Array.IndexOf(w,"pv"), multi = Array.IndexOf(w,"multipv");
            if (i<0 || i+2>=w.Length || pv<0 || pv+1>=w.Length || !int.TryParse(w[i+2],out int value)) continue;
            bool mate = w[i+1]=="mate";
            var result = new Line
            {
                Score = mate ? Math.Sign(value)*(30000-Math.Abs(value)) : value,
                Mate = mate ? value : 0, Depth = int.Parse(w[2]),
                Pv = w.Skip(pv+1).Take(5).ToArray()
            };
            if (multi>=0 && w[multi+1]=="2") second = result;
            else first = result;
        }
    }

    public void Dispose()
    {
        timer.Dispose();
        cancellation.Dispose();
        try
        {
            if (!process.HasExited)
            {
                process.StandardInput.WriteLine("quit");
                process.StandardInput.Flush();
                if (!process.WaitForExit(600)) Kill();
            }
        }
        catch { Kill(); }
        process.Dispose();
    }
}