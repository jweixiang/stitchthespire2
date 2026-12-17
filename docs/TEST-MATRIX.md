# 1.0.4 test matrix

Run this matrix on the release build before tagging `1.0.4`. Each row
covers one game session. Check the outcome against the "Pass" column.

Use **Slay the Spire 2 v0.115.0** as the reference build. That's the
version used to compile and verify the mod. Newer builds can run it but
remain unverified. If you have an older build, stop here. The startup
check disables the mod on those versions.

## How to read the log

Open the latest game log at `%APPDATA%\SlayTheSpire2\logs\godot.log`
and filter for `[StitchtheSpire2]`.

| Log line | Meaning |
|---|---|
| `health: ok (game v0.115.0, mod 1.0.4)` | Startup guard passed. |
| `health: degraded (…)` | Only cosmetic patches are missing; stitching still works. |
| `health: disabled (…)` / `disabled: …` | The mod refused to run. The Custom Mode screen shows the banner. |
| `exact room replay verified against the run's own seed in N ms` | Self-check passed at run start. |
| `exact room replay did not match the live run` | Self-check failed; the run is map-only. |
| `stitching act N from SEED` | Act N is being stitched. |
| `act N rooms ready (boss …, ancient …)` | Rooms installed. |
| `act N root seed -> SEED` | Root seed switched. |
| `act N relic queue -> SEED (M relics)` | The player's relic queue was replaced with that seed's, so shops and relic rewards follow the act. |
| `keeping previous relic queue` or `no relic queue replay` | Shops and rewards keep the previous queue. |
| `active run record recovered from backup` | Continue verified a matching backup and restored it. |
| `root seed follows the loaded act` | Continue re-applied the root seed. |
| `active run record refused: …` | Continue rejected the saved seed record. Saved state remains in place and further stitching stops. |

## Matrix

| # | Session | Steps | Pass |
|---|---|---|---|
| 1 | Console-free three-act, standard | Choose Singleplayer → Custom → Standard and start a run with three known seeds in ACT1/2/3. Play Act 1 → Act 2 → Act 3 without the console. | The log shows `health: ok`, a successful self-check, `act 2/3 rooms ready` and `root seed ->`. Neither `did not match` nor `refused` appears. Ancients, bosses and encounters match the seed pools. |
| 2 | Console-free three-act, A10 | Same as #1 on Ascension 10. | Act 3 has two bosses; both match the replayed pool; no warnings. |
| 3 | Continue in Act 2 | In Act 2, quit to the main menu, relaunch, Continue. | `root seed follows the loaded act`; Act 3 still stitches; no `refused`; panel shows no issue. |
| 4 | Continue in Act 3 | Same, but quit during Act 3. | Act 3 rooms and boss are unchanged after Continue; no issue line. |
| 5 | Death | Die in Act 2. | `active_run<N>.json` stays on disk; a new run is unaffected. |
| 6 | Abandon | Choose Abandon Run on the main menu. | `active_run<N>.json` is deleted; the Custom Mode fields stay blank. |
| 7 | Victory | Win or force a victory. | `active_run<N>.json` is deleted; no errors. |
| 8 | Profile switch | Start a stitched run in save 1, then another in save 2. Switch back to save 1 and select Continue. | `active_run1.json` and `active_run2.json` keep separate seeds. Save 1 restores its own Act 2/3 seeds. |
| 9 | Low-unlock save | Start a stitched run on a fresh profile with few unlocks. | The self-check passes. The replay applies the same unlock filters as the game. |
| 10 | Another mod loaded | Enable the mod alongside RitsuLib (or the other mod you normally run), start a stitched run. | `health:` still reports `ok`/`degraded` without a required hook missing; no exception in the log; rooms still match. |
| 11 | 1080p / windowed / 1440p | Open Custom Mode at each resolution and resize the window. | The per-act box stays aligned with the right edge of the seed row; the arrow stays above it; nothing overlaps the seed field. |
| 12 | Chinese UI | Set the language to 简体中文 and choose 单人模式 → 自定模式 → 标准模式. | Labels read 第1幕/第2幕/第3幕, placeholders 随机/可选; no English leftovers in the mod's own text. Repeat for 繁體中文. |
| 13 | Unsupported build (optional) | Temporarily set `MinimumGameVersion` above the installed build (or run a game older than v0.115.0). | The Custom Mode screen shows the disabled banner with the "older than the minimum supported" reason; no stitching happens. Restore afterwards. |
| 14 | Refused record (optional) | Edit `active_run1.json` to `"schema": 99`, then Continue that save. | The readout and panel show a version warning, the backup does not override the refusal, and the log has `active run record refused`. |
| 15 | Act 2 shop queue | Enter different ACT1/ACT2 seeds. Visit a shop in each of the first two acts. | The second shop draws from its own queue. The log shows `act 2 relic queue -> SEED`. The two shops offer no duplicate relics or relics the player already owns. |
| 16 | Run History seeds | After #1, or after a death or victory in a stitched run, open that run in Run History. | The seed appears to the left of each act. Act 1 and acts left blank show the run seed. Unstitched runs have no labels. The game's `.run` file stays unchanged. |
| 17 | Cross-region A10 | With both regions discovered, choose random Act 1 and seeds 1 / 19 / 22. | Act 2 has Knowledge Demon. Both Act 3 bosses match a new seed 22 run with identical unlocks. |
| 18 | Fixed first region | Choose Overgrowth explicitly with 1 / 19. Continue in Act 1. Repeat on a profile with a forced first discovery. | The sidecar has `fixed_first_act` set. Act 2 matches seed 19 with that same region fixed. |
| 19 | Mode changes | Enter three seeds. Switch from Standard to Blitz, then Dread, then back to Standard. | Only Standard shows the panel. The other modes keep the original seed field and never use per-act seeds. |
| 20 | Deadly Events | Use 1 / 48 / blank with Deadly Events. Inspect the player queue in the Act 2 and Act 3 saves. | Juzu Bracelet stays absent. The shop and common reward pool respect the modifier. |
| 21 | Backup recovery | In a disposable profile, save 1 / 19 / 22 in Act 2. Back up the save and both records. Move the primary aside and Continue. Repeat with a truncated primary. | A recovery notice appears. Act 2 uses 19 and Act 3 switches to 22. The primary is repaired. |
| 22 | Missing records | Using a copy of #21, move both records aside. Compare with a new run in Custom Mode with the panel collapsed. | The stitched save shows a missing-record warning. It keeps loaded rooms and streams. The regular save has no warning. |
| 23 | Readout and history | Try blank / i9 / 1. Check English and both Chinese locales at 1080p with short and 12-character seeds. Hover over the labels in Run History. | The seed and outcome remain legible. Hover shows the original blank and i9, while the Act 2 map seed is 19. Older seed-only records still display. |
| 24 | Partial switch | In a test build, force a room replay or relic installation failure. Continue and then finish the run. | The readout and history distinguish Map only and Relic fallback after a restart. The previous queue survives a relic failure. |

## Run-history reconciliation

After sessions #1 and #2, keep each session's `.run` file and compare
the history with the replay.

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

- [ ] Matrix #1–#12 and #15–#24 pass on the release build.
- [ ] No `did not match`, `unavailable`, `refused`, `disabled:` or mod exception
      in any session that was supposed to work.
- [ ] `dotnet build StitchtheSpire2.csproj -c Release` is 0 warnings / 0 errors.
- [ ] Offline checks: `./scripts/verify.ps1` (or `cd tests/Verify && dotnet run -c Release`)
      prints `ALL CHECKS PASSED` (268 checks).
- [ ] `StitchtheSpire2.json` version is `1.0.4` and its description is present.
- [ ] `./scripts/package.ps1` produced `dist/StitchtheSpire2-1.0.4.zip`, containing dll + json + `README.md` +
      `README.zh-CN.md` + `LICENSE` + `docs/TEST-MATRIX.md` + `docs/WORKSHOP.md` +
      `docs/ARCHITECTURE.md` + `docs/RELEASE-1.0.4.md`.
