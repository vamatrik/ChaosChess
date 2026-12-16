using ChaosChess.UI;
using System;
using System.Collections.Generic;
using System.IO;
using ChaosChess.Chess;
using CommandSystem;
using LabApi.Features.Console;
using LabApi.Features.Wrappers;
using PlayerRoles;

namespace ChaosChess;

internal static class CardPreferences
{
    private static readonly HashSet<string> OptedOut = new(StringComparer.OrdinalIgnoreCase);
    private static string FileName => Path.Combine(ChessStorage.FolderPath, "DisableChess.txt");

    public static void Load()
    {
        OptedOut.Clear();
        try { if (File.Exists(FileName)) OptedOut.UnionWith(File.ReadAllLines(FileName)); }
        catch (Exception ex) { Logger.Warn(ex.Message); }
    }

    public static bool Disabled(Player p) => OptedOut.Contains(p.UserId);
    public static bool Set(Player p, bool disabled)
    {
        if (string.IsNullOrWhiteSpace(p.UserId)) return false;
        if (Disabled(p) == disabled) return true;
        var updated = new HashSet<string>(OptedOut, OptedOut.Comparer);
        if (disabled) updated.Add(p.UserId);
        else updated.Remove(p.UserId);
        try
        {
            Directory.CreateDirectory(ChessStorage.FolderPath);
            File.WriteAllLines(FileName, updated);
            OptedOut.Clear();
            OptedOut.UnionWith(updated);
            return true;
        }
        catch (Exception ex) { Logger.Warn(ex.Message); return false; }
    }
}

[CommandHandler(typeof(ClientCommandHandler))]
public sealed class ChessCommand : ICommand
{
    public string Command => "chess";
    public string[] Aliases => new[] { "ch" };
    public string Description => "Шахматы. Подсказка — .chess help";
    private const string Help = ".chess | .chess daily | .chess profile | .chess leaders [page] | .chess bot 1-5 [black] | .chess host [black] | .chess join ID | .chess e2e4 | .chess back | .chess exit | .chess card off/on | .chess lang ru/en | .chess sens 1.2 | .chess invert | .chess time 3+2 | .chess pre g1f3 | .chess cancel | .chess draw/accept/decline/rematch | .chess analyze | .chess archive ID";

    public bool Execute(ArraySegment<string> args, ICommandSender sender, out string response)
    {
        var plugin = ChaosChessPlugin.Instance;
        var p = Player.Get(sender);
        response = "Шахматы недоступны.";
        if (plugin?.Sessions == null || p == null || p.IsDestroyed) return false;
        string op = args.Count > 0 ? args.Array[args.Offset].ToLowerInvariant() : "";
        string T(string ru,string english) => Language.English(p) ? english : ru;
        if (op == "lang" && !plugin.Sessions.HasSession(p))
        {
            response = ".chess lang ru / .chess lang en";
            if (args.Count != 2) return false;
            var language = args.Array[args.Offset+1].ToLowerInvariant();
            if ((language!="ru" && language!="en") || !Language.Save(p,language=="en")) return false;
            response=T("Язык — русский","Language set to English");
            return true;
        }
        if (op == "help") { response = Help; return true; }
        if (op == "card" || op == "disablechess" || op == "enablechess")
        {
            string mode = op == "card" ? (args.Count > 1 ? args.Array[args.Offset + 1].ToLowerInvariant() : "") :
                op == "disablechess" ? "off" : "on";
            if (mode != "off" && mode != "on") { response = ".chess card on / .chess card off"; return false; }
            if (!CardPreferences.Set(p, mode == "off")) { response = T("Не удалось сохранить выбор.","Could not save your preference."); return false; }
            response = mode == "off" ? T("Осмотр карты Хаоса оставлен для змейки.","Inspect the Chaos card to play Snake.") :
                plugin.Config.AllowChaosKeycardTrigger ? T("Шахматы на карте включены.","Chess enabled on the card.") : T("Выбор сохранён. Администратор отключил запуск с карты.","Saved. Card launch is disabled by the server.");
            return true;
        }

        if (!plugin.Sessions.TryGetSession(p, out var session))
        {
            if (op != "daily" && op != "leaders" && op != "profile" && op != "" && op != "bot" && op != "host" && op != "join" && op != "archive" && op != "time") { response = Help; return false; }
            if (p.Role != RoleTypeId.Spectator)
            {
                if (op!="") { response=T("Сначала откройте шахматы.","Open chess first."); return false; }
                if (!plugin.Sessions.OpenPoint(p,out var reason))
                {
                    response=reason ?? T("Вход здесь недоступен. Проверьте точку входа, ПК или карту Хаоса.","Unavailable here. Try a chess point, PC or Chaos card.");
                    return false;
                }
                response=T("Шахматы открыты.","Chess opened.");
                return true;
            }
            if (!plugin.Sessions.OpenSession(p) || !plugin.Sessions.TryGetSession(p, out session)) return false;
        }
        if (op == "") { response = Help; return true; }
        if (op == "exit") { session.Close(); response = T("Шахматы закрыты.","Chess closed."); return true; }
        if (session.Constructing) { response = T("Доска загружается.","Loading board."); return false; }
        if (op == "back") { session.Screen.Back(); response = T("Назад","Back"); return true; }
        string param = args.Count > 1 ? args.Array[args.Offset + 1].ToLowerInvariant() : "";
        bool white = args.Count == 0 || !args.Array[args.Offset + args.Count - 1].Equals("black", StringComparison.OrdinalIgnoreCase);
        return session.Screen.Command(op, param, white, out response);
    }
}

[CommandHandler(typeof(ClientCommandHandler))]
public sealed class DisableChessCommand : ICommand
{
    public string Command => "disablechess";
    public string[] Aliases => Array.Empty<string>();
    public string Description => "Вернуть змейку на карту Хаоса. Для возврата шахмат — .chess card on";
    public bool Execute(ArraySegment<string> args, ICommandSender sender, out string response) =>
        new ChessCommand().Execute(new ArraySegment<string>(new[] { "card", "off" }), sender, out response);
}
