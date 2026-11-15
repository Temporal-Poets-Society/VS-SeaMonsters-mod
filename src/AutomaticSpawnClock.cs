using System;

namespace SeaMonsters;

public enum AutomaticSpawnPass { None, Survey, Spawn }

// A single server-wide opportunity, rather than one independent roll per player.
public sealed class AutomaticSpawnClock
{
    double seconds;
    public AutomaticSpawnPass Tick(double dt,int players,MonsterConfig config,Func<double> roll)
    {
        if(!config.Enabled) return AutomaticSpawnPass.None;
        seconds+=dt;
        if(seconds<config.SpawnIntervalSeconds) return AutomaticSpawnPass.None;
        seconds%=config.SpawnIntervalSeconds;
        if(players<=0) return AutomaticSpawnPass.None;
        return roll()<config.AutomaticSpawnChance?AutomaticSpawnPass.Spawn:AutomaticSpawnPass.Survey;
    }
}
