# Sea Monsters

> **Source for game 1.23, in development - not a release.** This branch holds the code of 0.3.0-rc.3 for the game's 1.23
> pre-release. It changes, and there is no download for it yet. For game 1.22 use the released version: the `main` branch
> and the [releases](https://github.com/Temporal-Poets-Society/VS-SeaMonsters-mod/releases). Don't open a world you care about with a build of this branch.

A Vintage Story mod that adds rare, giant Krakens corrupted by the Rust world to the deep oceans. They hunt the
crewed ships of the [Ships](https://mods.vintagestory.at/ships) mod: they chase a ship, circle it as a warning, grab
the hull and crush or bite it until cannon fire drives them off or kills them. Breached hull panels let water in, and
the ship can flood and sink.

Version **0.3.0-rc.3**, a test version for the game's 1.23 pre-release; 0.2.4 is the version for game 1.22. Downloads: [GitHub releases](https://github.com/Temporal-Poets-Society/VS-SeaMonsters-mod/releases).
Mod DB page: [mods.vintagestory.at/seamonsters](https://mods.vintagestory.at/seamonsters).

This is an early release, mainly for testing and feedback. The current version focuses on the Kraken and the Ships
caravel.

## Requirements

- **Vintage Story 1.23.0-pre.4** or later. Game 1.22 needs Sea Monsters 0.2.4.
- **[Ships](https://mods.vintagestory.at/ships) 0.2.0-dev.5** or later; tested with 0.2.0-dev.16.
- Install on the server and on every client.

## Compatibility

- **[Sea](https://mods.vintagestory.at/sea) is optional** since 0.2.4. Sea Monsters reads the waves and the open-sea
  shelter through the open sea contracts (`seacontracts:surface` and `seacontracts:seastate`), which Sea 0.6.0-pre.1
  and later publish; tested with Sea 0.7.0-rc.5. With Sea, the Kraken swims in Sea's waves. Without it, the water is calm and natural spawns
  follow the game's own ocean map. Versions before 0.2.4 require Sea.
- **[Earth](https://mods.vintagestory.at/earth)** is recommended but not required. The mod is designed for Earth and
  Ships, but it has no Earth-specific behaviour, and natural spawning in Earth worlds has not been verified yet.
- Other world generators, ship mods and mod combinations have not been tested.
- Sea Monsters is a separate mod: it does not change Ships or Sea.

## Install

1. Quit Vintage Story completely.
2. Put `seamonsters-0.3.0-rc.3.zip` in `%APPDATA%\VintagestoryData\Mods`, next to Ships (and Sea, if you use it). Remove
   any older Sea Monsters ZIP: keep only one version.
3. For multiplayer, install it on the server and on every client.
4. Start the game. Server settings are created at `VintagestoryData/ModConfig/seamonsters.json`.

Worlds and saved Krakens from 0.1.0 and 0.1.1 are compatible, and new settings are added to the config
automatically on startup.

## The Kraken

The Kraken of the old sea charts, built on the anatomy of the giant Pacific octopus: about **50 metres across its
arms**, a great mantle swept back over its head, and eight webbed arms that taper into whip tips. Two staggered rows
of pale, ridged suckers run under every arm, largest near the mouth. Big ringed eyes with horizontal bar pupils sit
under a heavy brow and horned papillae. Between the arms, a ring of lips holds a hooked, two-part beak of chitin.

The Rust world has got into it. Crusted wounds split by molten fissures open on the mantle and arms, and the sucker
wells smoulder the same orange. The wounds and wells breathe through an **eight-second** pulse; the eyes glow
steadily. Neither effect casts light onto the sea. Each creature pulses on its own phase, and the pulse stops on
death.

The pulse is a client shader extension: it lifts only the orange pixels on the Kraken's skin to a smooth 12–55%
emission floor, keeps the game's shadows, fog and underwater effects, and needs no server tick, extra mesh, texture
animation or network traffic. If the shader fails to compile, the game's normal entity shader is used and the eyes
still glow.

The model is a native Vintage Story model with 2063 elements and 43 animated joints, with swimming, circling,
reaching, grabbing, fleeing, biting, hurt and death animations.

## How an encounter goes

- **Spawning.** Krakens spawn in **loaded ocean water at least 14 blocks deep**, away from players, and travel through
  connected deep water. The mantle needs a clear 12-block footprint. They avoid shallow water and ungenerated chunks.
- **Persistence.** A living Kraken has **no timed or distance despawn** and stays active while its chunks are loaded,
  even beyond the normal creature simulation range. When its chunk unloads, the game saves it there; its identity,
  health, attack timers and population slot survive unloading and world restarts. It pauses while its water or chunks
  are unavailable. The mod does not keep an entire ocean loaded.
- **Pursuit.** A Kraken detects a crewed ship within **140 blocks**. A player standing on deck or below deck counts;
  nobody needs to be at the wheel. Once it has a target it keeps it through seat changes, and it **chases until it
  catches the ship**. A moving ship can escape pursuit.
- **Warning circle.** When it catches up, the Kraken shows its mantle and makes **two full laps** around the ship, with
  at least **35 seconds** of warning, before it closes in. Each later attack cycle gives a fresh warning circle. The
  circle widens to pass outside any other ship lying across it, and a Kraken whose way forward is blocked by a hull
  backs off instead of stopping. When the warning circle starts, the ship's watch wakes anyone asleep in a bunk aboard.
- **The grab.** It closes on the near side of the ship at her middle and turns side-on. Its mantle stays exposed at the
  waterline, where level cannon fire can hit it, and the beak faces the hull. Over a **5-second windup** the upper arms
  reach over the deck or grip the hull side, and four lower arms pass beneath the keel, wrapping the ship in a
  sideways U-shaped grip. Tall structures on deck turn an arm to the hull side instead. While attached, the Kraken
  moves and turns with the ship. Tentacles **crush hull planks every 4 seconds** and the beak **bites the hull
  amidships every 6 seconds**. A grab lasts up to 24 seconds.
- **Hull damage.** Attacks use the Ships hull damage system on exterior panels below the waterline. Holed panels admit
  water, and the ship can founder and sink through Ships' flooding. Pumps, repairs, the Ships `Damage` setting and
  laid-up crew protection are handled by Ships. Panels that are already holed are skipped.
- **Fighting back.** The Kraken has **900 health**. A typical full-energy cannon hit deals about **105**; ordinary
  weapons deal **20%** of their usual damage. Reduced-energy and underwater cannonballs hit less hard. Swivel-gun balls
  use the same shot handling but deal about **11.5** at full energy, and also count toward breaking a grab. Each
  cannon hit is capped at 120, so no single shot kills a healthy Kraken. Roughly **7 good cannon hits drive it away**
  and **9 can kill it**. **Two cannon hits during one grab make it let go.** The hull can shield parts of the creature
  during a grab, so aim at the exposed mantle or arms.
- **Enraged.** Damaging a Kraken **enrages it for 120 seconds**. It turns on the firing ship (or the attacker's ship)
  at once, ignores its encounter cooldown, swims **35% faster**, and attacks after **one lap** with a shorter warning.
  Windup and recovery take half as long; crushes and bites come at 70% of their usual interval. A player attacking
  without a ship is also pursued through loaded deep water. At critical health it still retreats.
- **Retreat and death.** A fleeing Kraken dives away, stays the same saved creature, and avoids starting another
  encounter for **12 in-game hours**; afterwards it slowly heals while it roams. A dead Kraken frees its population
  slot after **720 in-game hours** (30 game days), followed by the usual rare spawn chances.

Trying a fight in Creative first is recommended; otherwise you can lose your ship fast.

## Population and oceans

By default there is **at most one Kraken per discovered connected sea or ocean**, and **six in the whole world**.
Natural spawns must be at least **32,768 blocks** from every saved Kraken in the same dimension, including unloaded
and fleeing ones.

Every **five real minutes** the server makes **one 1% spawn roll** shared by all players. A successful roll allows at
most one spawn, 90 to 240 blocks from a randomly chosen player, subject to the population, spacing, deep-water and
open-ocean checks. More players do not add more rolls. With suitable water and free population slots, a successful
roll comes on average once per **8 hours 20 minutes** of server time; unsuitable locations and occupied seas make
spawns rarer still. The admin spawn command skips this system.

The game has no built-in identity or boundary for a whole sea or ocean, so the mod discovers deep-water connections
on a saved 64-block survey grid. Separate discoveries merge when the water between them becomes available; merging
keeps existing monsters and stops further spawns there until the count falls below the limit. Narrow or unsurveyed
straits can remain separate. `/seamonsters status` shows the ocean IDs and counts.

## Settings

Settings are in `VintagestoryData/ModConfig/seamonsters.json`. Restart the server after editing. Lowering a limit
prevents new spawns; Krakens already saved stay.

| Setting | Default | Meaning |
|---|---:|---|
| `Enabled` | true | Automatic spawning and active monster movement and attacks |
| `MaxKrakenPerOcean` | 1 | Maximum for each discovered connected ocean |
| `MaxKrakenWorldwide` | 6 | Maximum for automatic spawning across all saved monsters |
| `MinimumKrakenSeparation` | 32768 | Natural-spawn distance from every saved Kraken in the same dimension |
| `MinimumWaterDepth` | 14 | Minimum depth under the mantle |
| `RequireOceanMap` | true | Keep automatic spawns off inland water using the world's ocean map; movement uses the actual depth |
| `MinimumOceanWaveFactor` | 0.5 | Open-sea threshold for automatic spawns, read from the `seacontracts:seastate` shelter (Sea's sheltered-water factor). Without a sea-state provider, the equivalent vanilla oceanity, 1 − 1/(5 × this) (0.6 for 0.5) |
| `MinimumSpawnDistance` / `MaximumSpawnDistance` | 90 / 240 | Spawn distance in blocks from players |
| `SpawnIntervalSeconds` | 300 | Real seconds between server-wide spawn chances and water surveys |
| `AutomaticSpawnChance` | 0.01 | Chance per opportunity, one roll for the whole server; 0 disables natural spawning |
| `RespawnDelayHours` | 720 | In-game hours before an emptied sea can get another spawn |
| `WarningSeconds` / `CircleLaps` | 35 / 2 | Minimum surfaced warning and completed laps before the approach |
| `EnragedCircleLaps` / `AggressionSeconds` | 1 / 120 | Laps while provoked, and how long it stays provoked |
| `RetaliationRange` | 300 | Maximum pursuit range for a provoked target |
| `EnragedSpeedMultiplier` | 1.35 | Swimming speed multiplier after taking damage |
| `EnragedWarningMultiplier` / `EnragedAttackIntervalMultiplier` | 0.5 / 0.7 | Provoked warning, windup and recovery, and damage interval multipliers |
| `CrushEnergy` / `CrushRadius` | 180 / 1.7 | Spread-out tentacle damage, in Ships' kJ units |
| `BeakBiteEnergy` / `BeakBiteIntervalSeconds` | 260 / 6 | Concentrated amidships bite energy and interval |
| `KrakenHealth` / `CannonDamage` | 900 / 105 | Combat balance |
| `OtherWeaponMultiplier` | 0.2 | Damage from non-cannon sources |
| `CannonHitsToBreakGrab` | 2 | Cannon hits that make it release a grab |
| `FleeHealthFraction` | 0.25 | Fraction of health at which it retreats |
| `AttackUnmannedShips` | false | Also target ships without a crew |

The generated config holds further movement, timing and recovery settings. Invalid numbers are corrected to safe
ranges.

To set the limit for one discovered ocean, add its ID (from `/seamonsters status`) under `OceanPopulationOverrides`:

```json
{
  "MaxKrakenPerOcean": 1,
  "MaxKrakenWorldwide": 6,
  "MinimumKrakenSeparation": 32768,
  "SpawnIntervalSeconds": 300,
  "AutomaticSpawnChance": 0.01,
  "RespawnDelayHours": 720,
  "OceanPopulationOverrides": {
    "0:32:48": 1,
    "0:61:82": 0
  }
}
```

Overrides keep working when IDs become aliases after a merge. If several overrides refer to the same merged ocean,
the smallest limit wins.

Upgrading from a version before 0.1.6: the old default values (2 per ocean, 24 worldwide, 30-second checks and a
24-hour replacement delay) are raised to the rare defaults on first startup. Custom values are kept, and
`RarityConfigVersion` is then set to 1 so later edits are not changed again. Existing creatures stay saved and count
toward the new limits.

## Commands

Both need the `controlserver` privilege:

- `/seamonsters` or `/seamonsters status`: saved and loaded populations, ocean IDs, and each loaded Kraken's phase,
  target and completed laps.
- `/seamonsters spawn`: creates a Kraken 100 blocks ahead of you in loaded deep water. It ignores population limits,
  the respawn delay, spacing and the ocean-map filter; the depth and chunk checks still apply. If you are aboard a
  ship, the Kraken pursues it at once. Krakens spawned this way stay saved and count toward the population limits.

**Quick test:** sail a caravel into ocean water at least 14 blocks deep, face open water from the deck and run
`/seamonsters spawn`. Keep the sea ahead loaded and stay aboard while the Kraken catches up and circles. Bring
ammunition and use the normal Ships cannon controls. `/seamonsters status` shows whether it is chasing, circling or
attacking.

## Known limitations

- Only two Ships designs are tested: the caravel, on both sides and with modest pitch and roll, and the nao, in the
  server self-test only. How the grip looks on the nao, and all other designs, still need playtesting.
- Multiplayer rendering and waking crew in bunks with connected players have not been playtested.
- Swivel-gun hits pass the self-test on the nao but have not been tried in play.
- A second ship moving across the warning circle is untested, and a ship blocking the Kraken's final approach makes it
  wait there.
- Spawning uses game depth only: the 14-block minimum is measured in blocks, not by a continental shelf.
- Natural spawning in Earth worlds has not been verified.
- Killing a Kraken gives no drops yet.
- The arm grip uses conservative clearance around the hull, not soft-body contact; if a ship design leaves an arm no
  clear route around the hull, that arm stays on the open-water side.

Please report bugs in the [issue tracker](https://github.com/Temporal-Poets-Society/VS-SeaMonsters-mod/issues) with
your game and mod versions, relevant logs, and what happened. Feedback on spawning, ship attacks, cannon hits,
appearance and multiplayer is especially useful.

## For modders

### How it works

Movement checks a conservative mantle volume against Ships' live voxel collision grid and enclosed hull interior,
with short substeps so the Kraken cannot tunnel through hull planks. The arm solver finds routes around the hull and
above-deck fittings, and the native animation system applies them to all forty arm joints, with the suckers facing
the hull. Each arm has its own sector along the ship, so rigging does not bunch them into one gap. Client pose
blending moves the visible mantle outward when needed to keep clear of the hull. Cannon shots are swept against the
mantle and the articulated arms, including the wrapping paths; the collision volumes approximate the visible
segments. Ship data comes from each ship's definition, hull panels and moving collision grid.

### Build and test

Use the .NET 8 SDK with a .NET 10 runtime installed. No NuGet packages are downloaded. First copy read-only references
from the game and a built Ships mod into `.dependencies/`, then build:

```powershell
./tools/prepare-libraries.ps1 -GamePath <game folder> -HansaBuild <built Ships mod folder>
dotnet restore --configfile NuGet.Config
dotnet build -c Release --no-restore
dotnet run --project tests/SeaMonstersTests -c Release
./tools/run-selftest.ps1
```

- `prepare-libraries.ps1` also copies the Ships caravel definition and the game's entity shader to `.dependencies/` for
  the offline tests. The scripts take the game from `-GamePath`, then `VINTAGE_STORY`, then the 1.23 pre-release folder. `GameLibraries` can be passed to MSBuild instead. Game and dependency DLLs are references only and are
  not included in the mod ZIP.
- A Release build writes the mod to `bin/Release/mod` and packages it as `release/seamonsters-<version>.zip`.
- The offline tests cover the patches on Ships' private methods, cannon and swivel energy scaling, exterior panel selection, pursuit and warning timing, lap
  counts, aggression, crew detection, damage balance, population merging, saving and loading, cannon collision,
  native model parsing and actual caravel hull breaches. They also check mantle clearance, all eight wrapping arms
  through their motion, skinning matrices, the mesh vertices on both sides of the ship, client pose blending, and
  pitching and rolling hulls at several headings.
- `run-selftest.ps1` is optional. It starts a separate headless server on localhost port **42598** (it refuses
  42597), checks the port is free, and stops its server after a timeout. It plays a complete encounter against a moving
  ship, including approach, attachment, retaliation, population overrides, the beak, flooding and sinking; running it
  again checks that the saved Kraken reloads after a restart. It takes `-GamePath`, `-HansaBuild` and `-SeaBuild` (each a
  built mod folder or a packaged ZIP; pass `-SeaBuild ''` to test with Ships alone), `-Ship`, `-TestRoot`, `-Port` and
  `-TimeoutSeconds`, uses the packaged release ZIP and keeps its worlds under `testserver/`. The self-test does nothing
  in normal worlds.

### Model and textures

To regenerate the model, its UV layout and its animations (needs only Python 3):

```powershell
python tools/generate-kraken.py
```

The native model is `assets/seamonsters/shapes/entity/kraken.json`, editable in Vintage Story Model Creator. It uses
16 model units per block; the eight arm chains and the two beak halves have named animation tracks.

The textures are painted on that layout, not generated. Every face has its own place in five textures (skin,
underside, sucker, beak, eye), at about 24 texels per block on the hide and 36 on the suckers. Re-running the
generator on unchanged geometry keeps the layout; a change to the geometry means painting the textures again.
[Kraken materials](tools/art/kraken-textures.md) describes how they were made, and the earlier materials' source
atlases are kept in `tools/art/`.

After running the offline tests, `python tools/render-grip.py` (needs Pillow) draws the grip on the caravel from the
game animation matrices the tests export to `docs/kraken-grip-pose.json` and the caravel's voxel collision data.

Entity and animation formats follow the
[entity property documentation](https://wiki.vintagestory.at/Modding:Entity_Json_Properties) and the
[Vintage Story API](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.Entities.Entity.html).

## Credits

- The Kraken's model, textures and animations were reworked by
  [hoblin](https://mods.vintagestory.at/show/user/99CD92DD551C516918AE).
- The textures were painted in TextureCraft on the shape exported from Blender; see
  [Kraken materials](tools/art/kraken-textures.md) for how each set of materials was made.

**AI disclaimer:** AI tools are used in development. The ideas and design are mine, and I put extensive work into testing, refining and improving the mod.

## Licence

GNU General Public License v3.0. See [LICENSE](LICENSE).
