using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LabApi.Features.Wrappers;
using LabApi.Loader;
using UnityEngine;
using Logger=LabApi.Features.Console.Logger;

namespace ChaosChess.World;

internal sealed class PointManager
{
    private readonly ChaosChessPlugin plugin;
    private readonly List<InteractableToy> triggers=new();
    private const string FileName="points.yml";
    private ChessPointsConfig data;
    public IEnumerable<ChessPoint> Points => data?.Points ?? Enumerable.Empty<ChessPoint>();

    public PointManager(ChaosChessPlugin owner) => plugin=owner;
    public bool Reload()
    {
        var next=new ChessPointsConfig();
        bool loaded=File.Exists(plugin.GetConfigPath(FileName)) ? plugin.TryReadConfig(FileName,out next) : plugin.TrySaveConfig(next,FileName);
        if (!loaded || next==null || !next.Valid())
        {
            Logger.Warn("ChaosChess: ошибка в points.yml. Проверьте ID, режимы, радиусы и координаты.");
            return false;
        }
        data=next;
        Rebuild();
        return true;
    }

    private bool Commit(List<ChessPoint> list)
    {
        var next=new ChessPointsConfig{Points=list};
        const string tmp="points.pending.yml";
        if (!next.Valid() || !plugin.TrySaveConfig(next,tmp)) return false;
        var path=plugin.GetConfigPath(FileName);
        try
        {
            if (File.Exists(path)) File.Replace(plugin.GetConfigPath(tmp),path,null);
            else File.Move(plugin.GetConfigPath(tmp),path);
        }
        catch (Exception ex) { Logger.Warn(ex.Message);return false; }
        data=next;
        Rebuild();
        return true;
    }
    public bool Remove(int id) => Points.Any(p=>p.Id==id) && Commit(Points.Where(p=>p.Id!=id).ToList());

    public string Add(Player admin,string mode,float radius,out bool saved)
    {
        saved=false;
        if (data==null) return "Сначала исправьте points.yml и выполните chesspoint reload.";
        var room=admin.Room;
        if (room==null || room.IsDestroyed) return "Встаньте внутри комнаты.";
        Vector3 position=admin.Position;
        if (mode!="command")
        {
            var cam=admin.ReferenceHub.PlayerCameraReference;
            if (!Physics.Raycast(cam.position,cam.forward,out var hit,5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                return "Наведитесь на поверхность в пределах 5 м.";
            position=hit.point+hit.normal*.09f;
            if (!Room.TryGetRoomAtPosition(position,out var target) || target!=room)
                return "Встаньте в комнату, где находится выбранная точка.";
        }
        var local=room.Transform.InverseTransformPoint(position);
        var point=new ChessPoint{Id=Enumerable.Range(1,101).First(id=>Points.All(p=>p.Id!=id)),
            Room=room.Name.ToString(),Zone=room.Zone.ToString(),Shape=room.Shape.ToString(),
            X=local.x,Y=local.y,Z=local.z,Mode=mode,Radius=radius};
        if (Points.Any(p=>MatchesRoom(p,room) && (WorldPosition(p,room)-position).sqrMagnitude<.04f))
            return "Здесь уже есть точка. Список — chesspoint list.";
        if (!Commit(Points.Append(point).ToList())) return "Сохранить не удалось. Проверьте права на файл и лимит 100 точек.";
        saved=true;
        return $"Сохранена #{point.Id} в {point.Room}, режим {mode}, радиус {radius} м. Копий на карте: {Room.List.Count(r=>MatchesRoom(point,r))}.";
    }

    private static bool MatchesRoom(ChessPoint point,Room room) => room!=null && !room.IsDestroyed &&
        point.Matches(room.Name.ToString(),room.Zone.ToString(),room.Shape.ToString());
    private static Vector3 WorldPosition(ChessPoint point,Room room) => room.Transform.TransformPoint(new Vector3(point.X,point.Y,point.Z));

    public bool Allowed(Player p,bool key,ChessPoint specific=null,Room source=null)
    {
        if (!p.IsAlive) return false;
        if (!key && plugin.Config.AllowChessCommandAnywhere) return true;
        if (!plugin.Config.EnableChessPoints || data==null) return false;
        var room=p.Room;
        if (room==null || (key && (room!=source || specific==null))) return false;
        return Points.Any(point=>(!key || point==specific) && MatchesRoom(point,room) &&
            point.Allows(key,(WorldPosition(point,room)-p.Position).sqrMagnitude));
    }

    public void Clear()
    {
        foreach (var t in triggers)
            if (t!=null && !t.IsDestroyed) t.Destroy();
        triggers.Clear();
    }
    private void Rebuild()
    {
        Clear();
        if (!plugin.Config.EnableChessPoints) return;
        foreach (var point in Points.Where(p=>p.Key))
        foreach (var room in Room.List.Where(r=>MatchesRoom(point,r)))
        {
            var toy=InteractableToy.Create(WorldPosition(point,room),room.Rotation,Vector3.one*.46f,null,true);
            if (toy==null) continue;
            triggers.Add(toy);
            toy.InteractionDuration=0;
            toy.OnInteracted+=player=>{
                if (player==null || player.IsDestroyed || !Allowed(player,true,point,room)) return;
                if (plugin.Sessions.HasSession(player)) plugin.Sessions.RequestExit(player);
                else plugin.Sessions.OpenPoint(player,out _,point,room);
            };
        }
    }
}