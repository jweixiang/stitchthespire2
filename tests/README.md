# tests/

## Verify — the release gate

`tests/Verify` is the offline check suite (179 checks). It loads the built
`StitchtheSpire2.dll` next to the real game assemblies, installs hooks through
the mod's own `ModEntry.InstallHooks`, and exercises the room replay, the relic
queue install (against a fresh run's bag and shop stock), seed-file lifecycle,
record versioning and the saved replay verdict, the startup guard, the health
notification and the localization table.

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

`tests/Probes/` holds the small console programs used while reverse-engineering
seed generation (`Gen`, `Harness`, `Probe`, `SeedProbe`). They are kept on the
author's machine for reference when a game update changes generation, hardcode
the game path in their `ModuleInitializer`, and are gitignored. They are not part
of the solution, this repository, or the release gate.

## logs — local-only acceptance evidence

Raw game logs and `.run` history files from the 1.0 acceptance sessions, plus
`TRACKER.md` with the pass/fail notes. They are gitignored and not published:
the logs contain the tester's Steam account id and machine paths.
