using System;
using System.Collections.Generic;
using ChaosChess.Audio;
using ChaosChess.Input;
using ChaosChess.World;
using CustomPlayerEffects;
using DisplayKit.Elements;
using InventorySystem;
using InventorySystem.Items;
using InventorySystem.Items.ToggleableLights;
using LabApi.Features.Extensions.DisplayKit;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace ChaosChess.UI;

public sealed class ArcadeSessionManager
{
    public sealed class PlayerSession
    {
        public readonly Player Player;
        public readonly Config Config;
        public readonly ComputerStation Station;
        public readonly bool Spectator;
        public float Aspect => Player.ReferenceHub.aspectRatioSync?.AspectRatio ?? 0;
        public bool AllowInternalItemChange { get; private set; }
        public bool HasClickItem => clickSerial != 0 && Player.ReferenceHub.inventory.CurItem.SerialNumber == clickSerial;
        internal ChessScreen Screen { get; private set; }
        private readonly ArcadeSessionManager manager;
        private DisplayCanvas canvas;
        private bool sent, ready;
        private float sentAt;
        internal bool Constructing => sent && !ready;
        private StereoRig audio, alerts;
        private ushort previous, clickSerial;
        private bool temporary, slowed, heavy;
        private bool originalLight;

        internal PlayerSession(ArcadeSessionManager owner, Player player, ComputerStation station)
        {
            manager = owner;
            Config = owner.Config;
            Player = player;
            Station = station;
            Spectator = player.Role == RoleTypeId.Spectator;
        }

        internal void Start()
        {
            if (!Spectator)
            {
                if (Config.EnableStereoSound)
                    audio = ArcadeAudioBank.SpawnStereo(Player, Config.SoundVolume, Config.AudioOnlyForPlayer ? null : Station);
                Station?.SetActive(Player, audio);
                Equip();
                if (Config.SlownessIntensity > 0 && !Player.HasEffect<Slowness>())
                {
                    Player.EnableEffect<Slowness>((byte)Math.Min((int)Config.SlownessIntensity, 99));
                    slowed = true;
                }
                if (Config.HeavyFootedIntensity > 0 && !Player.HasEffect<HeavyFooted>())
                {
                    Player.EnableEffect<HeavyFooted>((byte)Math.Min((int)Config.HeavyFootedIntensity, 99));
                    heavy = true;
                }
                manager.Input.ResetSessionTracking(Player);
            }
            canvas = DisplayCanvasExtensions.CreateFullscreen();
            canvas.WithSortOrder(32000);
            Screen = new ChessScreen(this, canvas);
            canvas.OnPlayerCanvasConstructed += _ =>
            {
                ready = true;
                if (!Spectator) manager.Input.ResetSessionTracking(Player);
            };
        }

        // Include the first console command in the initial canvas. DisplayKit drops
        // changes sent before the client acknowledges construction.
        internal bool Ready()
        {
            if (!sent)
            {
                sent = true;
                sentAt = Time.unscaledTime;
                canvas.Spawn(Player);
            }
            if (!ready && Time.unscaledTime - sentAt > 12)
            {
                Logger.Warn("ChaosChess: DisplayKit не подтвердил открытие доски.");
                manager.CloseSession(Player, true, true);
            }
            return ready;
        }

        private void Equip()
        {
            var inv = Player.ReferenceHub.inventory;
            previous = inv.CurItem.SerialNumber;
            AllowInternalItemChange = true;
            try
            {
                foreach (var pair in inv.UserInventory.Items)
                    if (pair.Value is ToggleableLightItemBase light && pair.Value.ItemTypeId == ItemType.Flashlight)
                    {
                        clickSerial = pair.Key;
                        originalLight = light.IsEmittingLight;
                        break;
                    }
                if (clickSerial == 0)
                {
                    var item = inv.ServerAddItem(ItemType.Flashlight, ItemAddReason.Undefined);
                    if (item == null)
                    {
                        inv.ServerSelectItem(0);
                        if (inv.CurItem.SerialNumber != 0)
                            throw new InvalidOperationException("Не удалось освободить руки для игры.");
                        return;
                    }
                    clickSerial = item.ItemSerial;
                    temporary = true;
                }
                inv.ServerSelectItem(clickSerial);
                if (!HasClickItem)
                    throw new InvalidOperationException("Не удалось выбрать фонарик для управления.");
                if (inv.CurInstance is ToggleableLightItemBase selected)
                {
                    selected.IsEmittingLight = false;
                    Player.ReferenceHub.connectionToClient.Send(new FlashlightNetworkHandler.FlashlightMessage(clickSerial, false));
                }
            }
            finally { AllowInternalItemChange = false; }
        }

        public void Close() => manager.CloseSession(Player, true);
        public void Sound(ArcadeSfx sfx)
        {
            if (audio == null) return;
            if ((sfx == ArcadeSfx.Message || sfx == ArcadeSfx.Invite) && Station != null && !Config.AudioOnlyForPlayer)
                (alerts ??= ArcadeAudioBank.SpawnStereo(Player,Config.SoundVolume))?.Play(sfx,.5f);
            else audio.Play(sfx,.5f);
        }

        internal void Destroy(bool restore, bool interrupted)
        {
            Screen?.Leave(interrupted);
            try { canvas?.Destroy(); } catch (Exception ex) { Logger.Warn(ex.Message); }
            manager.Input.RemovePlayer(Player);
            if (Station != null) Station.ClearActive();
            else audio?.Destroy();
            alerts?.Destroy();
            if (!restore || Spectator || Player.IsDestroyed) return;
            if (slowed && Player.GetEffect<Slowness>()?.Intensity == Math.Min((int)Config.SlownessIntensity, 99))
                Player.DisableEffect<Slowness>();
            if (heavy && Player.GetEffect<HeavyFooted>()?.Intensity == Math.Min((int)Config.HeavyFootedIntensity, 99))
                Player.DisableEffect<HeavyFooted>();
            var inv = Player.ReferenceHub.inventory;
            if (clickSerial != 0 && inv.UserInventory.Items.TryGetValue(clickSerial, out var item))
            {
                if (temporary) inv.ServerRemoveItem(clickSerial, null);
                else if (item is ToggleableLightItemBase light)
                {
                    light.IsEmittingLight = originalLight;
                    Player.ReferenceHub.connectionToClient.Send(new FlashlightNetworkHandler.FlashlightMessage(clickSerial, originalLight));
                }
            }
            inv.ServerSelectItem(inv.UserInventory.Items.ContainsKey(previous) ? previous : (ushort)0);
        }
    }

    private readonly Dictionary<Player, PlayerSession> sessions = new();
    private readonly List<PlayerSession> active = new();
    private readonly ArcadeInputManager Input;
    private readonly Config Config;

    public ArcadeSessionManager(ArcadeInputManager input, Config config)
    {
        Input = input;
        Config = config;
    }

    public bool HasSession(Player p) => p != null && sessions.ContainsKey(p);
    public bool TryGetSession(Player p, out PlayerSession s) => sessions.TryGetValue(p, out s);

    public bool OpenSession(Player p, ComputerStation station = null)
    {
        if (p == null || p.IsDestroyed || HasSession(p) || station?.ActivePlayer != null) return false;
        if (p.Role == RoleTypeId.Spectator ? !Config.AllowSpectators || station != null :
            !p.IsAlive || !(p.ReferenceHub.roleManager.CurrentRole is IFpcRole) ||
            !(station == null ? Config.AllowChaosKeycardTrigger : Config.EnableWorldComputers)) return false;
        var session = new PlayerSession(this, p, station);
        sessions.Add(p, session);
        try { session.Start(); return true; }
        catch (Exception ex)
        {
            Logger.Error(ex.ToString());
            CloseSession(p, true, true);
            return false;
        }
    }

    public void RequestExit(Player p)
    {
        if (sessions.TryGetValue(p, out var session)) session.Screen?.Back();
    }

    public void CloseSession(Player player, bool restorePlayerState, bool interrupted = false)
    {
        if (player == null || !sessions.TryGetValue(player, out var session)) return;
        sessions.Remove(player);
        session.Destroy(restorePlayerState, interrupted);
    }

    public void CloseAll()
    {
        foreach (var p in new List<Player>(sessions.Keys)) CloseSession(p, true, true);
    }

    public void Update()
    {
        if (sessions.Count == 0) return;
        active.Clear();
        active.AddRange(sessions.Values);
        foreach (var session in active)
        {
            var p = session.Player;
            if (!HasSession(p)) continue;
            try
            {
                if (p.IsDestroyed || (session.Spectator ? p.Role != RoleTypeId.Spectator : !p.IsAlive))
                {
                    CloseSession(p, false, true);
                    continue;
                }
                if (!session.Ready()) continue;
                float dt = Mathf.Min(.1f, Time.unscaledDeltaTime);
                // No extra tick timer. DisplayKit flushes changes on LateUpdate.
                var input = session.Spectator ? default : Input.ConsumeFrame(p, dt, Config.EnableVirtualMenuCursor);
                session.Screen.Tick(dt, input);
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
                CloseSession(p, true, true);
            }
        }
        active.Clear();
    }
}
