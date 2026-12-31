# Stitch the Spire 2

**English** · [简体中文](README.zh-CN.md) · [Documentation](docs/)

Choose a seed for each act of Slay the Spire 2. Run one copy of the game
and select **Singleplayer → Custom → Standard** or **Dread**.

**v1.1.1 Revision 1** removes a Windows native call from save recovery.
The mod still reports version 1.1.1. Look for `loaded 1.1.1 (Revision 1)`
in the startup log. [Read the release notes](docs/releases/RELEASE-1.1.1-r1.md).

**Before upgrading**, back up the game save and its [seed files](#seed-files)
together. Continue updates the records. To roll back, restore the whole
set from the same backup. Runs started in v1.0.x keep their original
settings (Reset each act, repeat Ancients allowed). Versions 1.0.x
can't read a record rewritten by 1.1.x.

**To install manually**, close the game, extract the ZIP into the game's
mods folder, then launch the game and enable the mod. If you're upgrading,
keep your saves and mod data.

**To set the seeds**, click the arrow above the seed field.
ACT2 and ACT3 use the same length limit as ACT1.

| Panel | What happens when you start |
|---|---|
| **Expanded (arrow up)** | The game picks a random run seed if ACT1 is empty or contains only spaces. Leave ACT2 or ACT3 blank to use the run seed for that act. |
| **Collapsed (arrow down)** | The original seed field stays in place. The game uses one seed for the whole run and ignores the hidden ACT2 and ACT3 fields. |

For example, enter **1** for ACT1 and **19** for ACT2. With a full switch,
Act 2 uses seed 19's map, event pool, normal and elite encounters, boss
and Ancient. With the default settings, your ACT3 entry determines what
happens next.

* **19** gives you seed 19's Act 3 rooms. The run and player random
  streams pick up where Act 2 ended, as do your remaining relic queues.
* **Blank or 1** takes you back to seed 1. Its streams resume where you
  left them at the end of Act 1. The mod uses the relic order it saved
  then to sort the relics still available to you.

Stitching starts only if the panel is open and you've filled in ACT2 or
ACT3. Collapsing the panel keeps your entries for this session. When you
relaunch the game, the panel remembers whether you left it open or closed,
and the fields start empty.

Switching between Standard and Dread in the same singleplayer Custom
lobby keeps your entries. If you switch to Blitz with the panel collapsed,
editing or clearing the original seed field also updates ACT1. Switch back
to Standard or Dread and expand the panel to see the new seed or a blank
ACT1. If you switch to Blitz with the panel expanded, your per-act entries
stay intact.

Blitz runs always use the game's usual seed rules. Multiplayer lobbies keep
the original seed field and leave your singleplayer entries untouched.
The panel doesn't appear on the main menu or Character Select. Daily
challenges and runs started outside Custom Mode, including regular Dread
runs, are unaffected.

[Find each act's seed](#run-history) · [Back up a save](#seed-files) · [Troubleshoot stitching](#where-to-look-first-if-it-does-not-stitch)

## Settings

Expand the panel and select **Settings** beside the arrow. Press the
numbered button under **Random streams** to cycle through the three modes.
Select **Back** or press Esc with a panel button focused to return to the
seed fields. Esc puts focus back on **Settings**. The run uses the options
you confirmed, even after a reload. Later edits apply to the next run.

Changing one setting leaves the others alone. For example, collapsing
the panel keeps your stream policy. If a file is busy, the mod keeps
your last choice for each option and tries again the next time you
open Settings or enter the lobby.
An invalid Unicode escape affects only that setting. If the file is
damaged, the mod can recover pending choices and use defaults for
missing controls.

If the file is locked at startup, switching between Standard and Dread
keeps the current layout. Opening Settings applies the options you see
to this run. Otherwise the mod tries reading your preferences again
when you start. Once the file is available, reopening the lobby restores
the settings you left untouched.

| Random streams | Consecutive acts with the same seed | Return to the run seed after switching away |
|---|---|---|
| Continue and restore (default) | Keep going | Resume from the saved position |
| Continue on same seed | Keep going | Restart the streams |
| Reset each act (v1.0.x) | Restart for each explicitly seeded act | Restart the streams |

**Avoid repeat Ancients** is off by default. Turn it on to replace a
shared Ancient that already appeared in this run. The check also applies
when ACT3 is blank or a failed switch leaves the original rooms in place.
The mod first confirms that those rooms still match the opening seed.
The mod picks an eligible Ancient you haven't seen this run and leaves
the rest of the act intact. If none qualifies, the original stays.
Replacing an Ancient can change your choices and how the run plays out.

## How it works

**Maps** use a separate random number generator (RNG) stream for each act. The game names the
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
3. It assigns shared Ancients to all acts, then generates rooms
   in order through the target act. Only that act gets a new `RoomSet`
   in the live run.

At the start of a stitched run, the mod also replays the run seed and
compares each act with the rooms the game just generated.

When starting fresh on a seed, the mod resets the run's **RNG streams**
in place with
`Rng.LoadFromSerializable(new Rng(base, name).ToSerializable())` so
existing references stay valid.
It resets each player's streams with `Player.InitializeSeed(SEEDN)`, then
restores the accumulated card rarity and potion drop adjustments.

With **Continue and restore**, the mod snapshots the run and player
streams just before switching away from the run seed in Act 2. Returning
to that seed restores the streams. You keep your current card rarity and
potion drop odds and everything you gained or spent in Act 2. If the
room switch fails, only the map uses the requested seed. The mod keeps
the original rooms and tries to return to the run seed if needed.

**Shops and relic rewards** draw from the same `Player.RelicGrabBag`.
The game fills it once per run. `RunManager.InitializeNewRun` uses the
`up_front` stream to fill the shared bag first, then each player's bag.

Each rarity has its own queue. Rewards draw from the **front** and shops
draw from the **back** (`RelicFactory.PullNextRelicFromFront` /
`PullNextRelicFromBack`). Each draw removes a relic. `PlayerRng.Shops`
chooses the rarity for each slot. Resetting `PlayerRng.Shops` alone would
leave the shop drawing from the back of SEED1's queue.

When starting fresh on a seed, the mod sorts the remaining relics of each
rarity into the order the replay produced. It skips non-stackable relics you own, previous offers
and lost relics. Anything a modifier removed stays out of the pool. For
example, Deadly Events keeps Juzu Bracelet out of later acts.

Continuing on the same seed leaves the queues alone. Restoring a snapshot
uses the saved order without putting consumed relics back. Treasure
chests keep using the shared bag, which the mod leaves untouched.

**The root seed** (`RunRngSet.Seed`) affects monster groups, event outcomes
and monster AI. The property is read-only, so the mod writes to its backing
field to switch to the act's seed or return to the run seed for a blank act.
When you load a save, `RunRngSet.FromSave` recalculates the root from the
run seed. The mod restores the root seed the current act actually used
while preserving the saved progress of each RNG stream.

## 1.0 startup guard and failure behaviour

At startup the mod checks its patches, private fields and game version.
If a patch needs two callbacks, both must be present under the mod's
Harmony ID.

* **Required patches.** If any are missing, the mod disables itself for
  the session. A banner on the Custom Mode screen lists the missing hooks.
  If the hook for that screen is missing, check the log for the reason.
* **Private fields.** The mod checks the fields it accesses through
  reflection. It disables itself if the backing field for `RunRngSet.Seed`
  is missing, has a type other than `ulong` or can't be written. This
  prevents maps and rooms from switching while events, monster groups
  and AI still use the run seed. Continue can match the primary record by
  mode and seed alone only when both the save and the record lack a start time.
* **Game version.** Offline tests used **v0.115.0**. Newer builds trigger
  a warning and still go through the hook and field checks. Older builds
  disable the mod and display the banner.

The mod also checks the run as you play.

* **Room replay.** If any act fails the opening room check, **only maps
  use the per-act seeds** for the rest of the run. Rooms, RNG streams and
  the root seed stay on the run seed. Hover over the top-right seed to
  see the warning. The log identifies the act and the reason. The mod
  saves this result so it still applies after a restart.
* **Root seed write failure.** If the mod loses access to the root seed,
  the panel immediately shows the disabled banner. The mod logs the
  failure and stops copying seeds from the fields to the lobby.
* **Saved records.** If the mod can't restore the record, it stops
  stitching and keeps the rooms and streams the game loaded. These may
  come from different seeds. When the mod detects a problem, the readout
  and Custom Mode panel show a warning.

Stitching still works if the optional patches for the top-right seed
display or keyboard focus are missing.

## Seed files

Since 1.0, each account has its own folder under the game's `modded` directory.

```
%APPDATA%\SlayTheSpire2\<platform>\<account-id>\modded\StitchtheSpire2\
```

For Steam, the account folder is `steam\<steamid>\modded\StitchtheSpire2\`.
In the filenames, `N` is the profile number. Starting a run in profile 2
leaves profile 1's records alone.

If the game can't locate the account folder, the mod stops loading and
writes the error to the log. This keeps accounts from sharing seed files.

| File | Kept for | Contents |
|---|---|---|
| `active_run<N>.json` | One run per profile | Versions, game mode, run seed, start time, starting region choice, replay check, original inputs, per-act results, settings for this run and the snapshot of streams and relic order when needed. |
| `active_run<N>.backup.json` | One run per profile | A second copy when the start time is known. After a win or abandonment, the mod removes the matching records only if the game has finished saving and deleted both its save and its backup. |
| `history_seeds<N>.json` | Latest 300 entries per profile | Game mode, map seeds, original inputs and per-act results for finished runs, indexed by start time. |
| `settings.json` | Across sessions | Panel visibility, random stream mode and the repeat Ancient preference for new runs. |

The draft stays in memory until you exit. Each launch starts with
empty fields, even after a crash. The mod ignores any `run_seeds.json`
left by older versions and leaves it in place. Clearing the fields
doesn't change an active run.

**Close the game before moving or restoring a save.** Copy the game save,
both active records and their `.pending`, `.pending.next` and numbered
`.pending.*` files together. Preserve the original modification times.
The mod reads one account folder and won't combine separate backups.

If an older build left pending writes, release any file locks and
open that build in the original folder before upgrading. For an
active run, use **Continue** and check which act loads. For a
`history_seeds<N>.json.pending` file, open **Run History** in the
matching profile, select the run and wait for the pending file to
disappear. Close the game before moving files. Revision 1 applies
a pending write only when the saved original text matches the file
on disk. A file change number alone cannot authorize a write.

If a file is readable but can't be replaced, the mod can save changes
in a single `.pending` file beside it. The next read or save checks
those changes. There's no background retry. Continue checks staged
progress against the game save and ignores old requests to delete
the records.

If another program prevents even a read, the mod leaves the file
alone. It can retry your choices in the same session. If you quit
first, those edits may be lost. A lock at the end of a run can also
leave that entry in Run History without act labels.

If just one copy saves an act change, Continue can repair the other
once both are readable and match the run. If neither copy can be read
or updated, you may lose the latest act change when you quit.
When the panel says **Record in use**, close the program holding the file
and reload the save before moving on.

Each new stitched run has its own `run_id` in the mod's files. Even a
truncated file may contain a readable ID. If the IDs differ, keep both
files and check that you moved the right pair. To recover a missing copy
from a matching backup, reload the save.

Continue compares the game mode, seed, start time and player RNG with
the records. A backup can recover a missing or damaged primary only
with the same profile, mode, seed and exact positive start time.
If a previous run's primary survived a failed write, Continue can use
the matching backup when both records have distinct IDs and the
primary is verifiably older. If a lock hid that primary from v1.1.0,
the mod can also use a matching backup when the pending record confirms
its contents. It leaves the older primary and its pending file alone.
Only the backup receives updates, so **Save error** can still appear.
If two valid records match the same start but disagree on the run ID,
stitching stops and both files stay in place.
Records from before v1.0.5 without a mode count as Standard.

If the game closes while entering Act 3 and the save still shows Act 2,
click **Continue**. The mod checks the room counts, remaining relics,
player RNG and any recorded Act 2 room list before resuming. You
don't need to choose a snapshot. When you abandon a save from the menu,
the mod checks both files again before deleting them. Abandoning an
ordinary run leaves the previous stitched run's records alone.

Stitching follows Act 1 → Act 2 → Act 3. If a console command or another
mod skips an act or sends you back, stitching stops for that run and the
last records stay on disk. If an older record shows such a jump, Continue
leaves the records alone. To restore an earlier save, use the game save
and seed files from the same backup.

If you abandon a v1.0.x or v1.1.0 run from the menu before loading it
in v1.1.1, the mod keeps the old records. Run History can show seeds
from a v1.0.x record that matches the save, including its exact start
time and player RNG. For v1.1.0, both copies must also be identical
and pass the old checksum.

If Continue upgraded just one copy because the other was read-only,
Run History can use the upgraded copy once both are readable. The
starting options and inputs must agree, and the upgraded record must
match the save. Abandoning from the menu leaves both files intact.

If both copies upgraded and a later act change reached only one
file, the menu checks the link between the two records. When the
newer copy matches the save and confirms the earlier progress,
Run History shows the act seeds and both files stay intact.

Version 1.1.1 checks both the run's progress and its starting options.
The checksums tie the saved streams to the run, stream policy, Ancient
preference and starting region choice. If two older records agree on
progress but disagree on these options, Continue leaves both intact.

## Semantics

With **Avoid repeat Ancients** off and the same mode, ascension, profile,
unlocks and starting region rules, a full switch
reproduces the content the game generates for that act using the target seed.

* **Map.** The standard map matches the same act in a fresh run.
* **Rooms.** The event pool and its order, normal and elite encounters,
  boss and Ancient match that run's `RoomSet`. The replay accounts for
  every draw from `UpFront`, including the relic bags. Your route, event
  conditions and past encounters still affect what you see.
* **Shops and relic rewards.** The stream setting determines whether the
  mod keeps, restores or rebuilds the order of the remaining relics.
  Previous offers, items you've collected or lost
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

The top-right readout shows the current map seed. In Run History, each
act's map seed appears on one line to the left of its name. Hover over it
to see what you typed, including capitalization, characters the game
converted and fields you left blank. For example, if you entered `i9`,
the label shows `19` and the tooltip includes `i9`. A field containing
only spaces appears as **Blank** in the tooltip.

The mod saves each act's result in `history_seeds<N>.json` and marks
acts you never reached as `Unplayed`. Snapshots stay in the active record
and its backup. Other mods can still change the map
after the switch.

The mod looks up each run by profile and the start time in the game's
history filename. Runs started before v1.0.4 show only the seeds because
those versions didn't save what you typed.
If a record uses an unknown game mode, the mod skips its labels.
You can still view other runs and save new ones.
The game's history files and the display of unstitched runs stay unchanged.

## Build

You'll need the .NET 9 SDK and the game's managed assemblies. In
`Directory.Build.props`, `Sts2Dir` defaults to the Steam path used during
development. If you installed the game elsewhere, use `-p:Sts2Dir=...`
or set the `STS2_DIR` environment variable.

```powershell
dotnet build StitchtheSpire2.csproj -c Release -p:Sts2Dir="E:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64"
```

You can also use the helper scripts. Pass `-Sts2Dir` to `verify.ps1` to
select the same game directory for both builds and the test run.
Relative paths passed to the scripts start in your working directory.
See `tests/README.md` in the source tree to test a different build.

```powershell
./scripts/build.ps1          # build
./scripts/verify.ps1         # build + offline checks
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
docs/                  architecture, test matrix, Workshop copy and cover
  releases/            release notes by version
scripts/               build / verify / package helpers
```

Git ignores `archive/`, `tests/logs/` and `tests/Probes/`. These local folders
hold decompiled game code, acceptance logs and one-off experiments. None of
them ship with the mod.

Each class in `src/Hooks/` declares the Harmony patches for one part of
the game. The installer and startup checks share the 21 bindings in
`HookCatalog.All`.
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
* **All 1,525 offline checks passed** (`./scripts/verify.ps1`). The verifier
  loads the mod alongside the game assemblies. It compares each act's rooms
  with `RunManager.GenerateRooms()`, including the A10 second boss, and
  checks relic order and shop stock against a fresh run. It also tests
  modifier restrictions, seed files, version checks, replay results,
  interrupted writes, backup recovery, startup checks, runtime
  warnings, translations and every Harmony binding.
* At A0 and A10, the verifier tried 9,900 different pairs of Act 2 and
  Act 3 seeds per difficulty. At each difficulty, 110 pairs repeated an
  Ancient with **Avoid repeat Ancients** off. None did with it on.
* In Dread at A10, the verifier used seeds `1 / 19 / 22` and reloaded
  the save in Act 2. Maps, rooms, both final bosses and Dominions matched
  fresh Dread runs for the corresponding seeds.
* With Act 1 fixed at `1`, the verifier compared Acts 2 and 3 against
  fresh runs for seeds `2` through `101`. Both acts matched for all 100
  seeds, including 48 that selected a different starting region.
These checks used the v0.115.0 game assemblies on Windows. Separate
in-game tests for Revision 1 cover starting a run, continuing from
older saves and restoring a missing or damaged record from its backup.

The [test matrix](docs/TEST-MATRIX.md) covers a full run without console
shortcuts, Continue in Acts 2 and 3, death, abandonment, victory, profile
changes, profiles with few unlocks, other mods and the interface at 1080p.

Published release notes are available in the project's GitHub Releases.

## Known limitations (v1.1.1)

* **Singleplayer, one game instance.** Wait until the game closes before
  editing or replacing saves or mod files. Profiles share settings and
  the current draft. Multiplayer uses the game's seed field and leaves
  singleplayer records alone. The mod doesn't sync seeds.
* **Act 1 stays as generated.** The opening seed (SEED1) determines Act 1,
  including Neow.
* Run History needs a record from the end of the run. If the mod was
  disabled at that point or no record exists, the game shows its usual
  history screen.
* **A blank act uses the run seed.** If only the map changed in Act 2,
  a blank ACT3 leaves the original streams running in all three modes.
  If restoring the opening streams fails, the map still uses the run
  seed and the streams continue from the end of Act 2.
* With **Continue and restore**, the run seed's streams stay paused while
  Act 2 uses a different seed. In a single-seed run, those streams would
  keep advancing. Even with the same rooms, card rewards, some event
  outcomes and monster AI can differ.
* A fresh run with the target seed would have used some of its relics
  during Act 1. The mod reorders what's left in your run, so individual
  shop items and rewards may differ. Chests use the shared relic bag.
  You keep your Act 1 relics, card reward odds and record of events seen.
* Unlocks affect relics, events and encounters. Filling the relic bags
  also draws from `up_front`. If two profiles have unlocked different
  epochs, the same seed can produce different rooms.
* Different seeds can select the same Ancient. With **Avoid repeat
  Ancients** on, a replacement can differ from the target seed's Ancient.
  The option only applies to shared Ancients with a valid alternative.
* Achievements, leaderboards, replays and sharing a single seed can't
  fully describe a stitched run.
* If both seed files disappear, the save can look like an ordinary
  Custom run, especially in Act 1. You may see no warning.
* If a game update changes the generation order and the room check fails,
  the seed tooltip shows a warning and only maps switch seeds. Builds newer than
  v0.115.0 can run the mod but remain unverified. Older builds disable it.

## Where to look first if it does not stitch

Under **Singleplayer → Custom**, check that you chose **Standard** or
**Dread**, opened the panel and entered a seed in ACT2 or ACT3.
Then check the `health:` log entry.
If the startup check disabled the mod, `StitchState.TryGetActSeedText`
won't return a seed.

1. **Wrong map.** Check that `MapSeedHook` replaced the `Rng` argument in
   the `StandardActMap` constructor. Patching `CreateFor` directly can fail
   because the compiler may inline a method as small as `CreateFor`.
2. **Rooms didn't switch.** Check the rooms generated by `ActRoomReplay`
   and the result of installing them. The mod uses the game's generated
   rooms directly. It doesn't need `new RoomSet()` or `Activator`.
3. **RNG streams didn't switch.** Check the settings the run started with.
   Repeating a seed keeps the streams going by default. If you expected
   a reset, `RunRngSet.GetRng(...).LoadFromSerializable(...)`
   depends on `Rng.ToSerializable()` remaining public.
4. **Only the map matches.** If the log says `room replay failed`,
   the opening room check failed. Check the order of draws from `up_front`.
   The shared bag comes first, then each player's bag, the shared Ancients
   and each act's rooms in order. Skipping the bags shifts every later draw.
5. **Relic fallback.** Look for `keeping previous relic queue` or
   `no relic queue replay` in the log. The mod uses the game's public
   bag save and load methods to reorder remaining relics. If that fails,
   shops and rewards keep the previous queue.
6. **Continue lost the seeds.** Check the profile number, game mode, run seed and
   start time in the account's `modded` directory. The log records why
   the mod rejected a record.
