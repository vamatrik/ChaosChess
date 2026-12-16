using System;
using System.Linq;
using ChaosChess.World;
using CommandSystem;
using LabApi.Features.Wrappers;

namespace ChaosChess.Commands;

[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class ChessPointCommand : ICommand
{
    public string Command=>"chesspoint";
    public string[] Aliases=>Array.Empty<string>();
    public string Description=>"chesspoint add e|command|both [радиус]  /  list  /  remove ID  /  reload";

    public bool Execute(ArraySegment<string> args,ICommandSender sender,out string response)
    {
        if (!sender.CheckPermission(PlayerPermissions.ServerConfigs,out response)) return false;
        var plugin=ChaosChessPlugin.Instance;
        if (plugin?.Points==null) {response="ChaosChess отключён.";return false;}
        var manager=plugin.Points;
        string Arg(int i)=>args.Array[args.Offset+i].ToLowerInvariant();
        response=Description;
        if (args.Count==0) return false;
        switch (Arg(0))
        {
            case "list":
                response=string.Join("\n",manager.Points.Select(p=>$"#{p.Id}   {p.Zone}/{p.Room}/{p.Shape}   {p.Mode}   {p.Radius} м"));
                if (response.Length==0) response="Точек пока нет.";
                return true;
            case "reload":
                bool ok=manager.Reload();
                response=ok?"Точки обновлены.":"Ошибка points.yml. Проверьте журнал.";
                return ok;
            case "remove":
                if (args.Count!=2 || !int.TryParse(Arg(1),out int id)) return false;
                bool removed=manager.Remove(id);
                response=removed?"Точка удалена.":"Не удалось удалить точку.";
                return removed;
            case "add":
                if (args.Count<2 || args.Count>3 || !ChessPoint.Parse(Arg(1),args.Count==3?Arg(2):"2",out float radius)) return false;
                var player=Player.Get(sender);
                if (player==null || player.IsDestroyed || !player.IsAlive) {response="Встаньте живым персонажем в нужной комнате.";return false;}
                response=manager.Add(player,Arg(1),radius,out bool saved);
                return saved;
            default:return false;
        }
    }
}