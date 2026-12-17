# Stitch the Spire 2

**English** · [简体中文](README.zh-CN.md)

Choose a seed for each act of Slay the Spire 2. The mod works in
**Singleplayer → Custom → Standard**. Offline tests
used the game assemblies from v0.115.0.

**v1.0.4** keeps relics removed by modifiers out of the pool when you
change acts. You can see which parts of each act switched seeds, both
during play and in Run History. Continue can recover a missing or damaged
record from a matching backup. See the [upgrade notes](docs/RELEASE-1.0.4.md).

**To install manually**, close the game, extract the ZIP into the game's
mods folder, then launch the game and enable the mod. If you're upgrading,
keep your saves and mod data.

**To set the seeds**, choose **Singleplayer → Custom → Standard** and
click the arrow above the seed field.

| Panel | What happens when you start |
|---|---|
| **Expanded (arrow down)** | You get three fields. Leave ACT1 blank for a random run seed. Leave ACT2 or ACT3 blank to use the run seed for that act. |
| **Collapsed (arrow up)** | The original seed field stays in place. The game uses one seed for the whole run and ignores the hidden ACT2 and ACT3 fields. |

For example, enter **1** for ACT1 and **19** for ACT2. Leave **ACT3 blank**.
You start on seed 1. With a full switch, Act 2 uses seed 19's map,
event pool, normal and elite encounters, boss and Ancient. Act 3 returns
to seed 1.

When the seed switches, the run and player random number generators (RNGs)
restart from that seed. Shops and rewards draw from the relics still
available in this run, in the new seed's order. You keep the relics you've
collected and the reward odds you've built up.

Stitching starts only if the panel is open and you've filled in ACT2 or
ACT3. Collapsing the panel keeps your entries for this session. When you
relaunch the game, the panel remembers whether you left it open or closed,
and the fields start empty.

The panel appears only under **Singleplayer → Custom → Standard**.
The main menu and Character Select stay unchanged. Multiplayer lobbies
keep the original seed field. The mod checks `RunState.IsCustomGame` and
`GameMode.Standard` before stitching. Normal runs, Daily, Blitz, Dread,
multiplayer and unmodded runs are unaffected.

[Read the status labels](#run-history) · [Back up a save](#seed-files) · [Troubleshoot stitching](#where-to-look-first-if-it-does-not-stitch)

## How it works

**Maps** use a separate RNG stream for each act. The game names the
stream after the act number.

```csharp
// StandardActMap.CreateFor
new Rng(runState.Rng.Seed, $"act_{runState.CurrentActIndex + 1}_map")
```

For a regular seed string, `RunRngSet.Seed = xxHash64(stringSeed)` and
`Rng(seed, name)` is equivalent to `new Rng(seed + StringHelper.GetDeterministicHashCode(name))`.
Only `(seed, actIndex)` determines which stream the standard map uses.
That's why the mod can generate the Act 2 map directly from SEED2.

**Rooms** share one RNG stream across all three acts. By the time
`RunManager.GenerateRooms()` generates the rooms at the start of the run,
the game has already drawn from `UpFront` to fill the relic bags. Skipping
even one draw can change the rooms that follow.

The mod replays the start of the run on temporary copies of the acts.

1. It uses the target seed's `act_selection` stream to pick an unlocked
   starting region. If you chose the region or the game forced a first
   discovery, the replay keeps that choice. Your actual Act 1 stays intact.
2. Starting at counter 0, it fills the shared relic bag, then each player's
   bag in turn.
3. It assigns shared Ancients to the acts and generates each act's rooms
   in order. Only the target act gets a new `RoomSet` in the live run.

At the start of a stitched run, the mod also replays the run seed and
compares each act with the rooms the game just generated.

The mod resets the run's **RNG streams** in place with
`Rng.LoadFromSerializable(new Rng(base, name).ToSerializable())` so
existing references stay valid.
It resets each player's streams with `Player.InitializeSeed(SEEDN)`, then
restores the accumulated card rarity and potion drop adjustments. If the
room switch fails, the mod restores the original rooms and RNG state.
Only the map uses the act's seed.

**Shops and relic rewards** draw from the same `Player.RelicGrabBag`.
The game fills it once per run. `RunManager.InitializeNewRun` uses the
`up_front` stream to fill the shared bag first, then each player's bag.

Each rarity has its own queue. Rewards draw from the **front** and shops
draw from the **back** (`RelicFactory.PullNextRelicFromFront` /
`PullNextRelicFromBack`). Each draw removes a relic. `PlayerRng.Shops`
chooses the rarity for each slot. Resetting `PlayerRng.Shops` alone would
leave the shop drawing from the back of SEED1's queue.

The mod sorts the remaining relics of each rarity into the order the
replay produced. It skips non-stackable relics you own, previous offers
and lost relics. Anything a modifier removed stays out of the pool. For
example, Deadly Events keeps Juzu Bracelet out of later acts.

If Act 2 switched seeds and ACT3 is blank, the mod sorts the remaining
relics back into the run seed's order. Treasure chests keep using the
shared bag.

**The root seed** (`RunRngSet.Seed`) affects monster groups, event outcomes
and monster AI. The property is read-only, so the mod writes to its backing
field to switch to the act's seed or return to the run seed for a blank act.
When you load a save, `RunRngSet.FromSave` recalculates the root from the
run seed. The mod restores the root seed the current act actually used
while preserving the saved progress of each RNG stream.

## 1.0 startup guard and failure behaviour

Since 1.0, the mod checks its patches, private fields and game version
at startup.

* **Required patches.** If any are missing, the mod disables itself for
  the session. A banner on the Custom Mode screen lists the missing hooks.
  If the hook for that screen is missing, check the log for the reason.
* **Private fields.** The mod checks the fields it accesses through
  reflection. It disables itself if the backing field for `RunRngSet.Seed`
  is missing, has a type other than `ulong` or can't be written. This
  prevents maps and rooms from switching while events, monster groups
  and AI still use the run seed. If the optional `RunManager._startTime`
  field is missing, Continue may have only the seed text to match a record.
* **Game version.** Offline tests used **v0.115.0**. Newer builds trigger
  a warning and still go through the hook and field checks. Older builds
  disable the mod and display the banner.

The mod also checks the run as you play.

* **Room replay.** If any act fails the opening room check, **only maps
  use the per-act seeds** for the rest of the run. Rooms, RNG streams and
  the root seed stay on the run seed. The panel shows a warning and the
  log identifies the act and the reason. The mod saves this result so it
  still applies after a restart.
* **Root seed write failure.** If the mod loses access to the root seed,
  the panel immediately shows the disabled banner. The mod logs the
  failure and stops copying seeds from the fields to the lobby.
* **Saved records.** If the mod can't restore the record, it stops
  stitching and keeps the rooms and streams the game loaded. These may
  come from different seeds. When the mod detects a problem, the readout
  and Custom Mode panel show a warning.

Missing optional patches for the top-right seed display, the quit hook or
keyboard focus don't prevent stitching.

## Seed files

Since 1.0, each account has its own folder under the game's `modded` directory.

```
%APPDATA%\SlayTheSpire2\<platform>\<account-id>\modded\StitchtheSpire2\
```

For Steam, the account folder is `steam\<steamid>\modded\StitchtheSpire2\`.
In the filenames, `N` is the profile number. Starting a run in profile 2
leaves profile 1's records alone.

| File | Kept for | Contents |
|---|---|---|
| `run_seeds.json` | One session | A copy of the three fields, updated after every edit. |
| `active_run<N>.json` | One run per profile | Versions, run seed, start time, starting region choice, replay check, original inputs and per-act results. |
| `active_run<N>.backup.json` | One run per profile | A second copy when the start time is known. Winning or abandoning the run removes both copies. |
| `history_seeds<N>.json` | Latest 300 entries per profile | Seeds and results for finished runs, indexed by start time. |
| `settings.json` | Across sessions | Whether the panel was open or closed. |

Closing the window, pressing Alt+F4 or choosing Quit from the main menu
clears `run_seeds.json`. After a crash, the next launch clears the file
before filling in any fields. Clearing the fields leaves the active run intact.

**When moving a save, copy both the active record and its backup.**
Continue checks the versions, run seed and start time. In Acts 2 and 3
it also checks the player's RNG seed. The mod tries the backup only if
the primary record is missing or damaged. A primary record for another
run or an incompatible version stops stitching.

## Semantics

With the same profile, unlocks and starting region rules, a full switch
reproduces the content the game generates for that act using the target seed.

* **Map.** The standard map matches the same act in a fresh run.
* **Rooms.** The event pool and its order, normal and elite encounters,
  boss and Ancient match that run's `RoomSet`. The replay accounts for
  every draw from `UpFront`, including the relic bags. Your route, event
  conditions and past encounters still affect what you see.
* **Shops and relic rewards.** The target seed determines the order of
  the remaining relics. Previous offers, items you've collected or lost
  and the card reward odds you've built up still matter.

For example, when Act 2 switches to seed 19, the root seed
(`RunRngSet.Seed`) also switches to 19. That affects event outcomes,
monster groups and monster AI. Even when the map matches exactly,
your choices in Act 1 can change how Act 2 plays out.

The initial relic bag depends on your character's relic pool and your
unlocks. In this build, every character's pool has the same distribution
of rarities, so switching characters usually makes no difference to rooms.
The replay uses your actual character and unlocks in case those
distributions change.

## Localization and layout

Labels, placeholders and status messages follow the game language. The mod
supports English, Simplified Chinese (`zhs`) and Traditional Chinese (`zht`).
Other languages default to English. The game keeps its own translations,
and the mod installs no language packs.

When you resize the window, the panel realigns with the original seed row.
It uses the same layout in windowed mode and at 1080p, 1440p and 4K,
without fixed 520/529 offsets.

## Run History

During a run, the top-right readout shows the current map seed and the
result of the switch. After the run, you can see each act's result in
Run History. Hover over the seed to the left of an act to see exactly
what you typed, including capitalization, characters the game converted
and fields you left blank.

| Label | Meaning |
|---|---|
| Run seed | Act 1 or an act you left blank uses the opening seed. |
| Full | Rooms, RNG streams and relic order all switched to the map seed. |
| Map only | Only the map uses the seed you entered for this act. |
| Relic fallback | Shops and rewards kept the previous queue. If only the map switched, the label shows both results. |
| Rooms switched | An older record confirms a seed switch but doesn't say whether the relic order changed. |

**Full** describes the changes the mod made. Other mods can still alter the
map afterwards. The history file marks acts you never reached as unplayed.

The mod looks up each run by profile and the start time in the game's
history filename. Older seed-only records keep their original labels.
The game's history files and the display of unstitched runs stay unchanged.

## Build

You'll need the .NET 9 SDK and the game's managed assemblies. In
`Directory.Build.props`, `Sts2Dir` defaults to the Steam path used during
development. If you installed the game elsewhere, use `-p:Sts2Dir=...`
or set the `STS2_DIR` environment variable.

```powershell
dotnet build StitchtheSpire2.csproj -c Release -p:Sts2Dir="E:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64"
```

You can also use the helper scripts.

```powershell
./scripts/build.ps1          # build
./scripts/verify.ps1         # build + 268 offline checks
./scripts/package.ps1        # build + dist zip
```

`StitchtheSpire2.sln` includes the mod and the offline verifier. The older
one-off probes stay local and aren't part of the solution.

### Repository layout

```
src/
  ModEntry.cs          mod initializer: load, install hooks, run startup guard
  Core/                state, room replay, health, logging, localization
  Hooks/               one component per game seam (see docs/ARCHITECTURE.md)
  UI/                  Custom Run seed box and top-right seed readout
tests/
  Verify/              offline check suite
docs/                  architecture, test matrix, Workshop copy, release notes
scripts/               build / verify / package helpers
```

Git ignores `archive/`, `tests/logs/` and `tests/Probes/`. These local folders
hold decompiled game code, acceptance logs and one-off experiments. None of
them ship with the mod.

`src/Hooks/` replaces `src/Patches/`. Each Harmony patch belongs to a named
`ModHook` component that declares its target, whether it's required and how
to install it. `HookCatalog` lists all components.
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) explains how they work and
which patches could use official game events.

If you built the mod from source, copy the DLL and JSON manifest into
the same folder under the game directory.

```
Slay the Spire 2/mods/StitchtheSpire2/
  StitchtheSpire2.dll
  StitchtheSpire2.json
```

To check the installation, open Custom Mode, expand the panel and enter
SEED1, SEED2 and SEED3 in the three fields. When Act 2 loads, the
top-right readout should change from SEED1 to SEED2 and the map should
match SEED2's Act 2. In Act 3, both should switch to SEED3.

## Verification

* `dotnet build StitchtheSpire2.csproj -c Release` completed with 0 warnings
  and 0 errors.
* **All 268 offline checks passed** (`./scripts/verify.ps1`). The verifier
  loads the mod alongside the game assemblies. It compares each act's rooms
  with `RunManager.GenerateRooms()`, including the A10 second boss, and
  checks relic order and shop stock against a fresh run. It also tests
  modifier restrictions, seed files, version checks, replay results,
  backup recovery, startup checks, runtime warnings, translations and
  every Harmony binding.
* With Act 1 fixed at `1`, the verifier compared Acts 2 and 3 against
  fresh runs for seeds `2` through `101`. Both acts matched for all 100
  seeds, including 48 that selected a different starting region.
* An earlier A10 playtest used ACT1/2/3 = 1/2/3 and console shortcuts
  to finish the run. Run History matched the replayed Ancients, boss
  order (including the A10 second boss), encounter order and event pool.
  The in-game room check passed and Act 3 kept its seed after a restart.

The [test matrix](docs/TEST-MATRIX.md) covers a full run without console
shortcuts, Continue in Acts 2 and 3, death, abandonment, victory, profile
changes, profiles with few unlocks, other mods and the interface at 1080p.

Published release notes are available in the project's GitHub Releases.

## Known limitations (v1.0.4)

* **Singleplayer only.** Multiplayer lobbies keep the original seed field.
  Ending a multiplayer run leaves the singleplayer record untouched.
* **Act 1 stays as generated.** The opening seed (SEED1) determines Act 1,
  including Neow.
* Run History needs a record from the end of the run. If the mod was
  disabled at that point or no record exists, the game shows its usual
  history screen.
* **A blank act uses the run seed.** For example, if ACT3 is blank, Act 3
  returns to the opening seed. The run and player RNG streams restart
  only if Act 2 actually switched them. A map-only Act 2 leaves those
  streams running.
* Restarting the streams can't reproduce the progress they'd have made
  in a single-seed run. Rooms generated at the start stay the same,
  but card rewards, some event outcomes and monster AI can differ.
* A fresh run with the target seed would have used some of its relics
  during Act 1. The mod reorders what's left in your run, so individual
  shop items and rewards may differ. Chests use the shared relic bag.
  You keep your Act 1 relics, card reward odds and record of events seen.
* Unlocks affect relics, events and encounters. Filling the relic bags
  also draws from `up_front`. If two profiles have unlocked different
  epochs, the same seed can produce different rooms.
* Entering the same seed in consecutive acts restarts its RNG streams.
  Different seeds can select the same Ancient in more than one act.
* Achievements, leaderboards, replays and sharing a single seed can't
  fully describe a stitched run.
* **Backup recovery has limits.** Continue supports records from mod 1.0.x
  on game v0.115.0 or later. The backup must match the profile, run seed
  and exact nonzero start time. If both files disappear, the save can
  look like an ordinary run in Custom Mode, especially in Act 1. In that case
  you may see no warning.
* If a game update changes the generation order and the room check fails,
  the panel shows a warning and only maps switch seeds. Builds newer than
  v0.115.0 can run the mod but remain unverified. Older builds disable it.
* The mod compiles against v0.115.0. A complete playthrough of 1.0.4
  without console shortcuts is still on the release checklist.

## Where to look first if it does not stitch

Check that you chose **Singleplayer → Custom → Standard** with the panel
open and a seed in ACT2 or ACT3. Then check the `health:` log entry.
If the startup check disabled the mod, `StitchState.TryGetActSeedText`
won't return a seed.

1. **Wrong map.** Check that `MapSeedHook` replaced the `Rng` argument in
   the `StandardActMap` constructor. Patching `CreateFor` directly can fail
   because the compiler may inline a method as small as `CreateFor`.
2. **Rooms didn't switch.** Check the rooms generated by `ActRoomReplay`
   and the result of installing them. The mod uses the game's generated
   rooms directly. It doesn't need `new RoomSet()` or `Activator`.
3. **RNG streams didn't switch.** `RunRngSet.GetRng(...).LoadFromSerializable(...)`
   depends on `Rng.ToSerializable()` remaining public.
4. **Only the map matches.** If the log says `exact room replay did not match the live run`,
   the opening room check failed. Check the order of draws from `up_front`.
   The shared bag comes first, then each player's bag, the shared Ancients
   and each act's rooms in order. Skipping the bags shifts every later draw.
5. **Relic fallback.** Look for `keeping previous relic queue` or
   `no relic queue replay` in the log. The mod uses the game's public
   bag save and load methods to reorder remaining relics. If that fails,
   shops and rewards keep the previous queue.
6. **Continue lost the seeds.** Check the profile number, run seed and
   start time in the account's `modded` directory. The log records why
   the mod rejected a record.
