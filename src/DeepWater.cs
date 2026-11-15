using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

// The sea is read through the open sea contracts (Sea's docs/open-sea-contracts.md): entries in
// api.ObjectCache that Sea, or any other mod, publishes. No Sea.dll, so Sea Monsters runs with Ships alone.
// Without a producer the water is calm and the ocean gate reads vanilla's ocean map.
public sealed class DeepWater
{
    const string SurfaceKey = "seacontracts:surface", SeaStateKey = "seacontracts:seastate";
    readonly ICoreAPI api;
    readonly MonsterConfig cfg;
    bool heightFailed, shelterFailed;
    public DeepWater(ICoreAPI api, MonsterConfig cfg)
    {
        this.api = api; this.cfg = cfg;
    }

    // Looked up on every call, as the contracts ask: an entry can change owner while the world runs.
    System.Func<double, double, double> Member(string key, string name)
    {
        object entry;
        lock (api.ObjectCache) api.ObjectCache.TryGetValue(key, out entry);
        return entry is IDictionary<string, object> members && members.TryGetValue(name, out var member) ? member as System.Func<double, double, double> : null;
    }

    // An exception, NaN or infinity is no answer (contract rule R7): the caller falls back, and it is logged once.
    double? Ask(string key, string name, double x, double z, ref bool failed)
    {
        var member = Member(key, name);
        if (member == null) return null;
        string why;
        try
        {
            double value = member(x, z);
            if (double.IsFinite(value)) return value;
            why = "no finite answer";
        }
        catch (Exception e) { why = e.Message; }
        if (!failed) { failed = true; api.Logger.Warning("[seamonsters] {0} {1} failed ({2}); using the fallback", key, name, why); }
        return null;
    }

    // Vanilla's oceanity at a place, 0..1, from the region's ocean map (its first byte, 0..255).
    static double Oceanity(IMapRegion region, double x, double z, int regionSize)
    {
        var map = region.OceanMap;
        if (map == null || map.InnerSize <= 0) return 0;
        try
        {
            double fx = (x - Math.Floor(x / regionSize) * regionSize) / regionSize * map.InnerSize;
            double fz = (z - Math.Floor(z / regionSize) * regionSize) / regionSize * map.InnerSize;
            return Math.Clamp(map.GetUnpaddedIntLerped((float)fx, (float)fz) / 255.0, 0, 1);
        }
        catch (IndexOutOfRangeException) { return 0; }
    }

    // Sea's shelter follows vanilla's oceanity as 1 / (5 (1 - oceanity)) from oceanity 0.25 (shelter 0.27) up to
    // 1 at oceanity 0.8, and less below 0.25. Without a sea-state producer the same gate is this oceanity
    // (the default shelter 0.5 is oceanity 0.6); a minimum below 0.27 lets in slightly more coast than Sea would.
    public static double OceanityFor(double minimumShelter) => Math.Clamp(1 - 1 / (5 * minimumShelter), 0, 1);

    bool OpenOcean(IMapRegion region, double x, double z, int regionSize)
    {
        double? shelter = Ask(SeaStateKey, "shelter", x, z, ref shelterFailed);
        return shelter != null ? shelter >= cfg.MinimumOceanWaveFactor
            : Oceanity(region, x, z, regionSize) >= OceanityFor(cfg.MinimumOceanWaveFactor);
    }

    public bool TryColumn(double x, double z, int dimension, out double surface, bool requireOcean = true)
    {
        surface = double.NaN;
        var ba = api.World.BlockAccessor;
        var bp = new BlockPos((int)Math.Floor(x), api.World.SeaLevel + 8, (int)Math.Floor(z), dimension);
        // Missing chunks must never be interpreted as empty water or trigger new chunk generation.
        for (int i = 0; i < 20; i++, bp.Y--)
        {
            if (ba.GetChunkAtBlockPos(bp) == null) return false;
            var liquid = ba.GetBlock(bp, BlockLayersAccess.Fluid);
            if (!liquid.IsLiquid()) continue;
            if (liquid.Code.Path.Contains("lava")) return false;
            if (ba.GetBlock(bp, BlockLayersAccess.Solid).Id != 0) return false;
            surface = bp.Y + 0.875;
            for (int depth = 1; depth <= cfg.MinimumWaterDepth; depth++)
            {
                var below = bp.AddCopy(0, -depth, 0);
                if (below.Y < 1 || ba.GetChunkAtBlockPos(below) == null
                    || !ba.GetBlock(below, BlockLayersAccess.Fluid).IsLiquid()
                    || ba.GetBlock(below, BlockLayersAccess.Solid).Id != 0) return false;
            }
            if (requireOcean && cfg.RequireOceanMap)
            {
                if (dimension != 0) return false;
                int rs = ba.RegionSize;
                var region = ba.GetMapRegion((int)Math.Floor(x / rs), (int)Math.Floor(z / rs));
                if (region?.OceanMap == null || !OpenOcean(region, x, z, rs)) return false;
            }
            return true;
        }
        return false;
    }

    public bool CanOccupy(double x, double z, int dimension, out double surface, bool requireOcean = true)
    {
        if (!TryColumn(x, z, dimension, out surface, requireOcean)) return false;
        // The mantle needs twelve blocks of clear, deep water. Arms may reach further.
        foreach (var offset in new[] { (6.0, 0.0), (-6.0, 0.0), (0.0, 6.0), (0.0, -6.0) })
            if (!TryColumn(x + offset.Item1, z + offset.Item2, dimension, out double other, requireOcean) || Math.Abs(other - surface) > 1) return false;
        return true;
    }

    public bool Connected(OceanCell a, OceanCell b)
    {
        if (a.Dimension != b.Dimension || Math.Abs(a.Surface - b.Surface) > 1) return false;
        double dx = b.X - a.X, dz = b.Z - a.Z;
        int steps = (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / 8);
        for (int i = 1; i < steps; i++)
            if (!TryColumn(a.X + dx * i / steps, a.Z + dz * i / steps, a.Dimension, out double h) || Math.Abs(h - a.Surface) > 1) return false;
        return true;
    }

    // The drawn surface's height above still water now (m), shelter included; calm without a surface producer.
    public double WaveHeight(double x, double z) => Ask(SurfaceKey, "height", x, z, ref heightFailed) ?? 0;
}
