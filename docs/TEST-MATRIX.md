# 1.1.0 test matrix

Before tagging `1.1.0`, run **25 required cases** on **Slay the Spire 2
v0.115.0**. Use the release build for 24 cases and a fault-injection build
for #24. Cases #13 and #14 are optional. Newer game builds are unverified.
The startup guard disables the mod on older builds.

The 27 rows keep the original case numbers. A plus sign joins two cases
that now share one result. For separate rows that use the same run or
save, record each result independently. Mark a merged case as passed
only after checking both parts.

## How to read the log

Open the latest game log at `%APPDATA%\SlayTheSpire2\logs\godot.log`
and filter for `[StitchtheSpire2]`.

| Log line | Meaning |
|---|---|
| `health: ok (game v0.115.0, mod 1.1.0)` | Startup guard passed. |
| `health: degraded (…)` | Only cosmetic patches are missing; stitching still works. |
| `health: disabled (…)` / `disabled: …` | The mod refused to run. The Custom Mode screen shows the banner. |
| `exact room replay verified against the run's own seed in N ms` | Self-check passed at run start. |
| `exact room replay did not match the live run` | Self-check failed; the run is map-only. |
| `stitching act N from SEED` | Act N is being stitched. |
| `act N rooms ready (boss …, ancient …)` | Rooms installed. |
| `act N root seed -> SEED` | Root seed switched. |
| `act N continues streams from SEED` | The new rooms use the same seed as the previous act. Its streams and remaining relic order carry over. |
| `act N repeated Ancient … -> …` | The mod replaced a repeated shared Ancient. |
| `act N relic queue -> SEED (M relics)` | The player's relic queue was replaced with that seed's, so shops and relic rewards follow the act. |
| `keeping previous relic queue` or `no relic queue replay` | Shops and rewards keep the previous queue. |
| `active run record recovered from backup` | Continue verified a matching backup and restored it. |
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
| 1 | Standard below A10 | Play all three acts. Check the log at startup and on both transitions. | The log shows `health: ok` and a successful opening room check. Both transitions log `rooms ready` and `root seed ->`. Ancients, bosses and encounters match the replay. |
| 15 | Shop relics | Visit a shop in each of the first two acts. If the route misses a shop, repeat just this check with different ACT1 and ACT2 seeds that have accessible shops. | The Act 2 log shows `act 2 relic queue ->` with the ACT2 seed. Neither shop offers an owned relic or repeats an earlier offer. |
| 3 + 4 | Continue in Acts 2 and 3 | After Act 2 switches to 19, save and quit. Keep a clean copy of the game save and both seed records. Relaunch and Continue. In Act 3, note the rooms and boss, then quit, relaunch and Continue again. | Act 2 resumes on 19 with `root seed follows the loaded act`. Act 3 switches to 22 and retains its rooms and boss after the second reload. Neither reload shows a warning or refusal. |
| 7 | Victory | Check the active records immediately after winning. If needed, force a win in a separate run for this check only. | Victory removes the primary and backup for this profile without errors. |
| 2 + 17 | Cross-region A10 | With both starting regions discovered, select random Act 1 and play `1 / 19 / 22` at A10. Keep this run's `.run` file too. | The opening check and both transitions pass as in #1. Act 2 has Knowledge Demon. Act 3 has the same two bosses in the same order as a fresh A10 run on 22 with matching unlocks. No warnings appear. |

### Copies of the Act 2 save · release build

Keep the original snapshot from #3 + #4 untouched. It contains the game
save, `active_run<N>.json` (primary) and `active_run<N>.backup.json`
(backup) from the same profile and start time. With the game closed,
restore a fresh copy to that profile **before each attempt**, including
each variation of #21 and optional #14. Recovery rewrites the primary.
Save the log from each attempt before relaunching.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 21 | Backup recovery | Move only the primary aside and Continue. Repeat from a fresh copy with a truncated primary. In both runs, enter Act 3. | Each attempt shows the corresponding recovery notice and repairs the primary. Act 2 uses 19 and Act 3 switches to 22. |
| 22 | Both records missing | Move both records aside and Continue. For comparison, start a new Custom Run with the panel collapsed, save and Continue. | The stitched save warns about the missing record and keeps the loaded rooms and RNG streams. The single-seed save shows no warning. |
| 5 | Death | Continue with both records intact. Die in Act 2 and start a new run. | The primary remains on disk after death. The next run ignores the old record. |
| 6 | Main-menu abandonment | With both records intact, choose Abandon Run from the main menu before loading the save. Open Custom Mode. | Both active records are gone and the seed fields are blank. |

### Mode switching and Dread · release build

After the Blitz check, return to Custom. Reuse the inputs from #19
for #25 and #26. A restart clears the draft, so re-enter it if needed.
Start a separate run from each Dread menu entry.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 19 | Mode switching | In Singleplayer → Custom, enter `1 / 19 / 22`. Switch from Standard to Dread, Blitz and back to Standard. Repeat with the panel collapsed, then reopen it. Start a Blitz run with the draft still set and check Act 2. | Standard and Dread preserve all three inputs and the panel preference. Blitz shows only the original field and ignores ACT2 and ACT3. |
| 25 | Custom Dread | Select Dread in Custom with the panel expanded. Play `1 / 19 / 22` at A10. Save in Act 2 and Continue. Finish Act 3, open Run History and keep the `.run` file. | Act 2 uses 19 before and after Continue. Act 3 uses 22. Both maps, the Dominions and the two final bosses match fresh Dread runs on the corresponding seeds. History shows one seed per act. |
| 26 | Dread outside Custom | Leave the three inputs in Custom, return to the menu and start Dread from its own entry. Check the next act and keep the history entry for #16 + #23. | The panel stays hidden. The run never switches seeds and the mod writes no seed record for it. |

### Profiles, modifiers and compatibility · release build

| ID | Case | Steps | Pass |
|---|---|---|---|
| 8 | Profile switch | Start stitched runs with different seeds in profiles 1 and 2. Switch back to profile 1 and Continue. | `active_run1.json` and `active_run2.json` keep separate seeds. Profile 1 restores its own Act 2 and 3 seeds. |
| 9 | Few unlocks | Start a stitched run on a fresh profile with few unlocks. | The opening check passes and replay uses the game's unlock filters. |
| 18 | Fixed first region | Choose Overgrowth explicitly with `1 / 19` and Continue in Act 1. Repeat with a forced first discovery, using the profile from #9 if eligible. | Both records set `fixed_first_act`. Each Act 2 matches a seed 19 run with the same first region fixed. |
| 20 | Deadly Events | Use `1 / 48 / blank` with Deadly Events. Inspect the player relic queue in the Act 2 and 3 saves. Keep the history entry for #16 + #23. | Juzu Bracelet remains absent from both queues, shops and common relic rewards. |
| 10 | Another mod loaded | Enable RitsuLib or another mod you normally use and start a stitched run. | Health is `ok` or `degraded`. All required hooks load, the rooms match and no mod exception appears. |
| 27 | Upgrade from 1.0.x | Use copies of two stitched saves, Standard from 1.0.4 and Dread from 1.0.5. In 1.1.0, Continue each run, quit and reload it. Open an older history entry and reuse it for #16 + #23. | Both active records show `"mod_version": "1.1.0"`, `"stream_policy": "Reset"` and `"avoid_repeat_ancients": false`. The Standard record gains `"game_mode": "Standard"` and the Dread record keeps `"game_mode": "Dread"`. Both runs retain their act seeds and the older history labels remain intact. |

### Settings and act transitions · release build

Use a fully unlocked profile with random Act 1 selection for #29–31.
Save the log before restarting. For #30, compare the same named run and
player streams in the game save and the mod's `run_seed_snapshot`. Pick
streams that advanced in Act 1 and take the Act 3 save before combat or
shopping. Account for any draws made on entering the act.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 28 | Settings | Start with fresh mod settings. Expand the panel and click **Settings** left of the arrow. Cycle through the three policies, toggle **Avoid repeat Ancients** and return to the seed fields. Check both Chinese locales and restart the game. | The initial choices are **Continue and restore** and **Off**. The policy cycles through **Reset each act**, **Continue on same seed** and **Continue and restore**. Hints follow the selection. The choices survive a restart and the seed draft clears. |
| 29 | Adjacent repeats | Play `1 / 19 / 19` under all three policies. Inspect the Act 3 log and compare rooms with a seed 19 run. | All three use seed 19's Act 3 rooms. Reset logs a root switch and relic reorder. Both other policies log `act 3 continues streams from 19` with no new relic queue. |
| 30 | Return to the opening seed | Play `1 / 19 / blank` under each policy. Save in Act 2, change the lobby preferences and Continue. Repeat with `1 / 19 / 1`. Inspect both seed records and the Act 3 save. | Both inputs return to seed 1 under the original policy. Only `Resume` stores the snapshot in both records and resumes the saved streams and remaining relic order. The other two restart seed 1. Relics consumed in Act 2 stay out. |
| 31 | Repeated shared Ancient | Play `1 / 4 / 2` with avoidance off and on. Repeat with `2 / 4 / blank`. Save and Continue in Acts 2 and 3. Compare the maps, encounters and bosses before choosing the Act 3 reward. | With DARV unlocked and repeated in the control run, only the second DARV changes. Both inputs give the same replacement. Reloading preserves it. The other generated rooms and map match the control. |

### Interface and history · release build

Use the same 1080p language checks for both rows. For history, reuse
#20 for a blank ACT3, #26 for an unstitched run and #27 for an older
entry. The seed-only tooltip check needs an entry without `inputs`.
A 1.0.4 entry can already contain that field.

| ID | Case | Steps | Pass |
|---|---|---|---|
| 11 + 12 | Panel layout and localization | Open Custom → Standard at 1080p and 1440p. Resize in windowed mode. At 1080p check Simplified and Traditional Chinese. | The box stays aligned to the seed row's right edge with the arrow above it. Nothing overlaps. Both locales show 第1幕/第2幕/第3幕, with 随机/可选 or 隨機/可選 respectively. No English text remains in the mod's Chinese UI. |
| 16 + 23 | Readout and Run History | Play `blank / i9 / 1`. Check short and 12-character seeds at 1080p in English and both Chinese locales. Inspect the readout, open the history entries and hover over their seeds. Compare the game's `.run` files before and after viewing. | Both views show the seed on one line without a result label. History places it left of the act name. Act 1 and blank acts show the run seed. The `i9` field displays `19`. Hover shows the full seed and original input, including `i9` and blanks. Entries without inputs show only the seed on hover. Unstitched runs have no labels. The `.run` files stay unchanged. |

### Fault injection · required test build

| ID | Case | Steps | Pass |
|---|---|---|---|
| 24 | Partial switch | In a test build, force a room replay or relic installation failure. Continue and finish the run. Check the readout, history labels, tooltips and `history_seeds<N>.json`. | The UI omits the result. The history file records `MapOnly` for a room replay failure or `RelicFallback` for a relic installation failure. In the latter case the previous queue survives. |

### Optional checks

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
- [ ] No `did not match`, `unavailable`, `refused`, `disabled:` or mod exception
      in any session that was supposed to work.
- [ ] `dotnet build StitchtheSpire2.csproj -c Release` is 0 warnings / 0 errors.
- [ ] Offline checks: `./scripts/verify.ps1` (or `cd tests/Verify && dotnet run -c Release`)
      prints `ALL CHECKS PASSED` (896 checks on Windows).
- [ ] `StitchtheSpire2.json` version is `1.1.0` and its description is present.
- [ ] `./scripts/package.ps1` produced `dist/StitchtheSpire2-1.1.0.zip`, containing dll + json + `README.md` +
      `README.zh-CN.md` + `LICENSE` + `docs/TEST-MATRIX.md` + `docs/WORKSHOP.md` +
      `docs/ARCHITECTURE.md` + `docs/RELEASE-1.1.0.md`.
