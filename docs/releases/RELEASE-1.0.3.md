**Per-act seeds in singleplayer Custom Mode.** Slay the Spire 2 **v0.115.0**.

## What changed in 1.0.3

- **Fixed incorrect bosses, Ancients, events and encounters when seeds pick
  different starting regions.** The replay now uses each seed's own Act 1
  region unless you chose one or the game forced a first discovery.
- Card rarity and potion drop odds carry over between acts.
- If room replay fails, the act keeps its original rooms and run seed.
  Only the map uses the new seed.
- After continuing a map-only Act 2, entering a blank Act 3 no longer
  resets the shuffle stream.
- Blitz and Dread now keep the original single seed field.

## Upgrade notes

- Keep your saves and mod data. `active_runN.json` still uses schema 1.
  Continue accepts records from mod 1.0.x on game v0.115.0 or later.
- Upgrading won't change rooms or bosses in acts you've already entered.
- New saves record how Act 1's region was chosen. On older saves, if a
  fixed region matched the random roll, the mod assumes a random start.

## What it still cannot do

- Act 1 stays unchanged, including Neow, relic rewards and events seen.
- Leaving an act blank after a stitched act restarts the run and player
  RNG streams from the beginning of the run seed.
- Shops and relic rewards can differ from a fresh run because of relics
  already used in this run. Matching rooms requires the same unlocks.

## Install

1. Close the game and download `StitchtheSpire2-1.0.3.zip`.
2. Extract `StitchtheSpire2.dll` and `StitchtheSpire2.json` into
   `Slay the Spire 2/mods/StitchtheSpire2/`, replacing the 1.0.2 files.
3. Start the game and enable the mod. No dependencies.

## Requirements

- **Slay the Spire 2 v0.115.0** is the tested build. Newer builds run with
  a warning. Older builds disable the mod and show a banner.
- **Singleplayer → Custom → Standard only.** Regular runs, Daily
  and multiplayer are unaffected.

## Verification

- `dotnet build -c Release` finished with 0 warnings and 0 errors.
  All 236 offline checks passed (`./scripts/verify.ps1`).
- With Act 1 seed `1`, Acts 2 and 3 matched fresh runs for all 100 seeds
  from `2` to `101`, including 48 with a different starting region.
- With both regions discovered and Act 1 set to random, the A10 test
  `1 / 19 / 22` matched Knowledge Demon in Act 2 and both bosses in Act 3.
- In-game checks are pending. See [test matrix, rows 17–19](https://github.com/jweixiang/stitchthespire2/blob/v1.0.3/docs/TEST-MATRIX.md).

**SHA-256** `6e0ccc90b9a8c3e0723a8a587c65ba02f06bd090ac70be1b1a0e548b081af764  StitchtheSpire2-1.0.3.zip`

MIT licensed. Bug reports and seed reports are welcome in Issues.

[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3852727168)

<details>
<summary>简体中文说明</summary>

**在“单人模式 → 自定模式”中为各阶段设置种子。** 对应 **Slay the Spire 2 v0.115.0**。

### 1.0.3 改了什么

- **修复跨地区拼接时 Boss、先古之民、事件和遭遇可能出错的问题。** 重放时按各阶段的种子选择起始地区。手选或首次发现时指定的地区保持不变。
- 切换阶段时保留卡牌稀有度修正和药水掉落概率。
- 房间重放失败时，保留原有房间和本局种子，只拼地图。
- 如果第二阶段只拼了地图，ACT3 留空，读档后进入第三阶段不再重置洗牌随机流。
- 极速和恐惧模式恢复原版单种子输入框。

### 升级说明

- 请保留存档和模组数据。`active_runN.json` 仍使用 schema 1，兼容模组 1.0.x 在游戏 v0.115.0 或更高版本上写入的记录。
- 已进入的阶段保留原有房间和 Boss。
- 新存档会记录起始地区的选择方式。旧存档中，如果指定地区恰好与随机结果相同，模组会按随机选择处理。

### 仍然做不到

- 第一阶段不会重新生成，涅奥、遗物奖励和已见过的事件都保持原样。
- 如果上一阶段用了独立种子，下一阶段留空，本局和玩家的随机流会从本局种子的起点重新开始。
- 本局已用过的遗物会影响商店和遗物奖励，结果可能与直接用该种子开局不同。要让房间完全匹配，存档的解锁进度也要一致。

### 安装

1. 退出游戏，下载 `StitchtheSpire2-1.0.3.zip`。
2. 将 `StitchtheSpire2.dll` 和 `StitchtheSpire2.json` 解压到 `Slay the Spire 2/mods/StitchtheSpire2/`，覆盖 1.0.2 的同名文件。
3. 启动游戏并启用模组，无需其他依赖。

仅支持**单人模式 → 自定模式 → 标准模式**。已在 **Slay the Spire 2 v0.115.0** 上验证。更新的版本可运行，但会提示尚未验证。旧版本会停用模组并显示横幅。

### 验证

- `dotnet build -c Release` 构建通过，0 警告、0 错误。`./scripts/verify.ps1` 的 236 项离线检查全部通过。
- 固定第一阶段种子为 `1`，逐一对照 `2` 到 `101` 共 100 个种子。第二和第三阶段的房间全部匹配，其中 48 组跨地区。
- 两个起始地区都已发现且随机选择起始地区时，用 `1 / 19 / 22` 测试进阶10，第二阶段的 Boss 是知识恶魔（Knowledge Demon），第三阶段的两位 Boss 也与原版一致。
- 游戏内验收尚未完成，见[测试矩阵第 17–19 项](https://github.com/jweixiang/stitchthespire2/blob/v1.0.3/docs/TEST-MATRIX.md)。

**校验和（SHA-256）** `6e0ccc90b9a8c3e0723a8a587c65ba02f06bd090ac70be1b1a0e548b081af764  StitchtheSpire2-1.0.3.zip`

采用 MIT 许可。欢迎在 Issues 里反馈问题或提交种子报告。

[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3852727168)

</details>
