# Stitch the Spire 2

**English** · [简体中文](README.zh-CN.md)

Per-act seed stitching for **Slay the Spire 2 v0.115.0**, available in **singleplayer Custom Run only**.

Open Custom Run. A small arrow button sits above the seed area:

| State | What the screen shows |
|---|---|
| **expanded (arrow down)** | a vanilla-styled box with three rows, ACT1 / ACT2 / ACT3 |
| **collapsed (arrow up)** | the unmodded Custom Run screen: the original single seed field in its original place |

In a **multiplayer** Custom Run lobby the arrow and the per-act box are not shown:
the screen keeps the vanilla single-seed layout, and that run stays vanilla.
Per-act seeds are singleplayer only.

Collapsing the box really is vanilla: ACT2/ACT3 are ignored for that run (leftover
text in the hidden fields is kept, but not used), and the mod's stitch patches stay
dormant. The expanded/collapsed state is remembered between sessions.

While expanded, Act 1 keeps the normal Custom Run seed. Before Act 2 and Act 3
start, the mod installs the rooms that a run with that act's seed generated for
that act — events (in order), monster/elite encounters, boss, and Ancient —
generates the map from the act seed, installs that seed's relic queue (so the
act's shops and relic rewards follow it instead of continuing the previous
act's leftovers), and reseeds the run/player RNG streams.

Normal runs are untouched. The panel is not attached to the main menu or
Character Select, and `RunState.IsCustomGame` is checked before anything is
stitched, so Character Select, Daily, Blitz, Dread and unmodded runs behave
exactly as vanilla.

## How it works

Vanilla derives each act map by name:

```csharp
// StandardActMap.CreateFor
new Rng(runState.Rng.Seed, $"act_{runState.CurrentActIndex + 1}_map")
```

and `Rng(seed, name)` is `new Rng(seed + StringHelper.GetDeterministicHashCode(name))`,
with `RunRngSet.Seed = xxHash64(stringSeed)`. That makes an act map a pure function of
`(seed, actIndex)` — so Act 2 with SEED2 is exactly SEED2's Act 2 map.

Rooms are different: `RunManager.GenerateRooms()` fills all three acts at run
start from one shared `UpFront` stream, after that stream has already been
consumed by the relic grab bags, and there is no per-act room stream. To get
seed N's Act N, the mod replays that exact consumption from counter 0 — shared
relic bag, each player's bag, the shared-Ancient subsets, then Act 1..N — on
throwaway act clones, and installs the target act's `RoomSet`. At run start it
also replays the run's own seed and compares the result with the rooms vanilla
just generated.

Streams are reseeded in place (`Rng.LoadFromSerializable(new Rng(base, name).ToSerializable())`)
so existing references stay valid; players are reseeded with
`Player.InitializeSeed(SEEDN)`.

Shops and relic rewards do not roll relics; they draw from one queue, each
player's `Player.RelicGrabBag`. Vanilla fills that queue once, at run start
(`RunManager.InitializeNewRun`: the shared bag consumes its part of the
`up_front` stream first, then each player's bag is filled in turn from the same
stream). The bag holds one deque per relic rarity, each in a seed-determined
order. The run then consumes it: relic rewards take from the front of a rarity's
deque, shops from the back, and a taken relic is gone
(`RelicFactory.PullNextRelicFromFront` / `PullNextRelicFromBack`).
`PlayerRng.Shops` only picks the rarity of a shop slot, never the relic itself.

So reseeding `PlayerRng.Shops` alone only moved the rarities an Act 2 shop
rolled; the stock was still the next relics from the back of SEED1's queue, i.e.
the continuation of Act 1's shop. A stitched act now replaces the whole queue: it
takes the `RelicGrabBag` that the same `up_front` replay the rooms use
reconstructs for the act's seed — the queue a run of that seed starts with — and
then drops the relics this run already owns, has been offered, and has lost
(which keeps vanilla's rule that a relic is not offered twice in a run). The
act's shops then take from the back of seed N's deques and its relic rewards from
the front: it deals what "Act 1 of seed N" deals, minus what this run has already
consumed.

A blank act after a stitched one repeats the same step with the run seed, so
Act 3 gets the run seed's queue back (again minus what the run consumed) instead
of selling what seed 2 left.

The root seed (`RunRngSet.Seed`) is read-only, so it is switched through its
backing field: to seed N on a stitched act, back to the run seed on an act that
is not stitched, and re-applied after a save load (where `RunRngSet.FromSave`
recomputes it from the run seed). That is what makes encounter monster line-ups,
event outcomes, monster AI, shop stock and relic rewards follow the act.

## 1.0 startup guard and failure behaviour

1.0 turns "a patch failed to apply" into one deliberate state instead of a
partially working mod:

* **Every required Harmony patch is verified after installation.** If one is
  missing, the mod disables itself for the session, refuses to stitch anything,
  and the Custom Run screen shows a banner with the missing hook names. (A
  missing Custom Run screen hook is the one case where the banner cannot attach
  — the reason is then in the log only.)
* **The private fields the mod reflects on are checked the same way.** A stitched
  act's root seed is written through `RunRngSet.Seed`'s compiler-generated
  backing field; if that field is missing, is no longer a `ulong`, or cannot be
  written, the mod disables itself instead of silently leaving event outcomes,
  encounter line-ups and monster AI on the run seed while maps and rooms follow
  the act. `RunManager._startTime` is optional: without it, Continue matches a
  saved per-act record by seed text only, which degrades the mod rather than
  disabling it.
* **The game version is checked.** This release was verified on **v0.115.0**.
  A newer build is allowed with a warning (the required hooks and reflected
  fields are still checked); only a build older than v0.115.0 disables the mod
  with the same banner.
* **The room-replay self-check runs at run start** (it replays the run's own
  seed and compares every act's rooms with what vanilla generated). If it does
  not match, the run falls back to **map-only stitching**: the act's map still
  comes from its own seed, but rooms, RNG streams and the root seed stay on the
  run seed. The Custom Run panel's status line explains this in game, and the
  log records the act and the reason. The verdict is written to the per-save
  record, so a Continue keeps that run map-only instead of re-trusting the
  replay on the next launch.
* **A late failure reaches the screen immediately.** If the root seed cannot be
  written mid-session, the live Custom Run panel switches to the disabled banner
  (and stops seeding the lobby from the draft) instead of only logging it.
* **A saved per-act record is version-checked** before Continue uses it. A
  record written by a different mod line or game line is refused and the run
  stays vanilla; the panel status line says why.

Cosmetic patches (the top-right seed readout, the quit hook, focus wiring) only
degrade the mod when missing; they never disable stitching.

## Seed files

1.0 stores its files per account and inside the game's own `modded`
namespace:

```
%APPDATA%\SlayTheSpire2\<platform>\<account-id>\modded\StitchtheSpire2\
```

For Steam that is `steam\<steamid>\modded\StitchtheSpire2\`.

| File | Lifetime | Purpose |
|---|---|---|
| `run_seeds.json` | one session | Live mirror of the Custom Run ACT1/ACT2/ACT3 fields. Rewritten after every edit, emptied when the game exits, and emptied again at the next launch, so a restart always opens with blank fields. |
| `active_run<N>.json` | one run per save | The seeds a stitched run was started with: `schema`, `mod_version`, `game_version`, `run_seed`, `start_time`, `replay_trusted`, `act1`, `act2`, `act3`. `N` is the save profile. Read when that save is loaded, so Continue keeps Act 2/3 stitched. Deleted only when that run is won or voluntarily abandoned. |
| `history_seeds<N>.json` | persistent, pruned | Per-act seeds of finished stitched runs, keyed by the history entry's start time, so Run History can label each act row. `N` is the save profile. The game's own history files are never modified. |
| `settings.json` | persistent | Whether the per-act box is expanded or collapsed. |

`run_seeds.json` is deliberately session state: closing the game (close button,
Alt+F4, or the main menu's Quit) leaves it empty, and a crash is covered because
the next launch clears it before anything can prefill. Each save profile has
its own active-run file, so a run in save 2 cannot overwrite save 1's record.

A run is only armed when it is started with the box expanded and ACT2 or ACT3
filled in. Collapsing the box and starting a run still leaves it vanilla, even
if ACT2/ACT3 text is sitting in the hidden fields.

## Semantics

Act N matches what a run started with seed N generated for Act N (on the same
save profile, with the same unlocks):

* map: identical to seed N's Act N map;
* events and their order, monster/elite encounters, boss, and Ancient: identical
  to the `RoomSet` that run generated for Act N. This is a replay of the run-start
  `UpFront` consumption (including the relic grab bags), not a fresh stream;
* relic queue: the grab bag is replaced by the queue a run of seed N starts with,
  so the act's shops and relic rewards draw from seed N. Relics the player already
  owns, has already been offered, or has lost are skipped, so nothing is offered
  twice in one run.

The run's root seed (`RunRngSet.Seed`) is switched to seed N while the stitched
act is active, so rolls the game derives directly from it — event outcomes, the
monster line-up inside an encounter, and monster AI — follow seed N too. An act
that is not stitched gets the run seed back, so it stays vanilla. What still
differs from a real seed-N run is Act 1's own history: relic rewards, card-reward
odds, and events skipped as already-seen. The shared-Ancient subset is replayed
from seed N, not taken from SEED1, and the run's own relic rewards in Act 1 still
come from SEED1's queue.

The relic-grab-bag pop only depends on the character's relic pool and the
unlock state, and in this build every character's pool has the same rarity
shape, so room generation is normally character-independent. The replay still
pops the bags with the live run's character and unlocks, so it stays exact if
that shape ever changes.

Leaving Act 2 or Act 3 blank leaves that act vanilla. Leaving Act 1 blank keeps
the game's normal random Custom Run seed. With the box collapsed, the whole run
is vanilla regardless of any leftover ACT2/ACT3 text.

## Localization and layout

The mod's own labels, placeholders and status line follow the game language:
English, Simplified Chinese (`zhs`) and Traditional Chinese (`zht`) are
included; other languages fall back to English. The game's own labels keep
using the game's localization, and no localization pack is installed.

The per-act box is anchored to the live vanilla seed row and repositions on
every window resize, so windowed mode, 1080p, 1440p and 4K keep the box aligned
with the row instead of relying on fixed 520/529 offsets.

## Run history

When a stitched run ends, the mod records that run's effective per-act seeds in
its own per-profile history store, keyed by the start time the game uses for the
history file. Act 1 is the run seed, and an act left blank records the run seed
it falls back to. Opening Run History then shows each act's seed to the left of
that act's row. The game's own history file is not modified, and a run the mod
never stitched stays exactly vanilla.

## Build

Requires the .NET 9 SDK and the game's managed assemblies. `Directory.Build.props`
holds the shared `Sts2Dir` default (the Steam path used during development);
override it with `-p:Sts2Dir=...` or the `STS2_DIR` environment variable:

```powershell
dotnet build StitchtheSpire2.csproj -c Release -p:Sts2Dir="E:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64"
```

or use the helper scripts:

```powershell
./scripts/build.ps1          # build
./scripts/verify.ps1         # build + 208 offline checks
./scripts/package.ps1        # build + dist zip
```

`StitchtheSpire2.sln` contains the mod and the offline verifier; the historical
one-off probes are local-only and not part of the solution.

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

`archive/`, `tests/logs/` and `tests/Probes/` are local-only reference
material (decompiled game code, acceptance logs, one-off experiments); they are
gitignored and never published.

`src/Hooks/` replaces the old `src/Patches/`. The Harmony bodies are still
there, but each one is now a named `ModHook` component that owns its target,
criticality and install logic; `HookCatalog` is the only list.
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) explains the layer and which seams
could move to official game events.

Copy to the game:

```
Slay the Spire 2/mods/StitchtheSpire2/
  StitchtheSpire2.dll
  StitchtheSpire2.json
```

Then open Custom Run, expand the box with the arrow button, fill ACT1/ACT2/ACT3,
and start the run. Act 2 should show SEED2's map; Act 3 SEED3's. The
top-right seed readout should switch from SEED1 to SEED2 as Act 2 loads, and to
SEED3 as Act 3 loads. Leave the box collapsed for a normal Custom Run.

## Verification

* `dotnet build StitchtheSpire2.csproj -c Release`: 0 warnings, 0 errors.
* Offline checks: **208 checks, all PASS** (`./scripts/verify.ps1`). They load the built assembly next to
  the real game assemblies and compare the replay with the game's own
  `RunManager.GenerateRooms()` for every act (including the A10 second boss),
  compare the replayed relic queue with a fresh run's bag and shop stock, cover
  the seed-file lifecycle, record versioning, the saved replay verdict,
  the startup guard, the health notification, the localization table and every
  Harmony binding.
* A three-act A10 run with ACT1/2/3 = 1/2/3 was checked against its run history:
  its Ancients, boss order (including the A10 second boss), encounter order and
  event pool matched the replayed seed pools, the startup self-check passed in
  game, and Act 3 stayed stitched across a restart + Continue. That run used
  console shortcuts to move quickly.
* The full test matrix (console-free three-act runs, Continue in Act 2 and
  Act 3, death/abandon/victory, profile switching, low-unlock saves, other mods,
  1080p) is listed in [docs/TEST-MATRIX.md](docs/TEST-MATRIX.md). It is the
  remaining release gate: run it before calling this build final.

Release notes are kept in the project's GitHub Releases.

## Known limitations (v1.0.2)

* **Multiplayer is intentionally unsupported.** A multiplayer Custom Run lobby
  shows the vanilla single-seed screen, multiplayer runs are never stitched, and
  a multiplayer run's end cannot touch a singleplayer active-run record.
* **Act 1 is not regenerated** — it keeps the Custom Run seed (SEED1), including Neow.
* Run History labels come from a record written when a stitched run ends with
  this build. A run finished before that record existed, or ended while the mod
  was disabled, still opens with the vanilla history screen; the game's own
  history files are never edited.
* The root seed follows the current stitched act and goes back to the run seed on
  an act without its own seed (for example Act 3 when ACT3 is blank).
* A blank act that follows a stitched one gets the run seed back, but the run and
  player streams restart from the beginning of that seed instead of continuing
  where a never-stitched run would be. The act's rooms are unaffected (they were
  generated at run start); in-act rolls such as card rewards, some event outcomes
  and monster AI can differ from a truly vanilla run.
* The relic queue is rebuilt per stitched act, so Act 2/3 shops and relic rewards
  follow seed N. They still cannot match a real seed-N run exactly: that run's
  Act 1 would have consumed part of the same queue, and the mod only knows what
  this run consumed. Treasure chests are unaffected — they use the game's shared
  relic bag, which keeps the run's own history. Act 1's relic rewards, card-reward
  odds and already-seen events keep following Act 1.
* Exact room matching assumes the same unlock state (profile progress): relic,
  event and encounter pools are unlock-filtered, and the grab-bag pop consumes
  the `up_front` stream, so a seed shared between profiles with different epoch
  unlocks can roll different rooms.
* The top-right seed readout shows the current act's stitched seed, and falls
  back to the run seed on an act without its own seed.
* Achievements, leaderboards, replays, and single-seed sharing no longer describe
  the run accurately.
* Continuing a run after a restart keeps Act 2/3 stitched only while the
  matching per-save record still matches the save's run seed and start time, was
  written by mod 1.0.x, and was made on game v0.115.0 or newer. Otherwise later
  acts fall back to the vanilla single-seed generation and the panel reports the
  reason.
* If a game update changes the run-start generation order, the startup
  self-check notices and the run falls back to map-only stitching with a visible
  status line. Newer game builds are deliberately allowed as unverified instead
  of disabling the mod; only a build older than v0.115.0 is refused.
* Compiles against v0.115.0. A normal console-free playthrough of the 1.0.2 build
  is still worth doing before calling it release-final.

## Where to look first if it does not stitch

1. `MapSeedHook` replaces the `Rng` argument of the `StandardActMap` constructor
   rather than patching `CreateFor`, because the small `CreateFor` method may be
   inlined.
2. `new RoomSet()` is created through `Activator` because its constructor may be
   internal in this build.
3. `RunRngSet.GetRng(...).LoadFromSerializable(...)` assumes `Rng.ToSerializable()`
   stays public.
4. If the map stitches but events/encounters/boss/Ancient do not, look at
   `ActRoomReplay`: it must consume the `up_front` stream in vanilla's order —
   shared relic bag, each player's bag, shared-Ancient subsets, Act 1..N. Missing
   the bag pops shifts every later draw. The log line
   `exact room replay did not match the live run` means the startup self-check
   failed and the run is map-only.
5. If rooms stitch but a shop still sells the previous act's relics, look at
   `RelicBagStitch`: it reflects `RelicGrabBag._deques` and `_originalRelics`, so
   a game build that renames those fields degrades to "no relic queue stitch"
   (the log's `health: degraded` line names the missing optional field) while
   everything else keeps working.
6. `StitchState.TryGetActSeedText` rejects runs with `IsCustomGame == false`,
   multiplayer runs, runs started with the panel collapsed, and every run when
   the startup guard disabled the mod; check the `health:` log line first.
7. Seed files live under the account-scoped `modded` directory; a missing
   Continue stitch usually means the record was refused for a version reason
   (the log and the panel status line say which).
