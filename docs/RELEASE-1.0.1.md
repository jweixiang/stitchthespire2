**Per-act seeds in singleplayer Custom Mode.** Slay the Spire 2 **v0.114.0 (beta branch)**.

![Stitch the Spire 2](https://raw.githubusercontent.com/jweixiang/stitchthespire2/v1.0.1/docs/preview-512.png)

**In 1.0.1, shops and relic rewards in Acts 2 and 3 use that act's seed.**

In 1.0.0, an Act 2 shop used SEED2 to pick rarities but still sold the next
relics in Act 1's queue. The game filled the queue once at the start of the
run. The mod now rebuilds it for each stitched act.

## What changed in 1.0.1

- The game fills each player's `RelicGrabBag` once per run. Relic rewards
  draw from the front of the queue for each rarity and shops draw from the
  back. Each draw removes the relic. In 1.0.0, reseeding `PlayerRng.Shops`
  changed only the rarities. Now the same `up_front` replay that generates
  the rooms also rebuilds the seed's starting queue. To avoid repeat offers,
  the mod removes relics you own, have been offered or have lost.
- Shops and relic rewards in Acts 2 and 3 work like "Act 1 of that seed".
  Shops draw from the back of seed N's queues and rewards from the front,
  skipping relics already used in this run.
- Leave Act 3 blank after stitching Act 2 and the mod restores the run
  seed's queue. Act 3 shops won't keep selling what's left from seed 2.
- Maps, events, encounters, bosses, Ancients, the root seed and RNG stream
  resets work as in 1.0.0. Act 1 stays unchanged.

## Upgrade notes

- The save and record formats are unchanged. `active_runN.json` still uses
  schema 1. Version 1.0.0 has the same major and minor version numbers,
  so Continue accepts its records and keeps stitching.
- If you upgrade during Act 2, the saved queue stays in use until Act 3.
  If you're already in Act 3, you'll finish the run with the old queue.
- Shops you've visited stay as they were.
- Relic stock differs from 1.0.0 by design. Use 1.0.1 to reproduce a seed.
- Only the relic queue needs the two extra private fields
  (`RelicGrabBag._deques` and `RelicGrabBag._originalRelics`). If a game
  update renames them, the mod skips the queue change and logs
  `health: degraded`. Maps, rooms and seeds still work.

## What it still cannot do

- Shops can't match a fresh run with seed N relic for relic. That run
  would have drawn from the queue during Act 1. The mod can only account
  for the relics used in your current run.
- Treasure chests are unchanged: they draw from the run-wide
  `RunState.SharedRelicGrabBag`, which keeps the run's own history.
- Act 1 is not regenerated (it keeps SEED1, including Neow); its relic rewards,
  card-reward odds and already-seen events follow the run's history.
- Multiplayer is not supported. Exact room matching still assumes the same
  unlocks.

## Install

1. Download `StitchtheSpire2-1.0.1.zip` below.
2. Unzip it so the folder lands at `Slay the Spire 2/mods/StitchtheSpire2/`,
   containing `StitchtheSpire2.dll` and `StitchtheSpire2.json`.
3. Replace the 1.0.0 files and start the game. No dependencies.

## Requirements

- **Slay the Spire 2 v0.114.0, beta branch.** If the major or minor version
  differs, the mod disables itself and displays a banner.
- **Singleplayer → Custom only.** Standard runs, Daily, Blitz, Dread and
  multiplayer are untouched.

## Verification

- `dotnet build -c Release`: 0 warnings, 0 errors.
- `./scripts/verify.ps1` runs 179 offline checks. The 12 new checks compare
  the rebuilt queue and shop stock with a fresh run, verify that a blank act
  restores the run seed's queue, check exclusions for owned and seen relics,
  and confirm that installing the queue twice gives the same result.
- Row 15 in `docs/TEST-MATRIX.md` covers the in-game check. Visit a shop
  in Act 1 and another in Act 2.

**SHA-256** `42ef9f5932097f96792c84200074d831849bc5f58ce645f8c4c883146ba16618  StitchtheSpire2-1.0.1.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

<!-- Workshop: add the link here once the item is public -->

<details>
<summary>简体中文说明</summary>

**在“单人模式 → 自定模式”中为各阶段设置种子。** 对应 **Slay the Spire 2 v0.114.0（beta 分支）**。

**从 1.0.1 起，第二和第三阶段的商店和遗物奖励都按各自阶段的种子生成遗物队列。** 在 1.0.0 里，第二阶段商店按 SEED2 抽取稀有度，卖的却还是第一阶段队列里剩下的遗物。因为原版只在开局时填一次队列，现在模组会在每次拼接时重建队列。

### 1.0.1 改了什么

- 原版开局时会为每位玩家填充一次 `RelicGrabBag`。整局游戏中，遗物奖励从对应稀有度的队首取，商店从队尾取，取走后就移出队列。1.0.0 切换阶段时只重设 `PlayerRng.Shops`，因此只影响商店的稀有度。现在，模组会在重放 `up_front` 生成房间时重建该种子的初始遗物队列，再剔除你已拥有、本局已提供过或你已失去的遗物，避免重复提供。
- 第二和第三阶段的商店和遗物奖励相当于从「该种子的第一阶段」开始取遗物。商店从种子 N 的队尾取，奖励从队首取，跳过本局已消耗的部分。
- 如果第二阶段用了独立种子，第三阶段留空，第三阶段就会恢复本局种子的队列。商店不会接着卖第二阶段剩下的货。
- 地图、事件、遭遇、Boss、先古之民、根种子和随机流的重设方式都与 1.0.0 相同。第一阶段不受影响。

### 升级说明

- 存档和记录格式不变，`active_runN.json` 仍使用 schema 1。由于主、次版本号相同，模组仍能读取 1.0.0 的记录，继续游戏时照常拼接。
- 如果升级时已在第二阶段，进入第三阶段时才会更换队列。如果已在第三阶段，本局就会沿用旧队列直到结束。
- 已经逛过的商店保持原样。
- 商店里的遗物和 1.0.0 不同，属于预期变化。要复现同一个种子，请用 1.0.1。
- 只有重建遗物队列时才需要通过反射访问两个额外的私有字段（`RelicGrabBag._deques`、`RelicGrabBag._originalRelics`）。如果游戏更新后改了字段名，模组会跳过这一步，并在日志里写入 `health: degraded`。地图、房间和种子仍会照常拼接。

### 仍然做不到

- 如果从头用种子 N 开局，第一阶段就会用掉队列里的一部分遗物。模组只能根据你在本局用过的遗物调整队列，所以第 N 阶段商店里的遗物无法逐件匹配。
- 宝箱不变：它用的是整局共享的 `RunState.SharedRelicGrabBag`，沿用本局自己的历史。
- 第一阶段不会重新生成（仍是 SEED1，含涅奥）；第一阶段的遗物奖励、卡牌奖励概率和已见过的事件跟随本局历史。
- 不支持多人；精确匹配房间仍要求解锁进度一致。

### 安装

1. 下载 `StitchtheSpire2-1.0.1.zip`。
2. 解压到 `Slay the Spire 2/mods/StitchtheSpire2/`（含 `StitchtheSpire2.dll` 与 `StitchtheSpire2.json`）。
3. 覆盖 1.0.0 的文件，启动游戏。无依赖。

需要 **Slay the Spire 2 v0.114.0（beta 分支）**；版本不符时模组会整体停用并在界面说明。仅支持单人模式下的自定模式。

**校验和（SHA-256）** `42ef9f5932097f96792c84200074d831849bc5f58ce645f8c4c883146ba16618  StitchtheSpire2-1.0.1.zip`

采用 MIT 许可。欢迎在 Issues 里反馈问题或提交种子报告。

</details>
