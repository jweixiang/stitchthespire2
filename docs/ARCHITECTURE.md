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
| `ActTransitionHook` | `RunManager.SetActInternal` | prefix | yes | root seed, rooms and the relic queue must change before `GenerateMap()`; the official `BeforeActEntered` fires after it |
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
singleplayer Custom lobbies in Standard or Dread. Both modes use
`StandardActMap`. The transition prefix installs the target rooms before
`DreadRunModel.BeforeActEntered` reads `ActModel.DominionBossEncounter`.
On Continue, the game applies the Dominion from the saved bosses.

`StitchState` keeps the seeds you're editing separate from those in use.

* `DraftSeeds` holds the three Custom Mode fields. Each edit updates
  `run_seeds.json`. Startup and exit both clear the draft.
* `ActiveSeeds` holds the seeds used to start the current run.
  `active_runN.json` preserves them for Continue.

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
changes. Without `RunManager._startTime`, Continue matches the primary by
mode and seed. Automatic backup recovery requires a known start time.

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
just their seed. Upgraded active records cannot recover the first field's
original spelling or the success of earlier relic queue switches.

Version 1.0.5 stores `game_mode` in the active record, backup and history
entries. Earlier records without that field count as Standard. A 1.0.5
active record missing the field triggers the usual recovery check.
The history UI checks the mode and run seed against the game's entry
before adding labels.

`StitchState.Resume` discards outcomes beyond the saved act in case a
transition reached disk before the game saved. For 1.0.3 it reads the mask.
For earlier versions it uses the replay verdict and configured seeds.
It compares the loaded solo player's RNG seed with the hash of the expected
seed text before applying the root. The saved streams remain untouched.

For runs with a positive start time, each update also writes a second
atomic copy at `active_runN.backup.json`. A missing or unreadable primary
permits recovery only for the same profile, mode, seed and exact nonzero start
time. A mismatched or incompatible primary stops recovery. Missing files
alone are normal for an unstitched run in Custom Mode. An active session or a
different player RNG seed can reveal a lost record when both copies are
gone. The mod warns in the readout and panel and stops stitching in that
case. It never reconstructs a seed string from RNG state.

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
