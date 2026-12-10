**Per-act seeds for singleplayer Custom Run.** Slay the Spire 2 **v0.114.0 (beta branch)**.

![Stitch the Spire 2](https://raw.githubusercontent.com/jweixiang/stitchthespire2/v1.0.1/docs/preview-512.png)

**1.0.1: Act 2 and Act 3 draw their shops and relic rewards from the act's seed.**
In 1.0.0 an Act 2 shop rolled the rarities of SEED2 but sold the relics that
were next in Act 1's relic queue — the queue was filled once at run start and
never rebuilt. It is now rebuilt for every stitched act.

## What changed in 1.0.1

- **The relic queue follows the act.** Vanilla fills each player's
  `RelicGrabBag` once, at run start, and then uses that one queue for the whole
  run: relic rewards pull from the front of a rarity's deque, shops from the
  back, and a pulled relic is removed. Reseeding `PlayerRng.Shops` — what 1.0.0
  did at an act transition — only changed the rarities a shop rolled, never the
  relics. A stitched act now installs the queue that the same `up_front` replay
  that generates its rooms reconstructs for that seed (the queue a run of that
  seed starts with), then drops the relics the player already owns, has already
  been offered, or has lost, so nothing is offered twice in one run.
- **Act 2/3 shops and relic rewards now behave like "Act 1 of that seed".**
  The act's shops draw from the back of seed N's queues and its relic rewards
  from the front, minus what this run has already consumed.
- **A blank act after a stitched one gets the run seed's queue back**, so Act 3
  no longer keeps selling what seed 2 left.
- Nothing else changes: maps, events, encounters, bosses, Ancients, the root
  seed and the stream reseeding are as in 1.0.0, and Act 1 is untouched.

## Upgrade notes

- No save or record format change: `active_runN.json` stays schema 1, and a
  record written by 1.0.0 is still accepted (same major/minor), so Continue
  keeps stitching.
- A run that is already in Act 2 or Act 3 when you upgrade keeps the queue its
  save holds until the next act transition. Act 3 has no further transition, so
  that run finishes on the old queue.
- Shops you already visited are not retroactively changed.
- Relic stocks differ from 1.0.0 by design; when reproducing a seed, use 1.0.1.
- The relic-queue step is the only part that reflects two extra private fields
  (`RelicGrabBag._deques`, `RelicGrabBag._originalRelics`). If a future game
  build renames them, the mod stays enabled and only skips that step
  (`health: degraded` in the log); maps, rooms and seeds keep stitching.

## What it still cannot do

- A stitched act's shop cannot match a real seed-N run relic for relic: that
  run's Act 1 would have consumed part of the same queue, and the mod only knows
  what this run consumed. It gets as close as the history allows.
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

- **Slay the Spire 2 v0.114.0, beta branch.** On a major/minor mismatch the mod
  disables itself with an on-screen banner instead of half-working.
- **Singleplayer Custom Run.** Standard runs, dailies, Blitz, Dread and
  multiplayer are untouched.

## Verification

- `dotnet build -c Release`: 0 warnings, 0 errors.
- 179 offline checks via `./scripts/verify.ps1`, 12 of them new for the relic
  queue: the replayed queue vs. a fresh run's bag, shop stock vs. a fresh run's
  shop, the run-seed restore on a blank act, the owned/seen exclusions and
  idempotency.
- In-game acceptance is tracked in `docs/TEST-MATRIX.md`; row 15 covers this fix
  (an Act 1 shop followed by an Act 2 shop).

**SHA-256** `5fa79e7202ebc3493255a03f908d1c65400fafd45716a958eeaad3eab2fb6a95  StitchtheSpire2-1.0.1.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

<!-- Workshop: add the link here once the item is public -->

<details>
<summary>简体中文说明</summary>

**单人自定义模式的「分幕种子」。** 对应 **Slay the Spire 2 v0.114.0（beta 分支）**。

**1.0.1：第二、三幕的商店与遗物奖励改为来自该幕种子的遗物队列。** 1.0.0 里第二幕商店只是稀有度跟着 SEED2，货却是第一幕队列里接下来的那几件——抓包只在开局填一次，之后从不重建。现在每个拼接幕都会重建它。

### 1.0.1 改了什么

- **遗物队列跟随该幕。** 原版只在开局填一次每个玩家的 `RelicGrabBag`，之后整局共用：遗物奖励从所属稀有度队列的队首取，商店从队尾取，取走即删除。1.0.0 在进幕时只重设了 `PlayerRng.Shops`，那只会改变商店掷出的稀有度，不会改变具体遗物。现在拼接幕会装入「用该种子开一局」开局时的那一份队列（与生成该幕房间用的是同一次 `up_front` 重放），并剔除玩家已拥有、已提供过、已失去的遗物，所以同一局内不会有遗物被提供两次。
- **第二、三幕的商店与遗物奖励等价于「该种子的第一幕」**：商店从种子 N 队列的队尾取货，遗物奖励从队首取货，只是跳过本局已经消耗掉的部分。
- **拼接幕之后留空的幕会拿回本局种子的队列**，第三幕不会再接着卖第二幕种子剩下的货。
- 其余不变：地图、事件、遭遇、首领、先古之民、根种子与随机流重设都与 1.0.0 相同，第一幕不受影响。

### 升级说明

- 存档与记录格式没变：`active_runN.json` 仍是 schema 1，1.0.0 写下的记录仍会被接受（主/次版本相同），继续游戏照常拼接。
- 升级时已经处在第二幕或第三幕的存档，会保留存档里那份队列，直到下一次进幕；第三幕没有下一次进幕，所以那一局会用旧队列打完。
- 已经逛过的商店不会追溯改变。
- 遗物货架与 1.0.0 不同是预期行为；要复现同一个种子，请用 1.0.1。
- 只有遗物队列这一步额外反射两个私有字段（`RelicGrabBag._deques`、`RelicGrabBag._originalRelics`）。游戏以后若改掉它们，模组仍会正常运行，只跳过这一步（日志里是 `health: degraded`），地图、房间和种子照常拼接。

### 仍然做不到

- 拼接幕的商店无法与「真正用种子 N 开一局」的第 N 幕逐件一致：那一局的第一幕已经消耗过同一个队列，而模组只知道本局消耗了什么。它只能尽量贴近历史。
- 宝箱不变：它用的是整局共享的 `RunState.SharedRelicGrabBag`，沿用本局自己的历史。
- 第一幕不会重新生成（仍是 SEED1，含涅奥）；第一幕的遗物奖励、卡牌奖励概率和已见过的事件跟随本局历史。
- 不支持多人；精确匹配房间仍要求解锁进度一致。

### 安装

1. 下载 `StitchtheSpire2-1.0.1.zip`。
2. 解压到 `Slay the Spire 2/mods/StitchtheSpire2/`（含 `StitchtheSpire2.dll` 与 `StitchtheSpire2.json`）。
3. 覆盖 1.0.0 的文件，启动游戏。无依赖。

需要 **Slay the Spire 2 v0.114.0（beta 分支）**；版本不符时模组会整体停用并在界面说明。仅支持单人自定义模式。

**校验和（SHA-256）** `5fa79e7202ebc3493255a03f908d1c65400fafd45716a958eeaad3eab2fb6a95  StitchtheSpire2-1.0.1.zip`

MIT 许可。问题与种子报告欢迎提到 Issues。

</details>
