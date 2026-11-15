using System;
using System.Linq;
using Hansa;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

public static class KrakenHullAttack
{
    public static DamagePart Panel(ShipDefinition definition, bool beak, int sequence,int side=0, DamageState state=null)
    {
        double middle = definition.WaterClip?.WaterlineCentre ?? 0;
        double reach = Math.Min(6, definition.Length * .25);
        // Slots include the inner ceiling on lined ships. Attack the outer shell,
        // and move on from panels already out rather than spending blows on air.
        var panels = definition.DamageParts.Parts.Where(p => p.Kind == DamageKind.Hull && !p.Inner
            && Math.Abs(p.Center.X - middle) < reach && p.Center.Y < definition.Waterline - .4
            && (state == null || state.Hurt[p.Index] < definition.DamageParts.D.Holed)).ToList();
        if (panels.Count == 0) return null;
        if(beak && side!=0)
        {
            var broadside=panels.Where(p=>p.Normal.Z*side>.5).ToList();
            if(broadside.Count>0) return broadside.OrderBy(p=>Math.Abs(p.Center.X-middle)+Math.Abs(p.Center.Y-definition.Waterline)).First();
        }
        return beak ? panels.OrderBy(p => Math.Abs(p.Center.X - middle) + Math.Abs(p.Center.Z)).First()
            : panels[Math.Abs(sequence % panels.Count)];
    }

    // Damage() takes the impact point, not the start of a ray. Stay just outside
    // the surface so the small beak radius actually overlaps the chosen panel.
    public static Vec3d Start(DamagePart panel) => panel.Center.AddCopy(panel.Normal.X * .02, panel.Normal.Y * .02, panel.Normal.Z * .02);
    public static Vec3d Direction(DamagePart panel) => new(-panel.Normal.X, -panel.Normal.Y, -panel.Normal.Z);
}
