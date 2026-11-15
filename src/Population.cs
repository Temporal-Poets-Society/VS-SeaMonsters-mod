using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaMonsters;

public sealed class OceanCell
{
    public string Ocean;
    public int Dimension;
    public double X, Z, Surface;
}

public sealed class MonsterRecord
{
    public long EntityId;
    public string Ocean;
    public double X, Y, Z;
    public int Dimension;
}

public sealed class Population
{
    public const int CellSize = 64;
    public Dictionary<string, OceanCell> Cells = new();
    public Dictionary<string, string> Parents = new();
    public Dictionary<long, MonsterRecord> Monsters = new();
    public Dictionary<string, double> RespawnAfter = new();

    public static string Key(double x, double z, int dimension) => $"{dimension}:{(int)Math.Floor(x / CellSize)}:{(int)Math.Floor(z / CellSize)}";
    public string Root(string ocean)
    {
        if (ocean == null) return null;
        string current = ocean;
        int guard = 0;
        while (Parents.TryGetValue(current, out string parent) && parent != current && guard++ <= Parents.Count) current = parent;
        if (current != ocean) Parents[ocean] = current;
        return current;
    }

    public string AddCell(double x, double z, double surface, int dimension)
    {
        string key = Key(x, z, dimension);
        if (!Cells.TryGetValue(key, out var cell))
            Cells[key] = cell = new OceanCell { Ocean = key, X = x, Z = z, Surface = surface, Dimension = dimension };
        return Root(cell.Ocean);
    }

    public string Merge(string a, string b)
    {
        a = Root(a); b = Root(b);
        if (a == b) return a;
        string keep = string.CompareOrdinal(a, b) <= 0 ? a : b;
        string remove = keep == a ? b : a;
        Parents[remove] = keep;
        RespawnAfter[keep] = Math.Max(RespawnAfter.GetValueOrDefault(keep), RespawnAfter.GetValueOrDefault(remove));
        RespawnAfter.Remove(remove);
        return keep;
    }

    public int Count(string ocean) => Monsters.Values.Count(m => Root(m.Ocean) == Root(ocean));
    public int Limit(string ocean, MonsterConfig cfg)
    {
        ocean = Root(ocean);
        // An override remains attached to its ocean even if its original ID became a merge alias.
        var limits = cfg.OceanPopulationOverrides.Where(p => Root(p.Key) == ocean).Select(p => p.Value).ToList();
        return limits.Count == 0 ? cfg.MaxKrakenPerOcean : limits.Min();
    }

    public bool CanSpawn(string ocean, double hours, MonsterConfig cfg) =>
        cfg.Enabled && ocean != null && Monsters.Count < cfg.MaxKrakenWorldwide && Count(ocean) < Limit(ocean, cfg)
        && hours >= RespawnAfter.GetValueOrDefault(Root(ocean));

    public bool HasSpace(double x,double z,int dimension,MonsterConfig cfg) =>
        !Monsters.Values.Any(m=>m.Dimension==dimension
            && Math.Pow(m.X-x,2)+Math.Pow(m.Z-z,2)<cfg.MinimumKrakenSeparation*cfg.MinimumKrakenSeparation);

    public void Remove(long id, double hours, MonsterConfig cfg)
    {
        if (!Monsters.Remove(id, out var monster)) return;
        string ocean = Root(monster.Ocean);
        RespawnAfter[ocean] = Math.Max(RespawnAfter.GetValueOrDefault(ocean), hours + cfg.RespawnDelayHours);
    }
}
