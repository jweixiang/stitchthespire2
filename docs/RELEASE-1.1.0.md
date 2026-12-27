# Stitch the Spire 2 v1.1.0

## What's new

Expand the seed panel and select **Settings** to the left of the arrow.
The numbered button cycles through three modes. Select **Back** to return
to your seeds. Settings save immediately and each run keeps the ones it
started with.

* **Consecutive acts with the same seed.** With `1 / 19 / 19`, Act 3
  uses seed 19's Act 3 rooms. Its random streams and remaining relic
  queues pick up where Act 2 ended.
* **Returning to the run seed.** With `1 / 19 / 1` or a blank ACT3,
  seed 1's random streams resume where you left them at the end of Act 1.
  The mod uses the saved order for your remaining relics. Spent relics
  stay out of the queues, and you keep your current reward odds.
* **Avoid repeat Ancients** is off by default. Turn it on to replace a
  repeated shared Ancient with one you haven't seen this run. If no
  eligible replacement exists, the original stays.

New runs default to **Continue and restore**, which covers both examples.
**Continue on same seed** restarts the streams when you switch back.
**Reset each act** follows the v1.0.x rules.

## Fixes

* Spaces alone in ACT1 let the game pick a random seed. Stitching keeps
  working after you load the save.
* If a restore fails with ACT3 blank, the map uses the opening seed and
  the random streams continue from the end of Act 2.
* Continue checks for missing fields and incomplete relic queues before
  updating either copy of the seed record. A record without a start time
  can't take over a dated run. An unknown mode in a future version leaves
  that version's record intact.
* If another program locks the seed record and all existing pending
  files, the mod saves the change in a new numbered file. After a forced
  quit, Continue picks up the latest saved change. Abandoning a run
  cancels earlier writes.
* If you quit while another program holds a pending file for an
  abandoned run, the mod removes it at the next startup or retries
  when the lock clears. You don't need to start another run.
* If a staged change is lost, Continue checks the matching backup for
  a missed transition or a failed room check.
* Continue checks both later seeds against the original inputs and
  verifies the saved random streams and relic order before updating
  the backup. Pending writes also check for an incompatible replacement
  that kept the original file's size and modification time.
* Run History keeps the act seeds when you abandon a solo save after
  multiplayer or a replay. If the main record is locked, the mod can
  use a matching backup. A locked pending history file no longer drops
  the next run.
* If settings were locked at startup, collapsing the panel keeps your
  stream policy and Ancient preference.
* Run History shows only the seeds for runs started before v1.0.4.
  Those versions didn't save the original spelling.
* If another mod sends you back to an earlier act, the map and random
  streams follow that act again. Skipped acts no longer count toward
  repeat Ancients. If the game closes before it saves the backward
  transition, Continue can still load the later act.

## Install and upgrade

You can continue a stitched Standard or Dread run from v1.0.x if the mod
saved its seed record on game v0.115.0 or later. These runs keep **Reset
each act** and allow repeat Ancients. Records from before v1.0.5 without
a game mode still count as Standard.

If you might return to v1.0.x, back up your game save and the matching
`active_run<N>.json` and `active_run<N>.backup.json` files first. When
you resume the run, v1.1.0 updates its seed records. Older versions
can't read the updated records.

Close the game and extract `StitchtheSpire2-1.1.0.zip` into the game's
`mods` folder. Replace the files in `mods/StitchtheSpire2/` and keep your
saves and mod data. Launch the game and enable the mod.

## Verification

All 896 offline checks passed on Windows with the v0.115.0 game assemblies.
Separate tests held 6 or 24 files open, killed the writer process after
the save operation returned and checked recovery in a new process.
Tests covered locked files, upgrades, backward transitions, save recovery,
an interrupted restore and the map, both final
bosses and Dominion in Dread at A10. At A0 and A10, the verifier tested
9,900 seed pairs per difficulty. At each difficulty, 110 pairs repeated
an Ancient with the option off and none did with it on.

**SHA-256** `3778917833be4d9c66d026ab00b6df40f98a2ec9a76eee8435d1c45571ed703a  StitchtheSpire2-1.1.0.zip`

---

## 简体中文

### 新功能

展开三幕种子面板，点击箭头左侧的“设置”。点击带编号的按钮可以切换随机流模式，点“返回”回到种子输入框。设置会立即保存，每局沿用开局时的选择。

* **相邻两幕同种子时延续进度**。例如填入 `1 / 19 / 19`，第三幕使用种子 19 的第三幕房间，随机流和剩余遗物队列接着第二幕结束时的进度走。
* **回到开局种子时恢复进度**。例如填入 `1 / 19 / 1`，或把第三幕留空，种子 1 的随机流就从第一幕结束时继续。模组按当时记下的顺序重排剩余遗物，已经抽走的遗物不会补回。卡牌稀有度修正和药水掉落概率保留当前值。
* **避免先古之民重复**默认关闭。开启后，遇到重复的共享先古之民时，模组会从当幕可选的先古之民中挑一位本局尚未出现过的。没有合适的人选就保持原样。

新局默认使用“延续并恢复”，上述两个例子都适用。选择“同种子延续”时，切回开局种子会重置随机流。选择“每幕重置”则沿用 v1.0.x 的规则。

### 修复

* 第一幕只填空格时，游戏会随机选种子。读档后仍能继续拼接。
* 第三幕留空且快照恢复失败时，地图仍使用开局种子，随机流从第二幕结束时继续。
* 读档时，模组会先检查必要字段和遗物队列，再更新主记录和备份。没有开始时间的旧记录不会套用到有开始时间的新局。遇到新版记录中不认识的游戏模式时，模组会保留原文件。
* 种子文件和已有的暂存文件都被占用时，模组会新建带编号的暂存文件。即使随后强制退出游戏，下次读档也能恢复最新改动。放弃对局会取消之前排队的写入。
* 放弃对局后，如果退出游戏时暂存文件仍被占用，模组会在下次启动时清理。届时若文件还没解锁，模组会在后台重试，无需另开一局。
* 暂存文件失效时，模组会检查同一局的备份，恢复主记录漏记的转幕进度或自检失败结果。
* 读档时会把第二、三幕的种子与原始输入逐一核对，校验保存的随机流和遗物顺序后再更新备份。补写前也会检查文件是否被换成了不兼容的版本，即使文件大小和修改时间都没变。
* 联机或看完回放后，从主菜单放弃单人存档，历史仍会显示各幕种子。主记录被占用时，模组可以用同一局的有效备份补记历史。历史暂存文件被占用时，新结束的一局也能排队写入。
* 启动时如果读不到设置文件，之后收起面板会保留原来的随机流模式和先古之民偏好。
* v1.0.4 之前的版本没有保存原始输入，这些对局的历史只显示种子。
* 其他模组把玩家送回之前的幕时，地图和随机流会重新跟随目标幕。跳过的幕不再影响先古之民去重。回退后若游戏还没保存就退出，仍可读取回退前的存档。

### 安装与升级

只要写入种子记录时的游戏版本为 v0.115.0 或更高，v1.0.x 的标准模式和恐惧模式拼接对局都可以继续。旧局沿用“每幕重置”，允许先古之民重复。v1.0.5 之前没有模式字段的记录仍按标准模式读取。

如果以后可能退回 v1.0.x，请先备份游戏存档和对应的 `active_run<N>.json`、`active_run<N>.backup.json`。v1.1.0 成功恢复对局后会更新种子记录，旧版无法读取更新后的记录。

退出游戏，把 `StitchtheSpire2-1.1.0.zip` 解压到游戏的 `mods` 目录，覆盖 `mods/StitchtheSpire2/` 下的旧版文件，保留游戏存档和模组数据。启动游戏并启用模组。

### 验证

在 Windows 上使用游戏 v0.115.0 的程序集运行了 896 项离线检查，全部通过。另做了两轮强退测试，分别锁住 6 个和 24 个文件。保存操作返回后，测试程序强制结束写入进程，再用新进程验证恢复结果。

测试还覆盖了旧版升级、跨幕回退、读档、快照恢复中途失败时的回滚，以及恐惧模式进阶 10 的地图、双 Boss 和 Boss 效果。进阶 0 和进阶 10 各测试了 9,900 组种子组合。关闭“避免先古之民重复”时，两个难度各有 110 组出现重复，开启后均为 0 组。

**SHA-256** `3778917833be4d9c66d026ab00b6df40f98a2ec9a76eee8435d1c45571ed703a  StitchtheSpire2-1.1.0.zip`
