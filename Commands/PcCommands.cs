using System;
using CommandSystem;
using LabApi.Features.Wrappers;
using UnityEngine;

namespace ChaosChess.Commands;

[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class PcSpawnCommand : ICommand
{
    public string Command => "pcspawn";
    public string[] Aliases => Array.Empty<string>();
    public string Description => "Спавнит тестовый игровой ПК с неоновым экраном и стерео-звуком перед тобой.";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        var plugin = ChaosChessPlugin.Instance;
        if (plugin?.Stations == null)
        {
            response = "ChaosChess не инициализирован.";
            return false;
        }

        if (!plugin.Config.EnableWorldComputers)
        {
            response = "Компьютеры отключены в настройках ChaosChess.";
            return false;
        }

        var player = Player.Get(sender);
        if (player == null || player.IsDestroyed)
        {
            response = "Команда только для игрока.";
            return false;
        }

        Vector3 front = -player.ReferenceHub.PlayerCameraReference.forward;
        Vector3 spawnPos = player.ReferenceHub.PlayerCameraReference.position + player.ReferenceHub.PlayerCameraReference.forward * 1.15f;
        spawnPos.y -= 0.1f;

        var st = plugin.Stations.SpawnManualAt(spawnPos, front, 0.56f, 0.36f, player.Room);
        response = $"Игровой ПК #{st.Id} создан прямо перед тобой! Подойди и нажми E.";
        return true;
    }
}

[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class PcDumpCommand : ICommand
{
    public string Command => "pcdump";
    public string[] Aliases => new[] { "pcscan" };
    public string Description => "Выводит объекты текущей комнаты и список найденных компьютеров.";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        var plugin = ChaosChessPlugin.Instance;
        if (plugin?.Stations == null)
        {
            response = "ChaosChess не инициализирован.";
            return false;
        }

        var player = Player.Get(sender);
        if (player?.Room != null)
        {
            response = $"Всего игровых ПК на карте: {plugin.Stations.Stations.Count}\n" + plugin.Stations.DumpRoomProps(player.Room);
            return true;
        }

        response = $"Всего игровых ПК на карте: {plugin.Stations.Stations.Count}";
        return true;
    }
}
