# 1.0.2 test matrix

This is the release gate for `1.0.2`. Each row is one game session; the
"Pass" column is what must be true afterwards. Run the whole matrix on the
release build, then tag the release.

The build was compiled against **Slay the Spire 2 v0.115.0**. If the game has
moved to an older build, stop: the startup guard will disable the mod and the
matrix does not apply. Newer builds are allowed as unverified (the matrix is the
reference for the verified build).

## How to read the log

The game log is `%APPDATA%\SlayTheSpire2\logs\godot.log` (the newest file).
Filter for `[StitchtheSpire2]`.

| Log line | Meaning |
|---|---|
| `health: ok (game v0.115.0, mod 1.0.2)` | Startup guard passed. |
| `health: degraded (…)` | Only cosmetic patches are missing; stitching still works. |
| `health: disabled (…)` / `disabled: …` | The mod refused to run. The Custom Run screen shows the banner. |
| `exact room replay verified against the run's own seed in N ms` | Self-check passed at run start. |
| `exact room replay did not match the live run` | Self-check failed; the run is map-only. |
| `stitching act N from SEED` | Act N is being stitched. |
| `act N rooms ready (boss …, ancient …)` | Rooms installed. |
| `act N root seed -> SEED` | Root seed switched. |
| `act N relic queue -> SEED (M relics)` | The player's relic queue was replaced with that seed's, so shops and relic rewards follow the act. |
| `act N: the relic queue stays on the run's own history (…)` | The grab-bag fields were unavailable; shops and rewards keep the run's queue. |
| `root seed follows the loaded act` | Continue re-applied the root seed. |
| `active run record refused: …` | Continue found a record it cannot vouch for; the run is vanilla. |

## Matrix

| # | Session | Steps | Pass |
|---|---|---|---|
| 1 | Console-free three-act, standard | Start a Custom Run with ACT1/2/3 = three known seeds. Play Act 1 → Act 2 → Act 3 without the console. | `health: ok`, self-check line present, `act 2/3 rooms ready` and `root seed ->` present, no `did not match`, no `refused`. Ancients/bosses/encounters match the seed pools. |
| 2 | Console-free three-act, A10 | Same as #1 on Ascension 10. | Act 3 has two bosses; both match the replayed pool; no warnings. |
| 3 | Continue in Act 2 | In Act 2, quit to the main menu, relaunch, Continue. | `root seed follows the loaded act`; Act 3 still stitches; no `refused`; panel shows no issue. |
| 4 | Continue in Act 3 | Same, but quit during Act 3. | Act 3 rooms and boss are unchanged after Continue; no issue line. |
| 5 | Death | Die in Act 2. | `active_run<N>.json` stays on disk; a new run is unaffected. |
| 6 | Abandon | Abandon the run from the main menu. | `active_run<N>.json` is deleted; the Custom Run fields stay blank. |
| 7 | Victory | Win or force a victory. | `active_run<N>.json` is deleted; no errors. |
| 8 | Profile switch | Start a stitched run in save 1, switch to save 2, start a second stitched run, switch back and Continue save 1. | `active_run1.json` and `active_run2.json` each keep their own seeds; save 1 restores its own Act 2/3. |
| 9 | Low-unlock save | Use a fresh profile with few unlocks, start a stitched run. | No self-check failure; the replay is unlock-filtered like vanilla. |
| 10 | Another mod loaded | Enable the mod alongside RitsuLib (or the other mod you normally run), start a stitched run. | `health:` still reports `ok`/`degraded` without a required hook missing; no exception in the log; rooms still match. |
| 11 | 1080p / windowed / 1440p | Open Custom Run at each resolution and resize the window. | The per-act box stays aligned with the right edge of the seed row; the arrow stays above it; nothing overlaps the seed field. |
| 12 | Chinese UI | Set the game language to 简体中文, open Custom Run. | Labels read 第1幕/第2幕/第3幕, placeholders 随机/可选; no English leftovers in the mod's own text. Repeat for 繁體中文. |
| 13 | Unsupported build (optional) | Temporarily set `MinimumGameVersion` above the installed build (or run a game older than v0.115.0). | The Custom Run screen shows the disabled banner with the "older than the minimum supported" reason; no stitching happens. Restore afterwards. |
| 14 | Refused record (optional) | Edit `active_run1.json` to `"schema": 99`, then Continue that save. | The run is vanilla, the panel status line says the record was refused, and the log has `active run record refused`. |
| 15 | Act 2 shop queue | With distinct ACT1/ACT2 seeds, visit a shop in Act 1 and a shop in Act 2. | The Act 2 shop is not the continuation of the Act 1 shop's queue; `act 2 relic queue -> SEED` is logged; no relic is offered twice across the two shops, and none the player already owns is sold. |
| 16 | Run History seeds | After #1 (or after a death/victory in a stitched run), open Run History and view that run. | Each act row shows that act's effective seed on its left (Act 1 = run seed; an act without its own seed = the run seed). A normal or never-stitched run shows no labels, and the game's `.run` file is unchanged. |

## Run-history reconciliation

After sessions #1 and #2, keep the generated `.run` history file and check it
against the replayed pools:

1. Read the `.run` JSON and list, per act, the Ancient, boss order, encounter
   ids and event ids in visit order.
2. Replay the same three seeds with the mod's replay (or start a separate run
   with each seed and read the same act) and compare ids.
3. Expected: event indices are not necessarily 0,1,2 — vanilla's `IsAllowed`
   filter skips events — but they must be an increasing subsequence of the
   replayed event pool. Encounters and bosses must match position by position.

An earlier three-act A10 run was reconciled this way for
`ACT1/2/3 = 1/2/3`: Ancients, boss order (including the A10 second boss),
encounter order and event pools all matched.

## Release checklist

- [ ] Matrix #1–#12 and #15–#16 pass on the release build.
- [ ] No `did not match`, `unavailable`, `refused`, `disabled:` or mod exception
      in any session that was supposed to work.
- [ ] `dotnet build StitchtheSpire2.csproj -c Release` is 0 warnings / 0 errors.
- [ ] Offline checks: `./scripts/verify.ps1` (or `cd tests/Verify && dotnet run -c Release`)
      prints `ALL CHECKS PASSED` (208 checks).
- [ ] `StitchtheSpire2.json` version is `1.0.2` and its description is present.
- [ ] `./scripts/package.ps1` produced `dist/StitchtheSpire2-1.0.2.zip`, containing dll + json + `README.md` +
      `README.zh-CN.md` + `LICENSE` + `docs/TEST-MATRIX.md` + `docs/WORKSHOP.md` +
      `docs/ARCHITECTURE.md`.
