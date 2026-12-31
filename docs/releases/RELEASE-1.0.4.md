# Stitch the Spire 2 v1.0.4

Choose **Singleplayer → Custom → Standard** to set a seed for each act.
Click the arrow above the seed field. Offline tests used the
Slay the Spire 2 v0.115.0 game assemblies.

## What changed

- **Relics removed by modifiers stay out of the pool.** With Deadly
  Events enabled, switching from seed `1` to `48` used to put Juzu
  Bracelet back in the pool. The new seed now determines the order
  of the relics still available in your run.
- **Continue can recover a missing or damaged record.** When the run's
  start time is known, the mod saves `active_runN.backup.json` alongside
  `active_runN.json`. Recovery requires the same profile, run seed and
  exact nonzero start time. The top-right readout tells you when the mod
  recovers a backup, rejects a record or can't save a file.
- **The result appears beside the map seed.** Full means rooms, RNG
  streams and relic order all switched. Map only means only the map
  changed. Relic fallback means shops and rewards kept the previous queue.
- **Run History shows what you entered.** Hover over the seed beside
  each act to see the original input, including fields you left blank.
  Each act has its own result. Older history entries keep their seed-only
  labels.
- **Updated the seed instructions.** They now use the same terms as the
  game and explain which seed each act uses if you leave a field blank.

## Install and upgrade

1. Close the game and extract `StitchtheSpire2-1.0.4.zip` into the game's
   `mods` folder.
2. Check that `mods/StitchtheSpire2/` contains the DLL and JSON manifest.
   If you're upgrading, replace the old mod files and keep your saves
   and mod data.
3. Launch the game and enable the mod.

The record format stays at schema 1. You can continue a run saved with
mod 1.0.x on a supported game build. Upgrading leaves the rooms and
relics already in your save intact.

**Moving a save? Copy both the active record and its backup.** If neither
copy is usable, the mod stops stitching and keeps the state the game
loaded. Without those files, the mod may have no way to tell a stitched
run from a regular run in Custom Mode, especially in Act 1.

Entering the same seed again still restarts its RNG streams. Different
seeds can select the same Ancient. Treasure chests still draw from the
run's shared relic bag.

## Verification

The Release build completed with 0 warnings and 0 errors. All 268 offline
checks passed, covering modifier restrictions, save recovery, history and
failure handling. Acts 2 and 3 matched fresh runs for all 100 target seeds,
including 48 that picked a different starting region.

See the [test matrix](../TEST-MATRIX.md) for steps and expected results.

**SHA-256** `a8f6f890c309db259fda1d2da498633a1ccc02b1165795af96e40c636d3ce9c8  StitchtheSpire2-1.0.4.zip`

---

## 简体中文

依次选择**单人模式 → 自定模式 → 标准模式**，点击种子框上方的小箭头，就能为每个阶段单独设置种子。本版已用《杀戮尖塔 2》v0.115.0 的游戏程序集完成离线验证。

### 更新内容

- **特效移除的遗物不会再出现。** 例如，启用“致命事件”特效（`DeadlyEvents`）后，从种子 `1` 切到 `48`，旧版会把“佛珠手链”放回遗物池。现在，模组只按新种子重排本局剩余的遗物。
- **分幕记录丢失或损坏时，可以从备份恢复。** 能取得对局开始时间时，模组会在主记录 `active_runN.json` 旁保存一份 `active_runN.backup.json`。恢复时，存档槽和本局种子必须匹配，开始时间必须完全相同且不为零。恢复成功、记录不匹配或写入失败时，右上角都会显示提示。
- **地图种子旁会显示拼接结果。** “完整拼接”表示房间、随机流和遗物顺序都已切换。“仅地图”表示只有地图用了你为该阶段填写的种子。“遗物降级”表示商店和遗物奖励沿用上一阶段的队列。
- **历史记录保留每个阶段的原始输入和拼接结果。** 把鼠标悬停在种子上，就能查看当时填了什么，哪一栏留了空。旧版历史条目仍只显示种子。
- **更新了种子设置说明。** 说明沿用游戏内的术语，并写明了各输入框留空时会使用哪个种子。

### 安装与升级

1. 退出游戏，把 `StitchtheSpire2-1.0.4.zip` 解压到游戏的 `mods` 目录。
2. 确认 `mods/StitchtheSpire2/` 下有 DLL 和 JSON 文件。升级时覆盖旧版模组文件，保留游戏存档和模组数据。
3. 启动游戏，加载模组。

分幕记录仍使用 schema 1 格式。在受支持的游戏版本上，用模组 1.0.x 保存的对局可以继续玩。升级不会重新生成存档里已有的房间或遗物。

**迁移存档时，请把主记录和备份一起复制过去。** 如果两份记录都无法使用，模组会停止后续拼接，保留游戏已加载的状态。两份记录都丢失时，模组可能无法判断这局是否启用过拼接，尤其是在第一阶段。

连续两个阶段填写同一种子仍会重置随机流。不同种子可能选到同一位先古之民。宝箱仍从本局的共享遗物包中抽取遗物。

### 验证

Release 构建通过，0 警告、0 错误。268 项离线检查全部通过，覆盖特效限制、读档恢复、历史记录和拼接失败时的处理。100 组目标种子的第二阶段和第三阶段房间均与原版一致，其中 48 组的起始地区不同。

测试步骤和预期结果见[测试矩阵](../TEST-MATRIX.md)。

**SHA-256** `a8f6f890c309db259fda1d2da498633a1ccc02b1165795af96e40c636d3ce9c8  StitchtheSpire2-1.0.4.zip`
