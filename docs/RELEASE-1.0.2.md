**Per-act seeds for singleplayer Custom Run.** Slay the Spire 2 **v0.115.0**.

![Stitch the Spire 2](https://raw.githubusercontent.com/jweixiang/stitchthespire2/v1.0.2/docs/preview-512.png)

**1.0.2: Run History shows each act's seed, and the mod is updated for game v0.115.0.**

## What changed in 1.0.2

- **Run History labels each act with the seed it actually used.** When a
  stitched run ends, the mod records its effective per-act seeds — Act 1 is the
  run seed, and an act left blank records the run seed it falls back to. Opening
  Run History then shows that seed to the left of the act's row. This works for
  victory, death and abandon, including an abandon from the main menu.
- **The game's own history files are not modified.** The seeds are kept in a
  per-profile `history_seeds<N>.json`, keyed by the history entry's start time.
  Normal runs and histories recorded before this build stay exactly vanilla.
- **Game version support moved to v0.115.0.** This release is compiled and
  verified against v0.115.0. A newer game build is allowed with a warning (the
  required hooks and reflected fields are still checked); only a build older
  than v0.115.0 disables the mod with the on-screen banner.
- **Continue compatibility for 1.0.x runs.** An in-progress run whose
  `active_runN.json` was written by mod 1.0.x on game v0.115.0 or newer is still
  accepted, so Act 2/3 keep stitching after the update. `active_runN.json` stays
  schema 1. A record made on an older game build is refused rather than guessed
  at.
- Nothing else changes: maps, events, encounters, bosses, Ancients, the root
  seed, the relic queue and the startup self-check behave as in 1.0.1.

## Upgrade notes

- No save or record format change: `active_runN.json` is still schema 1, and
  mod 1.0.x records on v0.115.0+ are accepted.
- Run histories created before 1.0.2 do not have a per-act seed record. They
  open with the normal vanilla history screen; the game history file never
  contained the other acts' seeds, so they cannot be reconstructed.
- A stitched run saved on game v0.114.0 has a record from a build this release
  no longer supports. After the game update that run falls back to vanilla
  unless it is restarted; finish or restart it before upgrading if it matters.
- History labels are cosmetic. They do not change the run, the replay, the
  leaderboard or the record used by Continue.
- On a newer game build the mod stays enabled as unverified. The run-start
  self-check still protects the run: if the generation order changed, the run
  falls back to map-only stitching and the panel says so.

## What it still cannot do

- Act 1 is not regenerated (it keeps SEED1, including Neow); its relic rewards,
  card-reward odds and already-seen events follow the run's history.
- A blank act after a stitched one gets the run seed back, but its run/player
  streams restart from the beginning of that seed instead of continuing where a
  never-stitched run would be.
- A stitched act's shops and relic rewards get as close to a real seed-N run as
  the run's own history allows, but not relic for relic.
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
- **Singleplayer Custom Run.** Standard runs, dailies, Blitz, Dread and
  multiplayer are untouched.

## Verification

- `dotnet build -c Release`: 0 warnings, 0 errors.
- 208 offline checks via `./scripts/verify.ps1`, 29 more than 1.0.1. They cover
  the new history-seed store, the v0.115.0 version gate and continue-record
  rules, and the two new history hook bindings, in addition to the existing
  replay, relic-queue and seed-file checks.
- In-game acceptance is tracked in `docs/TEST-MATRIX.md`; row 16 covers the
  Run History labels.

**SHA-256** `e436206196b68c21f055d43e427189a07601fb31e92d535db4d83a2be6bb8ac1  StitchtheSpire2-1.0.2.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

<!-- Workshop: add the link here once the item is public -->

<details>
<summary>简体中文说明</summary>

**单人自定义模式的「分幕种子」。** 对应 **Slay the Spire 2 v0.115.0**。

**1.0.2：历史记录显示每一幕的种子，并适配 v0.115.0。**

### 1.0.2 改了什么

- **历史记录会在每一幕对应行的左侧显示该幕实际使用的种子。** 拼接对局结束后，模组记录该局每一幕实际生效的种子：第一幕是本局种子；留空的幕记录它回退到的本局种子。打开历史记录即可在对应幕行左侧看到。胜利、死亡、主动放弃都会记录，主菜单放弃存档也包括在内。
- **不修改游戏自己的历史文件。** 种子存在按存档份隔离的 `history_seeds<N>.json` 里，键是历史记录的开始时间。普通对局和本版本之前结束的对局保持原版历史界面。
- **游戏版本支持改为 v0.115.0。** 本次发布在 v0.115.0 上编译并验证；更新的游戏构建会放行并记录警告（必需 hook 与反射字段仍会校验），只有低于 v0.115.0 的构建才会用横幅停用模组。
- **1.0.x 的对局可以继续。** 只要 `active_runN.json` 由模组 1.0.x 写在 v0.115.0 或更新的游戏上，继续游戏时仍会被接受，第二/三幕保持拼接；`active_runN.json` 仍是 schema 1。由更旧游戏版本写下的记录会被拒绝，而不是猜测继续。
- 其余不变：地图、事件、遭遇、首领、先古之民、根种子、遗物队列和启动自检都与 1.0.1 相同。

### 升级说明

- 存档与记录格式没变：`active_runN.json` 仍是 schema 1，v0.115.0+ 上由模组 1.0.x 写下的记录仍会被接受。
- 1.0.2 之前结束的对局没有分幕种子记录，打开时仍是原版历史界面；游戏自己的历史文件里本来就没有其他幕的种子，无法事后补出。
- 在游戏 v0.114.0 上保存的拼接对局，其记录来自本版本已不支持的游戏版本。游戏更新后那一局会回退为原版；在意的话请在更新前打完或重新开一局。
- 历史记录里的种子只是显示，不改变对局、回放、排行榜，也不改变继续游戏使用的记录。
- 在更新的游戏构建上，模组会以「未验证」状态放行；开局自检仍然有效：如果生成顺序变了，本局会回退为只拼地图并在面板说明。

### 仍然做不到

- 不重新生成第一幕（仍是 SEED1，含涅奥）；第一幕的遗物奖励、卡牌奖励概率和已见过的事件跟随本局历史。
- 拼接幕之后留空的幕会拿回本局种子，但它的 run 流与玩家流从该种子开头重新开始，而不是接着「从未拼接过的一局」当时的位置。
- 拼接幕的商店与遗物奖励只能尽量贴近「真正用种子 N 开的一局」，无法逐件一致。
- 不支持多人；精确匹配房间仍要求解锁进度一致。

### 安装

1. 下载 `StitchtheSpire2-1.0.2.zip`。
2. 解压到 `Slay the Spire 2/mods/StitchtheSpire2/`（含 `StitchtheSpire2.dll` 与 `StitchtheSpire2.json`）。
3. 覆盖 1.0.1 的文件，启动游戏。无依赖。

需要 **Slay the Spire 2 v0.115.0 或更新版本**；验证过的构建是 v0.115.0，更新的构建会以未验证状态放行，更旧的构建会停用模组。仅支持单人自定义模式。

### 验证

- `dotnet build -c Release`：0 警告、0 错误。
- `./scripts/verify.ps1`：208 项离线检查全部 PASS，比 1.0.1 多 29 项，覆盖新的历史种子存储、v0.115.0 版本门槛与继续游戏记录规则，以及两个新的历史记录 hook 绑定；原有的重放、遗物队列和种子文件检查保留。
- 游戏内验收见 `docs/TEST-MATRIX.md`，第 16 行覆盖历史记录里的分幕种子。

**校验和（SHA-256）** `e436206196b68c21f055d43e427189a07601fb31e92d535db4d83a2be6bb8ac1  StitchtheSpire2-1.0.2.zip`

MIT 许可。问题与种子报告欢迎提到 Issues。

</details>
