# tests/

## Verify — the release gate

`tests/Verify` runs 1,525 offline checks on Windows. It checks the mod
for P/Invoke imports, then loads the built
`StitchtheSpire2.dll` and game assemblies, then installs the same hooks as
the game through `ModEntry.InstallHooks`. The suite models one singleplayer
game instance with one writer to the mod directory.
`DataDirectoryOverride` and `ProfileIdOverride` direct mod files to
temporary test profiles. The [manual matrix](../docs/TEST-MATRIX.md)
covers Godot rendering, input handling and actual gameplay.

Run the script from the repository root. To run the verifier directly,
build the mod in Release first.

```powershell
./scripts/verify.ps1
# or
cd tests/Verify
dotnet run -c Release
```

The verifier defaults to `<repo>/bin/Release/net9.0/StitchtheSpire2.dll`
and the repository's `StitchtheSpire2.json`. Set `STITCH_MOD_DLL` or
`STITCH_MANIFEST` to test another file. If an explicit path is invalid,
verification fails instead of using the default.

Use `STS2_DIR` or pass `-Sts2Dir` to select the directory containing the
game assemblies. By default the verifier uses the Steam path in
`Program.cs`. The script resolves relative paths from the caller's
working directory. To check precedence, run this command from the repository
root with your game directory. The wrapper sets an invalid environment
path, runs the suite with an explicit directory and checks that the
script restores the previous setting.

```powershell
./tests/VerifyPath.ps1 -Sts2Dir "E:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64"
```

Run `./tests/VerifyPackage.ps1` separately to check packaging. It uses a
temporary directory and a stub build. It checks missing files, malformed
checksum lines, rollback after a locked output on Windows and the final
ZIP and checksum. It also checks that an existing `dist/staging` stays
untouched.

### Startup and run setup

* The guard checks 21 bindings across nine components. It verifies each
  callback's Harmony ID, target and patch type.
  Missing a required singleplayer callback disables stitching. A missing
  optional lobby callback reports `Degraded`. Swapping two postfixes
  from the same class must also fail the check.
* `LobbySeedChecks.cs` and `ConfirmationChecks.cs` cover mode changes,
  the expanded and collapsed panel, blank ACT1 and edits during the fade.
  Seeds, original spelling, starting region and options come from the
  confirmation. Another lobby, mode or profile can't reuse it. Blitz
  and Daily ignore the draft. Multiplayer must leave singleplayer
  drafts and records alone. Editing a draft should create no file.
  Restarting should clear the fields and leave any legacy
  `run_seeds.json` untouched.
* `OpeningReplayChecks.cs` verifies all three acts in one replay without
  changing live rooms, relic queues or streams. The opening record
  must carry the final verdict. A mismatch or exception leaves only
  maps stitched, including after Continue. The tests check that the
  success logs appear only after a match or a successful room install.

### Rooms, streams and rewards

* With ACT1 fixed at `1`, the verifier compares both later acts with
  fresh runs for seeds 2–101. It also covers few unlocks, a fixed first
  region and A10's second final boss. `DreadChecks.cs` compares maps,
  bosses and Dominions at A10 for `1 / 19 / 22` before and after Continue.
  Standard and Dread must reject each other's records.
* `AncientChecks.cs` tests every ordered pair of different ACT2 and ACT3
  seeds from 2 through 101 at A0 and A10. At each difficulty, 110 of
  9,900 pairs repeated an Ancient with avoidance off and none did with
  it on. The tests check the other rooms and streams, reloads, blank
  ACT3 and fallback to the opening rooms after a failed switch.
* `StreamChecks.cs` compares counters and the next three draws for
  each run and player stream across transitions and reloads under all
  three policies. It also skips or redirects player initialization
  and checks rollback, including a reset to the same seed. Skipping
  either room setter on the live act must restore the original rooms,
  shared Ancients, streams and odds. The map-only result must survive
  a reload. A failed restore must roll back the streams while a blank
  ACT3 still uses the opening map seed. `SpoilsMapChecks.cs` checks
  the actual map generator for full and map-only switches.
* `RelicSnapshotChecks.cs` tests damaged snapshots and exhausted queues.
  `OutcomeChecks.cs` covers save round trips, reward odds, Deadly Events,
  relic installation failures and localized notices. The verifier also
  compares relic order and shop stock with fresh runs.

### Continue and run end

* `LegacyInputChecks.cs` covers all six 1.0.x releases, including older
  histories without literal inputs. It checks the full menu abandon
  sequence before Continue, including conflicting v1.0.3 switch masks.
  Upgrades keep Standard or Dread, reset streams each act and allow
  repeated Ancients. The v1.0.0 and v1.0.3 cases keep each file read-only
  in turn, then resume the same act or advance to Act 3 before reloading.
* `LegacyMenuChecks.cs` abandons a v1.1.0 save before Continue. It
  checks history and cleanup for identical copies, a lone backup, a
  different start time, an invalid checksum and conflicting options.
  Both legacy suites cover an interrupted upgrade and a later write
  failure after both copies upgraded. They check one or two missed
  transitions, menu abandonment before and after restart, unrelated
  records and recovery on Continue.
* `RecordIdentityChecks.cs` and `RecordRecoveryChecks.cs` test matching
  both records to the saved run. They cover incompatible versions,
  conflicting IDs, missing or repeated fields, invalid Unicode, partial
  files and older records with different replay verdicts or options.
  Mixed v1.1.0 and v1.1.1 pairs with conflicting options or a run ID
  in only one file must survive in either order. If a lock blocks
  comparison, Continue must leave both copies alone. The tests also
  cover two starts in the same second and a v1.1.0 opening write that
  left only a backup and a pending update beside an older primary.
  Reading two intact copies should preserve their timestamps.
* `ProgressChecks.cs` loads the last Act 2 save and the first Act 3 save
  with the same timestamp. It checks the next shuffle and relic, changes
  individual inputs and snapshot fields, and verifies that an unexpected
  act change leaves the last good records intact.
* `VisitRecoveryChecks.cs` checks Continue and menu abandon when either
  file trails the game or the mod has already recorded a later act.
  A saved Act 2 room list must match the recorded departure even when
  the seed and player RNG agree. A read-only copy cannot bring back a discarded
  shuffle when the player loads Act 1 and plays forward again, including
  a v1.1.0 save where only one file reached Act 2.
* `ActiveOwnershipChecks.cs` covers successive runs in one profile, a
  cancelled abandonment and records replaced between menu callbacks.
  Abandoning a later ordinary run must preserve earlier records without
  an ID and avoid a false save warning.
  The suite checks that late callbacks can't delete a newer run and
  that winning or abandoning leaves records available if the game
  still has a save or backup, or is still saving. It covers an opening
  write that reached only one file, a missing copy during play, a
  blocked Act 2 transition and a restored save with a stale deletion
  request or damaged pending record.

### Locked files and recovery

* `FileStoreChecks.cs` checks history merging by start time, the
  300-entry limit, unknown game modes and profile isolation. Repeated
  edits to a busy file should leave one pending update. The next read
  should merge it after the file becomes writable.
* `StageRecoveryChecks.cs` loads linked edits from older versions,
  rejects stale or malformed updates and protects restored files
  with the same size and timestamp as the originals. It checks that
  incomplete history updates cannot replace a good row on read or write.
* `SettingsRecoveryChecks.cs` checks what the player saw at confirmation,
  invalid settings, read-only files and independent edits to each option.
  It also verifies that a pending choice survives a restart and reaches
  disk when the player opens Settings after the lock clears.

The supported workflow assumes the game is closed when someone edits
or replaces files. Settings and history tests cover changes from this
game instance, including pending work recovered after a restart.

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
