**Per-act seeds in singleplayer Custom Mode.** Slay the Spire 2 **v0.114.0 (beta branch)**.

![Stitch the Spire 2](https://raw.githubusercontent.com/jweixiang/stitchthespire2/v1.0.0/docs/preview-512.png)

In Custom Mode, click the arrow above the seed field to reveal three rows
(ACT1 / ACT2 / ACT3). Enter a seed for each act. Act 1 uses the usual
Custom Mode seed. Before Acts 2 and 3 begin, the mod recreates what the
game would have generated for each act had you started with its seed.

- The map comes from the game's `act_N_map` stream.
- Events appear in the same order.
- Normal and elite encounters match the seed.
- The boss matches, including the second boss on A10.
- You meet the same Ancient.
- The root seed changes too, so event outcomes, monster groups and
  monster AI follow that act's seed.

Collapse the panel to restore the original seed field and play a regular
run in Custom Mode. Multiplayer lobbies keep the single field and stay unchanged.

## Install

1. Download `StitchtheSpire2-1.0.0.zip` below.
2. Unzip it so the folder lands at `Slay the Spire 2/mods/StitchtheSpire2/`,
   containing `StitchtheSpire2.dll` and `StitchtheSpire2.json`.
3. Launch the game and enable mods. No dependencies.

## Requirements

- **Slay the Spire 2 v0.114.0, beta branch.** At release, 0.114 is only
  available on the beta branch. On any other build, the mod disables
  itself and explains why on screen.
- **Singleplayer → Custom only.** Standard runs, Daily, Blitz, Dread and
  multiplayer are untouched.

## What it does not do

- Act 1 is not regenerated: relic rewards, card-reward rarity and already-seen
  events still follow Act 1's history.
- Multiplayer is not supported.
- Exact room matching assumes the same unlocks; the same seed on a profile with
  different unlocks can roll different rooms.

## Failure behaviour

At startup, 1.0 checks each required hook and the private field used to
write the root seed. If the check finds a missing field or hook, or reports
"the patch did not install", the mod disables itself and displays a banner.
An unsupported build has the same effect. The log always records the reason.

If the room replay check fails, only maps use per-act seeds for that run.
The panel explains why, and the mod saves the result so the same restriction
applies when you select Continue.

## Verified

- `dotnet build -c Release`: 0 warnings, 0 errors.
- 167 offline checks via `./scripts/verify.ps1`.
- Acceptance runs are tracked in `docs/TEST-MATRIX.md` (included in the zip).

**SHA-256** `3d3a2f91390f5e149db0cedc2dc12b8b53184060104c38fa33ef856247798cf4  StitchtheSpire2-1.0.0.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

<!-- Workshop: add the link here once the item is public -->

<details>
<summary>简体中文说明</summary>

选择“单人模式 → 自定模式”，点种子输入框上方的小箭头，就能在 ACT1 / ACT2 / ACT3 三行里分别填写种子。

第一阶段沿用本局种子。进入第二和第三阶段时，模组会重现用该阶段的种子开局时的地图、事件及其顺序、普通战斗、精英战斗、Boss（含进阶10的“双重Boss”）和先古之民。根种子也会切换，事件结果、怪物组合和怪物 AI 随之改变。

收起面板再开局，整局都按原版规则进行。多人模式不显示面板，对局也不受影响。

**需要 Slay the Spire 2 v0.114.0（beta 分支）。** 版本不符时，模组会停用并在界面上说明原因。

模组不支持多人模式，也不会重新生成第一阶段。第一阶段的遗物奖励、卡牌奖励稀有度和已见过的事件都会保留。如果两个存档的解锁进度不同，即使用同一个种子，也可能遇到不同的房间。

解压后，确认 `Slay the Spire 2/mods/StitchtheSpire2/` 下有 dll 和 json 文件，然后启动游戏并启用模组。

</details>
