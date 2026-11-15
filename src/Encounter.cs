using System;

namespace SeaMonsters;

// Append new phases so saved 0.1.0 creatures keep their existing phase IDs.
public enum KrakenPhase { Roam, Circle, Approach, Windup, Grab, Recover, Flee, Dead, Chase }

// Independent of the engine: timers only advance when the creature has valid loaded water.
public sealed class Encounter
{
    public KrakenPhase Phase;
    public double PhaseSeconds;
    public double CrushSeconds;
    public double CooldownSeconds;
    public int GrabCannonHits;
    public float Health;
    public int Crushes;
    public double CircleRadians;
    public double AngerSeconds;
    public bool Enraged => AngerSeconds > 0;

    public void Enter(KrakenPhase phase)
    {
        Phase = phase;
        PhaseSeconds = 0;
        CrushSeconds = 0;
        GrabCannonHits = 0;
        if (phase == KrakenPhase.Circle) CircleRadians = 0;
    }

    public void RecordOrbit(double before, double after, int direction)
    {
        if (Phase != KrakenPhase.Circle) return;
        double delta = Math.Atan2(Math.Sin(after - before), Math.Cos(after - before)) * direction;
        CircleRadians = Math.Max(0, CircleRadians + delta);
    }

    public bool Tick(double dt, bool validTarget, bool inReach, MonsterConfig cfg, bool caughtShip = false)
    {
        CooldownSeconds = Math.Max(0, CooldownSeconds - dt);
        AngerSeconds = Math.Max(0, AngerSeconds - dt);
        if (Phase == KrakenPhase.Dead) return false;
        if (Phase != KrakenPhase.Roam && Phase != KrakenPhase.Flee && !validTarget)
        {
            Enter(KrakenPhase.Roam);
            CooldownSeconds = cfg.EncounterCooldownSeconds;
        }
        PhaseSeconds += dt;
        switch (Phase)
        {
            case KrakenPhase.Chase when caughtShip: Enter(KrakenPhase.Circle); break;
            case KrakenPhase.Circle when PhaseSeconds >= cfg.WarningSeconds * (Enraged ? cfg.EnragedWarningMultiplier : 1)
                && CircleRadians >= Math.PI * 2 * (Enraged ? cfg.EnragedCircleLaps : cfg.CircleLaps):
                Enter(KrakenPhase.Approach); break;
            case KrakenPhase.Approach when inReach: Enter(KrakenPhase.Windup); break;
            case KrakenPhase.Approach when PhaseSeconds >= 60: Enter(KrakenPhase.Recover); break;
            case KrakenPhase.Windup:
                if (!inReach) Enter(KrakenPhase.Approach);
                else if (PhaseSeconds >= cfg.GrabWindupSeconds * (Enraged ? cfg.EnragedWarningMultiplier : 1)) Enter(KrakenPhase.Grab);
                break;
            case KrakenPhase.Grab:
                if (!inReach) { Enter(KrakenPhase.Approach); break; }
                if (PhaseSeconds >= cfg.GrabSeconds) { Enter(KrakenPhase.Recover); break; }
                CrushSeconds += dt;
                double interval = cfg.CrushIntervalSeconds * (Enraged ? cfg.EnragedAttackIntervalMultiplier : 1);
                if (CrushSeconds >= interval)
                {
                    CrushSeconds %= interval;
                    Crushes++;
                    return true;
                }
                break;
            case KrakenPhase.Recover when PhaseSeconds >= cfg.RecoverySeconds * (Enraged ? cfg.EnragedWarningMultiplier : 1): Enter(KrakenPhase.Circle); break;
            case KrakenPhase.Flee when PhaseSeconds >= cfg.FleeSeconds:
                Enter(KrakenPhase.Roam);
                CooldownSeconds = cfg.EncounterCooldownSeconds;
                break;
        }
        return false;
    }

    public float Hurt(float raw, bool cannon, MonsterConfig cfg)
    {
        if (Phase == KrakenPhase.Dead || !float.IsFinite(raw) || raw <= 0) return 0;
        // A cannon's muzzle energy sets the reference; underwater/spent balls hit less hard.
        float damage = cannon ? Math.Min(raw, cfg.MaximumCannonDamage) : raw * cfg.OtherWeaponMultiplier;
        Health = Math.Max(0, Health - damage);
        AngerSeconds = cfg.AggressionSeconds;
        CooldownSeconds = 0;
        if (Health <= 0) Enter(KrakenPhase.Dead);
        else if (Health <= cfg.KrakenHealth * cfg.FleeHealthFraction) Enter(KrakenPhase.Flee);
        else if (cannon && Phase == KrakenPhase.Grab && ++GrabCannonHits >= cfg.CannonHitsToBreakGrab) Enter(KrakenPhase.Recover);
        return damage;
    }
}
