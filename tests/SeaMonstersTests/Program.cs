using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Hansa;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SeaMonsters;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

static class Program
{
    static int checks, failures;
    static void Check(bool condition, string description)
    {
        checks++;
        Console.WriteLine($"{(condition ? "PASS" : "FAIL")} {description}");
        if (!condition) failures++;
    }

    static void Step(Encounter brain, double seconds, MonsterConfig cfg, bool target = true, bool reach = false)
    {
        for (int i = 0; i < (int)Math.Round(seconds * 20); i++) brain.Tick(.05, target, reach, cfg);
    }

    static int Main()
    {
        try { return Run(); }
        catch (Exception e) { Console.WriteLine("FAIL test runner: " + e); return 1; }
    }

    static int Run()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var cfg = new MonsterConfig(); cfg.Normalize();
        Check(cfg.MaxKrakenPerOcean==1 && cfg.MaxKrakenWorldwide==6 && cfg.MinimumKrakenSeparation==32768
            && cfg.SpawnIntervalSeconds==300 && cfg.AutomaticSpawnChance==.01 && cfg.RespawnDelayHours==720,
            "defaults make Krakens rare: one per sea, wide saved-monster spacing, rare server-wide opportunities and long replacement delay");
        var legacy=JsonConvert.DeserializeObject<MonsterConfig>("{\"MaxKrakenPerOcean\":2,\"MaxKrakenWorldwide\":24,\"SpawnIntervalSeconds\":30,\"RespawnDelayHours\":24}");
        legacy.Normalize();
        bool upgraded=legacy.MaxKrakenPerOcean==1 && legacy.MaxKrakenWorldwide==6 && legacy.SpawnIntervalSeconds==300 && legacy.RespawnDelayHours==720;
        legacy.MaxKrakenPerOcean=2; legacy.SpawnIntervalSeconds=30; legacy.Normalize();
        Check(upgraded && legacy.RarityConfigVersion==1 && legacy.MaxKrakenPerOcean==2 && legacy.SpawnIntervalSeconds==30,
            "old default configs upgrade once; later explicit settings remain intact");
        var custom=new MonsterConfig { MaxKrakenPerOcean=3,MaxKrakenWorldwide=12,SpawnIntervalSeconds=90,RespawnDelayHours=48 };
        custom.Normalize();
        Check(custom.MaxKrakenPerOcean==3 && custom.MaxKrakenWorldwide==12 && custom.SpawnIntervalSeconds==90 && custom.RespawnDelayHours==48,
            "rarity migration preserves non-default custom population and replacement settings");
        var spawnClock=new AutomaticSpawnClock(); int sampled=0;
        double Roll() { sampled++; return .001; }
        bool clockWaits=spawnClock.Tick(299,1,cfg,Roll)==AutomaticSpawnPass.None && sampled==0;
        bool clockPass=spawnClock.Tick(1,1,cfg,Roll)==AutomaticSpawnPass.Spawn && sampled==1;
        bool emptyPass=spawnClock.Tick(300,0,cfg,Roll)==AutomaticSpawnPass.None && sampled==1;
        Check(clockWaits && clockPass && emptyPass,"natural spawning waits the full interval, rolls once and does not populate without players");
        var soloClock=new AutomaticSpawnClock(); var groupClock=new AutomaticSpawnClock();
        int soloRolls=0,groupRolls=0,soloSpawns=0,groupSpawns=0; bool equalPasses=true;
        foreach(double roll in new[]{.8,.05,.005,.5,.9,.02,.7,.008,.6,.04})
        {
            var solo=soloClock.Tick(300,1,cfg,()=>{soloRolls++;return roll;});
            var group=groupClock.Tick(300,20,cfg,()=>{groupRolls++;return roll;});
            equalPasses &= solo==group;
            if(solo==AutomaticSpawnPass.Spawn) soloSpawns++;
            if(group==AutomaticSpawnPass.Spawn) groupSpawns++;
        }
        Check(equalPasses && soloRolls==10 && groupRolls==10 && soloSpawns==2 && groupSpawns==2,
            "twenty players receive the same rare server-wide opportunities as one player, without multiplying spawn rolls");
        Check((int)KrakenPhase.Dead == 7 && (int)KrakenPhase.Chase == 8, "new chase phase preserves saved encounter IDs");
        var brain = new Encounter { Health = cfg.KrakenHealth }; brain.Enter(KrakenPhase.Chase);
        Step(brain, 80, cfg);
        Check(brain.Phase == KrakenPhase.Chase && brain.CircleRadians == 0, "distant pursuit cannot consume the warning or count as circling");
        brain.Tick(.05, true, false, cfg, caughtShip: true);
        Check(brain.Phase == KrakenPhase.Circle, "catching the ship starts its warning circle");
        Step(brain, cfg.WarningSeconds - .5, cfg);
        Check(brain.Phase == KrakenPhase.Circle && brain.Crushes == 0, "warning phase cannot hurt the ship");
        Step(brain, 1, cfg);
        Check(brain.Phase == KrakenPhase.Circle, "warning timer alone cannot skip actual laps");
        for (int i=0;i<63;i++) brain.RecordOrbit(i*.1,(i+1)*.1,1);
        brain.Tick(.05,true,false,cfg);
        Check(brain.Phase == KrakenPhase.Circle, "one lap is insufficient for a calm Kraken");
        for (int i=63;i<126;i++) brain.RecordOrbit(i*.1,(i+1)*.1,1);
        brain.Tick(.05,true,false,cfg);
        Check(brain.Phase == KrakenPhase.Approach, "two physical laps and the warning timer precede approach");
        Step(brain, .1, cfg, reach: true);
        Check(brain.Phase == KrakenPhase.Windup && brain.Crushes == 0, "grabbing has a visible windup");
        Step(brain, cfg.GrabWindupSeconds + .1, cfg, reach: true);
        Check(brain.Phase == KrakenPhase.Grab, "windup transitions into the grab");
        Step(brain, cfg.CrushIntervalSeconds + .1, cfg, reach: true);
        Check(brain.Crushes == 1, "grab crushes only at the configured interval");
        brain.Hurt(cfg.CannonDamage, true, cfg);
        Check(brain.Phase == KrakenPhase.Grab, "one cannon hit does not release the grab");
        brain.Hurt(cfg.CannonDamage, true, cfg);
        Check(brain.Phase == KrakenPhase.Recover, "two cannon hits force the Kraken to release");
        brain.Enter(KrakenPhase.Grab); Step(brain, .1, cfg, target: false, reach: true);
        Check(brain.Phase == KrakenPhase.Roam && brain.CooldownSeconds > 0, "lost or shallow-water ships are released");
        var gun = new Encounter { Health = cfg.KrakenHealth };
        for (int i = 0; i < 6; i++) gun.Hurt(cfg.CannonDamage, true, cfg);
        Check(gun.Phase != KrakenPhase.Flee && gun.Health > 0, "six typical shots do not instantly kill or scare away a healthy Kraken");
        gun.Hurt(cfg.CannonDamage, true, cfg);
        Check(gun.Phase == KrakenPhase.Flee, "seven typical shots drive it away");
        gun.Hurt(cfg.CannonDamage, true, cfg); gun.Hurt(cfg.CannonDamage, true, cfg);
        Check(gun.Phase == KrakenPhase.Dead, "continued cannon fire can kill it");
        var sword = new Encounter { Health = cfg.KrakenHealth }; sword.Hurt(10, false, cfg);
        Check(Math.Abs(sword.Health - 898) < .01, "ordinary weapons deal much less damage");
        Check(sword.Enraged && sword.AngerSeconds == cfg.AggressionSeconds && sword.CooldownSeconds == 0, "dealt damage provokes sustained aggression and cancels encounter cooldown");
        sword.Enter(KrakenPhase.Circle);
        for(int i=0;i<63;i++) sword.RecordOrbit(i*.1,(i+1)*.1,1);
        Step(sword,cfg.WarningSeconds*cfg.EnragedWarningMultiplier+.1,cfg);
        Check(sword.Phase == KrakenPhase.Approach, "enraged Kraken attacks after one lap and a shorter warning");
        var orbit = new Encounter(); orbit.Enter(KrakenPhase.Circle); orbit.RecordOrbit(3.1,-3.1,1);
        Check(orbit.CircleRadians > 0 && orbit.CircleRadians < .1, "lap tracking handles the angular wrap without inventing a full turn");
        var oversized = new Encounter { Health = cfg.KrakenHealth }; oversized.Hurt(100000, true, cfg);
        Check(oversized.Health == cfg.KrakenHealth - cfg.MaximumCannonDamage, "large guns cannot one-shot a healthy Kraken");
        var finite = new MonsterConfig { WarningSeconds = double.NaN, CannonDamage = float.PositiveInfinity }; finite.Normalize();
        Check(double.IsFinite(finite.WarningSeconds) && float.IsFinite(finite.CannonDamage), "invalid numeric config values are normalized");

        var scarcity=new Population(); string seaA=scarcity.AddCell(0,0,100,0),seaB=scarcity.AddCell(16000,0,100,0);
        scarcity.Monsters[10]=new MonsterRecord { EntityId=10,Ocean=seaA,X=0,Z=0,Dimension=0 };
        scarcity=JsonConvert.DeserializeObject<Population>(JsonConvert.SerializeObject(scarcity));
        Check(!scarcity.CanSpawn(seaA,0,cfg) && scarcity.Count(seaA)==1,"one saved Kraken fills the entire discovered sea population");
        Check(scarcity.CanSpawn(seaB,0,cfg) && !scarcity.HasSpace(16000,0,0,cfg)
            && scarcity.HasSpace(32768,0,0,cfg) && scarcity.HasSpace(0,0,1,cfg),
            "saved unloaded Krakens prevent duplicates in nearby unconnected ocean discoveries; distant seas and other dimensions remain eligible");
        var populationCfg=new MonsterConfig { RarityConfigVersion=1,MaxKrakenPerOcean=2,RespawnDelayHours=24 };
        populationCfg.Normalize();
        var population = new Population();
        string a = population.AddCell(-1, -1, 100, 0), b = population.AddCell(64, 64, 100, 0);
        Check(a == "0:-1:-1", "population cells handle negative coordinates correctly");
        population.Monsters[21] = new MonsterRecord { EntityId = 21, Ocean = a };
        population.Monsters[22] = new MonsterRecord { EntityId = 22, Ocean = b };
        population.Merge(a, b);
        Check(population.Count(a) == 2 && !population.CanSpawn(b, 0, populationCfg), "connected seas share one population cap");
        population = JsonConvert.DeserializeObject<Population>(JsonConvert.SerializeObject(population));
        Check(population.Count(a) == 2 && !population.CanSpawn(a, 0, populationCfg), "unloaded monsters still reserve their slots after a save/reload");
        population.Remove(21, 10, populationCfg);
        Check(!population.CanSpawn(a, 10, populationCfg) && population.CanSpawn(a, 34, populationCfg), "death releases a slot after the respawn delay");
        populationCfg.OceanPopulationOverrides[b] = 0;
        Check(!population.CanSpawn(a, 100, populationCfg), "per-ocean overrides remain valid after oceans merge");
        populationCfg.OceanPopulationOverrides.Clear(); populationCfg.MaxKrakenWorldwide = 1;
        Check(!population.CanSpawn("new-ocean", 100, populationCfg), "global limit includes all saved monsters");

        var shape = JObject.Parse(File.ReadAllText(Path.Combine(root,"assets/seamonsters/shapes/entity/kraken.json")));
        var names = new HashSet<string>();
        // Keep output compact; the aggregate check below covers every name and animation target.
        void Gather(JToken e) { if (!names.Add(e["name"].Value<string>())) failures++; foreach (var child in e["children"] ?? new JArray()) Gather(child); }
        Gather(shape["elements"][0]);
        Check(names.Count == 2063, "all 2063 model elements have unique names");
        var animated = new HashSet<string>(); bool validTargets = true;
        foreach (var animation in shape["animations"])
        foreach (var keyframe in animation["keyframes"])
        foreach (var p in ((JObject)keyframe["elements"]).Properties()) { validTargets &= names.Contains(p.Name); animated.Add(p.Name); }
        Check(validTargets && animated.Count <= 46, $"all animation targets exist, within the 46-joint budget ({animated.Count} joints)");
        Check(names.Count(n => n.Contains("-joint")) == 40 && names.Count(n => n.StartsWith("cup-")) == 240, "eight articulated arms with two rows of suckers");
        Check(shape["animations"].Any(x => x["code"].Value<string>() == "bite") && names.Contains("beak-upper") && names.Contains("beak-lower"), "separate animated upper and lower beak");
        var engineShape = JsonConvert.DeserializeObject<Shape>(shape.ToString());
        Check(engineShape.Elements.Length == 1 && engineShape.Animations.Length == 8, "the actual game API deserializes the model and all animations");
        double meshTop=double.MinValue; var tips=new List<ShapeElement>();
        void Bounds(ShapeElement element, float[] parent)
        {
            var matrix=Mat4f.Create(); Mat4f.Mul(matrix,parent,element.GetLocalTransformMatrix(0));
            if(element.Name.StartsWith("armtip-0-")) tips.Add(element);
            foreach(double vx in new[]{0.0,element.To[0]-element.From[0]}) foreach(double vy in new[]{0.0,element.To[1]-element.From[1]}) foreach(double vz in new[]{0.0,element.To[2]-element.From[2]})
                meshTop=Math.Max(meshTop,Mat4f.MulWithVec4(matrix,(float)vx/16,(float)vy/16,(float)vz/16,1)[1]);
            foreach(var child in element.Children??Array.Empty<ShapeElement>()) Bounds(child,matrix);
        }
        Bounds(engineShape.Elements[0],Mat4f.Create());
        var entityType=JObject.Parse(File.ReadAllText(Path.Combine(root,"assets/seamonsters/entities/kraken.json")));
        Check(KrakenGrip.BodyHeight>=meshTop && entityType["hitboxSize"]["y"].Value<double>()>=meshTop && entityType["collisionboxSize"]["y"].Value<double>()>=meshTop,
            $"movement bounds, hitbox and collision box reach the top of the mantle at y {meshTop:0.00}");
        Check(tips.Count==KrakenGeometry.TipSpans.Length && tips.Select((e,i)=>Math.Abs((e.To[2]-e.From[2])/16-KrakenGeometry.TipSpans[i])<1e-6
            && Math.Abs(Math.Abs(e.RotationY)-KrakenGeometry.TipCurls[i])<1e-6).All(x=>x),"the coil used for clearance and cannon hits matches the model's arm tips");
        int emissiveFaces=0; bool eyesOnly=true;
        void CheckEmission(ShapeElement element)
        {
            foreach(var face in element.FacesResolved ?? Array.Empty<ShapeElementFace>())
            {
                if(face==null) continue;
                bool iris=element.Name=="eye--1" || element.Name=="eye-1";
                bool skin=face.Texture=="#skin" || face.Texture=="skin";
                eyesOnly &= face.Glow==(iris ? 224 : skin ? KrakenRustGlow.SkinMarker : 0);
                if(face.Glow>KrakenRustGlow.SkinMarker) emissiveFaces++;
            }
            foreach(var child in element.Children ?? Array.Empty<ShapeElement>()) CheckEmission(child);
        }
        CheckEmission(engineShape.Elements[0]);
        Check(eyesOnly && emissiveFaces==12,$"native model loads steady amber irises, marked rust skin and dark pupils ({emissiveFaces} bright iris faces)");
        bool pulseBounded=true;
        for(int step=0;step<=800;step++)
        {
            float pulse=KrakenRustGlow.Strength(step*.01,0);
            pulseBounded &= pulse>=KrakenRustGlow.Minimum && pulse<=KrakenRustGlow.Maximum;
        }
        Check(pulseBounded && Math.Abs(KrakenRustGlow.Strength(0,0)-.12f)<.00001
            && Math.Abs(KrakenRustGlow.Strength(4,0)-.55f)<.00001
            && Math.Abs(KrakenRustGlow.Strength(8,0)-KrakenRustGlow.Strength(0,0))<.00001
            && KrakenRustGlow.Strength(4,0,false)==0,
            "rust breathes smoothly over eight seconds within a 12–55% range and stops on death");
        string gameShader=File.ReadAllText(Path.Combine(root,".dependencies/entityanimated.fsh"));
        string pulsedShader=KrakenRustGlow.Inject(gameShader);
        Check(pulsedShader!=null && pulsedShader.Contains("(renderFlags & 255) == 1")
            && pulsedShader.Contains("texColor.r - texColor.g")
            && pulsedShader.Contains("glowLevel + glow + seamonstersEmission")
            && pulsedShader.Contains("glowLevel+glow+seamonstersEmission")
            && pulsedShader.Contains("getUnderwaterMurkiness()")
            && KrakenRustGlow.Inject(pulsedShader)==pulsedShader && KrakenRustGlow.Inject("unrecognized shader")==null,
            "installed entity shader accepts one guarded orange-mask extension for opaque/OIT passes while retaining fog and underwater effects");
        File.WriteAllText(Path.Combine(root,"tools/art/pulse-entityshader-test.fsh"),pulsedShader);
        bool triplets=true;
        foreach(var animation in shape["animations"])
        foreach(var keyframe in animation["keyframes"])
        foreach(var p in ((JObject)keyframe["elements"]).Properties())
        foreach(string group in new[]{"rotation","offset"})
        {
            bool any="XYZ".Any(axis=>p.Value[group+axis]!=null);
            if(any) triplets &= "XYZ".All(axis=>p.Value[group+axis]!=null);
        }
        Check(triplets,"all animation channels have complete XYZ triplets for the game's interpolator");
        foreach(var element in engineShape.Elements) element.ResolveReferences();
        engineShape.InitForAnimations(null,"kraken");
        foreach(var animation in engineShape.Animations) animation.GenerateAllFrames(engineShape.Elements,engineShape.JointsById,new AssetLocation("seamonsters:kraken"));
        Check(engineShape.JointsById.Count==43 && engineShape.Animations.All(a=>a.PrevNextKeyFrameByFrame.Length==a.QuantityFrames),
            "game animation compiler builds every frame of all eight animations");
        var entity = new EntityKraken(); entity.Pos.SetPos(0,0,0);
        Check(entity.AlwaysActive && entity.SimulationRange >= 256, "loaded ocean creatures stay active outside the default simulation range");
        Check(KrakenGeometry.FirstHit(entity, new Vec3d(-20,3,0), new Vec3d(40,0,0)) < 1, "cannon swept collision hits the mantle");
        Check(KrakenGeometry.FirstHit(entity, new Vec3d(-20,9.5,0), new Vec3d(40,0,0)) < 1, "cannon swept collision hits the upper mantle swept back over the head");
        Check(KrakenGeometry.FirstHit(entity, new Vec3d(-30,20,0), new Vec3d(60,0,0)) == double.MaxValue, "cannon shots above the creature miss");
        Check(KrakenGeometry.FirstHit(entity, new Vec3d(-5,0,-9), new Vec3d(10,0,0)) < 1, "cannons can hit arms beyond the mantle");

        // The three patches must fit the Ships.dll built against, and one that does not fit must not stop the others.
        var harmony=new HarmonyLib.Harmony("seamonsters.test");
        var patchLog=System.Reflection.DispatchProxy.Create<ILogger,CountingLogger>(); var patchCount=(CountingLogger)(object)patchLog;
        Check(CannonIntegration.PatchShips(harmony,patchLog)==CannonIntegration.ShipsPatches && patchCount.Errors==0,"all patches on Ships fit this Ships.dll");
        bool missing=CannonIntegration.TryPatch(harmony,patchLog,typeof(CannonShots),"RenamedStrike",nameof(CannonIntegration.BeforeStrike),null,"test");
        bool changed=CannonIntegration.TryPatch(harmony,patchLog,typeof(Ballistics),nameof(Ballistics.Energy),nameof(CannonIntegration.BeforeStrike),null,"test");
        Check(!missing && !changed && patchCount.Errors==2,"a renamed or changed Ships member is logged as an error and does not throw");
        harmony.UnpatchAll("seamonsters.test");
        var cannon = new CannonDef();
        var standardBall = new CannonShots.Ball { D=cannon, Mass=cannon.ShotMass };
        var swivelBall = new CannonShots.Ball { D=cannon, Mass=SwivelGun.ShotKg };
        double fullEnergy=Ballistics.Energy(cannon,standardBall.Mass,cannon.MuzzleVelocity);
        double swivelEnergy=Ballistics.Energy(cannon,swivelBall.Mass,cannon.MuzzleVelocity);
        Check(Math.Abs(CannonIntegration.HitDamage(standardBall,fullEnergy,cfg)-cfg.CannonDamage)<.01
            && CannonIntegration.HitDamage(swivelBall,swivelEnergy,cfg)<cfg.CannonDamage*.12
            && CannonIntegration.HitDamage(swivelBall,swivelEnergy,cfg)>0,
            "Hansa's light swivel mass deals proportionally less damage than a full-energy cannonball");
        Check(Math.Abs(CannonIntegration.HitDamage(standardBall,fullEnergy*.25,cfg)-cfg.CannonDamage*.25)<.01
            && CannonIntegration.HitDamage(standardBall,0,cfg)==0
            && CannonIntegration.HitDamage(standardBall,fullEnergy*100,cfg)<=cfg.MaximumCannonDamage,
            "impact energy preserves reduced/underwater hits, spent shots and the maximum damage cap");

        string caravelPath = Path.Combine(root,".dependencies/ships-caravel.json");
        var def = JsonConvert.DeserializeObject<ShipDefinition>(File.ReadAllText(caravelPath)); def.Init();
        Check(def.Code=="caravel" && def.Hull?.Count>0 && def.DamageParts.Parts.Any(p=>p.Slot>=0),
            "offline fixture is Hansa's built caravel with real hull slots and damage parts");
        var deckShip = new EntityShip { Def=def }; deckShip.Pos.SetPos(100,100,100); deckShip.Pos.Yaw=.7f;
        var deckPlayer = new EntityPlayer();
        deckShip.LocalToWorld(3,def.DeckY,0,out double px,out double py,out double pz);
        deckPlayer.Pos.SetPos(px,py,pz);
        Check(deckPlayer.MountedOn == null && ShipCrew.IsAboard(deckShip,deckPlayer), "an unmounted player standing on deck counts as crew without the wheel");
        deckShip.LocalToWorld(0,def.KeelY+2,0,out px,out py,out pz); deckPlayer.Pos.SetPos(px,py,pz);
        Check(ShipCrew.IsAboard(deckShip,deckPlayer), "a player below deck also counts as crew");
        deckShip.LocalToWorld(def.Grid.OX+1,def.DeckY,0,out px,out py,out pz); deckPlayer.Pos.SetPos(px,py,pz);
        Check(ShipCrew.IsAboard(deckShip,deckPlayer),"the caravel's offset stern remains aboard beyond a symmetric half-length box");
        deckPlayer.Pos.X+=100;
        Check(!ShipCrew.IsAboard(deckShip,deckPlayer), "a nearby player outside the ship does not count as aboard");
        var gripMonster=new EntityKraken { GripTurn=1,GripClosure=1 };
        gripMonster.Pos.Dimension=deckShip.Pos.Dimension;
        gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,1);
        gripMonster.Pos.SetPos(deckShip.Pos.XYZ.AddCopy(0,-4.8,0));
        Check(KrakenGrip.BodyBlocked(gripMonster,deckShip,gripMonster.Pos.XYZ,0), "actual Hansa grid and dry hold reject the old body-through-hull position");
        deckShip.LocalToWorld(def.WaterClip?.WaterlineCentre??0,KrakenGrip.Keel(def)+1-9.5,0,out double underX,out double underY,out double underZ);
        Check(KrakenGrip.BodyBlocked(gripMonster,deckShip,new Vec3d(underX,underY,underZ),0), "a level body under the keel is blocked when its swept-back mantle would reach the hull");
        gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip));
        Check(!KrakenGrip.BodyBlocked(gripMonster,deckShip,gripMonster.Pos.XYZ,1), "90-degree mantle stops beside the broadside at the waterline");
        bool diveClear=true;
        for(int i=0;i<=40;i++)
        {
            double turn=i/40.0; gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip,turn));
            diveClear &= !KrakenGrip.BodyBlocked(gripMonster,deckShip,gripMonster.Pos.XYZ,turn);
        }
        Check(diveClear,"all intermediate 90-degree side turn poses have body clearance against the real hull");
        gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip));
        bool armsClear=true; int collidedArm=-1,collidedJoint=-1; double collidedClosure=0;
        for(int tick=0;tick<=40;tick++)
        for(int arm=0;arm<8;arm++)
        {
            var points=KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,tick/40.0,tick*.1);
            for(int joint=0;joint<5;joint++)
                if(KrakenGrip.SegmentBlocked(deckShip,points[joint],points[joint+1],KrakenGrip.ArmRadius(joint)))
                { armsClear=false; collidedArm=arm; collidedJoint=joint; collidedClosure=tick/40.0; }
        }
        Check(armsClear,$"all eight tentacles clear the hull throughout the U-shaped wrapping motion (last overlap {collidedArm}/{collidedJoint}, closure {collidedClosure})");
        if(!armsClear)
        {
            var points=KrakenGrip.ArmPoints(gripMonster,deckShip,collidedArm,1,collidedClosure,0);
            var diagStart=deckShip.WorldToLocal(points[collidedJoint].X,points[collidedJoint].Y,points[collidedJoint].Z);
            var diagEnd=deckShip.WorldToLocal(points[collidedJoint+1].X,points[collidedJoint+1].Y,points[collidedJoint+1].Z);
            Console.WriteLine($"Overlap local segment {diagStart} -> {diagEnd}, radius {KrakenGrip.ArmRadius(collidedJoint)}");
            double highest=def.KeelY;
            for(int j=0;j<def.Grid.NY;j++) for(int k=0;k<def.Grid.NZ;k++)
                if(def.Grid.Solid(def.Grid.CellX(diagStart.X),j,k)) highest=def.Grid.OY+(j+1)*def.Grid.V;
            Console.WriteLine($"Highest solid at that frame {highest}, deck {def.DeckY}");
            bool printed=false;
            for(int step=0;step<=100 && !printed;step++)
            {
                var p=diagStart.AddCopy((diagEnd.X-diagStart.X)*step/100,(diagEnd.Y-diagStart.Y)*step/100,(diagEnd.Z-diagStart.Z)*step/100);
                double radius=KrakenGrip.ArmRadius(collidedJoint); var g=def.Grid;
                for(int i=g.CellX(p.X-radius);i<=g.CellX(p.X+radius) && !printed;i++)
                for(int j=g.CellY(p.Y-radius);j<=g.CellY(p.Y+radius) && !printed;j++)
                for(int k=g.CellZ(p.Z-radius);k<=g.CellZ(p.Z+radius) && !printed;k++)
                    if(g.Solid(i,j,k)) { Console.WriteLine($"First obstacle {g.OX+i*g.V}, {g.OY+j*g.V}, {g.OZ+k*g.V}"); printed=true; }
            }
        }
        int upper=0,lower=0,sideGrips=0; bool tipsOutside=true;
        for(int arm=0;arm<8;arm++)
        {
            var points=KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,1,0);
            var tip=deckShip.WorldToLocal(points[5].X,points[5].Y,points[5].Z);
            var crossing=deckShip.WorldToLocal(points[3].X,points[3].Y,points[3].Z);
            if(tip.Z>KrakenGrip.HalfWidth(def)) sideGrips++;
            else if(crossing.Y>def.DeckY) upper++; else if(crossing.Y<KrakenGrip.Keel(def)) lower++;
            tipsOutside &= Math.Abs(tip.Z)>KrakenGrip.HalfWidth(def);
        }
        Check(upper>=2 && lower==4 && upper+lower+sideGrips==8 && tipsOutside,"all arms grip the waist above, beneath or on the hull side instead of crowding a deck gap");
        if(upper+lower+sideGrips!=8 || !tipsOutside)
            for(int arm=0;arm<8;arm++) Console.WriteLine($"Arm {arm}: "+string.Join(" -> ",KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,1,0).Select(p=>deckShip.WorldToLocal(p.X,p.Y,p.Z).ToString())));
        var mouth=KrakenGrip.BodyPoint(gripMonster,new Vec3d(0,-1.35,0),1);
        var mouthLocal=deckShip.WorldToLocal(mouth.X,mouth.Y,mouth.Z);
        var bodyLocal=deckShip.WorldToLocal(gripMonster.Pos.X,gripMonster.Pos.Y,gripMonster.Pos.Z);
        Check(mouthLocal.Z<bodyLocal.Z && mouthLocal.Z>KrakenGrip.HalfWidth(def),"beak faces the broadside without entering the hull");
        deckShip.LocalToWorld(def.WaterClip?.WaterlineCentre??0,def.DeckY+1,KrakenGrip.HalfWidth(def)+.1,out double gunX,out double gunY,out double gunZ);
        var broadsideRay=deckShip.LocalDirToWorld(0,0,30);
        Check(KrakenGeometry.FirstHit(gripMonster,new Vec3d(gunX,gunY,gunZ),broadsideRay)<1,"a level broadside cannon ray at deck height hits the exposed grabbing mantle");
        bool mirroredWrap=true;
        gripMonster.GripSide=-1; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,-1);
        gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip,1,-1));
        int mirroredUpper=0,mirroredLower=0,mirroredSide=0;
        for(int tick=0;tick<=40;tick++) for(int arm=0;arm<8;arm++)
        {
            var points=KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,tick/40.0,tick*.1);
            for(int joint=0;joint<5;joint++) mirroredWrap &= !KrakenGrip.SegmentBlocked(deckShip,points[joint],points[joint+1],KrakenGrip.ArmRadius(joint));
            if(tick==40)
            {
                var crossing=deckShip.WorldToLocal(points[3].X,points[3].Y,points[3].Z);
                double tipZ=deckShip.WorldToLocal(points[5].X,points[5].Y,points[5].Z).Z;
                if(tipZ<-KrakenGrip.HalfWidth(def)) mirroredSide++;
                else if(crossing.Y>def.DeckY) mirroredUpper++; else if(crossing.Y<KrakenGrip.Keel(def)) mirroredLower++;
                mirroredWrap &= Math.Abs(tipZ)>KrakenGrip.HalfWidth(def);
            }
        }
        Check(mirroredWrap && mirroredUpper>=2 && mirroredLower==4 && mirroredUpper+mirroredLower+mirroredSide==8,"opposite broadside mirrors the complete eight-arm grip without hull crossings");
        bool spaced=true;
        foreach(int side in new[]{-1,1})
        {
            gripMonster.GripSide=side; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,side);
            gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip,1,side));
            foreach(var group in new[]{new[]{2,3,4,5},new[]{0,1,6,7}})
            {
                var lanes=group.Select(a=>KrakenGrip.ArmPoints(gripMonster,deckShip,a,1,1,0)[2])
                    .Select(p=>deckShip.WorldToLocal(p.X,p.Y,p.Z).X).OrderBy(x=>x).ToArray();
                for(int i=1;i<4;i++) spaced &= lanes[i]-lanes[i-1]>3.8;
                spaced &= lanes[0]<(def.WaterClip?.WaterlineCentre??0)-5 && lanes[3]>(def.WaterClip?.WaterlineCentre??0)+5;
            }
        }
        Check(spaced,"upper and lower arms keep separate lanes spanning both ends of the waist on either broadside");
        gripMonster.GripSide=1; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,1);
        gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip));
        var heldBody=gripMonster.Pos.XYZ.Clone();
        // The caravel's stored collision grid ends just above her quarterdeck.
        // Grow the fixture grid so the tall test obstruction isn't silently clipped.
        int tallNY=(int)Math.Ceiling((def.DeckY+17-def.Grid.OY)/def.Grid.V);
        var changedGrid=new VoxelGrid(def.Grid.OX,def.Grid.OY,def.Grid.OZ,def.Grid.NX,tallNY,def.Grid.NZ,
            def.Grid.V);
        for(int i=0;i<def.Grid.NX;i++) for(int j=0;j<def.Grid.NY;j++) for(int k=0;k<def.Grid.NZ;k++)
            if(def.Grid.Solid(i,j,k)) changedGrid.Fill(new[]{def.Grid.OX+i*def.Grid.V,def.Grid.OY+j*def.Grid.V,def.Grid.OZ+k*def.Grid.V,
                def.Grid.OX+(i+1)*def.Grid.V,def.Grid.OY+(j+1)*def.Grid.V,def.Grid.OZ+(k+1)*def.Grid.V});
        deckShip.Grid=changedGrid;
        double middle=def.WaterClip?.WaterlineCentre??0,half=KrakenGrip.HalfWidth(def);
        changedGrid.Fill(new[]{middle-10,def.DeckY+1,-half,middle+10,def.DeckY+16,half});
        bool futureDeckClear=true;
        for(int tick=0;tick<=40;tick++) for(int arm=2;arm<=5;arm++)
        {
            var points=KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,tick/40.0,tick*.1);
            for(int joint=0;joint<5;joint++) futureDeckClear &= !KrakenGrip.SegmentBlocked(deckShip,points[joint],points[joint+1],KrakenGrip.ArmRadius(joint));
            if(tick==40) futureDeckClear &= deckShip.WorldToLocal(points[5].X,points[5].Y,points[5].Z).Z>half;
        }
        deckShip.Grid=def.Grid.Clone();
        int restoredCrossings=Enumerable.Range(2,4).Count(a=>{
            var p=KrakenGrip.ArmPoints(gripMonster,deckShip,a,1,1,0)[5]; return deckShip.WorldToLocal(p.X,p.Y,p.Z).Z<-half;
        });
        Check(futureDeckClear && restoredCrossings>=2 && gripMonster.Pos.XYZ.DistanceTo(heldBody)<.001,
            "changed deck structures redirect arms to hull sides without moving the mantle; removing obstacles restores deck grips");
        deckShip.Grid=null;
        bool tiltedClear=true;
        foreach(int side in new[]{-1,1})
        foreach(float yaw in new[]{-1.3f,0,.7f,2.9f})
        {
            deckShip.Pos.Yaw=yaw; deckShip.Pitch=.04f; deckShip.Roll=.08f;
            gripMonster.GripSide=side;
            gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,side); gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip,1,side));
            tiltedClear &= !KrakenGrip.BodyBlocked(gripMonster,deckShip,gripMonster.Pos.XYZ,1);
            for(int arm=0;arm<8;arm++)
            {
                var points=KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,1,1);
                for(int joint=0;joint<5;joint++) tiltedClear &= !KrakenGrip.SegmentBlocked(deckShip,points[joint],points[joint+1],KrakenGrip.ArmRadius(joint));
            }
        }
        Check(tiltedClear,"side grip stays outside a pitching/rolling hull on either broadside at multiple headings");
        deckShip.Pitch=0; deckShip.Roll=0; deckShip.Pos.Yaw=.7f;
        gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,1); gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip));
        var animator=new ClientAnimator(()=>1,engineShape.Animations,engineShape.Elements,engineShape.JointsById,_=>{},(_,_)=>{});
        animator.OnFrame(new Dictionary<string,AnimationMetaData> { ["grab"]=new() { Code="grab",Animation="grab",AnimationSpeed=.6f,Weight=1 } },.05f);
        KrakenRig.Apply(gripMonster,animator,deckShip,1,1,0);
        bool rigMatches=true;
        for(int arm=0;arm<8;arm++)
        {
            var points=KrakenGrip.ArmPoints(gripMonster,deckShip,arm,1,1,0);
            for(int joint=0;joint<5;joint++)
            {
                var e=animator.GetPosebyName($"arm{arm}-joint{joint}").ForElement;
                var rest=Mat4f.Create();
                foreach(var parent in e.GetParentPath()) Mat4f.Mul(rest,rest,parent.GetLocalTransformMatrix(0));
                Mat4f.Mul(rest,rest,e.GetLocalTransformMatrix(0));
                var skin=new float[16]; Array.Copy(animator.Matrices,e.JointId*16,skin,0,16);
                var matrix=Mat4f.Create(); Mat4f.Mul(matrix,skin,rest);
                var actual=Mat4f.MulWithVec4(matrix,(float)KrakenGeometry.ArmWidths[joint]/2,(float)KrakenGeometry.ArmWidths[joint]/2,0,1);
                var goal=KrakenGrip.WorldToModel(gripMonster,points[joint]);
                rigMatches &= new Vec3d(actual[0]-.5,actual[1],actual[2]-.5).DistanceTo(goal)<.001;
                if(new Vec3d(actual[0]-.5,actual[1],actual[2]-.5).DistanceTo(goal)>.001)
                    Console.WriteLine($"Rig mismatch {e.Name}: actual {actual[0]},{actual[1]},{actual[2]}, target {goal}");
            }
        }
        Check(rigMatches,"actual game skinning matrices place all forty arm joints on the collision-checked U paths");
        float[] NativeModelMatrix()
        {
            // Independently reproduce the installed EntityShapeRenderer's outer
            // model frame (size 1, no climb/pitch/roll), including its +90 yaw.
            var model=Mat4f.Create();
            Mat4f.Translate(model,model,(float)gripMonster.Pos.X,(float)gripMonster.Pos.Y,(float)gripMonster.Pos.Z);
            Mat4f.RotateY(model,model,gripMonster.Pos.Yaw+90f*((float)Math.PI/180f));
            Mat4f.Translate(model,model,-.5f,0,-.5f);
            return model;
        }
        bool meshClear=true;
        void CheckMesh(ShapeElement element)
        {
            double w=(element.To[0]-element.From[0])/16,h=(element.To[1]-element.From[1])/16,d=(element.To[2]-element.From[2])/16;
            if(w>0 && h>0 && d>0)
            {
                var rest=Mat4f.Create(); foreach(var parent in element.GetParentPath()) Mat4f.Mul(rest,rest,parent.GetLocalTransformMatrix(0));
                Mat4f.Mul(rest,rest,element.GetLocalTransformMatrix(0));
                var skin=new float[16]; Array.Copy(animator.Matrices,element.JointId*16,skin,0,16);
                var matrix=Mat4f.Create(); Mat4f.Mul(matrix,skin,rest);
                foreach(double vx in new[]{0.0,w}) foreach(double vy in new[]{0.0,h}) foreach(double vz in new[]{0.0,d})
                {
                    var posed=Mat4f.MulWithVec4(matrix,(float)vx,(float)vy,(float)vz,1);
                    var world=Mat4f.MulWithVec4(NativeModelMatrix(),posed[0],posed[1],posed[2],1);
                    var local=deckShip.WorldToLocal(world[0],world[1],world[2]);
                    meshClear &= !def.Grid.SolidAt(local.X,local.Y,local.Z) && !def.DryMask.SolidAt(local.X,local.Y,local.Z);
                }
            }
            foreach(var child in element.Children??Array.Empty<ShapeElement>()) CheckMesh(child);
        }
        CheckMesh(engineShape.Elements[0]);
        Check(meshClear,"native posed mesh vertices, including suckers, ridges and beak, stay outside actual hull and enclosed hold");
        var coilTip=animator.GetPosebyName("arm0-joint4").ForElement.Children.Single(c=>c.Name=="armtip-0-0");
        while(coilTip.Children?.Length>0) coilTip=coilTip.Children[0];
        var coilRest=Mat4f.Create(); foreach(var parent in coilTip.GetParentPath()) Mat4f.Mul(coilRest,coilRest,parent.GetLocalTransformMatrix(0));
        Mat4f.Mul(coilRest,coilRest,coilTip.GetLocalTransformMatrix(0));
        var coilSkin=new float[16]; Array.Copy(animator.Matrices,coilTip.JointId*16,coilSkin,0,16);
        var coilMatrix=Mat4f.Create(); Mat4f.Mul(coilMatrix,coilSkin,coilRest);
        var coilPosed=Mat4f.MulWithVec4(coilMatrix,(float)(coilTip.To[0]-coilTip.From[0])/32,(float)(coilTip.To[1]-coilTip.From[1])/32,(float)(coilTip.To[2]-coilTip.From[2])/32,1);
        var coilWorld=Mat4f.MulWithVec4(NativeModelMatrix(),coilPosed[0],coilPosed[1],coilPosed[2],1);
        var coilCentre=new Vec3d(coilWorld[0],coilWorld[1],coilWorld[2]);
        var shot=deckShip.LocalDirToWorld(0,0,1).Normalize();
        double coilHit=KrakenGeometry.FirstHit(gripMonster,coilCentre.AddCopy(shot.X*-3,shot.Y*-3,shot.Z*-3),shot.Clone().Mul(6),0,deckShip);
        Check(coilHit<=.5,$"a level shot from beyond the far side hits the posed coiled tip of a gripping arm ({coilHit*6-3:0.00} blocks from its centre)");
        meshClear=true;
        animator.OnFrame(new Dictionary<string,AnimationMetaData> { ["grab"]=new() { Code="grab",Animation="grab",AnimationSpeed=.6f,Weight=1 } },.05f);
        KrakenRig.Apply(gripMonster,animator,deckShip,.6,.5,0);
        CheckMesh(engineShape.Elements[0]);
        Check(meshClear,"client pose interpolation moves the visible body outward as needed instead of blending through the hull");
        var wrapOverlaps=new List<string>();
        foreach(int side in new[]{1,-1})
        {
            gripMonster.GripSide=side; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,side);
            gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip,1,side));
            for(int tick=0;tick<=40;tick++)
            {
                meshClear=true;
                animator.OnFrame(new Dictionary<string,AnimationMetaData> { ["grab"]=new() { Code="grab",Animation="grab",AnimationSpeed=.6f,Weight=1 } },.05f);
                KrakenRig.Apply(gripMonster,animator,deckShip,1,tick/40.0,tick*.1);
                CheckMesh(engineShape.Elements[0]);
                if(!meshClear) wrapOverlaps.Add($"side {side} closure {tick/40.0}");
            }
        }
        Check(wrapOverlaps.Count==0,$"native posed mesh, coiled arm tips included, stays outside the hull throughout the wrap on either broadside ({string.Join("; ",wrapOverlaps)})");
        gripMonster.GripSide=1; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,1); gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip));
        // A client position lagging into the hull must slide the drawn body out continuously,
        // not jump it to the anchor on frames where the overlap appears (seen as two Krakens).
        var anchor=KrakenGrip.Anchor(deckShip,1,1);
        deckShip.LocalToWorld(def.WaterClip?.WaterlineCentre??0,def.Waterline,0,out double hx,out double hy,out double hz);
        var inward=new Vec3d(hx-anchor.X,0,hz-anchor.Z).Normalize();
        bool pushSmooth=true; Vec3d lastDrawn=null;
        for(int i=0;i<=30;i++)
        {
            gripMonster.Pos.SetPos(anchor.AddCopy(inward.X*i*.05,0,inward.Z*i*.05));
            var drawn=KrakenGrip.PushOut(gripMonster,deckShip,gripMonster.Pos.XYZ,anchor,1);
            pushSmooth &= !KrakenGrip.BodyBlocked(gripMonster,deckShip,drawn,1) && (lastDrawn==null || drawn.DistanceTo(lastDrawn)<.15);
            lastDrawn=drawn;
        }
        Check(pushSmooth,"a client position lagging into the hull slides the drawn body out continuously instead of jumping to the anchor");
        bool transverse=true;
        foreach(int side in new[]{-1,1}) foreach(float yaw in new[]{-1.3f,0,.7f,2.9f})
        {
            deckShip.Pos.Yaw=yaw; deckShip.Pitch=.04f; deckShip.Roll=.08f;
            gripMonster.GripSide=side; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,side);
            gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip,1,side));
            animator.OnFrame(new Dictionary<string,AnimationMetaData> { ["grab"]=new() { Code="grab",Animation="grab",AnimationSpeed=.6f,Weight=1 } },.05f);
            KrakenRig.Apply(gripMonster,animator,deckShip,1,1,0);
            var shipModel=Mat4f.Create();
            Mat4f.Translate(shipModel,shipModel,(float)deckShip.Pos.X,(float)deckShip.Pos.Y,(float)deckShip.Pos.Z);
            Mat4f.RotateY(shipModel,shipModel,ShipFrame.ModelYaw(yaw));
            Mat4f.RotateZ(shipModel,shipModel,(float)deckShip.Pitch); Mat4f.RotateX(shipModel,shipModel,(float)deckShip.Roll);
            var worldToDrawnShip=Mat4f.Create(); Mat4f.Invert(worldToDrawnShip,shipModel);
            int crossings=0;
            for(int arm=0;arm<8;arm++)
            {
                var e=animator.GetPosebyName($"arm{arm}-joint2").ForElement;
                var rest=Mat4f.Create(); foreach(var parent in e.GetParentPath()) Mat4f.Mul(rest,rest,parent.GetLocalTransformMatrix(0));
                Mat4f.Mul(rest,rest,e.GetLocalTransformMatrix(0));
                var skin=new float[16]; Array.Copy(animator.Matrices,e.JointId*16,skin,0,16);
                var render=Mat4f.Create(); Mat4f.Mul(render,skin,rest);
                Mat4f.Mul(render,NativeModelMatrix(),render); Mat4f.Mul(render,worldToDrawnShip,render);
                float halfWidth=(float)KrakenGeometry.ArmWidths[2]/2;
                var from=Mat4f.MulWithVec4(render,halfWidth,halfWidth,0,1);
                var to=Mat4f.MulWithVec4(render,halfWidth,halfWidth,(float)KrakenGeometry.ArmLengths[2],1);
                if(Math.Abs(to[2]-from[2])>def.Beam)
                { crossings++; transverse &= Math.Abs(to[0]-from[0])<.001 && (to[2]-from[2])*side<0; }
            }
            transverse &= crossings>=5;
        }
        Check(transverse,"native creature and ship renderer matrices draw wrapping arms across the beam, perpendicular to the keel, on both sides at four headings");
        deckShip.Pitch=0; deckShip.Roll=0; deckShip.Pos.Yaw=.7f;
        gripMonster.GripSide=1; gripMonster.Pos.Yaw=KrakenGrip.Facing(deckShip,1); gripMonster.Pos.SetPos(KrakenGrip.Anchor(deckShip));
        animator.OnFrame(new Dictionary<string,AnimationMetaData> { ["grab"]=new() { Code="grab",Animation="grab",AnimationSpeed=.6f,Weight=1 } },.05f);
        KrakenRig.Apply(gripMonster,animator,deckShip,1,1,0);
        File.WriteAllText(Path.Combine(root,"docs/kraken-grip-pose.json"),JsonConvert.SerializeObject(new {
            root=new[]{gripMonster.Pos.X-deckShip.Pos.X,gripMonster.Pos.Y-deckShip.Pos.Y,gripMonster.Pos.Z-deckShip.Pos.Z},
            modelYaw=gripMonster.Pos.Yaw, shipYaw=deckShip.Pos.Yaw,side=gripMonster.GripSide,
            bones=engineShape.JointsById.ToDictionary(p=>p.Value.Element.Name,p=>animator.Matrices.Skip(p.Key*16).Take(16).ToArray()),
            hull=new{def.KeelY,def.DeckY,def.Beam,def.Length},
            arms=Enumerable.Range(0,8).Select(a=>KrakenGrip.ArmPoints(gripMonster,deckShip,a,1,1,0).Select(p=>deckShip.WorldToLocal(p.X,p.Y,p.Z)).Select(p=>new[]{p.X,p.Y,p.Z}).ToArray()).ToArray()
        }));
        var state = new DamageState(def.DamageParts.Parts.Length);
        int hits=0;
        for (int i=0;i<60;i++)
        {
            bool beak = i%3==0;
            var panel=KrakenHullAttack.Panel(def,beak,i*7);
            var result=ShipDamage.Apply(def.DamageParts,state,def.Grid,KrakenHullAttack.Start(panel),KrakenHullAttack.Direction(panel),
                beak?cfg.BeakBiteEnergy:cfg.CrushEnergy,beak?.65:cfg.CrushRadius,DamageKinds.Hull);
            hits+=result.Hits.Count;
        }
        Check(hits>0,"Kraken bites and crushes hit real Hansa hull panels");
        var pose = new FloodPose { Y=100, Surface=(_,_)=>100 };
        double leaks=ShipFlood.Leaks(def.DamageParts,state,0,pose,1,out _);
        Check(leaks>0,"attacks create breaches that admit water through Hansa's flooding model");
        var beakPanel=KrakenHullAttack.Panel(def,true,0);
        Check(Math.Abs(beakPanel.Center.X-(def.WaterClip?.WaterlineCentre??0))<2,"beak bites target the middle of the ship");
        foreach(int side in new[]{-1,1})
        {
            var panel=KrakenHullAttack.Panel(def,true,0,side);
            Check(panel!=null && !panel.Inner && panel.Normal.Z*side>.5 && panel.Center.Y<def.Waterline-.4,
                $"beak selects the exterior underwater panel on broadside {side}");
        }
        var holed=new DamageState(def.DamageParts.Count);
        foreach(var panel in def.DamageParts.Parts.Where(p=>p.Kind==DamageKind.Hull)) holed.Hurt[panel.Index]=1;
        Check(KrakenHullAttack.Panel(def,false,0,0,holed)==null,"crushing skips panels already out of the ship");

        // 0.2.4: the sea through the open sea contracts in api.ObjectCache, no Sea.dll.
        var fakeApi=FakeApi.Create(out var cache, out var log);
        var water=new DeepWater(fakeApi,cfg);
        Check(water.WaveHeight(10,20)==0,"without a seacontracts:surface producer the sea is calm");
        cache["seacontracts:surface"]=new Dictionary<string,object>{ ["owner"]="sea", ["height"]=new System.Func<double,double,double>((x,z)=>x*.01+z*.001) };
        Check(Math.Abs(water.WaveHeight(10,20)-.12)<1e-9,"wave height is the seacontracts:surface height at the asked place");
        cache["seacontracts:surface"]=new Dictionary<string,object>{ ["height"]=new System.Func<double,double,double>((x,z)=>double.NaN) };
        bool calmOnNaN=water.WaveHeight(1,1)==0;
        cache["seacontracts:surface"]=new Dictionary<string,object>{ ["height"]=new System.Func<double,double,double>((x,z)=>throw new InvalidOperationException("probe")) };
        Check(calmOnNaN && water.WaveHeight(1,1)==0 && log.Warnings==1,"a NaN or failing height falls back to calm water and is logged once (contract rule R7)");
        cache["seacontracts:surface"]=new Dictionary<string,object>{ ["height"]="not a delegate" };
        Check(water.WaveHeight(1,1)==0,"a malformed surface entry is ignored");
        // Sea's shelter from vanilla oceanity (its WaveFactorAt): smoothstep(o/0.25)/(5·max(0.2,1-o)).
        static double SeaShelter(double o) { double div=5*Math.Max(.2,1-o), t=Math.Clamp((1-div/5)/.25,0,1); return t*t*(3-2*t)/div; }
        bool sameGate=true;
        foreach(double minimum in new[]{.3,.5,.75,1.0})
            for(int i=0;i<=255;i++) { double o=i/255.0; sameGate&=(SeaShelter(o)>=minimum-1e-9)==(o>=DeepWater.OceanityFor(minimum)-1e-9); }
        Check(sameGate && Math.Abs(DeepWater.OceanityFor(.5)-.6)<1e-9,"without a sea-state producer the ocean gate on vanilla oceanity admits the same water as Sea's shelter");

        // 0.2.4: a second ship on the warning circle (in game, 8 November: an anchored caravel 32 blocks from the
        // target, heading 56°, held the Kraken at laps 0.6 for minutes; removing that ship freed it at once).
        var target=new EntityShip { Def=def }; target.Pos.SetPos(513444.9,109.8,512642.6); target.Pos.Yaw=(float)((180-307)*Math.PI/180);
        var other=new EntityShip { Def=def }; other.Pos.SetPos(513474.6,109.8,512654.5); other.Pos.Yaw=(float)((180-56)*Math.PI/180);
        var fleet=new[]{target,other};
        var frozen=new EntityKraken(); frozen.Pos.SetPos(513481.0363398602,104.25,512639.1214307405); frozen.Pos.Yaw=0.62072235f;
        double toGoal=Math.Atan2(512647.3-frozen.Pos.Z,513482.6-frozen.Pos.X);
        Vec3d FreezeStep(double turn)=>new Vec3d(frozen.Pos.X+Math.Cos(toGoal+turn)*.3,frozen.Pos.Y,frozen.Pos.Z+Math.Sin(toGoal+turn)*.3);
        Check(new[]{0.0,0.6,-0.6,1.2,-1.2,1.9,-1.9}.All(t=>KrakenGrip.BodyBlocked(frozen,fleet,FreezeStep(t),0))
            && new[]{2.5,-2.5,Math.PI}.Any(t=>!KrakenGrip.BodyBlocked(frozen,fleet,FreezeStep(t),0)),
            "the in-game freeze: the second caravel blocks all seven forward headings, and backing off is clear");
        double alone=KrakenGrip.CircleRadius(target,new[]{target}), widened=KrakenGrip.CircleRadius(target,fleet);
        Check(alone==Math.Max(def.Length/2+18,38),"with no other ship the warning circle keeps its radius");
        bool circleClear=true;
        for(int deg=0;deg<360;deg+=2)
        {
            double angle=deg*Math.PI/180;
            var swimmer=new EntityKraken();
            swimmer.Pos.SetPos(target.Pos.X+Math.Cos(angle)*widened,target.Pos.Y-5.5,target.Pos.Z+Math.Sin(angle)*widened);
            for(int yaw=0;yaw<360;yaw+=15) { swimmer.Pos.Yaw=(float)(yaw*Math.PI/180); circleClear&=!KrakenGrip.BodyBlocked(swimmer,fleet,swimmer.Pos.XYZ,0); }
        }
        Check(widened>alone && circleClear,$"a second caravel across the circle widens it ({alone:0.0} to {widened:0.0} blocks) so the body never meets either hull at any yaw");
        var rafted=new EntityShip { Def=def }; rafted.Pos.SetPos(target.Pos.X+8,target.Pos.Y,target.Pos.Z); rafted.Pos.Yaw=target.Pos.Yaw;
        double raftRadius=KrakenGrip.CircleRadius(target,new[]{target,rafted});
        bool raftClear=true;
        for(int deg=0;deg<360;deg+=2)
        {
            var swimmer=new EntityKraken(); double angle=deg*Math.PI/180;
            swimmer.Pos.SetPos(target.Pos.X+Math.Cos(angle)*raftRadius,target.Pos.Y-5.5,target.Pos.Z+Math.Sin(angle)*raftRadius);
            for(int yaw=0;yaw<360;yaw+=15) { swimmer.Pos.Yaw=(float)(yaw*Math.PI/180); raftClear&=!KrakenGrip.BodyBlocked(swimmer,rafted,swimmer.Pos.XYZ,0); }
        }
        Check(raftClear && raftRadius<alone+12,$"a ship moored alongside keeps the circle clear and close ({raftRadius:0.0} blocks)");
        // SM-0008: the nao's mainmast stands in the lane of one upper arm, which then stayed on the near side.
        var nao=JsonConvert.DeserializeObject<ShipDefinition>(File.ReadAllText(Path.Combine(root,".dependencies/ships-nao.json"))); nao.Init();
        int naoArms=0; bool naoClear=true; double closest=double.MaxValue;
        foreach(int side in new[]{1,-1})
        {
            var held=new EntityShip { Def=nao }; held.Pos.SetPos(100,100,100); held.Pos.Yaw=.7f;
            var holder=new EntityKraken { GripTurn=1,GripClosure=1,GripSide=side }; holder.Pos.SetPos(KrakenGrip.Anchor(held,1,side)); holder.Pos.Yaw=KrakenGrip.Facing(held,side);
            var lanes=new List<double>();
            for(int arm=2;arm<=5;arm++)
            {
                for(int tick=0;tick<=40;tick++)
                {
                    var points=KrakenGrip.ArmPoints(holder,held,arm,1,tick/40.0,tick*.1);
                    for(int joint=0;joint<5;joint++) naoClear&=!KrakenGrip.SegmentBlocked(held,points[joint],points[joint+1],KrakenGrip.ArmRadius(joint));
                }
                var grip=KrakenGrip.ArmPoints(holder,held,arm,1,1,0).Select(p=>held.WorldToLocal(p.X,p.Y,p.Z)).ToArray();
                if(grip[5].Z*side<0) naoArms++; lanes.Add(grip[2].X);
            }
            lanes.Sort(); for(int i=1;i<4;i++) closest=Math.Min(closest,lanes[i]-lanes[i-1]);
        }
        Check(naoArms==8 && naoClear && closest>2.8,$"on the nao all four upper arms reach over the deck from either side, round her mainmast ({naoArms} of 8, {closest:0.0} blocks apart, clear of her: {naoClear})");

        bool ahead=true;
        for(int deg=0;deg<360;deg+=30)
        {
            var eye=new Vintagestory.API.Common.Entities.EntityPos(10,0,20,(float)(deg*Math.PI/180),(float)Math.PI,0); var view=eye.GetViewVector(); var (aheadX,aheadZ)=SeaMonstersMod.Ahead(eye,100);
            ahead&=Math.Abs(aheadX-10-view.X*100)<.01 && Math.Abs(aheadZ-20-view.Z*100)<.01;
        }
        Check(ahead,"/seamonsters spawn's place lies where the caller looks, not behind (SM-0007)");

        // SM-0006: turning in from right ahead or astern, the Kraken shuffled against the end of the hull until its approach
        // timed out. Its own tick hunts a ship from all round, circling either way, calm and enraged.
        foreach(double way in new[]{0.0,1.0,3.0})
        {
            int hunts=0; double longest=0; string worst=""; var late=new List<string>();
            for(int deg=0;deg<360;deg+=5) foreach(int id in new[]{3,4}) foreach(bool enraged in new[]{false,true})
            {
                var sea=new OpenWater(def,deg*Math.PI/180,55,id); double seconds=sea.Approach(way,enraged); string from=$"{deg}° id {id}{(enraged?" enraged":"")}";
                hunts++; if(seconds>longest) { longest=seconds; worst=from; }
                if(seconds>15) late.Add($"{from} {seconds:0} s");
            }
            Check(late.Count==0,$"from every side of a ship {(way==0?"lying still":$"making {way:0} m/s")} the Kraken turns in and takes hold within 15 s ({late.Count} of {hunts} late, longest {longest:0.0} s from {worst}) {string.Join(", ",late.Take(8))}");
        }
        Console.WriteLine($"{checks} checks, {failures} failures; Kraken hull damage: {hits} panel hits, {leaks:0.000} cubic metres/second leaking.");
        return failures==0?0:1;
    }
}

// Just enough of ICoreAPI for DeepWater: the shared ObjectCache and a logger; anything else throws.
public class FakeApi : System.Reflection.DispatchProxy
{
    public readonly Dictionary<string, object> Cache = new();
    ILogger logger;
    CountingLogger counter;
    public static ICoreAPI Create(out Dictionary<string, object> cache, out CountingLogger log)
    {
        var api = Create<ICoreAPI, FakeApi>();
        var fake = (FakeApi)(object)api;
        fake.logger = System.Reflection.DispatchProxy.Create<ILogger, CountingLogger>();
        fake.counter = (CountingLogger)(object)fake.logger;
        cache = fake.Cache; log = fake.counter;
        return api;
    }
    protected override object Invoke(System.Reflection.MethodInfo method, object[] args) => method.Name switch
    {
        "get_ObjectCache" => Cache,
        "get_Logger" => logger,
        _ => throw new NotSupportedException(method.Name),
    };
}

// The game's LoggerBase cannot start outside the game, so the logger is a proxy too: it counts warnings.
public class CountingLogger : System.Reflection.DispatchProxy
{
    public int Warnings, Errors;
    protected override object Invoke(System.Reflection.MethodInfo method, object[] args)
    {
        if (method.Name == "Warning") Warnings++;
        if (method.Name == "Error") Errors++;
        return method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
    }
}
