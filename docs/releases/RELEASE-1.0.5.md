# Stitch the Spire 2 v1.0.5

Under **Singleplayer → Custom**, select **Dread** or **Standard**.
Click the arrow above the seed field to set a seed for each act.
Leave ACT2 or ACT3 blank to use the opening seed for that act.

## What changed

- **Dread now supports per-act seeds.** The game applies the Dominion
  for the act's boss after the rooms switch. Blitz, Daily, multiplayer
  and runs started outside Custom Mode keep their usual rules.
- **Continue and Run History check the game mode.** Standard and Dread
  no longer share a record even when the seed and start time match.
  Older records without a mode still work in Standard.
- **The seed fits on one line.** The top-right readout and Run History
  omit the result label. Save warnings still appear. Hover over a seed
  in Run History to see your original input.

## Install and upgrade

Close the game and extract `StitchtheSpire2-1.0.5.zip` into the game's
`mods` folder. Replace the old files in `mods/StitchtheSpire2/` and
keep your saves and mod data. Launch the game and enable the mod.

## Verification

All 293 offline checks passed with the v0.115.0 game assemblies. In Dread
at A10, the verifier used seeds `1 / 19 / 22` and reloaded the save in Act 2.
The maps, rooms, Dominions and both final bosses matched fresh runs for
the corresponding seeds. The [test matrix](../TEST-MATRIX.md) lists the
in-game checks still to run.

**SHA-256** `88545afe3b4043620a682cf737940c0cbdc610e6ebc56d546360852a410db563  StitchtheSpire2-1.0.5.zip`

---

## 简体中文

进入**单人模式 → 自定模式**，选择**恐惧模式**或**标准模式**，点击种子框上方的小箭头，就能为每一幕设置种子。第 2 幕或第 3 幕留空时，该幕沿用开局种子。

### 更新内容

- **恐惧模式支持分幕种子。** 切换房间后，游戏会按原版规则应用该幕 Boss 的效果。极速模式、每日挑战、多人联机和从自定模式以外入口开始的对局都不受影响。
- **继续游戏和查看历史记录时会核对游戏模式。** 即使开局种子和开始时间相同，标准模式和恐惧模式也不会互用记录。旧版记录没有模式字段，仍可在标准模式下使用。
- **种子只显示一行。** 去掉了对局右上角和历史记录里的拼接结果提示。存档异常仍会提醒。把鼠标悬停在历史记录中的种子上，仍能查看原始输入。

### 安装与升级

退出游戏，把 `StitchtheSpire2-1.0.5.zip` 解压到游戏的 `mods` 目录。升级时覆盖 `mods/StitchtheSpire2/` 下的旧版文件，保留游戏存档和模组数据。启动游戏并启用模组。

### 验证

已用游戏 v0.115.0 的程序集通过全部 293 项离线检查。恐惧模式进阶 10 的测试使用种子 `1 / 19 / 22`，在第 2 幕读档后继续。第 2、3 幕的地图、房间、Boss 效果和第 3 幕的两位 Boss 都与对应种子的新局一致。待完成的游戏内测试见[测试矩阵](../TEST-MATRIX.md)。

**SHA-256** `88545afe3b4043620a682cf737940c0cbdc610e6ebc56d546360852a410db563  StitchtheSpire2-1.0.5.zip`
