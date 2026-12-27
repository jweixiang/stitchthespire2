# Architecture

## The short version

Each of the mod's four layers has a separate job.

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

Keep the component layer in 1.0. Use Harmony wherever the official API
can't run code at the point the mod needs it.

* A **component** groups the target method, whether it's required, the
  installation code, the health check and the documentation.
* **Harmony** attaches the component's callback to a game method when
  there's no suitable official event.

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
* There are no public events for ending a run, loading or abandoning a save,
  quitting or setting up the Custom Mode screen.

Revisit the decision if the game adds a hook before map generation.
The migration options under "Can these patches become normal components"
are for that eventuality. They aren't pending work for 1.0.

## What `src/Hooks/` is (it was `src/Patches/`)

The mod changes when and how the game generates a run. It adds no cards,
relics, characters or other content models, so it patches lifecycle methods
with Harmony.

The name `Hooks/` describes the part of the game each component handles.
A patch is how that component connects to the game. Each file declares
the following details.

* the target method it needs,
* whether the mod can still stitch without it,
* which patch callback implements it,
* its own documentation comment.

`ModEntry` no longer maintains a separate list of required patches.
`HookCatalog` lists every hook, and `ModHealth` reads that catalog.

### Component model

```text
ModEntry.Initialize()
  └─ InstallHooks(harmony)
       └─ HookCatalog.All          // 10 components, 19 bindings
            └─ ModHook.Install()
                 └─ HookBinding.Install()  // resolve target, apply Harmony patch
  └─ ModHealth.Evaluate(HookCatalog.Requirements(), field requirements)
  └─ StitchState.SetEnabled(ModHealth.Usable)
```

* `HookBinding` describes a target method, its patch type, whether it's
  required, how to resolve it on demand and how to apply the patch. If
  resolution fails or `Harmony.Patch` throws, the startup check reports
  the failure instead of letting the exception escape.
* `ModHook` groups the bindings for one feature so you can add, read and
  test them together.
* `HookCatalog` lists the components. `Requirements()` builds the startup
  checks from their bindings, keeping the checks in sync with installation.
* `ModEntry.InstallHooks` is public so `tests/Verify` can install hooks
  exactly as the game does.

### Hook inventory

| Component | Target | Patch | Critical | Why this seam |
|---|---|---|---|---|
| `MapSeedHook` | `StandardActMap` ctor | prefix | yes | `CreateFor` may be inlined; the ctor receives the `Rng`, so swapping it is reliable |
| `ActTransitionHook` | `RunManager.SetActInternal` | prefix | yes | apply the selected stream policy and any room or relic changes before `GenerateMap()` |
| `RunSetupHook` | `StartRunLobby.BeginRunForAllPlayersIfAllReady` | prefix | no | the lobby chooses its seed on ready-up, and a programmatic `LineEdit.Text` does not emit `text_changed` |
| `RunSetupHook` | `NCustomRunScreen.BeginRun` | prefix | yes | capture explicit or first-discovery region selection before the run starts |
| `RunSetupHook` | `RunManager.SetUpNewSingleplayer` | postfix | yes | snapshot the draft and self-check the replay as soon as the run exists |
| `RunSetupHook` | `RunManager.SetUpNewMultiplayer` | postfix | no | drop singleplayer ownership when a multiplayer run replaces it |
| `SavedRunHook` | `RunManager.InitializeSavedRun` | postfix | yes | adopt the saved per-act record and restore the root seed before room RNG is built |
| `SavedRunHook` | `NMainMenu.AbandonRun` | postfix | no | abandoning a *saved* run never calls `OnEnded`, so the record must be deleted here |
| `RunEndHook` | `RunManager.OnEnded` | postfix | yes | victory/abandon deletes the active-run record |
| `RunHistoryHook` | `RunHistoryUtilities.CreateRunHistoryEntry` | postfix | no | the only point where a finished run's per-act seeds are still available; main-menu abandon writes a history entry through the same method |
| `RunHistoryHook` | `NMapPointHistory.LoadHistory` | postfix | no | the act rows have just been rebuilt; attach each act's seed label to the left of its row |
| `ProfileHook` | `SaveManager.InitProfileId` | postfix | yes | mods load before the profile exists; this is the first reliable profile read |
| `ProfileHook` | `SaveManager.SwitchProfileId` | prefix | yes | the old profile's in-memory run must stop stitching before the switch completes |
| `CustomRunScreenHook` | `NCustomRunScreen._Ready` | postfix | yes | attach the box, or the disabled banner, to the screen |
| `CustomRunScreenHook` | `NCustomRunScreen.GameModeChanged` | postfix | yes | restore the panel preference for Standard and Dread in singleplayer Custom Mode |
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeSingleplayer` | postfix | yes | apply the remembered mode and seed rows |
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeMultiplayerAsHost/Client` | postfix | no | force the vanilla single-seed layout in multiplayer |
| `CustomRunScreenHook` | `NCustomRunScreen.UpdateGameModeDropdownOptionsAndVisibility` | postfix | no | keep focus/tab wiring correct after the game rebuilds its layout |
| `SeedReadoutHook` | `NRun._Ready` | postfix | no | vanilla writes `%DebugSeed` once from the run seed; refresh it per act |
| `QuitHook` | `NGame.Quit` | prefix | no | empty the session seed mirror on a clean exit |

`CustomRunScreenHook` looks up the screen type by name. If a build lacks
`NCustomRunScreen`, that lookup can report "no panel" without failing to
load the type directly. The two multiplayer bindings are optional. Without
them, an extra seed row may appear in the lobby, but stitching stays off.

## Can these patches become normal components instead of patches?

That depends on what "component" means here.

1. A **lifecycle component** owns installation and health checks. That's how
   `src/Hooks/` already works, and that structure can stay if the underlying
   mechanism changes.
2. A **game content component** uses the official mod API. This mod has
   no cards, relics or other content to register with `ModHelper.AddModelToPool`.
   It could use `ModHelper.SubscribeForRunStateHooks` with an `AbstractModel`
   subclass. Its `Hook.*` overrides could then handle `BeforeActEntered`,
   `AfterActEntered`, `ModifyGeneratedMap` and `AfterMapGenerated`.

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
| quit | none | **No.** `NGame.Quit` has no event. |

In v0.115.0, neither map generation nor act transitions expose a public
"before generation" event. Both still require Harmony. The component layer
gives these patches a common structure for installation and testing.

If a future version lets us remove patches, try the changes in this order.

1. Move new-run and multiplayer setup to `RunStarted` (one subscription replaces
   two patch bindings).
2. Move room installation to `RunStarted` and root-seed/readout switching to
   `ActEntered`, leaving `MapSeedHook` as the only core patch.
3. Only then consider `ModifyGeneratedMap`, and only with a full in-game matrix
   run, because it changes which map object the rest of the game sees.

## Seed and run state

`StitchState.SupportsLobby` limits the panel and ACT1 override to
singleplayer Custom lobbies in Standard or Dread. With the panel open,
`RunSetupHook` passes `null` to the lobby for a blank or whitespace-only
ACT1 so the game can pick a random seed. Both modes use
`StandardActMap`. The transition prefix installs the target rooms before
`DreadRunModel.BeforeActEntered` reads `ActModel.DominionBossEncounter`.
On Continue, the game applies the Dominion from the saved bosses.

`StitchState` keeps the seeds you're editing separate from those in use.

* `DraftSeeds` holds the three Custom Mode fields. Each edit updates
  `run_seeds.json`. Startup and exit both clear the draft.
* `ActiveSeeds` holds the seeds used to start the current run.
  `active_runN.json` preserves them for Continue.

`SeedPanel.Options` saves `stream_policy` and `avoid_repeat_ancients` in
`settings.json`. New runs default to `Resume` with repeat avoidance off.
`BeginRunWithSelection` copies both preferences into the active record.
Continue uses those saved values. Runs from 1.0.x lack both fields and
keep `Reset` with repeat avoidance off.

For finished runs, `history_seedsN.json` maps each start time to the seeds
used in that run. The mod updates this file just after the game saves a
history entry, including when the player abandons a run from the main menu.
It keeps the newest entries. Only the Run History labels read this file,
and the game's own `.run` files stay untouched.

`StitchState.Storage` handles account paths, atomic writes, record validation
and settings. Keeping this part of the partial class in a separate file
makes the run and act logic easier to follow.

For a random start, `ActRoomReplay` uses the target seed's `act_selection`
stream to pick from the unlocked first regions. It keeps the live region
for manual choices, first discoveries and overrides. All of this happens
on temporary copies.

The replay draws from `up_front` in the game's order, starting with relic
bags, then shared Ancients, then acts 1 through N. It returns the target
`RoomSet` and the resulting relic queues, or reports why it failed. At
startup, the mod replays the run seed and compares the rooms with the ones
the game just generated. If they differ, only maps use per-act seeds.

`RelicBagStitch` takes the live player's remaining relic IDs from
`ToSerializable()`, drops owned non-stackables, offers and losses, then
sorts each rarity by the replay's order. Relics missing from the live bag
stay out, including removals by modifiers such as Deadly Events. The
public `LoadFromSerializable()` applies that order to the existing bag.
The original snapshot is available for rollback. Neither the shared chest
bag nor the modifier setup hooks are touched.

### Stream policy at act transitions

`ActTransitionHook` ignores duplicate entries into the current act. If
another mod sends the player back, the hook keeps the target act's rooms
and switches to the streams recorded for that act. Map-only acts use
the opening streams. The hook uses the opening snapshot when available.
It resets later outcomes and restores the opening rooms for later acts
that had switched seeds, so a failed replay on re-entry has a fallback.
When choosing an Ancient, the hook skips acts the player never entered.
On a backward transition it also undoes replacements in later acts.
For a first visit to Act 2 from Act 3, the source of the live streams is
Act 3. This keeps same-seed counters and relic queues in place.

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

Under `Resume`, `RunSeedSnapshot` captures the run and player streams and
the player's relic order just before the first switch away from A, even
if that happens in Act 3. Only
a successful switch commits `run_seed_snapshot` to the active record and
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

1. Add a `ModHook` subclass in `src/Hooks/`, with a `Component` name and one
   `HookBinding` per target. Use `HookPatch.Prefix` / `HookPatch.Postfix` for
   the apply action.
2. Add the component to `HookCatalog.All`.
3. Add or extend a check in `tests/Verify/Program.cs` if the target is new.
4. Run `./scripts/verify.ps1`. The startup guard will also report a missing
   critical target in game through the Custom Mode banner.

## Startup guard

After installation, `ModHealth` checks the bindings, reflected fields and
game version once.

* A missing required binding or field sets the state to `Disabled`. Stitching
  stops and the Custom Mode screen explains why.
* A missing optional binding sets the state to `Degraded`. Stitching continues.
* Game versions below `0.115.0` trigger `Disabled`. Newer builds run as
  `Unverified` with one warning. The tested build `0.115.0` reports `Ok`.

Two fields are required. The mod uses `RunRngSet.<Seed>k__BackingField` to
switch the root seed and `ActModel._sharedAncientSubset` to roll back room
changes. If `RunManager._startTime` is unavailable, the mod writes zero.
Continue can match by mode and seed alone only when both the primary and
the game save have no start time. Backup recovery requires an exact match
between two positive start times.

During play, `ModHealth` raises `Changed` when the state becomes `Degraded`
or `Disabled`. The Custom Mode panel listens for that event. If a root seed
write fails, the panel immediately switches to the same banner used at
startup. The mod reads `ModVersion` from the assembly's informational
version to keep the project `Version`, manifest and saved records in sync.

## Replay verdict and Continue

Continue restores RNG state from the middle of a run, so it can't repeat
the startup check. In `active_runN.json`, `replay_trusted` holds the result.
`BeginRun` writes the initial value, and the mod updates it after
`VerifyAgainstLiveRun`. `AdoptFromSave` restores that result. If the
original check failed, the run still stitches only maps after a restart.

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

Mod 1.1.x reads schema 1 active records from 1.0.x and 1.1.x. Continue
checks the schema and versions before decoding the game mode or snapshot.
An unknown mode in a future format cannot trigger recovery from an older
backup. All released formats include the three seed fields. Records from
1.0.4 onward require `inputs`, `results`, `fixed_first_act` and
`replay_trusted`. Records from 1.1.x also require both options. The
canonical inputs for Acts 2 and 3 must match their stored seeds, even
after the acts have been played. The `progress_checksum` field detects
changes to these seeds, the original inputs, the suspended streams, relic
order and backward transition data. If two older unsigned 1.1 records
disagree about the same progress, Continue leaves both copies intact.
After a successful restore, 1.1.0 rewrites the record with
`mod_version` set to `1.1.0`. Mod 1.0.x rejects the rewritten record.

`StitchState.Resume` discards outcomes beyond the saved act in case a
transition reached disk before the game saved. For 1.0.3 it reads the mask.
For earlier versions it uses the replay verdict and configured seeds.
It compares the loaded solo player's RNG seed with the hash of the expected
seed text before applying the root. The saved streams remain untouched.

Before a backward transition, the mod saves one `before_backtrack`
checkpoint with the previous outcomes, switch mask and opening snapshot.
If the game still has a save in the later act, Continue can recover it.
For an A/B/A run, the `second_departure` field records a digest of the
streams, reward odds and remaining relics at the end of Act 2. It lets
Continue recognize that earlier save after a return to B has updated the
suspended A streams.

For runs with a positive start time, each update also writes a second
atomic copy at `active_runN.backup.json`. A missing or unreadable primary
permits recovery only for the same profile, mode, seed and exact nonzero start
time. A readable primary can lag behind the save if a staged change was
lost. In that case the backup must cover the saved act and match the
player's RNG, act seeds, inputs and options. A failed self-check in a
matching backup also takes precedence over the initial provisional pass.
A mismatched or incompatible primary stops recovery. Missing files
alone are normal for an unstitched run in Custom Mode. An active session or a
different player RNG seed can reveal a lost record when both copies are
gone. The mod warns in the readout and panel and stops stitching in that
case. It never reconstructs a seed string from RNG state.

### Locked seed files

`SeedFileStore` replaces each JSON file atomically. If a reader blocks
replacement, the mod writes the change to `<path>.pending` and retries
in the background at intervals of up to five seconds. If the staging
file is locked, the latest change goes to `<path>.pending.next`. These
two names count as slots 1 and 2. If the newest slot is locked, the mod
creates the next numbered file, starting with `<path>.pending.0000000000000003`.
It flushes the temporary file to disk before renaming it. Later writes
reuse the highest slot until that file is locked too.

The primary and backup update independently. Each retry uses the original
path and serialized data. A later write or deletion supersedes the queued
operation. After a restart, the highest slot wins regardless of file
timestamps or gaps in the sequence. Cleanup runs oldest first and stops
at a locked file so a restart cannot expose an obsolete operation.

On startup, the mod checks pending files for each profile's active
record and backup. A pending write depends on its original file. If the
file is gone, the mod removes the staging slots, even if the player never
selects Continue. A locked slot goes back into the retry queue. Cleanup
stops if the target reappears. Before retrying, the mod also checks the
highest slot number, modification time and file size. If any of them
changed, it leaves the newer write for recovery. A read error alone does
not establish that a file is missing. Settings and history use their own
recovery paths.

Settings and history resume pending writes on read. If a pending update
is unreadable, the next slot records which earlier slot it depends on.
History updates merge by start time once the entries are readable. If the
settings file was locked at startup, only the controls the player edited
are written back. If the directory
cannot accept a new file, the mod reports the write error and retries in
memory while the game runs.

Continue checks for staged changes even after a restart. They apply only
if the original file still matches its saved size, modification time and,
when readable, contents. The normal record checks still apply. If an
exclusive lock prevents checking the original during recovery, Continue
reports the lock and leaves both copies alone. For an old pending write
with no original text, the mod checks earlier slots for that text and
refuses to overwrite an incompatible active record.

At the main menu, the previous session's network service may still exist.
History uses the saved run's players and identity once the live session
has ended. If the primary is locked, history can use a matching backup
before abandonment clears the active records.

## Verification

`tests/Verify` loads the built assembly next to the real game assemblies,
installs hooks through `ModEntry.InstallHooks`, and checks:

* replay vs. `RunManager.GenerateRooms()` for every act, including A10;
* the replayed relic queue vs. a fresh run's bag, its shop stock, the run-seed
  restore on a blank act, and the owned/seen exclusions;
* seed-file lifecycle, record versioning, profile isolation;
* the saved replay verdict, map-only fallback and the health notification;
* every hook binding and the startup guard states;
* localization tables and version consistency.

The local probe projects under `tests/Probes/` are historical one-off experiments
(seed generation, reflection probing); they are gitignored and are not part of
the release gate, the published repository, or the solution.
