# Architecture

## The short version

The mod has four layers:

| Layer | Files | Responsibility |
|---|---|---|
| Entry | `src/ModEntry.cs` | load persisted state, install hooks, run the startup guard |
| Hooks | `src/Hooks/` | attach the mod to game lifecycle seams (Harmony, one component per seam) |
| Core | `src/Core/` | what a stitched act *is*: state, seed files, room replay, relic queue, health, logging, L10N |
| UI | `src/UI/` | the Custom Run three-row seed box, the top-right seed readout, and the Run History seed labels |

Everything below the hook layer is ordinary C# with no Harmony dependency, which
is why the offline verifier can load the assembly outside Godot and exercise the
replay and seed-file logic directly.

## Decision (1.0): components stay, Harmony stays where it is needed

**Keep this component layer. Do not chase a patch-free core in 1.0.**

The two ideas are not alternatives:

* a **component** is the unit of ownership — target, criticality, install path,
  health check and documentation in one place;
* **Harmony** is the mechanism used to attach to a game method that has no
  official event.

The core seams cannot be replaced credibly in v0.115.0:

* there is no event before `RunManager.GenerateMap()`;
* `Hook.BeforeActEntered` / `RunManager.ActEntered` run after
  `SetActInternal` has already generated the map;
* `Hook.ModifyGeneratedMap` can replace a map, but only after vanilla generated
  the wrong one, so it costs a second generation and changes which map object
  the rest of the game sees;
* `RunManager.RunStarted` fires for loaded runs too, and
  `SaveManager.ProfileIdChanged` fires after the profile switch has written its
  file — migrating those two would add state or weaken timing for no functional
  gain;
* run end, saved-run load, saved-run abandon, quit and the Custom Run screen
  have no public event at all.

So: keep the component architecture, keep Harmony as the last mile, and revisit
only if a game build exposes a hook *before* map generation. The migration notes
in "Can these patches become normal components" below are a contingency plan,
not unfinished work.

## What `src/Hooks/` is (it was `src/Patches/`)

The mod adds no cards, relics, characters or other content models. It changes
*when and how* the game generates a run, so its integration points are the
game's lifecycle methods, not content registration. In practice that means
Harmony patches.

The rename to `Hooks/` is deliberate: a patch is a low-level mechanism, while a
hook is the seam the mod owns. Each file is now a component that declares:

* the target method it needs,
* whether the mod can still stitch without it,
* which patch callback implements it,
* its own documentation comment.

There is no longer a second, hand-maintained list of required patches in
`ModEntry`: `HookCatalog` is the single source of truth, and `ModHealth` reads
the catalog.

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

* **`HookBinding`** — one target method, its patch type, criticality, lazy target
  resolver and apply action. A missing target or a throwing `Harmony.Patch`
  becomes a health fact instead of an unhandled exception.
* **`ModHook`** — a feature-sized group of bindings. It is the unit you add,
  test and read.
* **`HookCatalog`** — the only list. `Requirements()` flattens bindings for the
  startup guard, so an installed hook and its health requirement cannot drift.
* **`ModEntry.InstallHooks`** — public so `tests/Verify` installs hooks through
  the exact same path the game uses.

### Hook inventory

| Component | Target | Patch | Critical | Why this seam |
|---|---|---|---|---|
| `MapSeedHook` | `StandardActMap` ctor | prefix | yes | `CreateFor` may be inlined; the ctor receives the `Rng`, so swapping it is reliable |
| `ActTransitionHook` | `RunManager.SetActInternal` | prefix | yes | root seed, rooms and the relic queue must change before `GenerateMap()`; the official `BeforeActEntered` fires after it |
| `RunSetupHook` | `StartRunLobby.BeginRunForAllPlayersIfAllReady` | prefix | no | the lobby chooses its seed on ready-up, and a programmatic `LineEdit.Text` does not emit `text_changed` |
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
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeSingleplayer` | postfix | yes | apply the remembered mode and seed rows |
| `CustomRunScreenHook` | `NCustomRunScreen.InitializeMultiplayerAsHost/Client` | postfix | no | force the vanilla single-seed layout in multiplayer |
| `CustomRunScreenHook` | `NCustomRunScreen.UpdateGameModeDropdownOptionsAndVisibility` | postfix | no | keep focus/tab wiring correct after the game rebuilds its layout |
| `SeedReadoutHook` | `NRun._Ready` | postfix | no | vanilla writes `%DebugSeed` once from the run seed; refresh it per act |
| `QuitHook` | `NGame.Quit` | prefix | no | empty the session seed mirror on a clean exit |

`CustomRunScreenHook` resolves the screen type by name, so a build without
`NCustomRunScreen` degrades to "no panel" instead of failing to load. The two
multiplayer bindings are optional: losing them only leaves an extra seed row
visible in a lobby that never stitches.

## Can these patches become normal components instead of patches?

Partly. It is worth separating two meanings of "component":

1. **A lifecycle component** (an object with install/health metadata). That is
   what `src/Hooks/` now is. It is the right architecture regardless of the
   underlying mechanism.
2. **A content/game component** registered through the official mod API. That
   does not apply here: `ModHelper.AddModelToPool` registers cards/relics/etc.,
   and this mod has none. The relevant official API is
   `ModHelper.SubscribeForRunStateHooks` plus an `AbstractModel` subclass whose
   `Hook.*` overrides receive events such as `BeforeActEntered`,
   `AfterActEntered`, `ModifyGeneratedMap` and `AfterMapGenerated`.

For each seam:

| Seam | Could use an official API? | Verdict |
|---|---|---|
| new run setup | `RunManager.RunStarted` event | **Yes, with a guard.** It also fires for loaded runs, so the handler must distinguish "new" from "loaded" (a flag set by the load path). |
| multiplayer start | `RunManager.RunStarted` | **Yes.** Check `RunManager.NetService.Type`. |
| root seed / readout at act transition | `RunManager.ActEntered` event, or `Hook.BeforeActEntered` | **Later, maybe.** Both fire after `SetActInternal` has already generated the map. Room sets could be installed at `RunStarted` (all acts are generated then) and the root seed switched at `ActEntered`, before the map room is entered. This is the most promising reduction, but it changes timing and needs in-game testing. |
| map seed | `Hook.ModifyGeneratedMap` via a run-hook `AbstractModel` | **Possible, not free.** Vanilla generates the wrong map first, then the hook returns a replacement. The ctor prefix avoids the double generation and matches `CreateFor` exactly. Keep the prefix unless the official path is required. |
| profile switch | `SaveManager.ProfileIdChanged` event | **Possible, weaker.** The event fires after `SwitchProfileId` has already written the profile file; the current prefix guarantees the new profile is visible to code called from inside the switch. |
| saved run load | none | **No.** `InitializeSavedRun` is private and has no event. |
| run end / saved-run abandon | none | **No.** No `RunEnded` event in this build. |
| custom run screen | none (`_Ready`/initializers are plain methods) | **No clean event.** A Godot scene-tree signal could detect the screen, but it is more fragile than the `_Ready` hook. |
| quit | none | **No.** `NGame.Quit` has no event. |

Conclusion: the core stitching seams — map generation and act transition — have
no public "before generation" event in v0.115.0, so Harmony remains the only
mechanism there. The component layer makes those patches explicit, testable and
uniform; the table above is the migration path for the seams that can move.

If you want to reduce the patch surface further, do it in this order:

1. Move new-run and multiplayer setup to `RunStarted` (one subscription replaces
   two patch bindings).
2. Move room installation to `RunStarted` and root-seed/readout switching to
   `ActEntered`, leaving `MapSeedHook` as the only core patch.
3. Only then consider `ModifyGeneratedMap`, and only with a full in-game matrix
   run, because it changes which map object the rest of the game sees.

## Seed and run state

`StitchState` owns two seed stores:

* `DraftSeeds` — the three fields currently shown on the Custom Run screen,
  mirrored to `run_seeds.json` after every edit and cleared at startup/exit.
* `ActiveSeeds` — the seeds the live run was started with, mirrored to
  `active_runN.json` for Continue.

A third, finished-run store lives next to them: `history_seedsN.json` maps a
run-history start time to that run's effective per-act seeds. It is written just
after the game saves a history entry (including an abandon from the main menu),
pruned to the newest entries, and read only by the Run History label code. This
keeps the game's own `.run` history files untouched.

`StitchState.Storage` is the file half of the same partial class: account-scoped
paths, atomic writes, record validation and the settings file. Splitting it
keeps the run/act logic readable.

`ActRoomReplay` is pure computation: it replays vanilla's `up_front` consumption
(relic grab bags, shared-Ancient subsets, Act 1..N) and returns the `RoomSet` for
a seed plus the relic queues that consumption produced, or refuses with a reason.
The startup self-check replays the run's own seed and compares the result with
the rooms vanilla just generated. If they differ, the run falls back to map-only
stitching.

`RelicBagStitch` installs one of those queues into the live player's
`RelicGrabBag`, dropping relics the player owns, has been offered, or has lost.
It exists because shops and relic rewards pull from that one run-long queue
rather than rolling from `PlayerRng.Shops`; reseeding the stream alone would only
change the rarities. The bag is edited through its `_deques`/`_originalRelics`
fields (optional health requirements) so the instance the rest of the game holds
stays valid.

## Adding a hook

1. Add a `ModHook` subclass in `src/Hooks/`, with a `Component` name and one
   `HookBinding` per target. Use `HookPatch.Prefix` / `HookPatch.Postfix` for
   the apply action.
2. Add the component to `HookCatalog.All`.
3. Add or extend a check in `tests/Verify/Program.cs` if the target is new.
4. Run `./scripts/verify.ps1`. The startup guard will also report a missing
   critical target in game through the Custom Run banner.

## Startup guard

`ModHealth` is evaluated once after installation:

* any missing **critical** binding or reflected field → `Disabled`; the mod
  refuses to stitch and the Custom Run screen shows the reason;
* a missing optional binding → `Degraded`; stitching still runs;
* a game build older than the minimum `0.115.0` → `Disabled`; newer builds are
  accepted as `Unverified` (one warning) and the verified `0.115.0` is `Ok`.

The reflected fields are `RunRngSet.<Seed>k__BackingField` (critical: the root
seed must follow the act), `RelicGrabBag._deques` and
`RelicGrabBag._originalRelics` (optional: without them an act still stitches its
map and rooms but keeps the run's own relic queue), and `RunManager._startTime`
(optional: without it Continue matches the saved record by seed text only).

The health state is not write-once: `ModHealth` raises `Changed` whenever it
becomes `Degraded` or `Disabled`, and the Custom Run panel listens so a runtime
disable (a root-seed write failure) replaces the live panel with the same
banner the startup guard uses. `ModVersion` is read from the assembly's
informational version, so the csproj `Version`, the manifest and the record
metadata cannot drift apart.

## Replay verdict and Continue

The run-start self-check is only meaningful in the session that ran it: the
loaded save restores mid-run RNG state, so the check cannot be re-run on
Continue. `active_runN.json` therefore carries `replay_trusted`, written once by
`BeginRun` and rewritten after `VerifyAgainstLiveRun`. `AdoptFromSave` restores
that verdict, so a save written after a failed self-check stays map-only instead
of re-trusting the replay on the next launch.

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
