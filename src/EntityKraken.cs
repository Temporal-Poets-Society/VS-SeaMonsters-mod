using System;
using System.IO;
using System.Linq;
using Hansa;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace SeaMonsters;

public sealed class EntityKraken : EntityAgent
{
    public SeaMonstersMod Mod;
    public Encounter Brain = new();
    public string Ocean;
    public long TargetId;
    public long AggressorId;
    public double FleeUntilHours;
    public double OrbitAngle;
    public int OrbitDirection = 1;
    public double BiteSeconds;
    public double SwimClock;
    public double GripTurn, GripClosure;
    public int GripSide = 1;
    float syncSeconds, navigationSeconds, scanSeconds;
    double surface;
    double wanderAngle;
    double wanderSeconds;
    bool navigable;
    bool removed;
    KrakenPhase shownPhase = (KrakenPhase)(-1);
    int hurtSerial, biteSerial, shownHurt, shownBite;

    public EntityKraken()
    {
        AllowDespawn = false;
        // Ocean spawns can be beyond the engine's default creature simulation range.
        // AlwaysActive ticks loaded creatures; it does not load or generate chunks.
        AlwaysActive = true;
        SimulationRange = 512;
        AnimManager = new KrakenAnimationManager(this);
    }
    public override bool ApplyGravity => false;
    public override bool CanStepPitch => false;
    public override bool CanSwivel => false;
    public override bool AllowOutsideLoadedRange => true;
    public override double FrustumSphereRadius => 40;
    public override bool ShouldDespawn => removed || Brain.Phase == KrakenPhase.Dead && Brain.PhaseSeconds > 120;
    public override bool ShouldReceiveDamage(DamageSource source, float damage) => Alive && Brain.Phase != KrakenPhase.Dead;

    public override void Initialize(EntityProperties properties, ICoreAPI api, long inChunkIndex3d)
    {
        base.Initialize(properties, api, inChunkIndex3d);
        Mod = api.ModLoader.GetModSystem<SeaMonstersMod>();
        ReadState();
        if (api.Side == EnumAppSide.Server)
        {
            if (!WatchedAttributes.HasAttribute("krakenHealth")) Brain.Health = Mod.Config.KrakenHealth;
            wanderAngle = Pos.Yaw;
            if (TargetId == 0 && AggressorId == 0 && Brain.Phase is not KrakenPhase.Roam and not KrakenPhase.Flee and not KrakenPhase.Dead) Brain.Enter(KrakenPhase.Roam);
            WriteState();
        }
    }

    public override void OnGameTick(float dt)
    {
        base.OnGameTick(dt);
        dt = Math.Min(dt, 0.2f);
        if (Api.Side == EnumAppSide.Client) { ClientTick(); return; }
        if (Mod == null) return;
        if (!Alive && Brain.Phase != KrakenPhase.Dead) Brain.Enter(KrakenPhase.Dead);
        if (Brain.Phase == KrakenPhase.Dead) { Brain.PhaseSeconds += dt; WriteState(); return; }
        if (!Mod.Config.Enabled) return;
        var cfg = Mod.Config;
        var ships = Api.ModLoader.GetModSystem<HansaMod>()?.ServerShips ?? Enumerable.Empty<EntityShip>();
        navigationSeconds -= dt;
        if (navigationSeconds <= 0)
        {
            navigable = Mod.Water.CanOccupy(Pos.X, Pos.Z, Pos.Dimension, out surface, requireOcean: false);
            navigationSeconds = 0.5f;
        }
        if (!navigable) return; // save/keep an unloaded monster; never replace it or walk through ungenerated land
        SwimClock += dt;
        scanSeconds -= dt;
        if (Brain.Phase == KrakenPhase.Roam && scanSeconds <= 0 && Brain.CooldownSeconds <= 0
            && World.Calendar.TotalHours >= FleeUntilHours)
        {
            scanSeconds = 2;
            double range = Brain.Enraged ? cfg.RetaliationRange : cfg.DetectionRange;
            var candidate = ships
                .Where(s => ValidTarget(s) && (cfg.AttackUnmannedShips || ShipCrew.HasCrew(s)))
                .Where(s => DistanceSquared(s) < range * range)
                .OrderBy(DistanceSquared).FirstOrDefault();
            if (candidate != null) HuntShip(candidate);
        }
        var target = World.GetEntityById(TargetId) as EntityShip;
        bool shipValid = ValidTarget(target) && DistanceSquared(target) < Math.Pow(Math.Max(cfg.DetectionRange * 2, cfg.RetaliationRange), 2);
        var aggressor = AggressorId == 0 ? null : World.GetEntityById(AggressorId);
        bool aggressorValid = !shipValid && Brain.Enraged && aggressor is EntityPlayer && aggressor.Alive
            && aggressor.Pos.Dimension == Pos.Dimension
            && Pos.SquareDistanceTo(aggressor.Pos) < cfg.RetaliationRange * cfg.RetaliationRange
            && Mod.Water.TryColumn(aggressor.Pos.X, aggressor.Pos.Z, Pos.Dimension, out _, requireOcean: false);
        bool valid = shipValid || aggressorValid;
        double desiredX = Pos.X, desiredZ = Pos.Z, speed = cfg.CruiseSpeed;
        double depth = 8;
        double? gripHeight = null;
        bool contact = false, caught = false;
        double orbitBefore = 0, radius = 0;
        if (shipValid)
        {
            if(Brain.Phase==KrakenPhase.Approach && GripTurn<.001)
                GripSide=target.WorldToLocal(Pos.X,Pos.Y,Pos.Z).Z<0?-1:1;
            var grip = KrakenGrip.Anchor(target,1,GripSide);
            contact = Pos.XYZ.DistanceTo(grip) < 1.5 && GripTurn > .99;
            radius = KrakenGrip.CircleRadius(target, ships);
            double distance = Math.Sqrt(DistanceSquared(target));
            orbitBefore = Math.Atan2(Pos.Z - target.Pos.Z, Pos.X - target.Pos.X);
            if (Brain.Phase == KrakenPhase.Circle && distance > radius + 14) Brain.Enter(KrakenPhase.Chase);
            switch (Brain.Phase)
            {
                case KrakenPhase.Chase:
                    // Intercept the near side of the moving ship's warning circle.
                    desiredX = target.Pos.X + Math.Cos(orbitBefore) * radius;
                    desiredZ = target.Pos.Z + Math.Sin(orbitBefore) * radius;
                    speed = cfg.PursuitSpeed;
                    depth = 5;
                    break;
                case KrakenPhase.Circle:
                case KrakenPhase.Recover:
                    // Aim ahead of our actual position, so time spent catching up cannot count as a lap.
                    OrbitAngle = orbitBefore + OrbitDirection * 0.22;
                    desiredX = target.Pos.X + Math.Cos(OrbitAngle) * radius;
                    desiredZ = target.Pos.Z + Math.Sin(OrbitAngle) * radius;
                    speed = Math.Abs(distance - radius) > 5 ? cfg.PursuitSpeed
                        : cfg.CircleSpeed + Math.Abs(target.Speed) + 1;
                    depth = 5;
                    break;
                case KrakenPhase.Approach:
                case KrakenPhase.Windup:
                case KrakenPhase.Grab:
                    var course = KrakenGrip.Course(target, Pos.XYZ, GripSide);
                    desiredX = course.X; desiredZ = course.Z;
                    gripHeight = KrakenGrip.Anchor(target, GripTurn,GripSide).Y;
                    speed = cfg.PursuitSpeed;
                    break;
            }
        }
        else if (aggressorValid && Brain.Phase != KrakenPhase.Flee)
        {
            // A swimmer or creative player can provoke pursuit even without an occupied ship.
            desiredX = aggressor.Pos.X; desiredZ = aggressor.Pos.Z;
            speed = cfg.PursuitSpeed; depth = 5;
            if (Math.Pow(desiredX - Pos.X, 2) + Math.Pow(desiredZ - Pos.Z, 2) < 6 * 6) speed = 0;
        }
        double turnGoal=shipValid && KrakenGrip.Attacking(Brain.Phase)?1:0;
        double proposedTurn=Math.Clamp(GripTurn+Math.Sign(turnGoal-GripTurn)*dt*.5,0,1);
        if(!KrakenGrip.BodyBlocked(this,ships,Pos.XYZ,proposedTurn)) GripTurn=proposedTurn;
        double closeGoal=shipValid && Brain.Phase==KrakenPhase.Grab?1:
            shipValid && Brain.Phase==KrakenPhase.Windup?Math.Clamp(Brain.PhaseSeconds/(cfg.GrabWindupSeconds*(Brain.Enraged?cfg.EnragedWarningMultiplier:1)),0,1):0;
        GripClosure+=Math.Clamp(closeGoal-GripClosure,-dt*2,dt*2);
        if (Brain.Phase == KrakenPhase.Roam)
        {
            TargetId = 0;
            AggressorId = 0;
            wanderSeconds -= dt;
            if (wanderSeconds <= 0) { wanderAngle += (World.Rand.NextDouble() - 0.5) * 1.8; wanderSeconds = 12 + World.Rand.NextDouble() * 18; }
            desiredX = Pos.X + Math.Cos(wanderAngle) * 12;
            desiredZ = Pos.Z + Math.Sin(wanderAngle) * 12;
            if (World.Calendar.TotalHours >= FleeUntilHours) Brain.Health = Math.Min(cfg.KrakenHealth, Brain.Health + (float)(cfg.RegenerationPerSecond * dt));
        }
        if (Brain.Phase == KrakenPhase.Flee)
        {
            depth = 10; speed = cfg.PursuitSpeed;
            var away = shipValid ? target.Pos : aggressorValid ? aggressor.Pos : null;
            double angle = away != null ? Math.Atan2(Pos.Z - away.Z, Pos.X - away.X) : wanderAngle;
            desiredX = Pos.X + Math.Cos(angle) * 20; desiredZ = Pos.Z + Math.Sin(angle) * 20;
        }
        if (Brain.Enraged) speed *= cfg.EnragedSpeedMultiplier;
        // A moving hull can come onto us between ticks. Resolve toward open water.
        foreach(var ship in ships??Enumerable.Empty<EntityShip>())
            if(KrakenGrip.BodyBlocked(this,ship,Pos.XYZ,GripTurn))
            {
                int side=ship==target?GripSide:ship.WorldToLocal(Pos.X,Pos.Y,Pos.Z).Z<0?-1:1;
                Pos.SetPos(KrakenGrip.Anchor(ship,GripTurn,side));
            }
        double height=gripHeight??(surface-depth+Mod.Water.WaveHeight(Pos.X,Pos.Z)*.7);
        var vertical=Pos.XYZ.AddCopy(0,Math.Clamp(height-Pos.Y,-dt*4,dt*4),0);
        if(!KrakenGrip.BodyBlocked(this,ships,vertical,GripTurn)) Pos.Y=vertical.Y;
        // Carry the Kraken in the ship's frame once attached, instead of swimming through a translating hull.
        if(shipValid && Brain.Phase==KrakenPhase.Grab && contact)
        {
            var attached=KrakenGrip.Anchor(target,1,GripSide);
            if(!KrakenGrip.BodyBlocked(this,ships,attached,GripTurn))
            {
                Pos.Motion.Set(attached.X-Pos.X,attached.Y-Pos.Y,attached.Z-Pos.Z);
                Pos.SetPos(attached);
            }
        }
        else MoveToward(desiredX, desiredZ, speed, dt,ships);
        if (shipValid)
        {
            double distance = Math.Sqrt(DistanceSquared(target));
            caught = distance <= radius + 6;
            if (Math.Abs(distance - radius) <= 7)
                Brain.RecordOrbit(orbitBefore, Math.Atan2(Pos.Z - target.Pos.Z, Pos.X - target.Pos.X), OrbitDirection);
            contact=Pos.XYZ.DistanceTo(KrakenGrip.Anchor(target,1,GripSide))<1.5 && GripTurn>.99;
        }
        if(shipValid && KrakenGrip.Attacking(Brain.Phase))
        {
            float previous=Pos.Yaw;
            Pos.Yaw=KrakenGrip.Facing(target,GripSide);
            if(KrakenGrip.BodyBlocked(this,ships,Pos.XYZ,GripTurn)) Pos.Yaw=previous;
        }
        var phaseBefore = Brain.Phase;
        bool crush = Brain.Tick(dt, valid, contact, cfg, caught);
        // Hansa's watch turns out bunk sleepers when the warning circle starts.
        if (shipValid && Brain.Phase == KrakenPhase.Circle && phaseBefore != KrakenPhase.Circle) target.RaiseAlarm("kraken");
        if (crush) DamageHull(target, false);
        if (Brain.Phase == KrakenPhase.Grab && shipValid && contact)
        {
            BiteSeconds += dt;
            double interval = cfg.BeakBiteIntervalSeconds * (Brain.Enraged ? cfg.EnragedAttackIntervalMultiplier : 1);
            if (BiteSeconds >= interval) { BiteSeconds %= interval; DamageHull(target, true); biteSerial++; }
        }
        else BiteSeconds = 0;
        syncSeconds += dt;
        if (syncSeconds >= 0.5f) { syncSeconds = 0; WriteState(); Mod.UpdateRecord(this); }
    }

    // Headings tried in order, relative to the goal. Away from a ship the Kraken may also back off, so a hull
    // across every forward heading cannot hold it in place; while attacking it waits instead, as before.
    static readonly double[] AttackTurns = { 0.0, 0.6, -0.6, 1.2, -1.2, 1.9, -1.9 };
    static readonly double[] SwimTurns = { 0.0, 0.6, -0.6, 1.2, -1.2, 1.9, -1.9, 2.5, -2.5, Math.PI };

    void MoveToward(double x, double z, double speed, float dt, System.Collections.Generic.IEnumerable<EntityShip> ships)
    {
        double dx = x - Pos.X, dz = z - Pos.Z, distance = Math.Sqrt(dx * dx + dz * dz);
        Pos.Motion.Set(0, 0, 0);
        if (distance < 0.05 || speed <= 0) return;
        double step = Math.Min(distance, speed * dt);
        double heading = Math.Atan2(dz, dx);
        foreach (double turn in KrakenGrip.Attacking(Brain.Phase) ? AttackTurns : SwimTurns)
        {
            double mx = Math.Cos(heading + turn) * step, mz = Math.Sin(heading + turn) * step;
            double nx = Pos.X + mx, nz = Pos.Z + mz;
            if (!Mod.Water.CanOccupy(nx, nz, Pos.Dimension, out double nextSurface, requireOcean: false)) continue;
            // Substeps stop fast/enraged movement tunnelling through a thin hull.
            int steps=Math.Max(1,(int)Math.Ceiling(step/.2)); bool blocked=false;
            for(int i=1;i<=steps;i++)
                if(KrakenGrip.BodyBlocked(this,ships,new Vec3d(Pos.X+mx*i/steps,Pos.Y,Pos.Z+mz*i/steps),GripTurn)) { blocked=true; break; }
            if(blocked) continue;
            Pos.X = nx; Pos.Z = nz; surface = nextSurface;
            float yaw = (float)Math.Atan2(mx, mz);
            double delta = Math.Atan2(Math.Sin(yaw - Pos.Yaw), Math.Cos(yaw - Pos.Yaw));
            float previousYaw=Pos.Yaw;
            Pos.Yaw += (float)Math.Clamp(delta, -dt * 1.3, dt * 1.3);
            if(KrakenGrip.BodyBlocked(this,ships,Pos.XYZ,GripTurn)) Pos.Yaw=previousYaw;
            Pos.Motion.Set(mx, 0, mz);
            return;
        }
        wanderAngle += Math.PI * 0.7; wanderSeconds = 3;
    }

    double DistanceSquared(EntityShip ship) => Math.Pow(ship.Pos.X - Pos.X, 2) + Math.Pow(ship.Pos.Z - Pos.Z, 2);
    bool ValidTarget(EntityShip ship) => ship != null && ship.Alive && !ship.GoneDown && !ship.LaidUp && ship.Def != null
        && ship.Pos.Dimension == Pos.Dimension
        && Mod.Water.TryColumn(ship.Pos.X, ship.Pos.Z, ship.Pos.Dimension, out _, requireOcean: false);

    public bool HuntShip(EntityShip ship)
    {
        if (!ValidTarget(ship) || Brain.Phase is KrakenPhase.Dead or KrakenPhase.Flee) return false;
        if (TargetId != ship.EntityId || Brain.Phase == KrakenPhase.Roam)
        {
            TargetId = ship.EntityId;
            AggressorId = 0;
            OrbitAngle = Math.Atan2(Pos.Z - ship.Pos.Z, Pos.X - ship.Pos.X);
            OrbitDirection = EntityId % 2 == 0 ? 1 : -1;
            GripSide=ship.WorldToLocal(Pos.X,Pos.Y,Pos.Z).Z<0?-1:1;
            Brain.Enter(KrakenPhase.Chase);
        }
        Brain.CooldownSeconds = 0;
        WriteState();
        return true;
    }

    void Retaliate(Entity cause, EntityShip cannonShip)
    {
        if (Brain.Phase is KrakenPhase.Dead or KrakenPhase.Flee) return;
        var ships = Api.ModLoader.GetModSystem<HansaMod>()?.ServerShips;
        var from = cannonShip ?? cause as EntityShip
            ?? ships?.FirstOrDefault(s => ValidTarget(s) && ShipCrew.IsAboard(s, cause));
        if (from != null && DistanceSquared(from) <= Mod.Config.RetaliationRange * Mod.Config.RetaliationRange)
        {
            HuntShip(from);
            return;
        }
        if (cause is EntityPlayer && !ValidTarget(World.GetEntityById(TargetId) as EntityShip))
        {
            TargetId = 0;
            AggressorId = cause.EntityId;
            Brain.Enter(KrakenPhase.Chase);
        }
        scanSeconds = 0;
    }

    public bool IsHolding(EntityShip ship) => Brain.Phase == KrakenPhase.Grab && Alive && TargetId == ship.EntityId
        && ship.Pos.Dimension == Pos.Dimension && GripTurn>.99 && Pos.XYZ.DistanceTo(KrakenGrip.Anchor(ship,1,GripSide))<2;

    void DamageHull(EntityShip ship, bool beak)
    {
        if (ship?.DamageParts == null || !ship.DamageOn || ship.GoneDown || ship.LaidUp) return;
        var panel = KrakenHullAttack.Panel(ship.Def, beak, Brain.Crushes * 7 + (int)(EntityId % 1000),GripSide,ship.PartDamage);
        if (panel == null) return;
        var normal = panel.Normal;
        var result = ship.Damage(KrakenHullAttack.Start(panel), KrakenHullAttack.Direction(panel),
            beak ? Mod.Config.BeakBiteEnergy : Mod.Config.CrushEnergy, beak ? 0.65f : Mod.Config.CrushRadius,
            beak ? "kraken-beak" : "kraken-crush", DamageKinds.Hull);
        if (result?.Hits.Count > 0)
        {
            ship.LocalToWorld(panel.Center.X, panel.Center.Y, panel.Center.Z, out double x, out double y, out double z);
            CannonEffects.Splinters(World, new Vec3d(x, y, z), ship.LocalDirToWorld(normal.X, normal.Y, normal.Z));
        }
    }

    public override bool ReceiveDamage(DamageSource source, float damage)
    {
        if (Api?.Side != EnumAppSide.Server || !ShouldReceiveDamage(source, damage)) return false;
        bool cannon = CannonIntegration.CannonTarget == this;
        float hurt = Brain.Hurt(cannon ? CannonIntegration.CannonHitDamage : damage, cannon, Mod.Config);
        if (hurt <= 0) return false;
        hurtSerial++;
        Retaliate(source?.GetCauseEntity(), cannon ? CannonIntegration.CannonShip : null);
        if (Brain.Phase == KrakenPhase.Flee) FleeUntilHours = World.Calendar.TotalHours + Mod.Config.FleeCooldownHours;
        WriteState();
        if (Brain.Phase == KrakenPhase.Dead) { Mod.Killed(this); Die(EnumDespawnReason.Death, source); }
        return true;
    }

    public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource source = null)
    {
        if (Api?.Side == EnumAppSide.Server && reason is not EnumDespawnReason.Unload and not EnumDespawnReason.OutOfRange)
        {
            Brain.Enter(KrakenPhase.Dead);
            Brain.Health = 0;
            TargetId = 0;
            AggressorId = 0;
            removed = reason != EnumDespawnReason.Death;
            Mod?.Population.Remove(EntityId, World.Calendar.TotalHours, Mod.Config);
            WriteState();
        }
        base.Die(reason, source);
    }

    void ClientTick()
    {
        ReadState();
        if (shownPhase != Brain.Phase)
        {
            foreach (string name in new[] { "swim", "circle", "reach", "grab", "flee", "die" }) AnimManager?.StopAnimation(name);
            string animation = Brain.Phase switch { KrakenPhase.Circle or KrakenPhase.Recover => "circle",
                KrakenPhase.Approach or KrakenPhase.Windup => "reach", KrakenPhase.Grab => "grab",
                KrakenPhase.Flee => "flee", KrakenPhase.Dead => "die", _ => "swim" };
            AnimManager?.StartAnimation(animation);
            shownPhase = Brain.Phase;
        }
        if (shownHurt != hurtSerial) { AnimManager?.StopAnimation("hurt"); AnimManager?.StartAnimation("hurt"); shownHurt = hurtSerial; }
        if (shownBite != biteSerial) { AnimManager?.StopAnimation("bite"); AnimManager?.StartAnimation("bite"); shownBite = biteSerial; }
    }

    void ReadState()
    {
        var t = WatchedAttributes;
        Ocean = t.GetString("krakenOcean", Ocean);
        Brain.Health = t.GetFloat("krakenHealth", Brain.Health);
        Brain.Phase = (KrakenPhase)t.GetInt("krakenPhase");
        Brain.PhaseSeconds = t.GetDouble("krakenPhaseTime");
        Brain.CrushSeconds = t.GetDouble("krakenCrushTime");
        Brain.CooldownSeconds = t.GetDouble("krakenCooldown");
        Brain.GrabCannonHits = t.GetInt("krakenGrabHits");
        Brain.Crushes = t.GetInt("krakenCrushes");
        Brain.CircleRadians = t.GetDouble("krakenCircleRadians");
        Brain.AngerSeconds = t.GetDouble("krakenAngerSeconds");
        BiteSeconds = t.GetDouble("krakenBiteTime");
        TargetId = t.GetLong("krakenTarget");
        AggressorId = t.GetLong("krakenAggressor");
        FleeUntilHours = t.GetDouble("krakenFleeUntil");
        OrbitAngle = t.GetDouble("krakenOrbit");
        OrbitDirection = t.GetInt("krakenDirection", 1);
        SwimClock = t.GetDouble("krakenSwimClock");
        GripTurn=t.GetDouble("krakenGripTurn"); GripClosure=t.GetDouble("krakenGripClosure");
        GripSide=t.GetInt("krakenGripSide",1)<0?-1:1;
        hurtSerial = t.GetInt("krakenHurtSerial"); biteSerial = t.GetInt("krakenBiteSerial");
    }

    void WriteState()
    {
        var t = WatchedAttributes;
        t.SetString("krakenOcean", Ocean ?? "");
        t.SetFloat("krakenHealth", Brain.Health);
        t.SetInt("krakenPhase", (int)Brain.Phase);
        t.SetDouble("krakenPhaseTime", Brain.PhaseSeconds);
        t.SetDouble("krakenCrushTime", Brain.CrushSeconds);
        t.SetDouble("krakenCooldown", Brain.CooldownSeconds);
        t.SetInt("krakenGrabHits", Brain.GrabCannonHits);
        t.SetInt("krakenCrushes", Brain.Crushes);
        t.SetDouble("krakenCircleRadians", Brain.CircleRadians);
        t.SetDouble("krakenAngerSeconds", Brain.AngerSeconds);
        t.SetDouble("krakenBiteTime", BiteSeconds);
        t.SetLong("krakenTarget", TargetId);
        t.SetLong("krakenAggressor", AggressorId);
        t.SetDouble("krakenFleeUntil", FleeUntilHours);
        t.SetDouble("krakenOrbit", OrbitAngle);
        t.SetInt("krakenDirection", OrbitDirection);
        t.SetDouble("krakenSwimClock", SwimClock);
        t.SetDouble("krakenGripTurn",GripTurn); t.SetDouble("krakenGripClosure",GripClosure);
        t.SetInt("krakenGripSide",GripSide);
        t.SetInt("krakenHurtSerial", hurtSerial); t.SetInt("krakenBiteSerial", biteSerial);
    }

    public override void ToBytes(BinaryWriter writer, bool forClient)
    {
        if (Api?.Side == EnumAppSide.Server) WriteState();
        base.ToBytes(writer, forClient);
    }

    public override string GetName() => "Kraken";
    public override string GetInfoText() => $"Kraken — {Brain.Phase.ToString().ToLowerInvariant()}{(Brain.Enraged ? " (enraged)" : "")}\nHealth: {Brain.Health:0}";
}
