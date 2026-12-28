using System;
using HarmonyLib;
using Hansa;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace SeaMonsters;

public static class CannonIntegration
{
    [ThreadStatic] public static EntityKraken CannonTarget;
    [ThreadStatic] public static float CannonHitDamage;
    [ThreadStatic] public static EntityShip CannonShip;

    // Ships' members below are private, so a Ships update can rename them. Each patch stands alone: one that does not
    // fit is logged with what the player loses, and the caller goes on to register the population's save handlers.
    public const int ShipsPatches = 3;
    public static int PatchShips(Harmony harmony, ILogger logger)
    {
        int applied = 0;
        if (TryPatch(harmony, logger, typeof(CannonShots), "Strike", nameof(BeforeStrike), nameof(AfterStrike),
            "cannon hits hurt a Kraken only as ordinary weapons do and don't provoke it against the firing ship")) applied++;
        if (TryPatch(harmony, logger, typeof(CannonShots), "FirstCreature", nameof(BeforeFirstCreature), null,
            "cannon balls meet a Kraken only at its plain hitbox, not at its arms")) applied++;
        if (TryPatch(harmony, logger, typeof(EntityShip), "ServerTick", nameof(BeforeShipTick), null,
            "a Kraken's grip doesn't slow the ship")) applied++;
        return applied;
    }

    public static bool TryPatch(Harmony harmony, ILogger logger, Type type, string method, string prefix, string finalizer, string loss)
    {
        try
        {
            var target = AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.FullName, method);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(CannonIntegration), prefix),
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(CannonIntegration), finalizer));
            return true;
        }
        catch (Exception e)
        {
            logger.Error("[seamonsters] This version of Ships does not fit: {0}.{1} could not be patched, so {2}. {3}", type.Name, method, loss, e.Message);
            return false;
        }
    }

    public struct StrikeState
    {
        public EntityKraken Target;
        public EntityShip Ship;
        public float Damage;
    }

    public static void BeforeStrike(CannonShots.Ball b, Entity e, double energy, out StrikeState __state)
    {
        __state = new StrikeState { Target = CannonTarget, Ship = CannonShip, Damage = CannonHitDamage };
        CannonTarget = e as EntityKraken;
        CannonShip = b.From;
        if (CannonTarget == null) return;
        var cfg = CannonTarget.Mod.Config;
        CannonHitDamage = HitDamage(b, energy, cfg);
    }

    // Hansa uses kJ for both great guns and swivels. A design's standard cannon
    // is the reference: normalizing by each ball's mass would make a 0.45 kg
    // swivel hit as hard as a 4.1 kg great gun. Spent/underwater shots keep less.
    public static float HitDamage(CannonShots.Ball ball, double energy, MonsterConfig cfg)
    {
        double reference = Ballistics.Energy(ball.D, ball.D.ShotMass, ball.D.MuzzleVelocity);
        return (float)Math.Min(cfg.MaximumCannonDamage,
            cfg.CannonDamage * Math.Clamp(energy / Math.Max(1, reference), 0, 1.15));
    }

    public static Exception AfterStrike(Exception __exception, StrikeState __state)
    {
        CannonTarget = __state.Target;
        CannonShip = __state.Ship;
        CannonHitDamage = __state.Damage;
        return __exception;
    }

    public static bool BeforeFirstCreature(ICoreServerAPI ___sapi, CannonShots.Ball b, Vec3d a, Vec3d seg, double len, ref Entity found, ref double __result)
    {
        found = null;
        __result = double.MaxValue;
        var mid = a.AddCopy(seg.X / 2, seg.Y / 2, seg.Z / 2);
        float radius = (float)(len / 2 + 40);
        var entities = ___sapi.World.GetEntitiesAround(mid, radius, radius, e => e is EntityAgent && e.Alive);
        if (entities == null) return false;
        foreach (var entity in entities)
        {
            if (entity.Pos.Dimension != b.Dimension || b.Through.Contains(entity.EntityId)
                || entity == b.Firer && b.Travel < b.D.SelfSafe) continue;
            double t;
            if (entity is EntityKraken monster)
            {
                if (monster.Brain.Phase == KrakenPhase.Dead) continue;
                t = KrakenGeometry.FirstHit(monster, a, seg, b.HitRadius);
            }
            else
            {
                var box = entity.SelectionBox ?? entity.CollisionBox;
                if (box == null) continue;
                double ball = Math.Max(.01, b.HitRadius);
                t = Ballistics.RayBox(a, seg, entity.Pos.X + box.X1 - ball, entity.Pos.Y + box.Y1 - ball,
                    entity.Pos.Z + box.Z1 - ball, entity.Pos.X + box.X2 + ball, entity.Pos.Y + box.Y2 + ball, entity.Pos.Z + box.Z2 + ball);
            }
            if (t >= 0 && t <= 1 && t < __result) { __result = t; found = entity; }
        }
        return false;
    }

    public static void BeforeShipTick(EntityShip __instance, float dt)
    {
        var mod = __instance.Api?.ModLoader.GetModSystem<SeaMonstersMod>();
        if (mod == null) return;
        foreach (var monster in mod.Loaded.Values)
            if (monster.IsHolding(__instance))
            {
                __instance.Speed *= (float)Math.Exp(-3 * Math.Min(dt, 0.2));
                break;
            }
    }
}
