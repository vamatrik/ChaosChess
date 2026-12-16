using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ChaosChess.World;

internal static class EntryRules
{
    internal static bool AllowsScp(Config config,bool computerOrPoint) => !computerOrPoint || config.AllowScpComputers;
    internal static bool NeedsSlot(int count,int capacity,bool hasFlashlight) => count>=capacity && !hasFlashlight;
}

public sealed class ChessPointsConfig
{
    public List<ChessPoint> Points { get; set; } = new();
    public bool Valid() => Points!=null && Points.Count<=100 && Points.All(p=>p!=null && p.Valid()) &&
        Points.Select(p=>p.Id).Distinct().Count()==Points.Count;
}

public sealed class ChessPoint
{
    public int Id { get; set; }
    public string Room { get; set; }
    public string Zone { get; set; }
    public string Shape { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Radius { get; set; } = 2;
    public string Mode { get; set; } = "both";

    internal bool Key => Mode=="e" || Mode=="both";
    internal bool Command => Mode=="command" || Mode=="both";
    internal bool Matches(string room,string zone,string shape) => Room==room && Zone==zone && Shape==shape;
    internal bool Valid() => Id>0 && (Key || Command) && !string.IsNullOrWhiteSpace(Room) &&
        !string.IsNullOrWhiteSpace(Zone) && !string.IsNullOrWhiteSpace(Shape) &&
        Radius>=.5f && Radius<=30 && Math.Abs(X)<=1000 && Math.Abs(Y)<=1000 && Math.Abs(Z)<=1000;
    internal bool Allows(bool key,float distanceSquared) => (key?Key:Command) && distanceSquared<=Radius*Radius;
    internal static bool Parse(string mode,string text,out float radius) =>
        float.TryParse(text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out radius)
        && radius>=.5f && radius<=30 && (mode=="e" || mode=="command" || mode=="both");
}
