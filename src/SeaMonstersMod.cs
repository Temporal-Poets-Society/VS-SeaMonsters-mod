using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeaMonsters;

public sealed class SeaMonstersMod : ModSystem
{
    public MonsterConfig Config = new();
    public Population Population = new();
    public DeepWater Water;
    public readonly Dictionary<long, EntityKraken> Loaded = new();
    public ICoreServerAPI Server;
    Harmony harmony;
    long spawnTick;
    readonly AutomaticSpawnClock spawnClock=new();
    bool registryReady;
    bool registryWritable = true;
    const string SaveKey = "seamonsters-population-v1";

    public override void Start(ICoreAPI api)
    {
        base.Start(api);
        api.RegisterEntity("seamonsters.EntityKraken", typeof(EntityKraken));
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        Server = api;
        try { Config = api.LoadModConfig<MonsterConfig>("seamonsters.json") ?? new(); }
        catch (Exception e) { api.Logger.Warning("[seamonsters] Invalid config; using defaults: {0}", e.Message); }
        Config.Normalize();
        api.StoreModConfig(Config, "seamonsters.json");
        Water = new DeepWater(api, Config);
        harmony = new Harmony("seamonsters.kraken");
        // Patches are scoped to this mod and do not change the Hansa assembly on disk.
        harmony.Patch(AccessTools.Method(typeof(Hansa.CannonShots), "Strike"),
            prefix: new HarmonyMethod(typeof(CannonIntegration), nameof(CannonIntegration.BeforeStrike)),
            finalizer: new HarmonyMethod(typeof(CannonIntegration), nameof(CannonIntegration.AfterStrike)));
        harmony.Patch(AccessTools.Method(typeof(Hansa.CannonShots), "FirstCreature"),
            prefix: new HarmonyMethod(typeof(CannonIntegration), nameof(CannonIntegration.BeforeFirstCreature)));
        harmony.Patch(AccessTools.Method(typeof(Hansa.EntityShip), "ServerTick"),
            prefix: new HarmonyMethod(typeof(CannonIntegration), nameof(CannonIntegration.BeforeShipTick)));
        api.Event.SaveGameLoaded += Load;
        api.Event.GameWorldSave += Save;
        api.Event.OnEntitySpawn += Track;
        api.Event.OnEntityLoaded += Track;
        api.Event.OnEntityDespawn += Untrack;
        spawnTick = api.Event.RegisterGameTickListener(Tick, 1000);
        RegisterCommands(api);
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        KrakenRustGlow.Start(api);
    }

    void Load()
    {
        try
        {
            var data = Server.WorldManager.SaveGame.GetData(SaveKey);
            Population = data == null ? new() : JsonConvert.DeserializeObject<Population>(Encoding.UTF8.GetString(data)) ?? throw new Exception("Empty registry");
            Population.Cells ??= new(); Population.Monsters ??= new(); Population.Parents ??= new(); Population.RespawnAfter ??= new();
        }
        catch (Exception e)
        {
            // Never overwrite a damaged registry and silently duplicate saved, unloaded monsters.
            registryWritable = false;
            Config.Enabled = false;
            Server.Logger.Error("[seamonsters] Population registry could not be loaded; automatic spawning disabled. Existing creatures remain: {0}", e);
        }
        registryReady = true;
        foreach (var kraken in Loaded.Values) Track(kraken);
    }

    void Save()
    {
        if (!registryReady || !registryWritable) return;
        foreach (var monster in Loaded.Values) UpdateRecord(monster);
        Server.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Population)));
    }

    void Track(Entity e)
    {
        if (e is not EntityKraken kraken || !kraken.Alive || kraken.Brain.Phase == KrakenPhase.Dead) return;
        Loaded[e.EntityId] = kraken;
        if (registryReady) UpdateRecord(kraken);
    }

    public void UpdateRecord(EntityKraken monster)
    {
        if (!monster.Alive || monster.Brain.Phase == KrakenPhase.Dead) return;
        string ocean = monster.Ocean;
        if (string.IsNullOrEmpty(ocean))
        {
            ocean = Population.AddCell(monster.Pos.X, monster.Pos.Z, monster.Pos.Y, monster.Pos.Dimension);
            monster.Ocean = ocean;
        }
        Population.Monsters[monster.EntityId] = new MonsterRecord { EntityId = monster.EntityId, Ocean = ocean,
            X = monster.Pos.X, Y = monster.Pos.Y, Z = monster.Pos.Z, Dimension = monster.Pos.Dimension };
    }

    void Untrack(Entity e, EntityDespawnData data)
    {
        if (e is not EntityKraken kraken) return;
        Loaded.Remove(e.EntityId);
        if (data.Reason == EnumDespawnReason.Death || data.Reason == EnumDespawnReason.Removed || data.Reason == EnumDespawnReason.PickedUp)
            Population.Remove(e.EntityId, Server.World.Calendar.TotalHours, Config);
        // Unload is a normal save to the entity chunk; the registry reservation remains.
        else UpdateRecord(kraken);
    }

    public void Killed(EntityKraken kraken)
    {
        Population.Remove(kraken.EntityId, Server.World.Calendar.TotalHours, Config);
        Save();
    }

    void Tick(float dt)
    {
        if (!registryReady || !Config.Enabled) return;
        var players=Server.World.AllOnlinePlayers.Where(p=>p.Entity!=null).ToArray();
        var pass=spawnClock.Tick(dt,players.Length,Config,()=>Server.World.Rand.NextDouble());
        if(pass==AutomaticSpawnPass.None) return;
        foreach(var player in players) Survey(player.Entity.Pos);
        if(pass==AutomaticSpawnPass.Spawn)
        {
            var player=players[Server.World.Rand.Next(players.Length)];
            // At most one natural spawn per successful server-wide opportunity.
            for (int attempt = 0; attempt < 16; attempt++)
            {
                double angle = Server.World.Rand.NextDouble() * Math.PI * 2;
                double radius = Config.MinimumSpawnDistance + Server.World.Rand.NextDouble() * (Config.MaximumSpawnDistance - Config.MinimumSpawnDistance);
                var p = player.Entity.Pos;
                double x = p.X + Math.Cos(angle) * radius, z = p.Z + Math.Sin(angle) * radius;
                if (Server.World.AllOnlinePlayers.Any(other => other.Entity?.Pos.Dimension == p.Dimension
                    && other.Entity.Pos.SquareDistanceTo(x, p.Y, z) < Config.MinimumSpawnDistance * Config.MinimumSpawnDistance)) continue;
                if (TrySpawn(x, z, p.Dimension, out _, out _)) break;
            }
        }
        Save();
    }

    void Survey(EntityPos pos)
    {
        // Only loaded ocean columns. Persisted graph edges survive world restarts.
        int cx = (int)Math.Floor(pos.X / Population.CellSize), cz = (int)Math.Floor(pos.Z / Population.CellSize);
        for (int dx = -3; dx <= 3; dx++)
        for (int dz = -3; dz <= 3; dz++)
        {
            double x = (cx + dx + 0.5) * Population.CellSize, z = (cz + dz + 0.5) * Population.CellSize;
            if (Water.TryColumn(x, z, pos.Dimension, out double surface)) RegisterWater(x, z, surface, pos.Dimension);
        }
    }

    public string RegisterWater(double x, double z, double surface, int dimension)
    {
        Population.AddCell(x, z, surface, dimension);
        string key = Population.Key(x, z, dimension);
        var cell = Population.Cells[key];
        // Also retry cached edges after previously missing chunks load.
        foreach (var offset in new[] { (64, 0), (-64, 0), (0, 64), (0, -64) })
        {
            string adjacent = Population.Key(x + offset.Item1, z + offset.Item2, dimension);
            if (Population.Cells.TryGetValue(adjacent, out var next) && Water.Connected(cell, next)) Population.Merge(cell.Ocean, next.Ocean);
        }
        return Population.Root(cell.Ocean);
    }

    public bool TrySpawn(double x, double z, int dimension, out EntityKraken monster, out string error, bool ignorePopulationLimits = false)
    {
        monster = null;
        error = "No loaded deep ocean here (needs fourteen blocks of clear water by default).";
        if (!registryReady || !registryWritable || !Water.CanOccupy(x, z, dimension, out double surface, requireOcean: !ignorePopulationLimits)) return false;
        string ocean = RegisterWater(x, z, surface, dimension);
        if (!ignorePopulationLimits && !Population.CanSpawn(ocean, Server.World.Calendar.TotalHours, Config)) { error = $"Ocean {ocean} is at its limit, on respawn cooldown, or spawning is disabled."; return false; }
        if (!ignorePopulationLimits && !Population.HasSpace(x,z,dimension,Config))
        { error = $"Another saved Kraken is within {Config.MinimumKrakenSeparation:0} blocks; natural spawns are very rare."; return false; }
        var type = Server.World.GetEntityType(new AssetLocation("seamonsters:kraken"));
        if (type == null) { error = "Kraken entity asset is missing."; return false; }
        monster = Server.World.ClassRegistry.CreateEntity(type) as EntityKraken;
        if (monster == null) { error = "Kraken entity class is missing."; return false; }
        monster.Ocean = ocean;
        monster.Pos.SetPos(x, surface - 3, z);
        monster.Pos.Dimension = dimension;
        Server.World.SpawnEntity(monster);
        UpdateRecord(monster);
        error = null;
        return true;
    }

    void RegisterCommands(ICoreServerAPI api)
    {
        api.ChatCommands.Create("seamonsters").WithDescription("Sea Monsters administration").RequiresPrivilege(Privilege.controlserver)
            .HandleWith(args => TextCommandResult.Success(Status()))
            .BeginSubCommand("status").WithDescription("Population and nearby ocean IDs").HandleWith(args => TextCommandResult.Success(Status())).EndSubCommand()
            .BeginSubCommand("spawn").WithDescription("Admin test spawn in deep water; bypasses population limits and respawn cooldown").RequiresPlayer()
            .HandleWith(args =>
            {
                var p = args.Caller.Player.Entity.Pos;
                double x = p.X - Math.Sin(p.Yaw) * 100, z = p.Z - Math.Cos(p.Yaw) * 100;
                Survey(p);
                if (!TrySpawn(x, z, p.Dimension, out var monster, out string error, ignorePopulationLimits: true)) return TextCommandResult.Error(error);
                var ship = api.ModLoader.GetModSystem<Hansa.HansaMod>()?.ServerShips
                    .FirstOrDefault(s => ShipCrew.IsAboard(s, args.Caller.Player.Entity));
                if (ship != null) monster.HuntShip(ship);
                Save();
                return TextCommandResult.Success($"Kraken {monster.EntityId}, ocean {Population.Root(monster.Ocean)}, spawned 100 blocks ahead (admin population override).{(ship != null ? " Pursuing your ship." : "")}");
            }).EndSubCommand();
    }

    string Status()
    {
        var groups = Population.Monsters.Values.GroupBy(m => Population.Root(m.Ocean));
        return $"Sea Monsters: {Population.Monsters.Count}/{Config.MaxKrakenWorldwide} saved, {Loaded.Count} loaded. Automatic spawning: {Config.Enabled}.\n"
            + string.Join("\n", groups.Select(g => $"Ocean {g.Key}: {g.Count()}/{Population.Limit(g.Key, Config)} Krakens"))
            + "\n" + string.Join("\n", Loaded.Values.Select(k => $"Kraken {k.EntityId}: {k.Brain.Phase}, target {k.TargetId}, laps {k.Brain.CircleRadians / (Math.PI * 2):0.0}{(k.Brain.Enraged ? ", enraged" : "")}"));
    }

    public override void Dispose()
    {
        KrakenRustGlow.Dispose();
        harmony?.UnpatchAll("seamonsters.kraken");
        Server?.Event.UnregisterGameTickListener(spawnTick);
        base.Dispose();
    }
}
