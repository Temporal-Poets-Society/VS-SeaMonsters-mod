using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Hansa;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeaMonsters;

// Opt-in only; tools/run-selftest.ps1 uses a separate world under this workspace.
public sealed class SelfTest : ModSystem
{
    public sealed class Settings { public bool Enabled; public string Ship = "caravel"; }
    ICoreServerAPI api;
    Settings settings;
    int failures, checks;
    EntityKraken scheduledKraken;
    public override void StartServerSide(ICoreServerAPI api)
    {
        this.api = api;
        settings = api.LoadModConfig<Settings>("seamonsters-selftest.json");
        if (settings?.Enabled != true) return;
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => api.Event.RegisterCallback(_ => Begin(), 2000));
    }
    void Check(bool condition, string what)
    {
        checks++; if (!condition) failures++;
        api.Logger.Notification("KRAKENTEST {0} {1}", condition ? "PASS" : "FAIL", what);
    }
    void Begin()
    {
        try
        {
            var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
            int pending = 0;
            for (int x=(spawn.X-65)>>5; x<=(spawn.X+65)>>5; x++)
            for (int z=(spawn.Z-65)>>5; z<=(spawn.Z+65)>>5; z++)
            {
                pending++;
                api.WorldManager.LoadChunkColumnPriority(x,z,new ChunkLoadOptions { KeepLoaded=true, OnLoaded=()=>pending-- });
            }
            long listener=0; int attempts=0;
            listener=api.Event.RegisterGameTickListener(dt=>
            {
                if (pending>0 && ++attempts<600) return;
                api.Event.UnregisterGameTickListener(listener);
                try { Run(spawn); }
                catch(Exception e) { Check(false,e.ToString()); }
                if (scheduledKraken == null) { Finish(); return; }
                double clock = scheduledKraken.SwimClock;
                var position = scheduledKraken.Pos.XYZ.Clone();
                api.Event.RegisterCallback(_ =>
                {
                    Check(scheduledKraken.SwimClock > clock && scheduledKraken.Pos.XYZ.DistanceTo(position) > .1,
                        "engine schedules loaded Kraken movement with no nearby players (outside default simulation range)");
                    Finish();
                }, 1500);
            },100);
        }
        catch(Exception e) { Check(false,e.ToString()); Finish(); }
    }
    void Run(BlockPos spawn)
    {
        var mod = api.ModLoader.GetModSystem<SeaMonstersMod>();
        Check(mod.Config.MaxKrakenPerOcean==1 && mod.Config.MaxKrakenWorldwide==6 && mod.Config.AutomaticSpawnChance==.01
            && mod.Config.SpawnIntervalSeconds==300 && mod.Config.MinimumKrakenSeparation==32768 && mod.Config.RespawnDelayHours==720,
            "server loads very rare natural population defaults and upgrades its config");
        Check(mod.PatchesOnShips==CannonIntegration.ShipsPatches,$"all patches on Ships applied ({mod.PatchesOnShips} of {CannonIntegration.ShipsPatches})");
        var savedHealth = api.WorldManager.SaveGame.GetData("seamonsters-test-persistent-id");
        if (savedHealth != null)
        {
            long savedId = BitConverter.ToInt64(savedHealth);
            Check(mod.Population.Monsters.ContainsKey(savedId),"living monster reserves its slot across a real server restart");
            var restored = api.World.GetEntityById(savedId) as EntityKraken;
            Check(restored != null && restored.Brain.Health > 0 && !restored.ShouldDespawn,"saved living Kraken reloads from its entity chunk after restart");
        }
        Check(api.World.GetEntityType(new AssetLocation("seamonsters:kraken"))!=null,"Kraken entity registered in actual game");
        var ba=api.World.BlockAccessor;
        var water=api.World.GetBlock(new AssetLocation("game:water-still-7"));
        int sea=api.World.SeaLevel;
        var bp=new BlockPos(0);
        for(int x=spawn.X-62;x<=spawn.X+62;x++)
        for(int z=spawn.Z-62;z<=spawn.Z+62;z++)
        for(int y=sea-23;y<=sea+11;y++)
        {
            bp.Set(x,y,z); ba.SetBlock(0,bp,BlockLayersAccess.Solid);
            ba.SetBlock(y<=sea?water.Id:0,bp,BlockLayersAccess.Fluid);
        }
        // The artificial test pool intentionally bypasses the oceanity map, but still needs real depth and loaded chunks.
        mod.Config.RequireOceanMap=false; mod.Config.AttackUnmannedShips=true; mod.Config.RegenerationPerSecond=0;
        Check(mod.Water.CanOccupy(spawn.X,spawn.Z,0,out double surface),"loaded deep water accepted");
        Check(!mod.Water.CanOccupy(spawn.X+10000,spawn.Z+10000,0,out _),"unloaded terrain refused");
        foreach(var old in mod.Loaded.Values.ToArray()) old.Die(EnumDespawnReason.Removed);
        Check(mod.Loaded.Values.All(k=>k.Brain.Phase==KrakenPhase.Dead),"administrative removal retires creatures before a save can count them again");
        mod.Population=new Population();
        mod.Population.Monsters[-9]=new MonsterRecord { EntityId=-9,Ocean="unsurveyed-remote-sea",X=spawn.X+20000,Z=spawn.Z,Dimension=0 };
        Check(!mod.TrySpawn(spawn.X-55,spawn.Z,0,out _,out string spacingError) && spacingError.Contains("32768"),
            "natural spawner refuses a saved remote Kraken within the rarity spacing even before ocean discoveries merge");
        mod.Population.Monsters.Remove(-9);
        // The test world is kept between runs (the restart check); ships spawned by earlier runs lie at the same spot and the
        // Kraken (or a deck player's ship lookup) can pick one of them instead of this run's ship. Clear them first.
        var leftovers=api.World.GetEntitiesAround(new Vec3d(spawn.X+.5,sea,spawn.Z+.5),200,60,e=>e is EntityShip);
        foreach(var old in leftovers) old.Die(EnumDespawnReason.Removed);
        Check(api.World.GetEntitiesAround(new Vec3d(spawn.X+.5,sea,spawn.Z+.5),200,60,e=>e is EntityShip&&e.Alive).Length==0,
            $"ships left by earlier runs cleared from the test pool ({leftovers.Length})");
        var shipType=api.World.GetEntityType(new AssetLocation("ships:"+settings.Ship));
        var ship=api.World.ClassRegistry.CreateEntity(shipType) as EntityShip;
        ship.Pos.SetPos(spawn.X,surface,spawn.Z); ship.Pos.Yaw=(float)(Math.PI/2); api.World.SpawnEntity(ship);
        Check(ship?.Def!=null && ship.PartDamage!=null,"Hansa ship and damage layout initialized");
        // The caravel's hull is built of panels in slots, which come out of her collision; the nao's hull is one piece.
        bool slotted=ship.HullPanels?.Count>0;
        Check(ship.Def.Code==settings.Ship && ship.Def.DamageParts.Parts.Any(p=>p.Kind==DamageKind.Hull),
            $"test uses the real {ship.Def.Code}, hull {(slotted?"in slotted panels":"without panel slots")} (length {ship.Def.Length:0.00}, beam {ship.Def.Beam:0.00})");
        bool spawned=mod.TrySpawn(spawn.X-55,spawn.Z,0,out var kraken,out string error);
        Check(spawned,"Kraken spawned through population system: "+error);
        if(!spawned) return;
        mod.Config.RequireOceanMap=true;
        Check(!kraken.ShouldDespawn && kraken.AllowOutsideLoadedRange && kraken.AlwaysActive,"no distance or timed despawn; loaded monster stays active");
        // Drive the complete AI, without injecting a target or an attack phase.
        double startDistance=kraken.Pos.XYZ.DistanceTo(ship.Pos.XYZ);
        kraken.OnGameTick(.05f);
        Check(kraken.TargetId==ship.EntityId && kraken.Brain.Phase==KrakenPhase.Chase,
            "automatic detection starts pursuit before circling");
        for(int i=0;i<20;i++)
        {
            ship.Pos.X+=.1; // target moves away while the Kraken intercepts it
            kraken.OnGameTick(.05f);
        }
        Check(kraken.Pos.XYZ.DistanceTo(ship.Pos.XYZ)<startDistance,"Kraken closes distance on a moving ship");
        bool circled=false, woundUp=false,bodyClear=true; double completedLaps=0;
        for(int i=0;i<4000 && kraken.Brain.Phase!=KrakenPhase.Grab;i++)
        {
            if(kraken.Brain.Phase==KrakenPhase.Circle) circled=true;
            if(kraken.Brain.Phase==KrakenPhase.Windup) woundUp=true;
            double time=i*.05;
            ship.Pos.X=spawn.X+Math.Sin(time*.25)*10;
            ship.Speed=(float)(Math.Cos(time*.25)*2.5);
            kraken.OnGameTick(.05f);
            bodyClear &= !KrakenGrip.BodyBlocked(kraken,ship,kraken.Pos.XYZ,kraken.GripTurn);
            completedLaps=Math.Max(completedLaps,kraken.Brain.CircleRadians/(Math.PI*2));
        }
        Check(circled && completedLaps>=mod.Config.CircleLaps && woundUp && kraken.Brain.Phase==KrakenPhase.Grab,
            $"full AI catches, circles twice, closes amidships and grabs (laps {completedLaps:0.00}, phase {kraken.Brain.Phase})");
        Check(bodyClear,"autonomous dive and approach never put the mantle through the real hull");
        Check(kraken.Pos.XYZ.DistanceTo(KrakenGrip.Anchor(ship,1,kraken.GripSide))<1.5 && kraken.GripTurn>.99,"Kraken stops at the broadside waist with its mantle exposed at the waterline");
        bool movingGripClear=true;
        for(int i=0;i<60;i++)
        {
            ship.Pos.X+=.12; ship.Pos.Yaw+=.004f;
            kraken.OnGameTick(.05f);
            movingGripClear &= kraken.IsHolding(ship) && !KrakenGrip.BodyBlocked(kraken,ship,kraken.Pos.XYZ,kraken.GripTurn);
        }
        Check(movingGripClear,"attached Kraken follows ship translation and turns while remaining outside its hull");
        // Which arms lie within a block of the hull or deck, for judging the grip on a ship nobody has looked at yet.
        var touching=Enumerable.Range(0,8).Where(arm=>
        {
            var points=KrakenGrip.ArmPoints(kraken,ship,arm,kraken.GripTurn,kraken.GripClosure,kraken.SwimClock);
            return Enumerable.Range(1,4).Any(i=>KrakenGrip.SegmentBlocked(ship,points[i],points[i+1],KrakenGrip.ArmRadius(i)+1));
        }).ToArray();
        Check(touching.Length>0,$"the grip reaches the hull: {touching.Length} of 8 arms within a block of it ({string.Join(",",touching)}), closure {kraken.GripClosure:0.00}");
        for(int i=0;i<145;i++) kraken.OnGameTick(.05f);
        Check(ship.PartDamage.Hurt.Any(h=>h>0) && kraken.WatchedAttributes.GetInt("krakenBiteSerial")>0,
            "autonomous encounter damages the hull and triggers beak biting"+$" ({HullParts(ship,0)} hull parts hurt, {HullParts(ship,ship.Def.DamageParts.D.Holed)} holed)");
        Check(mod.Config.RequireOceanMap && kraken.SwimClock>1,"ocean spawning filter does not freeze physical deep-water pursuit");
        // This must be the alarm queued by the autonomous warning circle above.
        Check((string)typeof(EntityShip).GetField("pendingAlarm",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ship)=="kraken",
            "autonomous warning circle queues Hansa's Kraken watch alarm (live bunk-player wakeup needs a client)");
        var ships=api.ModLoader.GetModSystem<HansaMod>();
        var hurtBefore=ship.PartDamage.Hurt.ToArray();
        bool damageEnabled=ships.Config.Damage;
        try
        {
            ships.Config.Damage=false;
            typeof(EntityKraken).GetMethod("DamageHull",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(kraken,new object[]{ship,true});
            Check(ship.PartDamage.Hurt.SequenceEqual(hurtBefore),"Kraken attacks respect Hansa's disabled Damage setting");
        }
        finally { ships.Config.Damage=damageEnabled; }
        mod.Config.RequireOceanMap=false;
        ship.Speed=0;
        kraken.Brain.Enter(KrakenPhase.Roam); kraken.TargetId=0; kraken.Brain.CooldownSeconds=100;
        float health=kraken.Brain.Health;
        kraken.ReceiveDamage(new DamageSource { Source=EnumDamageSource.Unknown,Type=EnumDamageType.BluntAttack },10);
        Check(Math.Abs(kraken.Brain.Health-(health-2))<.01,"ordinary weapon resistance works in actual entity");
        var shots=api.ModLoader.GetModSystem<HansaMod>().Shots;
        var ball=new CannonShots.Ball { D=ship.Def.Cannon??new CannonDef(),Mass=4.1,From=ship };
        double energy=Ballistics.Energy(ball.D,ball.Mass,ball.D.MuzzleVelocity);
        var strike=typeof(CannonShots).GetMethod("Strike",BindingFlags.Instance|BindingFlags.NonPublic);
        float before=kraken.Brain.Health;
        strike.Invoke(shots,new object[]{ball,kraken,kraken.Pos.XYZ.Clone(),energy});
        Check(Math.Abs((before-kraken.Brain.Health)-mod.Config.CannonDamage)<.1,"real Hansa cannon strike receives Kraken cannon damage");
        Check(kraken.TargetId==ship.EntityId && kraken.Brain.Phase==KrakenPhase.Chase && kraken.Brain.Enraged && kraken.Brain.CooldownSeconds==0,
            "a cannon hit identifies its firing ship and immediately provokes pursuit despite cooldown");
        Check(CannonIntegration.CannonTarget==null && CannonIntegration.CannonShip==null,"cannon damage context is cleared after hit");
        // (Ships 0.1.0-dev.17, note 140: the caravel carries no swivels for now) the swivel checks run only on a ship that has one
        var swivel=ship.Def.Fixtures.FirstOrDefault(f=>f.Swivel);
        if (swivel!=null) {
        var lightBall=new CannonShots.Ball { D=ball.D,Mass=Ballistics.MassOf(swivel,ball.D),From=ship,HitRadius=swivel.HitRadius };
        double lightEnergy=Ballistics.Energy(lightBall.D,lightBall.Mass,lightBall.D.MuzzleVelocity);
        before=kraken.Brain.Health;
        strike.Invoke(shots,new object[]{lightBall,kraken,kraken.Pos.XYZ.Clone(),lightEnergy});
        Check(Math.Abs(before-kraken.Brain.Health-CannonIntegration.HitDamage(lightBall,lightEnergy,mod.Config))<.01
            && before-kraken.Brain.Health<mod.Config.CannonDamage*.12,
            "real Hansa swivel Strike uses its lighter mass and hurts the Kraken proportionally");
        } else api.Logger.Notification("KRAKENTEST skip: {0} has no swivel guns, the swivel strike and flight checks need one", ship.Def.Code);
        void FlightHits(FixtureDef gun,string label)
        {
            // Approach the exposed mantle from open water, above the surface.
            var aim=KrakenGrip.BodyPoint(kraken,new Vec3d(0,3.5,0),kraken.GripTurn).AddCopy(0,2,0);
            var outward=ship.LocalDirToWorld(0,0,kraken.GripSide);
            var dir=outward.Clone().Mul(-1);
            float healthBefore=kraken.Brain.Health;
            var flying=shots.Fire(new ShotSource(ship,gun),null,null,aim.AddCopy(outward.Clone().Mul(18)),dir.Clone().Mul(ball.D.MuzzleVelocity),dir);
            for(int i=0;i<80 && !flying.Done && !flying.Through.Contains(kraken.EntityId);i++) shots.Tick(.05f);
            var impact=shots.Records.LastOrDefault(r=>r.Id==flying.Id && r.What=="creature" && r.Entity==kraken.EntityId);
            Check(impact!=null && healthBefore>kraken.Brain.Health
                && Math.Abs(healthBefore-kraken.Brain.Health-CannonIntegration.HitDamage(flying,impact.Energy,mod.Config))<.01,
                label+" flies through Hansa's swept impact path and damages the exposed Kraken"+(impact!=null?"":" (this ball: "+string.Join("; ",shots.Records.Where(r=>r.Id==flying.Id).Select(r=>r.What+" "+r.Entity))+$", done {flying.Done}, kraken health {healthBefore}->{kraken.Brain.Health}; grip side {kraken.GripSide}, aim local {L(aim)}, start local {L(aim.AddCopy(outward.Clone().Mul(18)))}, body local {L(KrakenGrip.BodyPoint(kraken,new Vec3d(0,3.5,0),kraken.GripTurn))}, hits local "+string.Join(" ",shots.Records.Where(r=>r.Id==flying.Id&&r.At!=null).Select(r=>r.What+L(r.At)))+$"; ship pitch {ship.Pos.Pitch:0.000} roll {ship.Pos.Roll:0.000} yaw {ship.Pos.Yaw:0.000})"));
            string L(Vec3d v){ var q=ship.WorldToLocal(v.X,v.Y,v.Z); return $"({q.X:0.00},{q.Y:0.00},{q.Z:0.00})"; }
        }
        FlightHits(ship.Def.Fixtures.First(f=>f.Type=="gun" && !f.Swivel),"Great-gun ball");
        if (swivel!=null) FlightHits(swivel,"Swivel ball");
        // Standing on deck counts even without a mounted helm or deck seat.
        var player=new EntityPlayer(); ship.LocalToWorld(0,ship.Def.DeckY,0,out double px,out double py,out double pz);
        player.Pos.SetPos(px,py,pz);
        Check(ShipCrew.IsAboard(ship,player) && player.MountedOn==null,"unmounted deck player is recognized aboard real ship");
        kraken.TargetId=0; kraken.Brain.Enter(KrakenPhase.Roam); kraken.Brain.CooldownSeconds=100;
        kraken.ReceiveDamage(new DamageSource { Source=EnumDamageSource.Entity,SourceEntity=player,Type=EnumDamageType.BluntAttack },10);
        Check(kraken.TargetId==ship.EntityId && kraken.Brain.Phase==KrakenPhase.Chase && kraken.Brain.Enraged,
            "ordinary player damage from the deck provokes pursuit without the wheel"+$" (target {kraken.TargetId} vs ship {ship.EntityId}, phase {kraken.Brain.Phase}, enraged {kraken.Brain.Enraged}, health {kraken.Brain.Health}, aboard {ShipCrew.IsAboard(ship,player)})");
        var rayMethod=typeof(CannonShots).GetMethod("FirstCreature",BindingFlags.Instance|BindingFlags.NonPublic);
        var mantle=KrakenGrip.BodyPoint(kraken,new Vec3d(0,3.5,0),kraken.GripTurn);
        var rayStart=mantle.AddCopy(-40,0,0); var segment=new Vec3d(80,0,0);
        object[] arguments={ball,rayStart,segment,80.0,null}; ball.Through.Clear();
        double hit=(double)rayMethod.Invoke(shots,arguments);
        Check(hit>=0 && hit<=1 && arguments[4]==kraken,"patched cannon query detects giant creature from outside original search radius");
        ball.Through.Add(kraken.EntityId); arguments[4]=null;
        rayMethod.Invoke(shots,arguments);
        Check(arguments[4]!=kraken,"a penetrated creature cannot be hit twice by the same ball");
        ball.Through.Clear();
        // A gun set up on land fires without a ship.
        var landBall=new CannonShots.Ball { D=ball.D,Mass=ball.Mass,HitRadius=ball.HitRadius,Dimension=kraken.Pos.Dimension };
        arguments[0]=landBall; arguments[4]=null; rayMethod.Invoke(shots,arguments);
        before=kraken.Brain.Health;
        strike.Invoke(shots,new object[]{landBall,kraken,kraken.Pos.XYZ.Clone(),energy*.1});
        Check(arguments[4]==kraken && before>kraken.Brain.Health,"a ball from a gun on land finds and hurts the Kraken without a firing ship");
        kraken.TargetId=ship.EntityId; kraken.OrbitDirection=1;
        kraken.Pos.SetPos(KrakenGrip.Anchor(ship,1,kraken.GripSide)); kraken.Pos.Yaw=KrakenGrip.Facing(ship,kraken.GripSide);
        kraken.GripTurn=1; kraken.GripClosure=1;
        kraken.Brain.Enter(KrakenPhase.Grab);
        for(int i=0;i<150;i++) kraken.OnGameTick(.05f);
        Check(ship.PartDamage.Hurt.Any(h=>h>0),"grab crush and beak bite damage real ship hull");
        Check(kraken.WatchedAttributes.GetInt("krakenBiteSerial")>0,"beak bite animation is triggered and synced");
        ship.Speed=4; CannonIntegration.BeforeShipTick(ship,.2f);
        Check(ship.Speed<4,"grab restrains the ship's motion");
        strike.Invoke(shots,new object[]{ball,kraken,kraken.Pos.XYZ.Clone(),energy});
        strike.Invoke(shots,new object[]{ball,kraken,kraken.Pos.XYZ.Clone(),energy});
        Check(kraken.Brain.Phase==KrakenPhase.Recover && !kraken.IsHolding(ship),"retaliation preserves the release forced by two cannon hits during a grab");
        // Keep the warning timer saved; entity bytes are exactly the game's chunk-save representation.
        kraken.Brain.Enter(KrakenPhase.Circle); kraken.Brain.PhaseSeconds=17; kraken.Brain.CircleRadians=7;
        using var memory=new MemoryStream(); using(var writer=new BinaryWriter(memory,System.Text.Encoding.UTF8,true)) kraken.ToBytes(writer,false);
        var copy=api.World.ClassRegistry.CreateEntity(api.World.GetEntityType(new AssetLocation("seamonsters:kraken"))) as EntityKraken;
        var saved=new BinarySpanReader(memory.ToArray()); copy.FromBytes(ref saved,false);
        Check(copy.WatchedAttributes.GetFloat("krakenHealth")==kraken.Brain.Health
            && Math.Abs(copy.WatchedAttributes.GetDouble("krakenPhaseTime")-17)<.01
            && copy.WatchedAttributes.GetDouble("krakenCircleRadians")==7
            && copy.WatchedAttributes.GetDouble("krakenAngerSeconds")>0
            && copy.WatchedAttributes.GetDouble("krakenGripTurn")==kraken.GripTurn
            && copy.WatchedAttributes.GetInt("krakenGripSide")==kraken.GripSide,"game entity serialization keeps health, warning, actual laps, aggression and grip pose/side");
        // Escalate repeated attacks with the actual ship damage methods, then tick real flooding to sinking.
        for(int i=0;i<80;i++)
        {
            var panel=KrakenHullAttack.Panel(ship.Def,i%3==0,i*7,0,ship.PartDamage);
            if(panel==null) break;
            ship.Damage(KrakenHullAttack.Start(panel),KrakenHullAttack.Direction(panel),mod.Config.BeakBiteEnergy,.65f,"kraken-beak",DamageKinds.Hull);
        }
        int holed=HullParts(ship,ship.Def.DamageParts.D.Holed);
        Check(slotted ? Enumerable.Range(0,ship.HullPanels.Count).Any(ship.HullOpen) : holed>0,
            $"Kraken damage holes the hull before flooding{(slotted?" and takes the panels out of live collision":"")} ({holed} hull parts holed)");
        kraken.Brain.Enter(KrakenPhase.Roam);
        for(int i=0;i<18000 && !ship.GoneDown;i++) ship.OnGameTick(.05f);
        Check(ship.Water>0 && ship.GoneDown,"repeated Kraken attacks flood and sink the real Hansa ship");
        kraken.Brain.Health=1;
        kraken.ReceiveDamage(new DamageSource { Source=EnumDamageSource.Unknown,Type=EnumDamageType.BluntAttack },10);
        Check(kraken.Brain.Phase==KrakenPhase.Dead && !mod.Population.Monsters.ContainsKey(kraken.EntityId),"death frees saved population slot and preserves respawn cooldown");
        ship.Die(EnumDespawnReason.Removed);
        Fights(mod,spawn,surface);
        mod.Population.RespawnAfter.Clear();
        bool savedMonster=mod.TrySpawn(spawn.X+30,spawn.Z-30,0,out var persistent,out string persistentError);
        Check(savedMonster,"living Kraken retained for the next server-restart check: "+persistentError);
        if(savedMonster)
        {
            mod.Config.MaxKrakenWorldwide=1; mod.Config.MaxKrakenPerOcean=1;
            Check(!mod.TrySpawn(spawn.X+31,spawn.Z-30,0,out _,out _),"automatic spawns still respect population and proximity limits");
            bool overridden=mod.TrySpawn(spawn.X+31,spawn.Z-30,0,out var extra,out _,ignorePopulationLimits:true);
            Check(overridden && mod.Population.Monsters.Count==2,"admin test spawn bypasses limits and proximity while reserving a normal population slot");
            if(overridden) extra.Die(EnumDespawnReason.Removed);
            bool cooldownOverride=mod.TrySpawn(spawn.X+31,spawn.Z-30,0,out var extra2,out _,ignorePopulationLimits:true);
            Check(cooldownOverride,"admin test spawn also bypasses respawn cooldown");
            if(cooldownOverride) extra2.Die(EnumDespawnReason.Removed);
            api.WorldManager.SaveGame.StoreData("seamonsters-test-persistent-id",BitConverter.GetBytes(persistent.EntityId));
            scheduledKraken=persistent;
        }
        Commands(mod,new Vec3d(spawn.X-50,surface,spawn.Z-30));
    }
    // Can her own guns drive a Kraken off? The log says for each crew size; how hard it should be is a choice, not a check.
    void Fights(SeaMonstersMod mod,BlockPos spawn,double surface)
    {
        int all=1;
        foreach(int size in new[]{1,2,3,int.MaxValue}) if(size<all || size==1 || size==int.MaxValue) Fight(mod,spawn,surface,size,out all);
    }
    // A sound ship lies still, nobody at her pumps, her guns mounted through Ships' own calls. Each gunner fires one shot a
    // reload, a great gun if one is ready and bears, else a swivel. Training, elevation, powder and flight are Ships'.
    // The Kraken gets health to spare, so the fight goes on past the damage that puts one to flight: until she sinks.
    void Fight(SeaMonstersMod mod,BlockPos spawn,double surface,int gunners,out int all)
    {
        var ship=api.World.ClassRegistry.CreateEntity(api.World.GetEntityType(new AssetLocation("ships:"+settings.Ship))) as EntityShip;
        ship.Pos.SetPos(spawn.X,surface,spawn.Z); ship.Pos.Yaw=(float)(Math.PI/2); api.World.SpawnEntity(ship);
        var guns=ship.Def.Fixtures.Where(f=>f.Type=="gun").OrderBy(f=>f.Swivel).ToArray(); all=guns.Length;
        bool mounted=Mount(ship,guns,out string how);
        if(gunners==1) Check(all>0 && mounted,$"{ship.Def.Code} takes {guns.Count(g=>!g.Swivel)} bronze guns and {guns.Count(g=>g.Swivel)} swivel guns on empty places: {how}");
        gunners=Math.Min(gunners,all);
        foreach(var gun in guns) ship.OpenGunPort(gun,true);
        bool spawned=mod.TrySpawn(spawn.X-55,spawn.Z,0,out var kraken,out string error,ignorePopulationLimits:true);
        if(!spawned) { Check(false,"a sound Kraken for the fight: "+error); return; }
        const float spare=100000,step=.05f;
        // Roaming caps its health again, so it hunts her from the start, and the fight stops as she goes down.
        kraken.HuntShip(ship); kraken.Brain.Health+=spare; float full=kraken.Brain.Health, flight=mod.Config.KrakenHealth*(1-mod.Config.FleeHealthFraction);
        var shots=api.ModLoader.GetModSystem<HansaMod>().Shots;
        var powder=new ItemSlot[]{new DummySlot(new ItemStack(api.World.GetItem(new AssetLocation("game:blastingpowder")),1000))};
        var ready=guns.ToDictionary(g=>g,_=>0.0); var gunner=new double[gunners];
        int great=0,light=0,hits=0,grabs=0; double time=0,first=-1,won=-1; string refused=null, state=""; var phase=kraken.Brain.Phase; var log=new System.Text.StringBuilder();
        string Now() => $"{full-kraken.Brain.Health:0} damage, {HullParts(ship,ship.Def.DamageParts.D.Holed)} holed, water {ship.Water:0}";
        for(;time<600 && refused==null && !ship.GoneDown;time+=step)
        {
            ship.OnGameTick(step); if(ship.GoneDown) break;
            kraken.OnGameTick(step);
            for(int i=0;i<gunners && refused==null;i++)
            {
                if(time<gunner[i]) continue;
                var idle=guns.Where(g=>time>=ready[g]).ToArray();
                if((Bearing(ship,idle.Where(g=>!g.Swivel),kraken,surface)??Bearing(ship,idle.Where(g=>g.Swivel),kraken,surface)) is not {} aim) break;
                // The loop runs faster than the clock Ships reloads by; the reload has passed in the loop's own time.
                ship.Gun(aim.Gun.Code).FiredMs=long.MinValue/4;
                ship.SetGunLay(aim.Gun,aim.Lay);
                refused=ship.FireGun(aim.Gun,null,null,ammunition:powder);
                gunner[i]=ready[aim.Gun]=time+(aim.Gun.Reload>0?aim.Gun.Reload:ship.Def.Cannon.Cooldown);
                if(first<0) first=time;
                if(aim.Gun.Swivel) light++; else great++;
            }
            float health=kraken.Brain.Health;
            shots.Tick(step);
            if(kraken.Brain.Health<health) hits++;
            if(won<0 && full-kraken.Brain.Health>=flight) { won=time; state=Now(); }
            if(kraken.Brain.Phase==phase) continue;
            phase=kraken.Brain.Phase; if(phase==KrakenPhase.Grab) grabs++;
            log.Append($"{time:0}s {phase} ({Now()}); ");
        }
        float dealt=full-kraken.Brain.Health;
        api.Logger.Notification("KRAKENTEST FIGHT {0}, {1} of {2} guns served: {3}. First shot {4:0} s, {5} great and {6} swivel shots, {7} volleys hit, {8} grabs. {9} at {10:0} s: {11}. Flight takes {12:0} damage; this fight ends even at Kraken health {13:0}, or {14:0.00} times the damage a ball does. {15}",
            ship.Def.Code,gunners,all,won<0?"LOSES":$"WINS at {won:0} s ({state})",first,great,light,hits,grabs,ship.GoneDown?"She sinks":"Still afloat",time,Now(),flight,
            dealt/(1-mod.Config.FleeHealthFraction),flight/Math.Max(1,dealt),log);
        Check(refused==null && hits>0,$"{gunners} of her {all} guns fire and hit the Kraken {refused}");
        kraken.Die(EnumDespawnReason.Removed); ship.Die(EnumDespawnReason.Removed);
    }
    // A ship made without a charter comes armed: her guns are taken out first, so that they go onto empty places.
    static bool Mount(EntityShip ship,FixtureDef[] guns,out string how)
    {
        var steps=new System.Collections.Generic.List<string>(); int armed=guns.Count(g=>!ship.GunAbsent(g));
        foreach(var gun in guns)
        {
            var place=ship.GunPlaceOf(gun); string shut=gun.Lid==null?null:"ships:gun-housed";
            var block=ship.World.GetBlock(new AssetLocation(gun.Swivel?"ships:verso-iron":"ships:gun-bronze-north"));
            if(!EntityShip.GunFits(place,block)) { steps.Add($"{gun.Code}: {block?.Code} doesn't fit"); continue; }
            string taken=ship.GunAbsent(gun)?null:ship.TakeGun(place), empty=ship.FireGun(gun,null,null), put=ship.MountGun(place,false);
            string housed=gun.Lid==null?null:ship.FireGun(gun,null,null);
            if(taken!=null || empty!="ships:gunplace-no-gun" || put!=null || housed!=shut) steps.Add($"{gun.Code}: take {taken}, fire empty {empty}, mount {put}, fire housed {housed}");
        }
        how=$"she came with {armed}, taken out first; "+(steps.Count==0 ? "each refuses to fire while empty, and a mounted gun while its port is shut" : string.Join("; ",steps));
        return steps.Count==0;
    }
    // The gun and lay whose ball, falling on the way, passes nearest the part of the Kraken that shows; none if it misses widely.
    static (FixtureDef Gun,GunLay Lay)? Bearing(EntityShip ship,System.Collections.Generic.IEnumerable<FixtureDef> guns,EntityKraken kraken,double surface)
    {
        var target=KrakenGrip.BodyPoint(kraken,new Vec3d(0,3.5,0),kraken.GripTurn);
        target.Y=Math.Max(target.Y,surface+1.5);
        (FixtureDef,GunLay)? best=null; double nearest=2;
        foreach(var gun in guns)
        {
            GunLaying.Limits(gun,out float left,out float right,out float down,out float up);
            for(float train=left;train<=right;train+=2)
            for(float elevation=down;elevation<=up;elevation+=2)
            {
                var lay=GunLaying.Clamp(gun,new GunLay(train,elevation),false);
                ship.GunMuzzle(gun,lay,out var at,out var dir);
                var way=target.SubCopy(at); double along=way.X*dir.X+way.Y*dir.Y+way.Z*dir.Z;
                if(along<0 || along>50) continue;
                double seconds=along/ship.Def.Cannon.MuzzleVelocity;
                double miss=at.AddCopy(dir.X*along,dir.Y*along-4.9*seconds*seconds,dir.Z*along).DistanceTo(target);
                if(miss<nearest) { nearest=miss; best=(gun,lay); }
            }
        }
        return best;
    }
    // Hull parts hurt at least this much (0: hurt at all).
    static int HullParts(EntityShip ship,double least) => ship.Def.DamageParts.Parts.Count(p=>p.Kind==DamageKind.Hull
        && ship.PartDamage.Hurt[p.Index]>0 && ship.PartDamage.Hurt[p.Index]>=least);
    // The real commands, called as a player looking across the pool would call them.
    void Commands(SeaMonstersMod mod,Vec3d at)
    {
        var caller=DispatchProxy.Create<IPlayer,PlayerStub>();
        var body=new EntityPlayer(); body.Pos.SetPos(at); body.Pos.Yaw=(float)(Math.PI/2);
        ((PlayerStub)(object)caller).Body=body;
        TextCommandResult Call(string line)
        {
            TextCommandResult answer=null;
            api.ChatCommands.ExecuteUnparsed(line,new TextCommandCallingArgs { Caller=Caller.FromPlayer(caller,0,new[]{"*"}) },r=>answer=r);
            return answer;
        }
        var known=mod.Loaded.Keys.ToHashSet();
        var made=Call("/seamonsters spawn");
        var fresh=mod.Loaded.Values.Where(k=>!known.Contains(k.EntityId)).ToArray();
        Check(made?.Status==EnumCommandStatus.Success && fresh.Length==1 && Math.Abs(fresh[0].Pos.X-at.X-100)<5,"/seamonsters spawn puts one Kraken ahead of the caller: "+made?.StatusMessage);
        var status=Call("/seamonsters status");
        Check(status?.Status==EnumCommandStatus.Success && fresh.All(k=>status.StatusMessage.Contains("Kraken "+k.EntityId+":")),"/seamonsters status lists it: "+status?.StatusMessage?.Replace('\n',';'));
        foreach(var k in fresh) k.Die(EnumDespawnReason.Removed);
    }
    public class PlayerStub : DispatchProxy
    {
        public EntityPlayer Body;
        protected override object Invoke(MethodInfo method,object[] args) => method.Name=="get_Entity" ? Body
            : method.ReturnType.IsValueType && method.ReturnType!=typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
    }
    void Finish()
    {
        api.Logger.Notification("KRAKENTEST RESULT {0} checks, {1} failures",checks,failures);
        api.Event.RegisterCallback(_=>api.Server.ShutDown(),1000);
    }
}
