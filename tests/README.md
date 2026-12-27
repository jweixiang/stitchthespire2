# tests/

## Verify — the release gate

`tests/Verify` runs 896 checks on Windows outside the game. It loads the built
`StitchtheSpire2.dll` alongside the game assemblies and calls the mod's
own `ModEntry.InstallHooks`. The suite compares room replay, relic queues
and shop stock with fresh runs. It also checks how the mod manages seed
files, validates versions, restores replay results, handles startup
failures, reports health changes and translates the interface.

For seeds 2–101, the verifier compares both later acts with rooms generated
by the game. It tests 1 → 19 → 22 at A10, profiles with few unlocks, a fixed
first region, reward odds, replay failures and a failure partway through
room installation. It also checks Continue with a blank third act and
verifies that Blitz and Daily ignore the draft.

`StreamChecks.cs` compares the counter and the next three draws of each
run and player random stream across act changes and reloads. It checks
all three modes, remaining relics and reward odds. It also interrupts a
restore to check that the streams roll back and the Act 3 map still uses
the opening seed, both before and after a reload.

`RecordIdentityChecks.cs` starts two runs with the same seed at different
times. It checks which records Continue accepts and verifies that an
older backup cannot overwrite a record from an incompatible version.

`OccupiedFileChecks.cs` holds seed files open during act transitions,
edits and abandonment. It checks that the latest change survives a
restart with both copies locked and that delayed writes respect external
edits. It also tests history updates while an exclusive lock blocks reads.

`QueuedWriteChecks.cs` locks the primary, backup and their staging files
on Windows. It copies the files while readers still hold the locks, then
checks which change survives a restart, abandonment or a new run.
`OrphanStageChecks.cs` interrupts cleanup after abandonment and restarts
with a staging slot still locked. It checks that cleanup resumes after
unlock, keeps the history entry and leaves another profile's recoverable
update and unrelated files alone. It also checks that a delayed cleanup
leaves a new or rewritten `.pending.next` available for Continue.
`StagedHistoryChecks.cs` checks that a restart restores the latest settings,
merges all queued history entries and leaves the other profile alone.
`RecordRecoveryChecks.cs` puts the primary ahead of or behind the game
save and checks both Continue and main-menu history. It also tests six
kinds of conflicting backup.

`PendingConflictChecks.cs` blocks reads of the latest pending history
file and replaces the primary without changing its size or modification
time. `SettingsRecoveryChecks.cs` verifies that editing one control after
a blocked startup read keeps the other settings intact.

`ProgressChecks.cs` checks menu abandonment after multiplayer and replays,
including a locked primary, a mismatched backup and a real multiplayer
save. It changes individual inputs, RNG bits and relic positions, then
compares the recovered records with the undamaged copy. It also reloads
saves from both sides of a backward transition.

`JumpChecks.cs` skips Act 2, revisits it from Act 3 and checks the
Ancient, random streams and relic order after reload. It covers early
1.1 records that never saved the opening streams on a direct jump.

`LegacyInputChecks.cs` covers all six 1.0.x releases, including damaged
records, old histories without literal input and fields left blank.
`BacktrackChecks.cs` forces backward transitions and checks the rooms,
map, random streams, odds and remaining relics after reloading.

`RelicSnapshotChecks.cs` removes whole queues and individual relics from
the snapshot. It checks recovery against the next actual relic draw and
verifies that a player can still resume with an exhausted queue.

`AncientChecks.cs` pairs each Act 2 seed from 2 through 101 with every
different Act 3 seed in that range. At both A0 and A10, 110 of the 9,900
pairs repeated an Ancient with the option off. None did with it on.
The verifier checks that replacements leave other rooms and random
streams intact, then tests reloading with a blank or explicit ACT3.

`DreadChecks.cs` compares a Custom Dread run at A10 with fresh runs for
seeds 19 and 22. It calls the game's Dread callbacks on act entry and
reload, suppressing only the log calls that need Godot. It checks maps,
Dominions, both final bosses, relic order, save recovery and Run History.
It also checks that replacing a repeated Ancient in 1 → 4 → 2 preserves
the map, both bosses and the Dominion, and that Standard and Dread
reject each other's records. The lobby tests submit spaces in ACT1 and
check that the game picks a random seed and keeps stitching after Continue.

For both modes, the verifier loads a 1.0.5 record from the primary file
and then from the backup alone. Both copies must retain the original
seeds and game mode, reset streams each act and allow repeat Ancients.

`OutcomeChecks.cs` uses Deadly Events with 1 → 48 and tests save recovery
with 1 → 19 → 22 through the game's serialization methods. It checks the
next shuffle and shop rolls, malformed and mismatched records, write
failures, legacy upgrades, original inputs and localized status text.
It also forces a relic install failure. Godot layout and actual gameplay
remain in the [manual matrix](../docs/TEST-MATRIX.md).

```powershell
./scripts/verify.ps1
# or
cd tests/Verify
dotnet run -c Release
```

The verifier finds the mod at `<repo>/bin/Release/net9.0/StitchtheSpire2.dll`.
Set `STITCH_MOD_DLL` to point at another build, and `STITCH_MANIFEST` to point
at a different `StitchtheSpire2.json`. The game assemblies default to the Steam
path in `Program.cs`; set `STS2_DIR` to override it.

## Probes — local-only experiments

The author keeps small console programs in `tests/Probes/` to investigate
seed generation after game updates (`Gen`, `Harness`, `Probe`, `SeedProbe`).
Each has a hardcoded game path in its `ModuleInitializer`. Git ignores
these local experiments. They aren't part of the solution, repository or
release checks.

## logs — local-only acceptance evidence

The 1.0 acceptance sessions produced raw game logs, `.run` history files
and `TRACKER.md` with pass/fail notes. The logs include the tester's Steam
account ID and local paths, so Git ignores these files and they stay unpublished.
