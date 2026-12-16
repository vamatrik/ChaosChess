using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LabApi.Features.Wrappers;
using LabLogger = LabApi.Features.Console.Logger;

namespace ChaosChess.Chess;

public sealed class ChessEloRecord
{
    public string UserId;
    public string Name;
    public int Elo = 1000;
    public int Games;
    public int Wins;
    public int Draws;
    public int Losses;
}

public sealed class ArchivedChessGame
{
    public int ArchiveId;
    public long TimestampUnix;
    public string WhiteName;
    public string BlackName;
    public string ResultText;
    public int WhiteAccuracy;
    public int BlackAccuracy;
    public int BrilliantCount;
    public int GreatCount;
    public int MoveCount;
    public readonly List<string> UciMoves = new List<string>();
}

public static class ChessStorage
{
    private static readonly object Sync = new object();
    private static readonly Dictionary<string, ChessEloRecord> Ratings = new Dictionary<string, ChessEloRecord>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<ArchivedChessGame> Archive = new List<ArchivedChessGame>();
    private static bool _loaded;
    private static int _nextArchiveId = 1;

    internal static string FolderPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SCP Secret Laboratory", "LabAPI", "configs", "ChaosChess", Server.Port.ToString());

    private static string EloPath => Path.Combine(FolderPath, "elo.tsv");
    private static string ArchivePath => Path.Combine(FolderPath, "archive.tsv");

    public static string GetUserId(Player player)
    {
        if (player == null) return "local";
        if (!string.IsNullOrWhiteSpace(player.UserId)) return Sanitize(player.UserId);
        return Sanitize($"nick:{player.Nickname ?? "Player"}");
    }

    public static void EnsureLoaded()
    {
        lock (Sync)
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                Directory.CreateDirectory(FolderPath);

                if (File.Exists(EloPath))
                {
                    foreach (string line in File.ReadAllLines(EloPath, Encoding.UTF8))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        string[] p = line.Split('\t');
                        if (p.Length < 7) continue;
                        string id = Sanitize(p[0]);
                        string name = Sanitize(p[1]);
                        int.TryParse(p[2], out int elo);
                        int.TryParse(p[3], out int games);
                        int.TryParse(p[4], out int wins);
                        int.TryParse(p[5], out int draws);
                        int.TryParse(p[6], out int losses);
                        if (elo <= 0) elo = 1000;
                        Ratings[id] = new ChessEloRecord
                        {
                            UserId = id,
                            Name = string.IsNullOrWhiteSpace(name) ? id : name,
                            Elo = elo,
                            Games = games,
                            Wins = wins,
                            Draws = draws,
                            Losses = losses
                        };
                    }
                }

                if (File.Exists(ArchivePath))
                {
                    foreach (string line in File.ReadAllLines(ArchivePath, Encoding.UTF8))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        string[] p = line.Split('\t');
                        if (p.Length < 11) continue;
                        int.TryParse(p[0], out int aid);
                        long.TryParse(p[1], out long ts);
                        int.TryParse(p[5], out int wAcc);
                        int.TryParse(p[6], out int bAcc);
                        int.TryParse(p[7], out int bril);
                        int.TryParse(p[8], out int great);
                        int.TryParse(p[9], out int moves);

                        var g = new ArchivedChessGame
                        {
                            ArchiveId = aid > 0 ? aid : _nextArchiveId,
                            TimestampUnix = ts,
                            WhiteName = Sanitize(p[2]),
                            BlackName = Sanitize(p[3]),
                            ResultText = Sanitize(p[4]),
                            WhiteAccuracy = wAcc,
                            BlackAccuracy = bAcc,
                            BrilliantCount = bril,
                            GreatCount = great,
                            MoveCount = moves
                        };
                        if (g.ArchiveId >= _nextArchiveId)
                            _nextArchiveId = g.ArchiveId + 1;

                        if (!string.IsNullOrWhiteSpace(p[10]))
                        {
                            foreach (var u in p[10].Split(' '))
                                if (!string.IsNullOrWhiteSpace(u)) g.UciMoves.Add(u.Trim());
                        }
                        Archive.Add(g);
                    }
                }
            }
            catch (Exception ex)
            {
                LabLogger.Warn($"[ChaosChess/Chess] Ошибка загрузки ELO/Архива: {ex.Message}");
            }
        }
    }

    internal static List<ChessEloRecord> Rankings()
    {
        EnsureLoaded();
        lock (Sync) return Ranking.Sort(Ratings.Values);
    }

    public static ChessEloRecord GetOrCreate(Player player)
    {
        EnsureLoaded();
        string id = GetUserId(player);
        string nick = player?.Nickname ?? "Player";

        lock (Sync)
        {
            if (!Ratings.TryGetValue(id, out var rec))
            {
                rec = new ChessEloRecord { UserId = id, Name = nick, Elo = 1000 };
                Ratings[id] = rec;
                SaveEloLocked();
            }
            else if (!string.IsNullOrWhiteSpace(nick))
            {
                rec.Name = nick;
            }
            return new ChessEloRecord
            {
                UserId = rec.UserId,
                Name = rec.Name,
                Elo = rec.Elo,
                Games = rec.Games,
                Wins = rec.Wins,
                Draws = rec.Draws,
                Losses = rec.Losses
            };
        }
    }

    public static (int WhiteDelta, int BlackDelta) RecordPvpMatchElo(Player white, Player black, double whiteScore)
    {
        EnsureLoaded();
        string wid = GetUserId(white);
        string bid = GetUserId(black);
        string wNick = white?.Nickname ?? "White";
        string bNick = black?.Nickname ?? "Black";

        lock (Sync)
        {
            if (!Ratings.TryGetValue(wid, out var wRec))
                wRec = Ratings[wid] = new ChessEloRecord { UserId = wid, Name = wNick, Elo = 1000 };
            if (!Ratings.TryGetValue(bid, out var bRec))
                bRec = Ratings[bid] = new ChessEloRecord { UserId = bid, Name = bNick, Elo = 1000 };

            wRec.Name = wNick;
            bRec.Name = bNick;

            int wDelta = ComputeEloDelta(wRec.Elo, bRec.Elo, whiteScore, 32);
            int bDelta = -wDelta;

            wRec.Elo = Math.Max(100, wRec.Elo + wDelta);
            bRec.Elo = Math.Max(100, bRec.Elo + bDelta);
            wRec.Games++;
            bRec.Games++;

            if (whiteScore > 0.75) { wRec.Wins++; bRec.Losses++; }
            else if (whiteScore > 0.25) { wRec.Draws++; bRec.Draws++; }
            else { wRec.Losses++; bRec.Wins++; }

            SaveEloLocked();
            return (wDelta, bDelta);
        }
    }

    private static int ComputeEloDelta(int myElo, int oppElo, double actualScore, int kFactor)
    {
        double expected = 1.0 / (1.0 + Math.Pow(10.0, (oppElo - myElo) / 400.0));
        return (int)Math.Round(kFactor * (actualScore - expected));
    }

    public static int SaveArchivedGame(string whiteName, string blackName, string resultText, ChessGameReport report, List<string> uciMoves)
    {
        if (uciMoves == null || uciMoves.Count < 2)
            return -1;

        EnsureLoaded();
        lock (Sync)
        {
            var g = new ArchivedChessGame
            {
                ArchiveId = _nextArchiveId++,
                TimestampUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                WhiteName = Sanitize(whiteName),
                BlackName = Sanitize(blackName),
                ResultText = Sanitize(resultText),
                WhiteAccuracy = report?.WhiteAccuracyPct ?? 0,
                BlackAccuracy = report?.BlackAccuracyPct ?? 0,
                BrilliantCount = report?.BrilliantCount ?? 0,
                GreatCount = report?.GreatCount ?? 0,
                MoveCount = uciMoves.Count
            };
            g.UciMoves.AddRange(uciMoves);

            Archive.Add(g);
            Archive.Sort((a, b) => b.ArchiveId.CompareTo(a.ArchiveId));
            if (Archive.Count > 40)
                Archive.RemoveRange(40, Archive.Count - 40);

            SaveArchiveLocked();
            return g.ArchiveId;
        }
    }

    public static List<ArchivedChessGame> GetBestArchiveSnapshot()
    {
        EnsureLoaded();
        lock (Sync)
            return new List<ArchivedChessGame>(Archive);
    }

    private static void SaveEloLocked()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            var sb = new StringBuilder();
            foreach (var r in Ratings.Values)
                sb.Append($"{Sanitize(r.UserId)}\t{Sanitize(r.Name)}\t{r.Elo}\t{r.Games}\t{r.Wins}\t{r.Draws}\t{r.Losses}\n");
            File.WriteAllText(EloPath, sb.ToString(), Encoding.UTF8);
        }
        catch (Exception ex)
        {
            LabLogger.Warn($"[ChaosChess/Chess] Не удалось сохранить ELO: {ex.Message}");
        }
    }

    private static void SaveArchiveLocked()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            var sb = new StringBuilder();
            foreach (var g in Archive)
            {
                string movesJoined = string.Join(" ", g.UciMoves);
                sb.Append($"{g.ArchiveId}\t{g.TimestampUnix}\t{Sanitize(g.WhiteName)}\t{Sanitize(g.BlackName)}\t{Sanitize(g.ResultText)}\t{g.WhiteAccuracy}\t{g.BlackAccuracy}\t{g.BrilliantCount}\t{g.GreatCount}\t{g.MoveCount}\t{movesJoined}\n");
            }
            File.WriteAllText(ArchivePath, sb.ToString(), Encoding.UTF8);
        }
        catch (Exception ex)
        {
            LabLogger.Warn($"[ChaosChess/Chess] Не удалось сохранить архив партий: {ex.Message}");
        }
    }

    private static string Sanitize(string s)
    {
        return string.IsNullOrWhiteSpace(s) ? "Player" : s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
    }
}
