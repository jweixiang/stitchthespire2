**Per-act seeds for singleplayer Custom Run.** Slay the Spire 2 **v0.114.0 (beta branch)**.

![Stitch the Spire 2](https://raw.githubusercontent.com/jweixiang/stitchthespire2/v1.0.0/docs/preview-512.png)

Open Custom Run and click the small arrow above the seed field. The box expands
into three rows — ACT1 / ACT2 / ACT3 — and each act gets its own seed. Act 1
uses the normal Custom Run seed; just before Act 2 and Act 3 start, the mod
installs what a run with that act's seed would have generated for that act:

- the act map, from the game's own `act_N_map` stream;
- the events, in order;
- normal and elite encounters;
- the boss, including the A10 second boss;
- the Ancient;
- the root seed, so event outcomes, encounter monster line-ups and monster AI
  follow that act too.

Collapse the box and the screen is vanilla again — and so is the run. Multiplayer
lobbies keep the vanilla single-seed screen and are never modified.

## Install

1. Download `StitchtheSpire2-1.0.0.zip` below.
2. Unzip it so the folder lands at `Slay the Spire 2/mods/StitchtheSpire2/`,
   containing `StitchtheSpire2.dll` and `StitchtheSpire2.json`.
3. Launch the game and enable mods. No dependencies.

## Requirements

- **Slay the Spire 2 v0.114.0, beta branch.** 0.114 is beta-only right now. On a
  different build the mod disables itself and says so on screen instead of
  half-working.
- **Singleplayer Custom Run.** Standard runs, dailies, Blitz, Dread and
  multiplayer are untouched.

## What it does not do

- Act 1 is not regenerated: relic rewards, card-reward rarity and already-seen
  events still follow Act 1's history.
- Multiplayer is not supported.
- Exact room matching assumes the same unlocks; the same seed on a profile with
  different unlocks can roll different rooms.

## Failure behaviour

1.0 treats "the patch did not install" as a state, not a half-working mod. A
startup guard verifies every required hook and the private field the root seed
is written through; if anything is missing, or the build is unsupported, the mod
disables itself and shows a banner (the reason is always logged). If the
room-replay self-check fails, that run falls back to map-only stitching and the
panel says why — the verdict is saved with the run, so Continue does not
re-trust it.

## Verified

- `dotnet build -c Release`: 0 warnings, 0 errors.
- 167 offline checks via `./scripts/verify.ps1`.
- Acceptance runs are tracked in `docs/TEST-MATRIX.md` (included in the zip).

**SHA-256** `3d3a2f91390f5e149db0cedc2dc12b8b53184060104c38fa33ef856247798cf4  StitchtheSpire2-1.0.0.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

<!-- Workshop: add the link here once the item is public -->

<details>
<summary>简体中文说明</summary>

单人自定义模式的「分幕种子」。打开自定义模式，点种子框上方的小箭头，面板展开成
ACT1 / ACT2 / ACT3 三行，给每一幕填不同的种子。第一幕仍是本局种子；进入第二、三幕前，
模组会装入「用该幕种子开一局时，游戏为这一幕生成的内容」——地图、事件及其顺序、
普通与精英遭遇、首领（含 A10 双首领）、先古之民，并切换根种子，让事件结果、
遭遇阵容和怪物 AI 也跟随该幕。

收起面板即完全原版；多人模式不显示面板，也不会改动任何内容。

**需要 Slay the Spire 2 v0.114.0（beta 分支）。** 版本不符时模组会整体停用并在界面说明，
而不是「只生效一半」。不支持多人；第一幕不会重新生成，所以遗物奖励、卡牌奖励稀有度
和已见过的事件仍受第一幕历史影响。不同解锁进度的存档之间分享同一种子，可能抽到不同房间。

安装：解压到 `Slay the Spire 2/mods/StitchtheSpire2/`（含 dll 与 json），启动游戏后启用模组。

</details>
