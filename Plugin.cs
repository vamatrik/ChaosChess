using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using LabApi.Features.Wrappers;
using ChaosChess.Audio;
using ChaosChess.Chess;
using ChaosChess.Input;
using ChaosChess.UI;
using ChaosChess.World;
using InventorySystem.Items;
using InventorySystem.Items.ToggleableLights;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using LabApi.Features;
using LabApi.Features.Console;
using LabApi.Loader.Features.Plugins;
using PlayerRoles.FirstPersonControl;

namespace ChaosChess;

public sealed class ChaosChessPlugin : Plugin<Config>
{
    public static ChaosChessPlugin Instance { get; private set; }

    public override string Name => "ChaosChess";
    public override string Description => "Шахматы на ПК, карте Хаоса и в наблюдателях";
    public override string Author => "ChaosChess";
    public override Version Version => new Version(1, 7, 0);
    public override Version RequiredApiVersion => LabApiProperties.CurrentVersion;

    public ArcadeSessionManager Sessions { get; private set; }
    public ArcadeInputManager InputManager { get; private set; }
    internal PointManager Points { get; private set; }
    public ComputerStationManager Stations { get; private set; }

    public override void Enable()
    {
        Instance = this;

        if (!Config.Enabled)
        {
            Logger.Info("ChaosChess отключён в конфигурации.");
            return;
        }

        if (Config.EnableStereoSound) ArcadeAudioBank.EnsureInitialized();
        CardPreferences.Load();
        ChessStorage.EnsureLoaded();
        if (Config.EnableChat)
        {
            var dir=Config.ChatSharePorts ? Path.Combine(ChessStorage.FolderPath,"..","SharedClub") : ChessStorage.FolderPath;
            Club.Current=new Club(Config,Path.GetFullPath(dir),Server.Port.ToString());
            delivered=Club.Current.Data.Sequence;
        }
        InputManager = new ArcadeInputManager(Config);
        Sessions = new ArcadeSessionManager(InputManager, Config);
        Stations = new ComputerStationManager(OnStationInteracted);
        Points = new PointManager(this);
        Points.Reload();
        InventorySystem.InventoryExtensions.OnInventoryDropped += BeforeInventoryDrop;

        ServerEvents.MapGenerated += OnMapGenerated;
        ServerEvents.WaitingForPlayers += OnWaitingForPlayers;
        PlayerEvents.InspectingKeycard += OnInspectingKeycard;
        PlayerEvents.TogglingFlashlight += OnTogglingFlashlight;
        PlayerEvents.Jumped += OnPlayerJumped;
        PlayerEvents.MovementStateChanged += OnMovementStateChanged;
        PlayerEvents.ChangingItem += OnChangingItem;
        PlayerEvents.DroppingItem += OnDroppingItem;
        PlayerEvents.Dying += OnPlayerDying;
        PlayerEvents.Death += OnPlayerDeath;
        PlayerEvents.ChangingRole += BeforeRoleChange;
        PlayerEvents.ChangedRole += OnPlayerChangedRole;
        PlayerEvents.Left += OnPlayerLeft;
        StaticUnityMethods.OnUpdate += OnUpdate;

        Logger.Info("ChaosChess загружен.");
    }

    public override void Disable()
    {
        InventorySystem.InventoryExtensions.OnInventoryDropped -= BeforeInventoryDrop;
        Points?.Clear();
        Points=null;
        StaticUnityMethods.OnUpdate -= OnUpdate;
        PlayerEvents.Left -= OnPlayerLeft;
        PlayerEvents.ChangingRole -= BeforeRoleChange;
        PlayerEvents.ChangedRole -= OnPlayerChangedRole;
        PlayerEvents.Death -= OnPlayerDeath;
        PlayerEvents.Dying -= OnPlayerDying;
        PlayerEvents.DroppingItem -= OnDroppingItem;
        PlayerEvents.ChangingItem -= OnChangingItem;
        PlayerEvents.MovementStateChanged -= OnMovementStateChanged;
        PlayerEvents.Jumped -= OnPlayerJumped;
        PlayerEvents.TogglingFlashlight -= OnTogglingFlashlight;
        PlayerEvents.InspectingKeycard -= OnInspectingKeycard;
        ServerEvents.WaitingForPlayers -= OnWaitingForPlayers;
        ServerEvents.MapGenerated -= OnMapGenerated;

        Table.Reset();
        Sessions?.CloseAll();
        Stations?.ClearAll();
        foreach (var rig in sounds) rig.Destroy();
        sounds.Clear();
        Club.Current=null;
        Sessions = null;
        Stations = null;
        InputManager = null;
        Instance = null;
    }

    private void OnMapGenerated(MapGeneratedEventArgs ev)
    {
        Sessions?.CloseAll();
        Stations?.ClearAll();
        Points?.Clear();
    }

    private void OnWaitingForPlayers()
    {
        Table.Reset();
        Sessions?.CloseAll();
        if (Config.EnableWorldComputers && Stations != null && Stations.Stations.Count == 0)
            Stations.ScanAndSpawnAll();
        Points?.Reload();
    }

    private void OnStationInteracted(ComputerStation station, LabApi.Features.Wrappers.Player player)
    {
        if (player == null || player.IsDestroyed || !player.IsAlive)
            return;

        if (Sessions.HasSession(player))
        {
            Sessions.RequestExit(player);
            return;
        }

        if (station.ActivePlayer != null)
            return;

        Sessions.OpenSession(player, station);
    }

    private void BeforeInventoryDrop(ReferenceHub hub)
    {
        var player=Player.Get(hub);
        if (player!=null) Sessions?.CloseSession(player,true,interrupted:true);
    }

    private void OnPlayerLeft(PlayerLeftEventArgs ev)
    {
        Sessions?.CloseSession(ev.Player, false, interrupted: true);
        InputManager?.RemovePlayer(ev.Player);
    }

    private void OnPlayerDying(PlayerDyingEventArgs ev)
    {
        Sessions?.CloseSession(ev.Player, true, interrupted: true);
    }

    private void OnPlayerDeath(PlayerDeathEventArgs ev)
    {
        Sessions?.CloseSession(ev.Player, false, interrupted: true);
    }

    private void BeforeRoleChange(PlayerChangingRoleEventArgs ev)
    {
        if (ev.IsAllowed) Sessions?.CloseSession(ev.Player, true, interrupted: true);
    }

    private void OnPlayerChangedRole(PlayerChangedRoleEventArgs ev)
    {
        Sessions?.CloseSession(ev.Player, false, interrupted: true);
    }

    private void OnInspectingKeycard(PlayerInspectingKeycardEventArgs ev)
    {
        if (!ev.IsAllowed || !Config.AllowChaosKeycardTrigger || !ev.Player.IsAlive || CardPreferences.Disabled(ev.Player))
            return;

        if (ev.KeycardItem == null || ev.KeycardItem.Type != ItemType.KeycardChaosInsurgency)
            return;

        if (Sessions.HasSession(ev.Player))
        {
            ev.IsAllowed = false;
            Sessions.RequestExit(ev.Player);
        }
        else if (Sessions.OpenCard(ev.Player,out var reason) || reason!=null)
            ev.IsAllowed = false;
    }

    private void OnTogglingFlashlight(PlayerTogglingFlashlightEventArgs ev)
    {
        if (!Sessions.TryGetSession(ev.Player, out var session) || !session.HasClickItem)
            return;
        ev.IsAllowed = false;
        var hub = ev.Player.ReferenceHub;
        var serial = hub.inventory.CurItem.SerialNumber;
        hub.connectionToClient.Send(new FlashlightNetworkHandler.FlashlightMessage(serial, false));
        InputManager.NotifyActionPressed(ev.Player);
    }

    private void OnPlayerJumped(PlayerJumpedEventArgs ev)
    {
        if (!Sessions.HasSession(ev.Player))
            return;

        InputManager.NotifyJumpPressed(ev.Player);
    }

    private void OnMovementStateChanged(PlayerMovementStateChangedEventArgs ev)
    {
        if (!Sessions.HasSession(ev.Player))
            return;

        if (ev.NewState == PlayerMovementState.Sneaking || ev.NewState == PlayerMovementState.Crouching)
            InputManager.NotifyExitPressed(ev.Player);
    }

    private void OnChangingItem(PlayerChangingItemEventArgs ev)
    {
        if (Sessions.TryGetSession(ev.Player, out var s) && !s.AllowInternalItemChange)
            ev.IsAllowed = false;
    }

    private void OnDroppingItem(PlayerDroppingItemEventArgs ev)
    {
        if (!Sessions.HasSession(ev.Player))
            return;

        ev.IsAllowed = false;
        InputManager.NotifyExitPressed(ev.Player);
    }

    private int delivered;
    private double poll, heartbeat;
    private readonly List<StereoRig> sounds=new();

    private void PollClub()
    {
        var club=Club.Current;
        double now=UnityEngine.Time.realtimeSinceStartup;
        if (club==null || now<poll) return;
        poll=now+1;
        foreach (var sound in sounds) sound.Destroy();
        sounds.Clear();
        if (!club.Refresh()) return;
        var players=Player.List.Where(p=>p!=null && !p.IsDestroyed && !string.IsNullOrWhiteSpace(p.UserId)).ToArray();
        if (now>=heartbeat && players.Length>0)
        {
            if (club.Change(d=>{
                foreach (var p in players) club.Touch(d,p.UserId,p.Nickname,Sessions.HasSession(p));
                return true;
            })) heartbeat=now+10;
        }
        var data=club.Data;
        if (delivered>=data.Sequence) return;
        int previous=delivered;
        delivered=data.Sequence;
        var receivers=new Dictionary<ArcadeSfx,HashSet<Player>>();
        foreach (var p in players)
        {
            var post=data.Posts.LastOrDefault(m=>m.Id>previous && data.Notify(Config,p.UserId,m));
            if (post==null) continue;
            bool invite=post.Ticket!=null, english=Language.English(p);
            string label=invite ? (english ? "Match invitation" : "Приглашение на матч") :
                post.Room=="dm" ? (english ? "New DM" : "Личное сообщение") : (english ? "New message" : "Новое сообщение");
            string text=label+"  /  "+data.Users[post.From].Name+(invite ? "  ·  "+post.Port : "");
            if (invite && post.Port==club.Port && Table.Offered(post.Ticket) is Table offer)
                text+="   /   .chess join "+offer.Id;
            var tone=invite ? ArcadeSfx.Invite : ArcadeSfx.Message;
            if (Sessions.TryGetSession(p,out var s) && !s.Spectator)
                s.Screen?.Alert(text,tone,post);
            else
            {
                p.SendHint("CHAOS CHESS  /  "+text,4f);
                if (Config.EnableStereoSound)
                {
                    if (!receivers.TryGetValue(tone,out var set)) receivers[tone]=set=new();
                    set.Add(p);
                }
            }
        }
        // Non-spatial alerts can share a single filtered pair per tone.
        foreach (var pair in receivers)
        {
            var sound=ArcadeAudioBank.SpawnStereo(pair.Value.First(),Config.SoundVolume,null,pair.Value);
            if (sound!=null) { sounds.Add(sound); sound.Play(pair.Key,.5f); }
        }
    }

    private void OnUpdate()
    {
        Sessions?.Update();
        try { PollClub(); }
        catch (Exception ex) { Logger.Error(ex.ToString()); }
    }
}
