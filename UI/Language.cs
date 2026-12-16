using System;
using System.Collections.Generic;
using System.IO;
using ChaosChess.Chess;
using LabApi.Features.Wrappers;

namespace ChaosChess.UI;

internal static class Language
{
    private static HashSet<string> english;
    private static string FileName => Path.Combine(ChessStorage.FolderPath,"english.txt");
    public static bool English(Player player)
    {
        if (english == null)
        {
            try { english = new HashSet<string>(File.Exists(FileName) ? File.ReadAllLines(FileName) : Array.Empty<string>()); }
            catch { english = new HashSet<string>(); }
        }
        return english.Contains(player.UserId);
    }

    public static bool Save(Player p,bool enabled)
    {
        if (string.IsNullOrWhiteSpace(p.UserId)) return false;
        if (English(p)==enabled) return true;
        var copy = new HashSet<string>(english);
        if (enabled) copy.Add(p.UserId); else copy.Remove(p.UserId);
        try
        {
            Directory.CreateDirectory(ChessStorage.FolderPath);
            File.WriteAllLines(FileName,copy);
            english = copy;
            return true;
        }
        catch { return false; }
    }
}

internal sealed partial class ChessScreen
{
    private bool en;
    private string T(string ru,string english) => en ? english : ru;
    private string ControlName(Table t) => t.Control=="off" ? T("Без часов","Untimed") : t.Control;
    private string Opponent(string name) => !en ? name :
        name == "Свободно" ? "Open" : name.StartsWith("Бот  /  ") ? "Bot  /  " + name.Substring(8) : name;
    private string ResultText()
    {
        if (!en || table.Result == null) return table.Result;
        var parts = table.Result.Split(new[]{"   "},StringSplitOptions.None);
        string reason = parts[0] switch
        {
            "Мат" => "Checkmate", "Пат" => "Stalemate", "Сдача" => "Resigned",
            "50 ходов" => "50 moves", "Повтор позиции" => "Repetition",
            "Мало материала" => "Insufficient material", "Нет мата" => "No mating material",
            "Время" => "Time out", "Ничья" => "Draw", "Партия отменена" => "Game cancelled",
            _ => parts[0]
        };
        return reason + (parts.Length>1 ? "   "+parts[1] : "");
    }

    private bool SetLanguage(bool english)
    {
        if (!Language.Save(session.Player,english))
        {
            hint.Content=T("Ошибка сохранения","Could not save language");
            return false;
        }
        en=english;
        foreach (var label in empty) label.Content = T("Нет взятий","No captures");
        Render();
        return true;
    }
}