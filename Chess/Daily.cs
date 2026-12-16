using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ChaosChess.Chess;

internal static class Ranking
{
    internal static List<ChessEloRecord> Sort(IEnumerable<ChessEloRecord> rows) =>
        rows.Where(r=>r.Games>0).OrderByDescending(r=>r.Elo).ThenByDescending(r=>r.Wins)
            .ThenBy(r=>r.Name,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.UserId,StringComparer.Ordinal).ToList();
}

internal sealed class Personal
{
    private readonly string file;
    public float Speed;
    public bool Invert;
    public int Last, Streak, Total;
    public int Current(int day) => Last>=day-1 ? Streak : 0;
    public Personal(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        using var sha=SHA256.Create();
        string key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-","");
        file=Path.Combine(ChessStorage.FolderPath,"profiles",key+".txt");
        try
        {
            if (!File.Exists(file)) return;
            var a=File.ReadAllText(file).Split('|');
            if (a.Length!=5) return;
            float.TryParse(a[0],NumberStyles.Float,CultureInfo.InvariantCulture,out Speed);
            Invert=a[1]=="1";
            int.TryParse(a[2],out Last);
            int.TryParse(a[3],out Streak);
            int.TryParse(a[4],out Total);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    public bool Save()
    {
        if (file==null) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file+".tmp",Speed.ToString("R",CultureInfo.InvariantCulture)+"|"+(Invert?1:0)+"|"+Last+"|"+Streak+"|"+Total);
            if (File.Exists(file)) File.Replace(file+".tmp",file,null);
            else File.Move(file+".tmp",file);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    public bool Solved(int day)
    {
        if (day<=Last) return true;
        int previous=Last, streak=Streak;
        Streak=Current(day)+1;
        Last=day;
        Total++;
        if (Save()) return true;
        Last=previous; Streak=streak; Total--;
        return false;
    }
}

internal sealed class Daily
{
    private static readonly string[] Lines=Read();
    private static string[] Read()
    {
        using var reader=new StreamReader(typeof(Daily).Assembly.GetManifestResourceStream("Chess.Daily"));
        return reader.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    }
    public static int Today => (int)(DateTime.UtcNow.Date-new DateTime(2000,1,1)).TotalDays;
    public static int Count => Lines.Length;
    public readonly int Day;
    public readonly ChessBoard Board;
    public readonly bool Black;
    public readonly string[] Line;
    public int Ply { get; private set; }
    public int Errors;
    public bool Hint;
    public bool Done => Ply==3;
    public Daily(int day)
    {
        Day=day;
        var parts=Lines[day%Lines.Length].Split('|');
        Board=ChessBoard.BuildPositionAtPly(parts[0].Split(' ').ToList(),int.MaxValue);
        Black=!Board.WhiteToMove;
        Line=parts[1].Split(' ');
    }
    public bool Move(string uci)
    {
        if (Done || !Board.TryFindMoveByUci(uci,out var move)) return false;
        if (Line[Ply]!=uci) { Errors++; return false; }
        Board.PlayMove(move,out _,out _);
        Ply++;
        Hint=false;
        return true;
    }
}