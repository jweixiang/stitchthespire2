# Stitch the Spire 2

**English** · [简体中文](README.zh-CN.md)

Choose a seed for each act in **Slay the Spire 2 v0.115.0**. This works in
**singleplayer Custom Run** with **Standard** mode selected.

**v1.0.3** fixes a bug that could give you the wrong rooms in later acts
when two seeds picked different regions for Act 1. Card rarity and potion
drop odds carry over between acts. The mod also records which acts actually
switched RNG streams. See the [upgrade notes](docs/RELEASE-1.0.3.md).

In Custom Run, click the arrow above the seed field to expand or collapse the panel.

| State | What the screen shows |
|---|---|
| **expanded (arrow down)** | Three rows in the game's usual style, one each for ACT1 / ACT2 / ACT3 |
| **collapsed (arrow up)** | The original single seed field in its usual position |

Multiplayer lobbies keep the original single seed field. You won't see
the arrow or the panel, and the mod leaves the run alone.

Collapse the panel before you start to play a regular Custom Run. The
hidden ACT2 and ACT3 fields keep their text, but the mod ignores both
and skips stitching for the whole run. The next time you launch the game,
the panel opens or stays closed just as you left it.

With the panel open, Act 1 uses the usual Custom Run seed. Enter a different
seed for ACT2 and you'll get the map that a fresh run with that seed would
generate for Act 2. The same goes for the events and their order, normal
and elite encounters, the boss and the Ancient. ACT3 works the same way.

Before each stitched act starts, the mod reseeds the run and player RNG
streams. It also replaces the relic queue so shops and relic rewards draw
from the new seed's queue.

The panel appears only on the Custom Run screen. The main menu and
Character Select stay unchanged. The mod checks both `RunState.IsCustomGame`
and `GameMode.Standard` before stitching. Normal runs, Daily, Blitz, Dread
and unmodded runs are unaffected.

## How it works

The game gives each act's map its own named random stream.

```csharp
// StandardActMap.CreateFor
new Rng(runState.Rng.Seed, $"act_{runState.CurrentActIndex + 1}_map")
```

Here, `Rng(seed, name)` is equivalent to `new Rng(seed + StringHelper.GetDeterministicHashCode(name))`,
with `RunRngSet.Seed = xxHash64(stringSeed)`. The map depends only on
`(seed, actIndex)`. Entering SEED2 for Act 2 gives you the same map as
starting a run with SEED2 and reaching Act 2.

Before replaying rooms, the mod uses the target seed's `act_selection` stream
to choose the first region from the unlocked pool. This only affects the replay.
A manual first-region selection or forced first discovery stays fixed.

All three acts share one stream for rooms. At the start of a run, the game
fills the relic grab bags before `RunManager.GenerateRooms()` draws from
that same `UpFront` stream to generate all three acts.

To reproduce Act N, the mod starts at counter 0 and repeats those draws on
temporary copies of the acts. It fills the shared relic bag and each player's
bag, assigns each act its share of the common Ancients, then generates rooms
for acts 1 through N. Only the target act gets a new `RoomSet`. At the start
of the run, the mod also replays the run seed and checks the results against
the rooms the game just generated.

The mod reseeds run streams in place with
`Rng.LoadFromSerializable(new Rng(base, name).ToSerializable())` so existing
references stay valid. It calls `Player.InitializeSeed(SEEDN)` for each player,
then restores the accumulated card rarity and potion drop adjustments. If
installing rooms fails, the mod restores the original rooms and RNG state.
Only the map uses that act's seed.

Shops and relic rewards both draw from the player's `Player.RelicGrabBag`.
The game fills it once, at the start of a run. `RunManager.InitializeNewRun`
uses the `up_front` stream to fill the shared bag first, then each player's
bag in turn.

The seed sets the order of relics in a separate queue for each rarity.
Relic rewards take from the front and shops take from the back
(`RelicFactory.PullNextRelicFromFront` / `PullNextRelicFromBack`).
Each draw removes the relic. `PlayerRng.Shops` picks only the rarity of
each slot in the shop.

Reseeding `PlayerRng.Shops` alone used to give Act 2 shops the right
rarities, but the relics still came from the back of SEED1's queue.

Now the mod replaces the entire `RelicGrabBag` with the one it rebuilt
while replaying `up_front` for the rooms. This is the starting bag for
seed N. To avoid repeat offers, the mod removes relics you own, have
already been offered or have lost. Shops draw from the back and rewards
from the front, just as in "Act 1 of seed N", skipping what this run
has already used.

If you stitch Act 2 and leave Act 3 blank, the mod rebuilds the queue
from the run seed and again removes relics already used. Act 3 shops
won't keep selling what's left in the Act 2 queue.

The root seed (`RunRngSet.Seed`) is read-only. The mod writes to its backing
field to switch to seed N for a stitched act and back to the run seed for
an act left blank. On load, `RunRngSet.FromSave` recalculates the root
from the run seed, so the mod reapplies the current act's seed. These
switches let monster groups, event outcomes, monster AI, shop stock and
relic rewards follow the act's seed.

## 1.0 startup guard and failure behaviour

Since 1.0, the mod checks at startup whether each required patch installed
correctly. For a required hook, "a patch failed to apply" means stitching
is disabled for the session.

* **Harmony patches.** The mod verifies each required patch after installation.
  If any are missing, stitching stops for the session. A banner on the Custom
  Run screen lists the missing hooks. If that screen's hook is missing too,
  the reason appears only in the log.
* **Private fields.** The mod checks the fields it accesses through reflection.
  It disables itself if the compiler-generated backing field for `RunRngSet.Seed`
  is missing, no longer a `ulong` or unwritable. Otherwise, maps and rooms could
  change seeds while events, monster groups and AI still used the run seed.
  Without the optional `RunManager._startTime` field, Continue can still match
  records by seed text alone.
* **Game version.** This release was verified on **v0.115.0**. Newer builds
  trigger a warning and still go through the hook and field checks. Older
  builds disable the mod and display the banner.
* **Room replay.** At the start of a run, the mod replays the run seed and
  compares each act's rooms with the game's results. If any differ, **only
  maps use the per-act seeds**. Rooms, RNG streams and the root seed keep
  using the run seed. The panel shows a status message, and the log identifies
  the act and the reason. The mod saves this result, so the same restriction
  applies after a restart when you select Continue.
* **During play.** If the mod can no longer write the root seed, it logs the
  failure, immediately replaces the panel with the disabled banner and stops
  copying draft seeds to the lobby.
* **Saved records.** Continue checks the mod and game versions in the record.
  If either is incompatible, the run continues with one seed and the panel
  explains why.

Stitching still works if optional patches for the top-right seed display,
the quit hook or keyboard focus are missing.

## Seed files

Since 1.0, each account has its own folder under the game's `modded` directory.

```
%APPDATA%\SlayTheSpire2\<platform>\<account-id>\modded\StitchtheSpire2\
```

For Steam that is `steam\<steamid>\modded\StitchtheSpire2\`.

| File | Lifetime | Purpose |
|---|---|---|
| `run_seeds.json` | one session | Copies the ACT1/ACT2/ACT3 fields after each edit. The mod clears them on exit and again at startup. |
| `active_run<N>.json` | one run per save | Stores `schema`, `mod_version`, `game_version`, `run_seed`, `start_time`, `replay_trusted`, `fixed_first_act`, `reseeded_acts`, `act1`, `act2` and `act3` for profile `N`. Continue reads this record to restore Act 2 and Act 3 seeds. The mod deletes it only when you win or abandon the run. |
| `history_seeds<N>.json` | persistent, pruned | Stores the seeds shown in Run History for finished stitched runs in profile `N`, indexed by start time. The game's history files stay unchanged. |
| `settings.json` | persistent | Whether the per-act box is expanded or collapsed. |

Closing the window, pressing Alt+F4 or choosing Quit from the main menu
clears `run_seeds.json`. If the game crashes, the next launch clears the
file before filling in any fields. Each profile has its own active run
record, so save 2 can't overwrite save 1's seeds.

Stitching starts only if the panel is open and you've filled in ACT2 or
ACT3. If you start with the panel closed, the game ignores both hidden fields.

## Semantics

On the same profile with the same unlocks, entering seed N for Act N gives
you the following results.

* The map matches Act N in a fresh run with seed N.
* The events and their order, normal and elite encounters, boss and Ancient
  match that run's `RoomSet`. The replay accounts for every draw from
  `UpFront` at the start of the run, including the relic grab bags.
* Shops and relic rewards use seed N's initial queue. To avoid repeat offers,
  the mod skips relics you own, have already been offered or have lost.

During the stitched act, the root seed (`RunRngSet.Seed`) switches to seed N.
The game uses it directly for event outcomes, the monsters in each encounter
and monster AI. The selection of shared Ancients also comes from replaying
seed N. An act without its own seed switches back to the run seed.

Your Act 1 history still matters. Its relic rewards came from SEED1's queue.
Card reward odds carry over, and the game can skip events you've already seen.
These details can differ from a run played with seed N from the start.

Only your character's relic pool and your unlocks determine how the game
fills the bag. In this build, every character's pool has the same distribution
of rarities, so changing characters usually makes no difference to rooms.
The replay still uses your character and unlocks to stay accurate if those
distributions change.

Leave Act 2 or Act 3 blank to use the run seed for that act. Leave Act 1
blank to let the game pick a random Custom Run seed. Collapse the panel
before starting to ignore ACT2 and ACT3 for the entire run.

## Localization and layout

Labels, placeholders and status messages follow the game language. The mod
supports English, Simplified Chinese (`zhs`) and Traditional Chinese (`zht`).
Other languages default to English. The game keeps its own translations,
and the mod installs no language packs.

The panel lines up with the original seed row whenever the window changes
size. This keeps it aligned in windowed mode and at 1080p, 1440p and 4K
without fixed 520/529 offsets.

## Run history

After a stitched run, open Run History to see each act's seed to the left
of its row. Act 1 and any act left blank show the run seed.

The mod saves the seeds separately for each profile, using the same start
time as the game's history filename. It leaves the game's history files
and the display of unstitched runs unchanged.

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
./scripts/verify.ps1         # build + 236 offline checks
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

Copy both files into the game directory as shown below.

```
Slay the Spire 2/mods/StitchtheSpire2/
  StitchtheSpire2.dll
  StitchtheSpire2.json
```

Open Custom Run, click the arrow, fill in ACT1/ACT2/ACT3 and start the run.
As Act 2 loads, you should see SEED2's Act 2 map and the seed in the top
right should change from SEED1 to SEED2. Act 3 should show SEED3's map and
seed. For a regular Custom Run, leave the panel closed.

## Verification

* `dotnet build StitchtheSpire2.csproj -c Release`: 0 warnings, 0 errors.
* **All 236 offline checks passed** (`./scripts/verify.ps1`). The verifier
  loads the mod alongside the game assemblies. It compares each act's rooms
  with `RunManager.GenerateRooms()`, including the A10 second boss, and checks
  the relic queue and shop stock against a fresh run. It also tests seed file
  handling, record versions, saved replay results, startup checks, runtime
  notifications, translations and every Harmony binding.
* With Act 1 seed `1`, the verifier matched both later acts against fresh runs
  for seeds `2` through `101`, including 48 cross-region cases.
* In an earlier A10 run with ACT1/2/3 = 1/2/3, the run history matched the
  replayed Ancients, boss order (including the A10 second boss), encounter
  order and event pool. The in-game self-check passed, and Act 3 kept its seed
  after a restart and Continue. That run used console shortcuts.
* Before tagging the final release, complete [docs/TEST-MATRIX.md](docs/TEST-MATRIX.md).
  It covers three acts without console shortcuts, Continue in Acts 2 and 3,
  death, abandonment, victory, profile changes, profiles with few unlocks,
  other mods and the interface at 1080p.

Release notes are kept in the project's GitHub Releases.

## Known limitations (v1.0.3)

* **Multiplayer is unsupported.** Multiplayer Custom Run lobbies keep the
  original seed field. The mod never stitches a multiplayer run or changes
  a singleplayer record when a multiplayer run ends.
* **Act 1 stays as generated**, including Neow. It uses the Custom Run seed (SEED1).
* Run History can show labels only if the mod recorded the seeds when the
  run ended. Older entries and runs that ended while the mod was disabled
  keep the original display. The game's history files stay untouched.
* The root seed follows the current act. It switches back to the run seed
  for an act with no seed of its own, such as Act 3 when ACT3 is blank.
* If you leave an act blank after a stitched act, the run and player RNG
  streams restart at the beginning of the run seed. They can't resume where
  they'd be in a run that used one seed throughout. Rooms were generated at
  the start and stay the same. Card rewards, some event outcomes and monster
  AI can differ.
* Shops and relic rewards in Acts 2 and 3 draw from the queue rebuilt for
  seed N. In a fresh run with seed N, Act 1 would have used part of that
  queue. The mod only knows what you used in this run, so individual relics
  can differ. Treasure chests still use the run's shared relic bag. You keep
  your Act 1 relic rewards, card reward odds and record of events seen.
* To match rooms exactly, both profiles need the same unlocks. Unlocks
  determine which relics, events and encounters can appear, and filling
  the relic bags draws from `up_front`. If the profiles have unlocked
  different epochs, the same seed can produce different rooms.
* The top-right seed readout shows the current act's stitched seed, and falls
  back to the run seed on an act without its own seed.
* Achievements, leaderboards, replays, and single-seed sharing no longer describe
  the run accurately.
* After a restart, Continue restores the Act 2 and Act 3 seeds only if the
  record matches the run seed and start time and was written by mod 1.0.x
  on game v0.115.0 or later. Otherwise, later acts use the run seed and
  the panel explains why.
* If a game update changes the order of generation at the start of a run,
  the self-check detects the mismatch. Only maps then use per-act seeds,
  and the panel shows a warning. Newer builds can run the mod as unverified.
  Builds older than v0.115.0 disable it.
* The mod compiles against v0.115.0. A full playthrough of 1.0.3 without
  console shortcuts is still worth doing before release.

## Where to look first if it does not stitch

1. `MapSeedHook` replaces the `Rng` argument in the `StandardActMap` constructor.
   Patching `CreateFor` directly can fail because the compiler may inline a
   method as small as `CreateFor`.
2. `new RoomSet()` is created through `Activator` because its constructor may be
   internal in this build.
3. `RunRngSet.GetRng(...).LoadFromSerializable(...)` assumes `Rng.ToSerializable()`
   stays public.
4. If only the map matches, check `ActRoomReplay`. For events, encounters,
   bosses and Ancients to match, it must draw from `up_front` in the game's
   order. The shared bag comes first, then each player's bag, the shared
   Ancients and acts 1 through N. Skipping the bags shifts every later draw.
   If the log says `exact room replay did not match the live run`, the
   startup check failed and the run only stitches maps.
5. If rooms match but shops still sell relics from the previous act's queue,
   check `RelicBagStitch`. It accesses `RelicGrabBag._deques` and `_originalRelics`
   through reflection. Renaming those fields results in "no relic queue stitch"
   while other features keep working. The `health: degraded` log entry names
   the missing optional field.
6. `StitchState.TryGetActSeedText` requires a singleplayer Standard Custom Run
   started with the panel open. It rejects every run if the startup check
   disabled the mod. Check the `health:` log entry first.
7. Each account's seed files live in its own `modded` directory. When Continue
   loses the per-act seeds, a version mismatch is often the cause. The log
   and panel status message tell you which version failed the check.
