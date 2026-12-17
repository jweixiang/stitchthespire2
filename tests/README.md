# tests/

## Verify — the release gate

`tests/Verify` runs 293 checks outside the game. It loads the built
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

`DreadChecks.cs` compares a Custom Dread run at A10 with fresh runs for
seeds 19 and 22. It calls the game's Dread callbacks on act entry and
reload, suppressing only the log calls that need Godot. It checks maps,
Dominions, both final bosses, relic order, save recovery and Run History.
It also checks that Standard and Dread reject each other's records.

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
