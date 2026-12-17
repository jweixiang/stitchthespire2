**Per-act seeds in singleplayer Custom Mode.** Slay the Spire 2 **v0.115.0**.

![Stitch the Spire 2](https://raw.githubusercontent.com/jweixiang/stitchthespire2/v1.0.2/docs/preview-512.png)

**1.0.2: Run History shows each act's seed, and the mod is updated for game v0.115.0.**

## What changed in 1.0.2

- **Run History shows the seed to the left of each act.** Act 1 and any act
  left blank show the run seed. The mod records the seeds when you win,
  die or abandon a stitched run, including from the main menu.
- The game keeps its original history files. The mod stores seeds separately
  for each profile in `history_seeds<N>.json`, indexed by the run's start time.
  Normal runs and older history entries keep their original display.
- This release was built and verified against **v0.115.0**. Newer game
  versions trigger a warning and still go through the required hook and
  field checks. Older versions disable the mod and display a banner.
- Continue accepts `active_runN.json` records written by mod 1.0.x on game
  v0.115.0 or later. Acts 2 and 3 keep their seeds after the update.
  `active_runN.json` still uses schema 1. The mod rejects records from
  older game versions.
- Maps, events, encounters, bosses, Ancients, the root seed, the relic queue
  and the startup check work as in 1.0.1.

## Upgrade notes

- The save and record formats are unchanged. `active_runN.json` still uses
  schema 1 and accepts records from mod 1.0.x on game v0.115.0+.
- Runs that ended before 1.0.2 have no per-act seed record. Run History
  displays them as before. The game never saved the other seeds in its
  history file, so the mod can't recover them.
- If you want to keep the per-act seeds in a run saved on v0.114.0, finish
  or restart it before upgrading. This release no longer accepts that game's
  seed records, so continuing the old save after the update uses one seed.
- History labels don't affect the run, replay, leaderboard or Continue record.
- Newer game versions can run the mod but remain unverified. If the order
  of generation changes, the startup check limits stitching to maps and
  the panel explains why.

## What it still cannot do

- Act 1 is not regenerated (it keeps SEED1, including Neow); its relic rewards,
  card-reward odds and already-seen events follow the run's history.
- If you leave an act blank after a stitched act, the game returns to the
  run seed. The run and player RNG streams restart at the beginning of
  that seed. They can't resume where a single-seed run would be.
- The mod accounts for the relics used in this run. Shops and relic rewards
  can't match a fresh run with seed N item for item.
- Multiplayer is not supported. Exact room matching still assumes the same
  unlocks.

## Install

1. Download `StitchtheSpire2-1.0.2.zip` below.
2. Unzip it so the folder lands at `Slay the Spire 2/mods/StitchtheSpire2/`,
   containing `StitchtheSpire2.dll` and `StitchtheSpire2.json`.
3. Replace the 1.0.1 files and start the game. No dependencies.

## Requirements

- **Slay the Spire 2 v0.115.0 or newer.** The verified build is v0.115.0; newer
  builds stay enabled as unverified, and older builds are disabled with the
  banner.
- **Singleplayer → Custom only.** Standard runs, Daily, Blitz, Dread and
  multiplayer are untouched.

## Verification

- `dotnet build -c Release`: 0 warnings, 0 errors.
- `./scripts/verify.ps1` runs 208 offline checks, 29 more than 1.0.1.
  The new checks cover history seed storage, the v0.115.0 version check,
  Continue compatibility and both history hooks. The existing replay,
  relic queue and seed file checks still run.
- Row 16 of `docs/TEST-MATRIX.md` covers the Run History labels in game.

**SHA-256** `e436206196b68c21f055d43e427189a07601fb31e92d535db4d83a2be6bb8ac1  StitchtheSpire2-1.0.2.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

<!-- Workshop: add the link here once the item is public -->

<details>
<summary>简体中文说明</summary>

**在“单人模式 → 自定模式”中为各阶段设置种子。** 对应 **Slay the Spire 2 v0.115.0**。

**1.0.2：历史记录显示每个阶段的种子，并适配 v0.115.0。**

### 1.0.2 改了什么

- **打开历史记录，就能在每个阶段左侧看到实际使用的种子。** 第一阶段和留空的阶段都显示本局种子。拼接对局结束时，无论获胜、死亡还是主动放弃，模组都会记录种子。在主菜单选择“放弃当前游戏”也会记录。
- 模组按存档槽把种子单独保存在 `history_seeds<N>.json` 中，用对局开始时间查找记录，不会修改游戏的历史文件。普通对局和本版之前结束的对局仍按原版显示。
- 本版在 **v0.115.0** 上编译并验证。更新的游戏版本可以运行，模组会记录警告，并照常检查必需的钩子和反射字段。低于 v0.115.0 时，模组会停用并显示横幅。
- 如果 `active_runN.json` 是模组 1.0.x 在游戏 v0.115.0 或更高版本上写入的，继续游戏时第二和第三阶段仍能拼接。`active_runN.json` 继续使用 schema 1，不接受更早游戏版本的记录。
- 地图、事件、遭遇、Boss、先古之民、根种子、遗物队列和启动自检都与 1.0.1 相同。

### 升级说明

- 存档和记录格式不变。`active_runN.json` 仍使用 schema 1，兼容模组 1.0.x 在游戏 v0.115.0+ 上写入的记录。
- 1.0.2 之前结束的对局没有记录各阶段的种子，历史界面仍按原版显示。游戏的历史文件没保存其他阶段的种子，模组也就无法补回。
- 本版不再支持游戏 v0.114.0 的分幕记录。如果想保留拼接效果，请在升级前打完这局或重新开局。更新游戏后继续旧存档，只会使用本局种子。
- 历史记录中的种子标签只供查看，不影响对局、回放、排行榜或继续游戏时读取的记录。
- 更新的游戏版本可以运行模组，但会标记为「未验证」。如果开局生成顺序变了，自检后本局将只拼地图，面板会说明原因。

### 仍然做不到

- 不重新生成第一阶段（仍是 SEED1，含涅奥）；第一阶段的遗物奖励、卡牌奖励概率和已见过的事件跟随本局历史。
- 如果上一阶段用了独立种子，下一阶段留空，本局和玩家的随机流都会从本局种子的起点重新开始，无法接回全程使用同一种子时的进度。
- 商店和遗物奖励会尽量匹配从头用种子 N 开局的结果，但受本局经历影响，无法逐件一致。
- 不支持多人；精确匹配房间仍要求解锁进度一致。

### 安装

1. 下载 `StitchtheSpire2-1.0.2.zip`。
2. 解压到 `Slay the Spire 2/mods/StitchtheSpire2/`（含 `StitchtheSpire2.dll` 与 `StitchtheSpire2.json`）。
3. 覆盖 1.0.1 的文件，启动游戏。无依赖。

需要 **Slay the Spire 2 v0.115.0 或更新版本**，仅支持单人模式下的自定模式。已验证的游戏版本为 v0.115.0。更新的版本会标记为未验证，更早的版本会停用模组。

### 验证

- `dotnet build -c Release`：0 警告、0 错误。
- `./scripts/verify.ps1` 的 208 项离线检查全部通过，比 1.0.1 多 29 项。新增检查覆盖历史种子的保存、v0.115.0 版本校验、继续游戏时的记录兼容性，以及两个历史记录钩子的绑定。原有的重放、遗物队列和种子文件检查也都保留。
- 游戏内验收见 `docs/TEST-MATRIX.md`，第 16 行覆盖历史记录里的各阶段种子。

**校验和（SHA-256）** `e436206196b68c21f055d43e427189a07601fb31e92d535db4d83a2be6bb8ac1  StitchtheSpire2-1.0.2.zip`

采用 MIT 许可。欢迎在 Issues 里反馈问题或提交种子报告。

</details>
