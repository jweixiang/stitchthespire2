# 1.1.1 Revision 1 test matrix

Run one copy of **Slay the Spire 2 v0.115.0** in singleplayer on a
disposable profile. Of the **25 required cases**, 24 use the release
build and #24 needs a fault-injection build. Cases #13 and #14 are
optional. Newer game builds are unverified. The startup guard disables
the mod on older builds.

Use a test account. Settings belong to the account, and profiles share
the current draft. Close the game before moving, editing or restoring
any save or mod file. For lock tests, hold a read handle without
changing the file. Keep all files for a test in one account directory.

The 27 rows keep the original case numbers. A plus sign joins two cases
that now share one result. For separate rows that use the same run or
save, record each result independently. Mark a merged case as passed
only after checking both parts.

## How to read the log

Open the latest game log at `%APPDATA%\SlayTheSpire2\logs\godot.log`
and filter for `[StitchtheSpire2]`.

| Log line | Meaning |
|---|---|
| `health: ok (game v0.115.0, mod 1.1.1)` | Startup guard passed. |
| `loaded 1.1.1 (Revision 1)` | The revised build loaded. |
| `health: degraded (…)` | An optional patch is missing. Check the log for the affected feature. |
| `health: disabled (…)` / `disabled: …` | The mod refused to run. The Custom Mode screen shows the banner. |
| `opening room replay verified` | All three acts matched the opening replay. |
| `room replay failed` | The opening check failed. Only maps switch seeds for this run. |
| `act N rooms ready` | The mod installed the target rooms. |
| `act N root seed -> SEED` | Root seed switched. |
| `act N continues streams from SEED` | The new rooms use the same seed as the previous act. Its streams and remaining relic order carry over. |
| `act N repeated Ancient … -> …` | The mod replaced a repeated shared Ancient. |
| `act N relic queue -> SEED (M relics)` | The player's relic queue was replaced with that seed's, so shops and relic rewards follow the act. |
| `keeping previous relic queue` or `no relic queue replay` | Shops and rewards keep the previous queue. |
| `active run record recovered from backup` | Continue verified a matching backup and restored it. |
| `act N switch rolled back` | The switch failed. Check the reason and the recorded outcome for that act. |
| `root seed follows the loaded act` | Continue re-applied the root seed. |
| `active run record refused: …` | Continue rejected the saved seed record. Saved state remains in place and further stitching stops. |

## Matrix

Unless a case says otherwise, select **Continue and restore** and turn
**Avoid repeat Ancients** off. Use the same unlocks for comparisons.

### Standard runs · release build

In **Singleplayer → Custom → Standard**, use a disposable profile and
enter `1 / 19 / 22` with the panel expanded. Play without the console.
On the first run, visit the shops for #15, save and reload for #3 + #4
and check victory for #7. Run #2 + #17 separately at A10.

Save the log before each restart. Copy the finished #1 `.run` file and
logs outside the profile before reusing the Act 2 save. Each copy has
the same start time, which the game uses for the history filename.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 1 | Standard below A10 | Play all three acts. Check the log at startup and on both transitions. | The log shows `health: ok` and `opening room replay verified`. Both transitions log `rooms ready` and `root seed ->`. Ancients, bosses and encounters match the replay. |
| 15 | Shop relics | Visit a shop in each of the first two acts. If the route misses a shop, repeat just this check with different ACT1 and ACT2 seeds that have accessible shops. | The Act 2 log shows `act 2 relic queue ->` with the ACT2 seed. Neither shop offers an owned relic or repeats an earlier offer. |
| 3 + 4 | Continue in Acts 2 and 3 | After Act 2 switches to 19, save and quit. Keep a clean copy of the game save and both seed records. Relaunch and Continue. In Act 3, note the rooms and boss, then quit, relaunch and Continue again. | Act 2 resumes on 19 with `root seed follows the loaded act`. Act 3 switches to 22 and retains its rooms and boss after the second reload. Neither reload shows a warning or refusal. |
| 7 | Victory | After winning, wait for the game to finish saving. If needed, force a win in a separate run for this check only. | Once the game has deleted its save and backup, the mod removes this profile's two matching records without errors. |
| 2 + 17 | Cross-region A10 | With both starting regions discovered, select random Act 1 and play `1 / 19 / 22` at A10. Keep this run's `.run` file too. | The opening check and both transitions pass as in #1. Act 2 has Knowledge Demon. Act 3 has the same two bosses in the same order as a fresh A10 run on 22 with matching unlocks. No warnings appear. |

### Copies of the Act 2 save · release build

Keep the original snapshot from #3 + #4 untouched. It contains the game
save, `active_run<N>.json` (primary) and `active_run<N>.backup.json`
(backup) from the same profile and start time. Include any matching
`.pending*` files and preserve modification times. With the game closed,
restore a fresh copy to that profile **before each attempt**, including
each variation of #21 and optional #14. Recovery rewrites the primary.
Save the log from each attempt before relaunching.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 21 | Backup recovery | Move only the primary aside and Continue. Repeat from a fresh copy with a truncated primary. In both runs, enter Act 3. | Each attempt shows the corresponding recovery notice and repairs the primary. Act 2 uses 19 and Act 3 switches to 22. |
| 22 | Both records missing | Move both records aside and Continue. For comparison, start a new Custom Run with the panel collapsed, save and Continue. | The stitched save warns about the missing record and keeps the loaded rooms and RNG streams. The single-seed save shows no warning. |
| 5 | Death | Continue with both records intact. Die in Act 2 and start a new run. | The primary remains on disk after death. The next run ignores the old record. |
| 6 | Main-menu abandonment | Relaunch with both records intact. Before loading the save or entering any seeds, choose Abandon Run from the main menu. Open Custom Mode. | Once the game finishes saving and removes its save and backup, both matching records are gone. The new session's seed fields are blank. |

### Mode switching and Dread · release build

For #19, stay in the same **Singleplayer → Custom** lobby. In Standard,
expand the panel and enter `1 / 19 / 22`.

1. Switch to Dread and check that all three inputs remain. Switch to
   Blitz and change the original seed field to `7`. Return to Standard.
   The panel should reopen with `1 / 19 / 22`.
2. Collapse the panel, switch to Blitz and change the seed to `7`.
   Return to Standard. The single seed field should still show `7`.
   Expand the panel and check for `7 / 19 / 22`.
3. Collapse again, switch to Blitz and clear the field. Return to Dread
   and expand the panel. ACT1 should stay blank, with ACT2 and ACT3
   still set to `19` and `22`.

Restore `1 / 19 / 22` before starting Blitz. Reuse these inputs for #25
and #26, re-entering them after a restart. Start a separate run from
each Dread menu entry.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 19 | Mode switching | Check the switches above, then switch to Blitz, enter `7` and play into Act 2. | Standard and Dread restore the panel preference and the expected inputs at each step. Blitz shows only the original field, starts on `7` and never switches to the draft seeds. |
| 25 | Custom Dread | Select Dread in Custom with the panel expanded. Play `1 / 19 / 22` at A10. Save in Act 2 and Continue. Finish Act 3, open Run History and keep the `.run` file. | Act 2 uses 19 before and after Continue. Act 3 uses 22. Both maps, the Dominions and the two final bosses match fresh Dread runs on the corresponding seeds. History shows one seed per act. |
| 26 | Dread outside Custom | Leave the three inputs in Custom, return to the menu and start Dread from its own entry. Check the next act and keep the history entry for #16 + #23. | The panel stays hidden. The run never switches seeds and the mod writes no seed record for it. |

### Profiles, modifiers and compatibility · release build

For #27, keep an untouched copy of the v1.1.0 save and both seed
records. Use one copy for Continue. On another copy, abandon the run
from the menu without first loading it in v1.1.1. With two identical
records, a valid old checksum and the exact start time, Run History
should show the seeds and both original files should remain unchanged.
Repeat with only the old backup. The mod should leave the file intact
and skip the history labels for that run.

Also abandon a fresh copy of each v1.0.x save before using Continue.
Check that the old records stay intact and the history labels match the
saved run. For v1.0.3, check that hovering shows only the seed.

On another copy, block replacement of the primary while using
Continue so that only the backup upgrades. Quit, release the lock
and relaunch. Abandon from the menu before loading the save again.
Run History should show the correct act seeds. The old primary and
the upgraded backup should both remain unchanged. Repeat with the
backup locked during the upgrade.

On a fresh copy, let both records upgrade first. Block replacement
of one file during the next act change, then save and quit. Release
the lock, relaunch and abandon from the menu. Check the act seeds
in Run History and confirm both files are unchanged. Start a later
ordinary Custom Run, save and abandon it. The panel should show no
save error, and the earlier files should remain intact.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 8 | Profile switch | Start stitched runs with different seeds in profiles 1 and 2. Switch back to profile 1 and Continue. | `active_run1.json` and `active_run2.json` keep separate seeds. Profile 1 restores its own Act 2 and 3 seeds. |
| 9 | Few unlocks | Start a stitched run on a fresh profile with few unlocks. | The opening check passes and replay uses the game's unlock filters. |
| 18 | Fixed first region | Choose Overgrowth explicitly with `1 / 19` and Continue in Act 1. Repeat with a forced first discovery, using the profile from #9 if eligible. | Both records set `fixed_first_act`. Each Act 2 matches a seed 19 run with the same first region fixed. |
| 20 | Deadly Events | Use `1 / 48 / blank` with Deadly Events. Inspect the player relic queue in the Act 2 and 3 saves. Keep the history entry for #16 + #23. | Juzu Bracelet remains absent from both queues, shops and common relic rewards. |
| 10 | Another mod loaded | Enable RitsuLib or another mod you normally use and start a stitched run. | Health is `ok` or `degraded`. All required hooks load, the rooms match and no mod exception appears. |
| 27 | Upgrade from 1.0.x and 1.1.0 | Use copies of stitched saves from 1.0.4 (Standard), 1.0.5 (Dread) and 1.1.0 (with a non-default option). In 1.1.1, Continue each run, quit and reload it. Keep an older history entry for #16 + #23. | Both copies show `"mod_version": "1.1.1"` and preserve the act seeds and mode. The 1.0.x saves use `"stream_policy": "Reset"` and `"avoid_repeat_ancients": false`. The 1.1.0 save keeps its own options. Older history labels remain intact. |

### Settings and act transitions · release build

Use a fully unlocked profile with random Act 1 selection for #29–31.
Save the log before restarting. For #30, compare the same named run and
player streams in the game save and the mod's `run_seed_snapshot`. Pick
streams that advanced in Act 1 and take the Act 3 save before combat or
shopping. Account for any draws made on entering the act.
Use a second profile to change lobby preferences while the first profile
has an active save, then switch back to Continue.

For #28, check the draft and settings separately.

1. Enter `1 / 19 / 22`, collapse and expand the panel, then reopen Custom
   in the same session. All three entries should remain. Quit and restart.
   The fields should be blank. Check that the mod created no
   `run_seeds.json` or matching pending files. Repeat with a copy of an
   old `run_seeds.json` in place before launch. Its contents and
   modification time should stay unchanged.
2. Save a collapsed panel and non-default options. Lock `settings.json`
   before launch so the game can't read it. Enter ACT2, open Settings
   and note both options. Release the lock, switch from Standard to Dread
   and back, then start. Check that ACT2 applies and both options match
   what you saw. Reenter the lobby and check for the saved layout.
   Repeat without opening Settings. The run should use the saved options.
3. In a fresh lobby, hold a read handle that blocks replacement of
   `settings.json`. Change the stream policy twice and leave the Ancient
   option alone. Release the handle, close Settings and reopen it.
   Check that the file now contains the last policy and the untouched
   option. Restart and check both again.
   Repeat, this time quitting after a `.pending` file appears. Release
   the handle before relaunching and check the same two options.

On a separate start, note the panel state, all three inputs and both
options when you confirm the run. If the lobby still accepts input as
it fades out, change ACT2 or collapse the panel. The run should use
the confirmed values. Reopen Custom in the same session and check
that the later edits are there.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 28 | Draft and settings | Start with fresh mod settings. Expand the panel and click **Settings** left of the arrow. Cycle through the three policies, toggle **Avoid repeat Ancients** and return to the seed fields. Check both Chinese locales and run the three checks above. | The initial choices are **Continue and restore** and **Off**. The policy cycles through **Reset each act**, **Continue on same seed** and **Continue and restore**. Hints follow the selection. The choices survive a restart and the seed draft clears. |
| 29 | Adjacent repeats | Play `1 / 19 / 19` under all three policies. Inspect the Act 3 log and compare rooms with a seed 19 run. | All three use seed 19's Act 3 rooms. Reset logs a root switch and relic reorder. Both other policies log `act 3 continues streams from 19` with no new relic queue. |
| 30 | Return to the opening seed | Play `1 / 19 / blank` under each policy. Save in Act 2, change the lobby preferences and Continue. Repeat with `1 / 19 / 1`. Inspect both seed records and the Act 3 save. | Both inputs return to seed 1 under the original policy. Only `Resume` stores the snapshot in both records and resumes the saved streams and remaining relic order. The other two restart seed 1. Relics consumed in Act 2 stay out. |
| 31 | Repeated shared Ancient | Play `1 / 4 / 2` with avoidance off and on. Repeat with `2 / 4 / blank`. Save and Continue in Acts 2 and 3. Compare the maps, encounters and bosses before choosing the Act 3 reward. | With DARV unlocked and repeated in the control run, only the second DARV changes. Both inputs give the same replacement. Reloading preserves it. The other generated rooms and map match the control. |

### Interface and history · release build

Use the same 1080p language checks for both rows. For history, reuse
#20 for a blank ACT3, #26 for an unstitched run and #27 for an older
entry. The seed-only tooltip check needs an entry without `inputs`.
A 1.0.4 entry can already contain that field.

For #11 + #12, start at A0 so the right ascension arrow is visible.
Check the seed fields and each stream policy in Settings as you resize
the window. The panel should grow upward from the seed row's bottom
right corner, leaving the ascension text and arrow clear. If a warning
wraps onto several lines, check that the buttons above it stay on screen
the first time it appears.

With the mode dropdown visible, move right from it and then left back
to it. Repeat with the keyboard and controller after each step below
without leaving the lobby.

1. Collapse the panel (down arrow). Right should reach the single seed field.
2. Expand it (up arrow). Right should reach ACT1 in its new location.
3. Open Settings. Right should reach the stream policy button.
4. Select Back. Right should reach ACT1 again.
5. Reopen Settings. With the policy button focused, press Esc. The
   lobby should stay open, the fields should reappear and focus should
   return to Settings. Repeat with the Ancient option and controller cancel.
6. Paste the same overlong seed into ACT1, ACT2 and ACT3 in turn.
   Check that they accept the same number of characters. Repeat with
   typed input and verify the displayed values after reopening the panel.

Edit ACT1, then repeat with the single seed field after collapsing the
panel. Inside the text, Left should move the caret or clear a selection.
With the caret at the start and nothing selected, press Left once to
return to the mode dropdown. Holding Left to reach the start should keep
focus in the field until you release and press the key again.

For #16 + #23, also finish a stitched run with only spaces in ACT1
and a valid ACT2. The game should choose a random opening seed. In
Run History, hover over the Act 1 seed and check for **Blank** in English
and **留空** in both Chinese locales.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 11 + 12 | Panel layout and localization | Open Custom → Standard at 1080p and 1440p. Resize in windowed mode. At 1080p check Simplified and Traditional Chinese. | The box stays aligned to the seed row's right edge with the arrow above it. Nothing overlaps. Both locales show 第1幕/第2幕/第3幕, with 随机/可选 or 隨機/可選 respectively. No English text remains in the mod's Chinese UI. |
| 16 + 23 | Readout and Run History | Play `blank / i9 / 1`. Check short and 12-character seeds at 1080p in English and both Chinese locales. Inspect the readout, open the history entries and hover over their seeds. Compare the game's `.run` files before and after viewing. | Both views show the seed on one line without a result label. History places it left of the act name. Act 1 and blank acts show the run seed. The `i9` field displays `19`. Hover shows the full seed and original input, including `i9` and blanks. Entries without inputs show only the seed on hover. Unstitched runs have no labels. The `.run` files stay unchanged. |

### Fault injection · required test build

For #24, start with `1 / 19 / 22`. Pause inside the opening room check.
Neither the primary nor the backup should contain this run yet. Force a
room mismatch, then repeat in a new run with an exception during the
check. In both cases, the first write to each file must include
`"replay_trusted": false`.

In each case, save in Act 1, relaunch and Continue. Only the maps should
follow `19` and `22`. The rooms and root seed should still match a run on `1`.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 24 | Partial switch | Run both opening checks above, then force a relic installation failure in a separate run. In each run, hover over the top-right seed before and after Continue. Finish the run and check history. | The seed stays on one line. Both opening failures show a map-only warning in the tooltip before and after Continue. The previous queue survives a relic installation failure. History labels show only seeds. The history file records `MapOnly` for the opening failures and `RelicFallback` for the relic failure. |

### Optional checks

Use a separate copy of the profile for #13. Compare the native seed
field with the unmodded game. Disabling the mod should leave the
field's text and editability unchanged.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 13 | Unsupported build | Temporarily set `MinimumGameVersion` above the installed build or use a game older than v0.115.0. Restore the original setup afterwards. | Custom Mode shows the disabled banner with the "older than the minimum supported" reason. Stitching stays off. |
| 14 | Incompatible record | On a fresh copy of the Act 2 snapshot, set `"schema": 99` in the primary. Keep the valid backup and Continue. | The readout and panel show a version warning. The log contains `active run record refused`. The backup does not override the refusal. |

## Run-history reconciliation

Use the three `.run` files from #1, #2 + #17 and #25. Compare each with
its replay using the same mode, ascension, unlocks and starting region
settings.

1. Read the `.run` JSON. For each act, list the Ancient, bosses in order,
   encounter IDs and event IDs in the order you visited them.
2. Replay the three seeds with the mod, or start a separate run with each
   seed and inspect the corresponding act. Compare the IDs.
3. The game's `IsAllowed` filter can skip events, so the event indices
   needn't be 0,1,2. They must still appear in increasing order within the
   replayed event pool. Every encounter and boss must match its position.

An earlier three-act A10 run with `ACT1/2/3 = 1/2/3` passed this comparison.
The Ancients, boss order (including the second A10 boss), encounter order
and event pools all matched.

## Release checklist

- [ ] All 24 release-build rows pass, including both parts of each merged case.
- [ ] #24 passes on the fault-injection build.
- [ ] The three saved histories match their replays.
- [ ] No `room replay failed`, `switch rolled back`, `unavailable`, `refused`, `disabled:` or mod exception
      in any session that was supposed to work.
- [ ] `dotnet build StitchtheSpire2.csproj -c Release` is 0 warnings / 0 errors.
- [ ] The offline verifier `./scripts/verify.ps1` (or `cd tests/Verify && dotnet run -c Release`)
      prints `ALL CHECKS PASSED` (1,525 checks on Windows), including the check for zero P/Invoke imports.
- [ ] `StitchtheSpire2.json` version is `1.1.1` and its description is present.
- [ ] `./scripts/package.ps1` produced `dist/StitchtheSpire2-1.1.1-r1.zip`, containing dll + json + `README.md` +
      `README.zh-CN.md` + `LICENSE` + `docs/TEST-MATRIX.md` + `docs/WORKSHOP.md` +
      `docs/ARCHITECTURE.md` + `docs/releases/RELEASE-1.1.1-r1.md`.
- [ ] The ZIP's SHA-256 matches the `.zip.sha256` file and both language
      sections of the repository release notes. The copy inside the ZIP
      links to the release.
