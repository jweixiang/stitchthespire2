# Architecture

## The short version

Stitching supports one game process and one writer to the account's
mod directory. Use per-act seeds in singleplayer Custom runs in Standard
or Dread. Close the game before editing or replacing files.

| Layer | Files | Responsibility |
|---|---|---|
| Entry | `src/ModEntry.cs` | load persisted state, install hooks, run the startup guard |
| Hooks | `src/Hooks/` | connect Harmony patches to game lifecycle methods, with one component per integration point |
| Core | `src/Core/` | manage run state, seed files, room replay, relic queues, health checks, logging and L10N |
| UI | `src/UI/` | the Custom Mode three-row seed box, the top-right seed readout, and the Run History seed labels |

The code below the hook layer uses plain C# and has no Harmony dependency.
That lets the offline verifier load the assembly outside Godot and test
room replay and seed files directly.

## Decision (1.0): components stay, Harmony stays where it is needed

Each component declares its targets, callbacks and health requirements.
Harmony attaches callbacks where the game has no event at the required
point in the run.

Several timing constraints in v0.115.0 rule out replacing the core patches.

* No event fires before `RunManager.GenerateMap()`.
* `Hook.BeforeActEntered` and `RunManager.ActEntered` both run after
  `SetActInternal` has generated the map.
* `Hook.ModifyGeneratedMap` can replace the map only after the game has
  generated one with the wrong seed. That requires a second generation and
  changes which map object the rest of the game sees.
* `RunManager.RunStarted` also fires for loaded runs. `SaveManager.ProfileIdChanged`
  fires after the switch has written the profile file. Moving to those events
  would require extra state or give up control over timing without adding
  functionality.
* There are no public events for ending a run, loading or abandoning a save
  or setting up the Custom Mode screen.

Revisit these patches if the game adds an event before map generation.

## How the hooks load

Nine static classes in `src/Hooks/` declare 21 bindings. Each
`HookBinding` identifies one game method, says whether the mod needs
it for stitching and names the callbacks to install.

`ModEntry.InstallHooks` walks `HookCatalog.All`. Each binding resolves
its target and callbacks at installation time. If one lookup or patch
fails, the installer logs the failure and tries the next binding.
On a retry it installs only callbacks missing for this Harmony owner.

`ModEntry.BuildRequirements` reads the same bindings for the startup
check. `ModHealth.Evaluate` checks the installed callbacks, reflected
fields and game version before `StitchState.SetEnabled` enables stitching.
The offline verifier calls the same public installer as the game.

### Hook inventory

| Component | Target | Patch | Critical | Why this seam |
|---|---|---|---|---|
| `MapSeedHook` | `StandardActMap` ctor | prefix | yes | `CreateFor` may be inlined; the ctor receives the `Rng`, so swapping it is reliable |
| `MapSeedHook` | `SpoilsActMap` ctor | transpiler | no | Spoils Map replaces the standard map and seeds its own RNG from the run root |
| `ActTransitionHook` | `RunManager.SetActInternal` | prefix | yes | apply the selected stream policy and any room or relic changes before `GenerateMap()` |
| `RunSetupHook` | `StartRunLobby.BeginRunForAllPlayersIfAllReady` | prefix | no | the lobby chooses its seed on ready-up, and a programmatic `LineEdit.Text` does not emit `text_changed` |
| `RunSetupHook` | `NCustomRunScreen.BeginRun` | prefix | yes | capture the confirmed inputs, settings and starting region choice before the game records discovery |
| `RunSetupHook` | `RunManager.SetUpNewSingleplayer` | postfix | yes | match the run to the confirmed start and check room replay before writing the first active record |
| `RunSetupHook` | `RunManager.SetUpNewMultiplayer` | postfix | no | drop singleplayer ownership when a multiplayer run replaces it |
| `SavedRunHook` | `RunManager.InitializeSavedRun` | postfix | yes | adopt the saved per-act record and restore the root seed before room RNG is built |
| `SavedRunHook` | `NMainMenu.AbandonRun` | prefix and postfix | no | capture the save shown in the menu before it refreshes, then remove matching records only if the game ran the original method |
| `RunEndHook` | `RunManager.OnEnded` | prefix and postfix | yes | capture the live run and remove its records only if that same run won or was abandoned |
| `RunHistoryHook` | `RunHistoryUtilities.CreateRunHistoryEntry` | postfix | no | the only point where a finished run's per-act seeds are still available; main-menu abandon writes a history entry through the same method |
| `RunHistoryHook` | `NMapPointHistory.LoadHistory` | postfix | no | the act rows have just been rebuilt; attach each act's seed label to the left of its row |
| `ProfileHook` | `SaveManager.InitProfileId` | postfix | yes | mods load before the profile exists; this is the first reliable profile read |
| `ProfileHook` | `SaveManager.SwitchProfileId` | prefix | yes | the old profile's in-memory run must stop stitching before the switch completes |
| `CustomRunScreenHook` | `NCustomRunScreen._Ready` | postfix | yes | attach the box, or the disabled banner, to the screen |
| `CustomRunScreenHook` | `NCustomRunScreen.GameModeChanged` | postfix | yes | restore the panel preference for Standard and Dread in singleplayer Custom Mode |
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeSingleplayer` | prefix and postfix | yes | clear any multiplayer seed before setup, then restore the singleplayer panel and draft |
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeMultiplayerAsHost` | prefix and postfix | no | clear the previous role's seed on a role change, then show the game's single seed field |
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeMultiplayerAsClient` | prefix and postfix | no | clear the field before each join, then keep the seed the game received from the host |
| `CustomRunScreenHook` | `NCustomRunScreen.UpdateGameModeDropdownOptionsAndVisibility` | postfix | no | keep focus/tab wiring correct after the game rebuilds its layout |
| `SeedReadoutHook` | `NRun._Ready` | postfix | no | vanilla writes `%DebugSeed` once from the run seed; refresh it per act |

`CustomRunScreenHook` looks up methods by name on `NCustomRunScreen`.
The two multiplayer bindings are optional. Without
them, an extra seed row may appear in the lobby, but stitching stays off.

## Can these patches become normal components instead of patches?

The lifecycle components can keep their installation and health checks
if the underlying API changes. The mod has no cards, relics or other
models to register with `ModHelper.AddModelToPool`. A future
`AbstractModel` subclass could use `ModHelper.SubscribeForRunStateHooks`
and override `BeforeActEntered`, `AfterActEntered`, `ModifyGeneratedMap`
or `AfterMapGenerated`.

The choice of API depends on when each callback runs.

| Seam | Could use an official API? | Verdict |
|---|---|---|
| new run setup | `RunManager.RunStarted` event | **Yes, with a guard.** It also fires for loaded runs, so the handler must distinguish "new" from "loaded" (a flag set by the load path). |
| multiplayer start | `RunManager.RunStarted` | **Yes.** Check `RunManager.NetService.Type`. |
| root seed / readout at act transition | `RunManager.ActEntered` event, or `Hook.BeforeActEntered` | Both fire after `SetActInternal` generates the map. The most promising option is to install rooms at `RunStarted`, when the game generates all acts, then switch the root seed at `ActEntered` before entering the map room. The timing change needs in-game testing. |
| map seed | `Hook.ModifyGeneratedMap` via a run-hook `AbstractModel` | The game would generate a map with the wrong seed before the hook could replace it. Keep the constructor prefix unless the official API is required. It generates the map once and matches `CreateFor` exactly. |
| profile switch | `SaveManager.ProfileIdChanged` event | The event fires after `SwitchProfileId` writes the profile file. Only the current prefix guarantees that code running inside the switch sees the new profile. |
| saved run load | none | **No.** `InitializeSavedRun` is private and has no event. |
| run end / saved-run abandon | none | **No.** No `RunEnded` event in this build. |
| Custom Mode screen | none (`_Ready`/initializers are plain methods) | **No clean event.** A Godot scene-tree signal could detect the screen, but it is more fragile than the `_Ready` hook. |

Any move to `ModifyGeneratedMap` needs an in-game comparison because
it changes which map object other game code sees.

## Seed and run state

`StitchState.SupportsLobby` limits the panel and ACT1 override to
singleplayer Custom lobbies in Standard or Dread. Multiplayer uses the
game's own seed field. The mod doesn't synchronize seeds between clients.
Starting or ending a multiplayer run leaves singleplayer records on disk.

The game can reuse the same `NCustomRunScreen` for several lobbies.
`SeedPanel` caches the controls and original layout for each screen in a
`ConditionalWeakTable`. Once the lobby opens, the panel can move the
native ACT1 row into the seed list and restore the singleplayer draft.
Collapsing the panel or joining multiplayer puts the row back in its
original position. Multiplayer never receives the singleplayer draft.

With the panel open, `RunSetupHook` passes `null` for a blank or whitespace-only
ACT1 so the game can pick a random seed. Both modes use
`StandardActMap`. The transition prefix installs the target rooms before
`DreadRunModel.BeforeActEntered` reads `ActModel.DominionBossEncounter`.
On Continue, the game applies the Dominion from the saved bosses.

If Spoils Map replaces Act 2's map, the constructor patch changes the
seed passed to the `spoils_map` RNG. This matters when only the map
switches seeds and the run root stays on ACT1. The patch requires one
matching RNG construction. If that changes, the startup check reports
the missing optional patch and leaves standard maps available.

`StitchState` keeps the seeds you're editing separate from those in use.

* `DraftSeeds` holds the three Custom Mode fields in memory. Startup
  clears the draft. Edits and shutdown need no file operations. The mod
  leaves any legacy `run_seeds.json` and its pending files untouched.
* `ActiveSeeds` holds the seeds used to start the current run.
  `active_runN.json` preserves them for Continue.

`SeedPanel.Options` saves `stream_policy` and `avoid_repeat_ancients` in
`settings.json`. New runs default to `Resume` with repeat avoidance off.
Continue uses the preferences saved in the active record. Runs from
1.0.x lack both fields and keep `Reset` with repeat avoidance off.

If another program locks the settings at startup, the mod tries again
when the lobby opens. Switching modes in that lobby preserves the layout.
Opening Settings keeps the displayed choices for the rest of this lobby.
Otherwise, the mod retries the read when the player confirms the run.
The mod keeps explicit edits while the file is locked. The next lobby
can apply the saved layout and any untouched preferences.

ACT2 and ACT3 copy `MaxLength` from the native ACT1 field. The panel
updates focus on both the mode dropdown and its positioner because
the game copies neighbours only on visibility changes. Opening Settings
focuses the policy button. While Settings is open, the panel buttons
consume Esc or cancel, restore the seed rows and focus Settings.

When the player confirms a stitched run, the `NCustomRunScreen.BeginRun`
prefix copies the seed fields and both preferences. It marks the starting
region as fixed if the player chose it or the game forced a first discovery.
The `RunManager.SetUpNewSingleplayer` postfix matches the run to that
snapshot by the modifier list reference passed to `BeginRun`. The actual
run seed, game mode and profile must also match. Later lobby edits can't
change the confirmed inputs.

For finished runs, `history_seedsN.json` maps the latest 300 start
times per profile to the seeds used. The mod updates history when
the game creates a history entry, including main-menu abandonment.
The UI shows one seed per act. A whitespace-only input appears as
**Blank** in the tooltip. The game's own `.run` files stay untouched.
Before merging, the reader rejects duplicate fields and duplicate
start-time keys, including escaped spellings of the same key. The UI
checks just the selected row and its key so another damaged row does
not hide a valid run.

`StitchState.Storage` resolves the account's data directory and validates
records. Each profile has its own active record, backup and history.
Profiles share settings and the session draft.
The offline verifier sets `StitchState.DataDirectoryOverride` and
`StitchState.ProfileIdOverride` to select a test directory and profile.

`StitchState.Checkpoints` matches both copies to the saved act.
`StitchState.Settings` tracks the controls the player edited.
`SeedFileStore` replaces files atomically and checks ownership before
writing or removing the primary and backup.

For a random start, `ActRoomReplay` uses the target seed's `act_selection`
stream to pick from the unlocked first regions. It keeps the live region
for manual choices, first discoveries and overrides. All of this happens
on temporary copies.

The replay draws from `up_front` in the game's order. It fills the
shared bag and the player's bag, selects shared Ancients, then generates
rooms through the target act. Only the opening check needs to compare
every act. The result holds the target `RoomSet`, its shared Ancient
subset and the player's relic bag.

`RelicBagStitch` takes the live player's remaining relic IDs from
`ToSerializable()`, drops owned non-stackables, offers and losses, then
sorts each rarity by the replay's order. Relics missing from the live bag
stay out, including removals by modifiers such as Deadly Events. The
public `LoadFromSerializable()` applies that order to the existing bag.
The original snapshot is available for rollback. Neither the shared chest
bag nor the modifier setup hooks are touched.

### Stream policy at act transitions

`ActTransitionHook` ignores duplicate calls for the same act. It switches
seeds only when the game advances one act. A forced skip or return stops
stitching for the live run before any rooms, streams or seed files change.
The game can still load the last normal save.

For seeds A and B, the third act depends on the selected policy.

| Policy | A / B / B | A / B / A or A / B / blank |
|---|---|---|
| `Reset` | Restart B's streams and reorder remaining relics for B. | Restart A's streams and reorder remaining relics for A. |
| `Continue` | Install B's Act 3 rooms and keep its streams and relic queue at their current positions. | Restart A as in `Reset`. |
| `Resume` | Continue B as in `Continue`. | Restore A's streams and remaining relic order from the end of Act 1. |

The comparison uses canonical seeds and the streams that actually switched.
If Act 2 only changed the map, a blank Act 3 leaves A's streams alone.
With either continuation policy, entering A explicitly also keeps A's
original rooms. An empty field always uses those rooms.

Before switching seeds, the hook saves the player's RNG and odds
objects. It checks that initialization replaced both objects and set
the requested player seed. This catches a skipped initializer even
when resetting to the same seed. If the switch fails, the hook puts
the original objects back through their setters
and restores the run's stream counters. If the setters are unavailable,
the hook declines the switch before changing the root seed.

Under `Resume`, `RunSeedSnapshot` captures the run and player streams and
the player's relic order before switching away from A in Act 2. A first
switch in Act 3 needs no snapshot because there is no later act.
Only a successful switch commits `run_seed_snapshot` to the active record and
its backup. Continue validates it against A and discards it when loading
a save from before that switch. Restoring A preserves current card rarity
and potion odds and excludes relics removed since the switch.

The snapshot needs all four relic queues, even if some are empty. After
the switch, each remaining base-game relic in the save must also appear in
the snapshot under its usual rarity. If restoring A fails, the mod rolls
the streams back to B. For a blank ACT3, `MapSeedHook` uses A directly
so the map still matches the readout and Run History.

### Repeat Ancients

When enabled, `AncientSelection` compares the target Ancient with those
in the actual earlier acts. Only a repeated member of the target act's
shared subset can change. Candidates come from that act's unlocked
Ancients and its assigned shared subset, excluding earlier IDs. A separate
RNG uses the target seed and act index to pick from the sorted IDs.

Selection runs after room replay and leaves both bosses and the rest of
the room set intact. For original rooms, the mod first checks the saved
room IDs against a fresh replay of the opening seed. It skips tutorials,
untrusted replays, mismatches and empty candidate lists. The game saves
the chosen Ancient with the rooms, so Continue never rerolls it.

## Adding a hook

1. In `src/Hooks/`, return one `HookBinding` per target from the hook's
   static `Bindings()` method. Supply the target lookup, the `critical`
   flag and callback factories such as `prefix: static () => BeforeEnded`.
2. For a new hook class, include `.. MyHook.Bindings(),` in `HookCatalog.All`.
3. Add or extend a check in `tests/Verify/Program.cs` if the target is new.
4. Run `./scripts/verify.ps1`. The startup guard will also report a missing
   critical target in game through the Custom Mode banner.

## Startup guard

After installation, `ModHealth` checks the bindings, reflected fields and
game version once. For each binding, it checks the Harmony owner and
the exact method in every declared prefix, postfix and transpiler slot.
A surviving postfix alone cannot satisfy a binding that also needs a prefix.

* A missing required binding or field sets the state to `Disabled`. Stitching
  stops and the Custom Mode screen explains why.
* A missing optional binding sets the state to `Degraded`. Stitching continues.
* Game versions below `0.115.0` trigger `Disabled`. Newer builds run as
  `Unverified` with one warning. The tested build `0.115.0` reports `Ok`.

The mod uses `RunRngSet.<Seed>k__BackingField` to switch the root seed.
It also requires `ActModel._rooms` and `ActModel._sharedAncientSubset` to
verify room changes and restore both original references if a setter
fails. The game installs the room set directly and copies the shared
Ancients into a new list. The mod checks the room reference, the new
list and its contents before reporting success.
If `RunManager._startTime` is unavailable, the mod writes zero.
Continue can match by mode and seed alone only when both the primary and
the game save have no start time. Backup recovery requires an exact match
between two positive start times.

During play, `ModHealth` raises `Changed` when the state becomes `Degraded`
or `Disabled`. The Custom Mode panel listens for that event. If a root seed
write fails, the panel immediately switches to the same banner used at
startup. The mod reads `ModVersion` from the assembly's informational
version to keep the project `Version`, manifest and saved records in sync.

## Replay verdict and Continue

Once the game has generated the rooms for a new stitched run,
`ActRoomReplay.VerifyAgainstLiveRun` generates all three acts in one
replay and compares each act's rooms with the live ones, including
the second boss at Ascension 10. If the check fails or throws, only
maps use per-act seeds for the rest of the run. The mod waits for this
verdict before it first writes `active_runN.json` and, for a positive
start time, its backup. Both copies carry the verdict in `replay_trusted`.

Continue restores RNG state mid-run, so it can't repeat the opening check.
`AdoptFromSave` restores the saved verdict. The seed tooltip shows a failed
check alongside any record notice.

The primary and backup use the same progress checks. If the only
record from this run stops before the saved act, Continue reports a
mismatch and leaves the files and random streams untouched. An unrelated
record from a previous run doesn't trigger that warning.

Older builds could leave one copy with a provisional pass and the other
with the final failure. When the run ID and plan checksum match and the
provisional copy still shows the initial state, the final verdict takes
precedence.
If the copy with that verdict doesn't cover the saved act, Continue
stops stitching.

Schema 1 keeps `fixed_first_act` and the zero-based `reseeded_acts` mask.
Version 1.0.4 adds `inputs` with the literal field values and `results`
with the named `ActOutcome` of each act. The mask is derived from those
outcomes for older readers. The seed fields still hold canonical values.
The history store keeps effective map seeds alongside the same two arrays.
An unplayed act is explicitly marked. Older history entries still show
just their seed. When upgrading an earlier record, the mod stores
`[null, act2, act3]` for validation. A null first input means the original
spelling is unknown for all three acts. A field left blank in the panel
is an empty string. History omits the input line for unknown spelling.

Version 1.0.5 stores `game_mode` in the active record, backup and history
entries. Earlier records without that field count as Standard. If an active
record from 1.0.5 or later lacks that field, Continue checks for a backup.
The history UI checks the mode and run seed against the game's entry
before adding labels.

Continue checks the schema and version before decoding the mode or
snapshot. An incompatible primary stops recovery. If the primary belongs
to another run, Continue needs proof that it predates the save and
that the backup belongs to the current run, as described below. Missing
files alone are normal for an unstitched Custom run. If a live
session or the player's RNG reveals a lost record, the mod warns
the player and stops stitching.

Before restoring any streams, the mod compares the loaded run's seed,
act, player RNG and known start time with the save. A late end callback
cannot claim a new run just because its seed and start time match.

Each new run gets a `run_id`. Both mod files store it before the progress
fields so even a truncated file can identify a different run. A complete
GUID still counts as conflicting evidence if the closing quote is missing.
Only top-level fields count. A repeated identity field prevents recovery
from that record, even if the last value matches. A damaged record can
rule out a repair, but it can't establish ownership.

The `plan_checksum` covers the ID, run seed, start time, mode, stream policy,
Ancient setting and first region choice. The `progress_checksum` covers
the plan checksum, both later seeds, literal inputs, outcomes, replay
verdict, switch mask, suspended streams, relic order and act boundaries from
the first write. Each later seed must also match its input. A run ID
requires both checksums even if the version field is missing.

### Matching the saved act

The mod can write the Act 3 record before the game saves Act 3. Continue
uses the act in the game save, even when both writes fall in the same
second. Loading Act 2 in this case discards the Act 3 outcome. If the
game still has an Act 1 save, the next transition captures fresh streams.

Continue reads both files. If their text matches, it parses and checks
the record once. If the result would write the same text to both files
and no pending operation needs attention, Continue leaves them in place.
A repair, an upgrade or a rollback still goes through the normal writer.

Each file stores at most two transitions. The JSON names and field order
remain part of the checksum. `visit` holds the entry conditions for the
current act. `before_backtrack` describes the previous act. In Act 3,
`earlier_visits` can hold one entry for Act 1. Each transition links to
the previous progress checksum. With `Resume`, new records store the
opening streams and relic order once in `run_seed_snapshot`. The reader
can still verify earlier files that repeated this data.

Continue, Run History and menu abandon compare the saved player seed,
room counts and remaining relics with each record. If the record includes
the Act 2 room list at departure, they check it against both Act 2 and
Act 3 saves. A linked newer record can show that a relic
was still available on departure, ruling out a save that the older copy
alone would have accepted. The menu checks a copy of the outcomes so
inspecting an older save leaves the live game alone.

Upgrades preserve the original run ID, including its absence. A v1.1.0
record and a new run with an ID cannot be two stages of the same upgrade.
If both pass the save checks but disagree on the plan or only one has an
ID, Continue leaves the files alone. A later departure can rule out an
older save even when neither copy has an ID.

Before v1.0.4, the mod did not record individual act outcomes. After
checking the original file, the reader infers them from the replay verdict
and any switch mask. If both copies match the save after a partial
upgrade, the recorded outcome takes precedence over that inference.

The v1.1.0 progress checksum omits act outcomes. Two equal checksums
therefore cannot resolve a disagreement about a relic fallback. When
only one v1.1.0 copy reached Act 2 before an exit, loading Act 1 retires
that copy's snapshot even if the other file still matches Act 1.

When Continue discards later progress, it assigns a revision above both
files. `superseded_progress` records the checksums of the discarded
copies. If a read-only file missed the update, drawing the same relic
again cannot bring back the old shuffle. The reader leaves both files
alone if it detects a forced skip or return in a valid older record.

Runs with a positive start time have a second atomic copy in
`active_runN.backup.json`. Recovery from a missing or damaged primary
requires a match on profile, mode, seed and exact positive start time.
Continue checks both copies before repairing either. If a lock prevents
the comparison, Continue reports the lock and queues no replacement.

### Writing and recovering seed files

`SeedFileStore` flushes a temporary file to disk and renames it over
the destination in the same directory. Each file is atomic. The game
can still exit between the two writes, so Continue checks both records.
The mod has no timer, work queue or background writer.

`ActivePair` remembers the text it read or wrote for each owned file.
If a file changes, the mod stops the write. If one copy goes missing,
the surviving copy can still record the next act. A failed save raises
a warning.

After a defeat, an opening write may reach only one file. Continue
and Run History can use the new copy when both run IDs are present
and distinct, the old record passes its integrity checks, and its
positive start time predates the save. The new copy must match the
save. If the seed, mode and start time match but the IDs differ,
neither copy takes priority. The mod leaves both files intact.

If neither copy can be replaced, the store tries to stage the new
record beside each readable original. It also stages a new run over
an old one when necessary and updates any existing staged transition.
Only Continue can publish recovered progress after checking the game
save. Reads ignore old requests to delete a file, even if a restored
copy has the same contents and timestamp. If staging fails, the last
change can be lost on exit.

Settings edits merge by field. History entries merge by start time in
the current profile. A pending history row must give the run seed and
all three act seeds. The first act must match the run seed. When
present, inputs and outcomes must each have three entries. The later
inputs must resolve to the recorded seeds, including blanks that
inherit the run seed. Older entries already on disk remain readable.

On the next read or write, the mod checks the
original text, length and modification time. It skips an edit that
lacks the original text, even when the size and time match. If a
file cannot be read, settings can retry in the same session. A run
that ends while history is unreadable may lack act labels. Each
target needs at most one new `.pending` file.

Older builds could also create `.pending.next` and numbered files.
The reader starts with the newest and follows earlier links for
settings and history. It removes the oldest files first.
Revision 1 never queries the Windows change journal. A pending record
with only a change number cannot replace a file. The reader keeps
`OriginalChange` so a nonzero value cannot qualify for the v1.1.0
backup check below.

An exclusive lock at startup could leave v1.1.0 without either the
original text or a change number. If both records lack IDs and the
primary is verifiably older, Continue can use a separate backup that
matches the save and the staged v1.1.0 text exactly. After upgrading
the backup, Continue checks its plan, literal inputs and replay verdict
against that same staged record. Only the backup receives updates.
The mod reports the failed primary write and keeps the old primary
and its pending file.

At the main menu, the network service can still refer to an earlier
session. The abandon prefix captures the selected save and both
records. History can use a matching backup if the primary is locked,
or an intact copy if the other is truncated and the readable fields
agree. The truncated file can't authorize deletion.

For an untouched v1.0.x save, menu history requires an exact positive
start time and matching progress. If v1.0.3 switch masks disagree,
the saved player RNG can distinguish the two outcomes. For v1.1.0,
both copies must be identical and pass the original v1.1.0 checksum.
If Continue upgraded only one copy, the menu checks the original and
upgraded formats separately. The start times, plans, inputs and replay
verdicts must agree. The upgraded copy must cover the saved act and
pass the same progress checks as Continue. A pair containing a legacy
record never authorizes deletion from the menu.

After both copies upgrade, they still lack a run ID. If only one
records a later transition, the menu can match the older progress
checksum against either of the two earlier acts in the newer record.
An explicit rollback supersedes the discarded progress. The newer
record must cover the selected save. This evidence can supply history
labels, but the mod keeps both files and releases the live run.

The postfix checks the profile and both records again. The mod must
have been enabled at both hooks and the original game method must
have run. A victory or abandonment only clears matching records once
the game has finished saving and removed both its save and backup.
An ordinary run leaves previous stitched records intact. To skip a
spurious warning, the menu verifies that the records predate the
selected save and agree on identity, plan and replay verdict. This
check cannot authorize recovery or deletion.

## Verification

`tests/Verify` loads the built mod alongside the game assemblies and
installs hooks through `ModEntry.InstallHooks`. It compares room replay,
relic order and shop stock against fresh runs. It also checks startup
failures, localization, locked files and interrupted act changes.
The [in-game matrix](TEST-MATRIX.md) covers interface layout,
navigation and full runs.

The local projects in `tests/Probes/` are one-off experiments. Git
ignores them and the solution and release checks exclude them.
