using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hansa;
using SeaMonsters;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

// Endless deep, calm water with one ship in it, in which the Kraken's own OnGameTick runs without a server. Only what that
// tick asks of the game is answered; every other call returns nothing, and one that matters fails loudly.
public sealed class OpenWater
{
    public const int SeaLevel = 110;
    public readonly EntityShip Ship;
    public readonly EntityKraken Kraken;
    public readonly SeaMonstersMod Mod;

    public OpenWater(ShipDefinition def, double bearing, double distance, long krakenId)
    {
        var world = Answers.Of<IServerWorldAccessor>();
        var api = Answers.Of<ICoreServerAPI>();
        var blocks = Answers.Of<IBlockAccessor>();
        var water = new Block { BlockId = 1, Code = new AssetLocation("game:water-still-7"), LiquidCode = "water", MatterState = EnumMatterState.Liquid };
        var air = new Block { BlockId = 0, Code = new AssetLocation("game:air") };
        Answers.To(blocks)["GetBlock"] = a => a.Length > 1 && a[1] is int layer && layer == BlockLayersAccess.Fluid && ((BlockPos)a[0]).Y <= SeaLevel ? water : air;
        var chunk = Answers.Of<IWorldChunk>();
        Answers.To(blocks)["GetChunkAtBlockPos"] = _ => chunk;
        var calendar = Answers.Of<IGameCalendar>();
        var random = new Random(1);
        var profiler = (FrameProfilerUtil)RuntimeHelpers.GetUninitializedObject(typeof(FrameProfilerUtil));
        var hansa = (HansaMod)RuntimeHelpers.GetUninitializedObject(typeof(HansaMod));
        var ships = new HashSet<EntityShip>();
        typeof(HansaMod).GetField("ServerShips").SetValue(hansa, ships);
        Mod = new SeaMonstersMod { Config = new MonsterConfig { AttackUnmannedShips = true } };
        var loader = Answers.Of<IModLoader>();
        Answers.To(loader)["GetModSystem"] = _ => hansa;
        var cache = new Dictionary<string, object>();
        foreach (var (name, answer) in new (string, object)[] { ("get_BlockAccessor", blocks), ("get_SeaLevel", SeaLevel), ("get_Calendar", calendar),
            ("get_Rand", random), ("get_FrameProfiler", profiler), ("get_Side", EnumAppSide.Server), ("get_Api", api) }) Answers.To(world)[name] = _ => answer;
        Answers.To(world)["GetEntityById"] = a => Ship != null && (long)a[0] == Ship.EntityId ? Ship : null;
        foreach (var (name, answer) in new (string, object)[] { ("get_World", world), ("get_Side", EnumAppSide.Server), ("get_ModLoader", loader), ("get_ObjectCache", cache) })
            Answers.To(api)[name] = _ => answer;
        Mod.Water = new DeepWater(api, Mod.Config);

        Ship = new EntityShip { Def = def, EntityId = 2, Api = api, World = world };
        Ship.Pos.SetPos(1000, SeaLevel + .875, 1000); ships.Add(Ship);
        Kraken = new EntityKraken { EntityId = krakenId, Api = api, World = world, Mod = Mod, ServerBehaviorsMainThread = Array.Empty<EntityBehavior>(), ServerBehaviorsThreadsafe = Array.Empty<EntityBehavior>() };
        typeof(Entity).GetProperty("Properties").SetValue(Kraken, new EntityProperties { Server = new EntityServerProperties(Array.Empty<Vintagestory.API.Datastructures.JsonObject>(), null) { Behaviors = new List<EntityBehavior>() } });
        Kraken.Brain.Health = Mod.Config.KrakenHealth;
        Ship.LocalToWorld(Math.Cos(bearing) * distance, 0, Math.Sin(bearing) * distance, out double x, out _, out double z);
        Kraken.Pos.SetPos(x, SeaLevel + .875 - 5.5, z);
        Kraken.Pos.Yaw = (float)Math.Atan2(Ship.Pos.X - x, Ship.Pos.Z - z);
    }

    // Seconds from its turn toward the ship until it lies alongside, ready to grab; the approach gives up at 60.
    public double Approach(double shipSpeed, bool enraged)
    {
        const float dt = .05f;
        Kraken.HuntShip(Ship);
        for (double time = 0, began = -1; time < 300; time += dt)
        {
            if (enraged) Kraken.Brain.AngerSeconds = 100;
            Ship.LocalToWorld(shipSpeed * dt, 0, 0, out double x, out _, out double z);
            Ship.Pos.X = x; Ship.Pos.Z = z;
            Kraken.OnGameTick(dt);
            if (Kraken.Brain.Phase == KrakenPhase.Approach && began < 0) began = time;
            if (Kraken.Brain.Phase == KrakenPhase.Windup) return time - began;
            if (Kraken.Brain.Phase == KrakenPhase.Recover) return 60;
        }
        return 300;
    }
}

// Answers an interface's calls by method name; an unknown call gives the return type's empty value.
public class Answers : DispatchProxy
{
    readonly Dictionary<string, System.Func<object[], object>> known = new();
    public static T Of<T>() where T : class => Create<T, Answers>();
    public static Dictionary<string, System.Func<object[], object>> To(object proxy) => ((Answers)proxy).known;
    protected override object Invoke(MethodInfo method, object[] args) => known.TryGetValue(method.Name, out var answer) ? answer(args)
        : method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
}
