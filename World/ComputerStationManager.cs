using System;
using System.Collections.Generic;
using AdminToys;
using TextToy = LabApi.Features.Wrappers.TextToy;
using ChaosChess.Audio;
using LabLogger = LabApi.Features.Console.Logger;
using LabApi.Features.Wrappers;
using MapGeneration;
using UnityEngine;
using InteractableToy = LabApi.Features.Wrappers.InteractableToy;
using PrimitiveObjectToy = LabApi.Features.Wrappers.PrimitiveObjectToy;

namespace ChaosChess.World;

public sealed class ComputerStation
{
    public int Id;
    public Room Room;
    public Vector3 ScreenCenter;
    public Vector3 FrontDir;
    public Vector3 RightDir;
    public float Width;
    public float Height;

    public PrimitiveObjectToy ScreenPrimitive;
    public InteractableToy InteractTrigger;
    public Player ActivePlayer;
    public StereoRig Stereo;
    private TextToy _sign;

    public void ShowProgress(string state)
    {
        if (_sign == null || _sign.IsDestroyed) return;
        string label = "<b><color=#83ECD0>CHAOS  /  CHESS</color></b>\n<size=80%>" + state + "</size>";
        if (_sign.TextFormat != label) _sign.TextFormat = label;
    }

    public static readonly Color IdleColor = new Color(0.06f, 0.22f, 0.26f, 0.85f);
    public static readonly Color ActiveColor = new Color(0.12f, 0.65f, 0.51f, 1f);

    public void SetActive(Player player, StereoRig stereo)
    {
        ActivePlayer = player;
        Stereo = stereo;
        if (ChaosChessPlugin.Instance.Config.ShowStationStatus)
        {
            var pos = ScreenCenter + Vector3.up * (Height * .5f + .115f);
            _sign = TextToy.Create(pos, Quaternion.LookRotation(-FrontDir), Vector3.one * .23f, null, false);
            if (_sign != null)
            {
                _sign.DisplaySize = new Vector2(280, 85);
                _sign.IsStatic = true;
                ShowProgress("LOBBY");
                _sign.Spawn();
            }
        }
        if (ScreenPrimitive != null && !ScreenPrimitive.IsDestroyed)
            ScreenPrimitive.Color = ActiveColor;
    }

    public void ClearActive()
    {
        ActivePlayer = null;
        if (_sign != null && !_sign.IsDestroyed) _sign.Destroy();
        _sign = null;
        if (Stereo != null)
        {
            Stereo.Destroy();
            Stereo = null;
        }
        if (ScreenPrimitive != null && !ScreenPrimitive.IsDestroyed)
            ScreenPrimitive.Color = IdleColor;
    }

    public void Destroy()
    {
        ClearActive();
        if (ScreenPrimitive != null && !ScreenPrimitive.IsDestroyed)
        {
            try { ScreenPrimitive.Destroy(); } catch { }
        }
        if (InteractTrigger != null && !InteractTrigger.IsDestroyed)
        {
            try { InteractTrigger.Destroy(); } catch { }
        }
        ScreenPrimitive = null;
        InteractTrigger = null;
    }
}

public sealed class ComputerStationManager
{
    private readonly List<ComputerStation> _stations = new List<ComputerStation>();
    private readonly Action<ComputerStation, Player> _onInteract;
    private int _nextId = 1;

    private static readonly string[] MonitorKeywords =
    {
        "monitor", "screen", "crt", "display", "laptop", "terminal"
    };

    private static readonly string[] ExcludeKeywords =
    {
        "desk", "chair", "keyboard", "frame", "stand", "table",
        "case", "tower", "chassis", "pc_", "system", "mouse", "pad",
        "cabinet", "shelf", "divider", "partition", "wall", "cable", "wire"
    };

    public IReadOnlyList<ComputerStation> Stations => _stations;

    public ComputerStationManager(Action<ComputerStation, Player> onInteract)
    {
        _onInteract = onInteract;
    }

    public void ClearAll()
    {
        foreach (var s in _stations)
            s.Destroy();
        _stations.Clear();
        _nextId = 1;
    }

    public void ScanAndSpawnAll()
    {
        ClearAll();

        int roomCount = 0;
        var loggedRoomTypes = new HashSet<RoomName>();

        foreach (var room in Room.List)
        {
            if (room == null || room.IsDestroyed)
                continue;

            if (!IsTargetComputerRoom(room.Name))
                continue;

            roomCount++;
            int foundHere = ScanRoom(room, !loggedRoomTypes.Contains(room.Name));
            if (foundHere == 0)
                loggedRoomTypes.Add(room.Name);
        }

        LabLogger.Info($"[ChaosChess] Просканировано комнат ПК/Офисов: {roomCount}, создано игровых мониторов: {_stations.Count}.");
    }

    public ComputerStation SpawnManualAt(Vector3 center, Vector3 frontDir, float width = 0.52f, float height = 0.34f, Room room = null)
    {
        frontDir.y = 0f;
        if (frontDir.sqrMagnitude < 1e-4f)
            frontDir = Vector3.forward;
        frontDir.Normalize();

        var station = CreateStation(room, center, frontDir, width, height, depth: 0.08f);
        station.ScreenPrimitive = PrimitiveObjectToy.Create(center, Quaternion.LookRotation(frontDir),
            new Vector3(width, height, .08f), null, false);
        if (station.ScreenPrimitive != null)
        {
            station.ScreenPrimitive.Type = PrimitiveToyType.Cube;
            station.ScreenPrimitive.Flags = PrimitiveFlags.Visible;
            station.ScreenPrimitive.Color = ComputerStation.IdleColor;
            station.ScreenPrimitive.Spawn();
        }
        return station;
    }

    public string DumpRoomProps(Room room)
    {
        if (room == null || room.GameObject == null)
            return "Комната не найдена.";

        var seen = new HashSet<string>();
        var lines = new List<string>();
        var transforms = room.GameObject.GetComponentsInChildren<Transform>(true);

        foreach (var t in transforms)
        {
            if (t == null) continue;
            string goName = t.gameObject.name;
            string meshName = t.GetComponent<MeshFilter>()?.sharedMesh?.name ?? "";
            bool hasCol = t.GetComponent<Collider>() != null;
            Vector3 local = room.GameObject.transform.InverseTransformPoint(t.position);

            if (local.y < 0.4f || local.y > 2.4f)
                continue;

            string sig = $"{goName}|{meshName}|{hasCol}";
            if (seen.Add(sig))
            {
                lines.Add($"{goName} (mesh='{meshName}', col={hasCol}) @ local=({local.x:F2}, {local.y:F2}, {local.z:F2})");
                if (lines.Count >= 40)
                    break;
            }
        }

        return $"Комната {room.Name} ({lines.Count} объектов):\n" + string.Join("\n", lines);
    }

    private static bool IsTargetComputerRoom(RoomName name)
    {
        return name == RoomName.LczComputerRoom
            || name == RoomName.EzOfficeSmall
            || name == RoomName.EzOfficeLarge
            || name == RoomName.EzOfficeStoried;
    }

    private sealed class PlacedScreen
    {
        public Vector3 Center;
        public Vector3 FrontDir;
    }

    private int ScanRoom(Room room, bool logIfEmpty)
    {
        if (room.GameObject == null)
            return 0;

        var transforms = room.GameObject.GetComponentsInChildren<Transform>(true);
        var frontHints = new List<(Vector3 Pos, int Weight)>();

        // Сначала собираем клавиатуры, мыши и кресла — они всегда стоят со стороны ЭКРАНА монитора!
        foreach (var t in transforms)
        {
            if (t == null || t == room.GameObject.transform)
                continue;

            string gn = (t.gameObject.name ?? string.Empty).ToLowerInvariant();
            string mn = (t.GetComponent<MeshFilter>()?.sharedMesh?.name ?? string.Empty).ToLowerInvariant();
            string combined = $"{gn} {mn}";

            int weight = 0;
            if (combined.Contains("keyboard")) weight = 3;
            else if (combined.Contains("mouse")) weight = 2;
            else if (combined.Contains("chair")) weight = 1;

            if (weight > 0)
            {
                var c = t.GetComponent<Collider>();
                Vector3 pos = c != null ? c.bounds.center : t.position;
                frontHints.Add((pos, weight));
            }
        }

        var placedScreens = new List<PlacedScreen>();
        int created = 0;

        foreach (var t in transforms)
        {
            if (t == null || t == room.GameObject.transform)
                continue;

            string goName = t.gameObject.name ?? string.Empty;
            string meshName = t.GetComponent<MeshFilter>()?.sharedMesh?.name ?? string.Empty;

            if (!MatchesMonitor(goName) && !MatchesMonitor(meshName))
                continue;

            if (IsExcludedObject(goName, meshName))
                continue;

            if (!t.gameObject.activeInHierarchy) continue;
            var col = t.GetComponent<Collider>();
            var mesh = t.GetComponent<MeshFilter>()?.sharedMesh;
            // Box and mesh dimensions are in object space. World AABBs widen at 45 degrees.
            Vector3 center, dir;
            float width, height, depth;
            if (col is BoxCollider || mesh != null)
            {
                var bounds = col is BoxCollider box ? new Bounds(box.center, box.size) : mesh.bounds;
                center = t.TransformPoint(bounds.center);
                Vector3 x = t.TransformVector(Vector3.right * bounds.size.x);
                Vector3 y = t.TransformVector(Vector3.up * bounds.size.y);
                Vector3 z = t.TransformVector(Vector3.forward * bounds.size.z);
                if (Mathf.Abs(x.normalized.y) > Mathf.Abs(y.normalized.y)) (x, y) = (y, x);
                if (Mathf.Abs(z.normalized.y) > Mathf.Abs(y.normalized.y)) (z, y) = (y, z);
                if (x.sqrMagnitude < z.sqrMagnitude) (x, z) = (z, x);
                width = x.magnitude;
                height = y.magnitude;
                depth = z.magnitude;
                dir = Vector3.Cross(x, Vector3.up).normalized;
            }
            else if (col != null)
            {
                var size = col.bounds.size;
                center = col.bounds.center;
                width = Mathf.Max(size.x, size.z);
                height = size.y;
                depth = Mathf.Min(size.x, size.z);
                dir = size.x > size.z ? Vector3.forward : Vector3.right;
            }
            else
            {
                center = t.position + Vector3.up * .16f;
                width = .5f; height = .34f; depth = .1f;
                dir = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
            }
            if (width > 1.05f || width < .24f || depth > .36f || height > .72f ||
                height < .16f || dir.sqrMagnitude < .5f) continue;
            Vector3 frontDir = GuessFrontDirection(center, dir, frontHints);

            bool duplicate = false;
            foreach (var existing in placedScreens)
            {
                float dist = Vector3.Distance(existing.Center, center);
                bool sameFacing = Vector3.Dot(existing.FrontDir, frontDir) > 0.55f;
                if (dist < 0.22f || (dist < 0.38f && sameFacing))
                {
                    duplicate = true;
                    break;
                }
            }
            if (duplicate)
                continue;

            placedScreens.Add(new PlacedScreen { Center = center, FrontDir = frontDir });
            CreateStation(room, center, frontDir, width, height, depth);
            created++;
        }

        if (created == 0 && logIfEmpty)
        {
            LabLogger.Warn($"[ChaosChess] В {room.Name} не найдены мониторы по ключевым словам. Дамп объектов комнаты:");
            LabLogger.Info(DumpRoomProps(room));
        }

        return created;
    }

    private static bool MatchesMonitor(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        string lower = name.ToLowerInvariant();
        foreach (var kw in MonitorKeywords)
        {
            if (lower.Contains(kw))
                return true;
        }
        return false;
    }

    private static bool IsExcludedObject(string goName, string meshName)
    {
        string combined = $"{goName} {meshName}".ToLowerInvariant();
        foreach (var ex in ExcludeKeywords)
        {
            if (combined.Contains(ex))
                return true;
        }
        return false;
    }

    private static Vector3 GuessFrontDirection(
        Vector3 center, Vector3 dirA, List<(Vector3 Pos, int Weight)> frontHints)
    {
        Vector3 dirB = -dirA;
        // Выбираем ту сторону монитора, перед которой лежат клавиатура / мышь / кресло
        float scoreA = 0f;
        float scoreB = 0f;
        foreach (var hint in frontHints)
        {
            Vector3 delta = hint.Pos - center;
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist < 0.05f || dist > 1.35f)
                continue;

            Vector3 dirToHint = delta / dist;
            float dotA = Vector3.Dot(dirToHint, dirA);
            float dotB = Vector3.Dot(dirToHint, dirB);
            float weightFactor = hint.Weight / (0.35f + dist);

            if (dotA > 0.35f) scoreA += dotA * weightFactor;
            if (dotB > 0.35f) scoreB += dotB * weightFactor;
        }

        if (scoreA > scoreB + 0.05f) return dirA;
        if (scoreB > scoreA + 0.05f) return dirB;

        return PickOpenDirection(center, dirA, dirB);
    }

    private static Vector3 PickOpenDirection(Vector3 center, Vector3 dirA, Vector3 dirB)
    {
        // Свободная сторона (где нет стены за спиной монитора) — это передняя сторона экрана
        bool hitA = Physics.Raycast(center + dirA * 0.18f, dirA, 0.65f);
        bool hitB = Physics.Raycast(center + dirB * 0.18f, dirB, 0.65f);
        if (!hitA && hitB) return dirA;
        if (hitA && !hitB) return dirB;
        return dirA;
    }

    private ComputerStation CreateStation(Room room, Vector3 center, Vector3 frontDir, float width, float height, float depth)
    {
        Quaternion rot = Quaternion.LookRotation(frontDir, Vector3.up);
        Vector3 screenPos = center + frontDir * (depth * 0.5f + 0.012f);
        var trigger = InteractableToy.Create(screenPos, rot,
            new Vector3(Mathf.Clamp(width + .09f, .4f, .9f), Mathf.Max(height + .12f, .4f), .18f), null, true);
        var station = new ComputerStation
        {
            Id = _nextId++,
            Room = room,
            ScreenCenter = screenPos,
            FrontDir = frontDir,
            RightDir = Vector3.Cross(Vector3.up, frontDir).normalized,
            Width = width,
            Height = height,
            ScreenPrimitive = null,
            InteractTrigger = trigger
        };

        if (trigger != null)
        {
            trigger.Shape = InvisibleInteractableToy.ColliderShape.Box;
            trigger.InteractionDuration = 0f;
            trigger.OnInteracted += player => _onInteract?.Invoke(station, player);
        }

        _stations.Add(station);
        return station;
    }
}
