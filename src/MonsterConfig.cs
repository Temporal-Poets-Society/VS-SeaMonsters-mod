using System;
using System.Collections.Generic;

namespace SeaMonsters;

public sealed class MonsterConfig
{
    public bool Enabled = true;
    public int RarityConfigVersion;
    public int MaxKrakenPerOcean = 1;
    public int MaxKrakenWorldwide = 6;
    public Dictionary<string, int> OceanPopulationOverrides = new();
    public int MinimumWaterDepth = 14;
    public double MinimumOceanWaveFactor = 0.5;
    public bool RequireOceanMap = true;
    public double SpawnIntervalSeconds = 300;
    public double AutomaticSpawnChance = .01;
    public double MinimumKrakenSeparation = 32768;
    public double RespawnDelayHours = 720;
    public double MinimumSpawnDistance = 90;
    public double MaximumSpawnDistance = 240;
    public double DetectionRange = 140;
    public double WarningSeconds = 35;
    public int CircleLaps = 2;
    public int EnragedCircleLaps = 1;
    public double AggressionSeconds = 120;
    public double RetaliationRange = 300;
    public double EnragedSpeedMultiplier = 1.35;
    public double EnragedWarningMultiplier = 0.5;
    public double EnragedAttackIntervalMultiplier = 0.7;
    public double CircleSpeed = 5;
    public double CruiseSpeed = 2.8;
    public double PursuitSpeed = 8;
    public double GrabWindupSeconds = 5;
    public double GrabSeconds = 24;
    public double CrushIntervalSeconds = 4;
    public float CrushEnergy = 180;
    public float CrushRadius = 1.7f;
    public float BeakBiteEnergy = 260;
    public double BeakBiteIntervalSeconds = 6;
    public double RecoverySeconds = 10;
    public float KrakenHealth = 900;
    public float CannonDamage = 105;
    public float MaximumCannonDamage = 120;
    public float OtherWeaponMultiplier = 0.2f;
    public float FleeHealthFraction = 0.25f;
    public int CannonHitsToBreakGrab = 2;
    public double FleeSeconds = 45;
    public double FleeCooldownHours = 12;
    public double RegenerationPerSecond = 0.4;
    public double EncounterCooldownSeconds = 150;
    public bool AttackUnmannedShips = false;

    public void Normalize()
    {
        // Existing configs contain the old frequent-spawn defaults. Upgrade them
        // once; subsequent edits and non-default custom values are preserved.
        if(RarityConfigVersion<1)
        {
            if(MaxKrakenPerOcean==2) MaxKrakenPerOcean=1;
            if(MaxKrakenWorldwide==24) MaxKrakenWorldwide=6;
            if(SpawnIntervalSeconds==30) SpawnIntervalSeconds=300;
            if(RespawnDelayHours==24) RespawnDelayHours=720;
            RarityConfigVersion=1;
        }
        MaxKrakenPerOcean = Math.Clamp(MaxKrakenPerOcean, 0, 100);
        MaxKrakenWorldwide = Math.Clamp(MaxKrakenWorldwide, 0, 200);
        MinimumWaterDepth = Math.Clamp(MinimumWaterDepth, 8, 100);
        MinimumOceanWaveFactor = Clamp(MinimumOceanWaveFactor, 0.2, 1, 0.5);
        SpawnIntervalSeconds = Clamp(SpawnIntervalSeconds, 5, 3600, 300);
        AutomaticSpawnChance = Clamp(AutomaticSpawnChance,0,1,.01);
        MinimumKrakenSeparation = Clamp(MinimumKrakenSeparation,70,1000000,32768);
        RespawnDelayHours = Clamp(RespawnDelayHours, 0, 10000, 720);
        MinimumSpawnDistance = Clamp(MinimumSpawnDistance, 50, 1000, 90);
        MaximumSpawnDistance = Clamp(MaximumSpawnDistance, MinimumSpawnDistance + 10, 2000, 240);
        DetectionRange = Clamp(DetectionRange, 50, 500, 140);
        WarningSeconds = Clamp(WarningSeconds, 10, 300, 35);
        CircleLaps = Math.Clamp(CircleLaps, 1, 10);
        EnragedCircleLaps = Math.Clamp(EnragedCircleLaps, 1, CircleLaps);
        AggressionSeconds = Clamp(AggressionSeconds, 10, 1800, 120);
        RetaliationRange = Clamp(RetaliationRange, DetectionRange, 1000, 300);
        EnragedSpeedMultiplier = Clamp(EnragedSpeedMultiplier, 1, 3, 1.35);
        EnragedWarningMultiplier = Clamp(EnragedWarningMultiplier, 0.25, 1, 0.5);
        EnragedAttackIntervalMultiplier = Clamp(EnragedAttackIntervalMultiplier, 0.25, 1, 0.7);
        CircleSpeed = Clamp(CircleSpeed, 1, 20, 5);
        CruiseSpeed = Clamp(CruiseSpeed, 0.5, 15, 2.8);
        PursuitSpeed = Clamp(PursuitSpeed, 1, 25, 8);
        GrabWindupSeconds = Clamp(GrabWindupSeconds, 2, 30, 5);
        GrabSeconds = Clamp(GrabSeconds, 4, 120, 24);
        CrushIntervalSeconds = Clamp(CrushIntervalSeconds, 1, 30, 4);
        CrushEnergy = (float)Clamp(CrushEnergy, 1, 10000, 180);
        CrushRadius = (float)Clamp(CrushRadius, 0.5, 8, 1.7);
        BeakBiteEnergy = (float)Clamp(BeakBiteEnergy, 1, 10000, 260);
        BeakBiteIntervalSeconds = Clamp(BeakBiteIntervalSeconds, 2, 30, 6);
        RecoverySeconds = Clamp(RecoverySeconds, 3, 120, 10);
        KrakenHealth = (float)Clamp(KrakenHealth, 100, 100000, 900);
        CannonDamage = (float)Clamp(CannonDamage, 1, KrakenHealth / 3, 105);
        MaximumCannonDamage = (float)Clamp(MaximumCannonDamage, CannonDamage, KrakenHealth / 3, 120);
        OtherWeaponMultiplier = (float)Clamp(OtherWeaponMultiplier, 0.01, 1, 0.2);
        FleeHealthFraction = (float)Clamp(FleeHealthFraction, 0, 0.8, 0.25);
        CannonHitsToBreakGrab = Math.Clamp(CannonHitsToBreakGrab, 1, 10);
        FleeSeconds = Clamp(FleeSeconds, 10, 300, 45);
        FleeCooldownHours = Clamp(FleeCooldownHours, 0, 10000, 12);
        RegenerationPerSecond = Clamp(RegenerationPerSecond, 0, 100, 0.4);
        EncounterCooldownSeconds = Clamp(EncounterCooldownSeconds, 10, 3600, 150);
        OceanPopulationOverrides ??= new();
        foreach (string key in new List<string>(OceanPopulationOverrides.Keys))
            OceanPopulationOverrides[key] = Math.Clamp(OceanPopulationOverrides[key], 0, 100);
    }

    static double Clamp(double v, double lo, double hi, double fallback) => Math.Clamp(double.IsFinite(v) ? v : fallback, lo, hi);
}
