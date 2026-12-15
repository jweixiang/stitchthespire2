# Workshop / release copy

## Title

Stitch the Spire 2 — per-act seeds

## Short description (one line)

Pick a seed for each act's map, events, encounters, boss and Ancient in a singleplayer Custom Run (Standard mode).

## Long description (English)

**Choose a different seed for each act in a singleplayer Custom Run.**

Select Standard mode and click the arrow above the seed field. Enter a seed
in each of the three rows (ACT1 / ACT2 / ACT3), then start the run.

Act 1 uses the usual Custom Run seed. Enter a different seed for ACT2 and
you'll get the Act 2 you'd see if you started a fresh run with that seed.
ACT3 works the same way.

* The map uses the game's own `act_N_map` stream.
* Events appear in the same order.
* Normal and elite encounters match that act.
* The boss matches too, including the second boss on A10.
* You meet the same Ancient.
* Shops and relic rewards switch to the new seed's relic queue.
* The root seed changes with the act, so event outcomes, monster groups
  and monster AI follow the same seed.

After the run, open Run History to see each seed to the left of its act.
Act 1 and any act you left blank show the run seed. Runs that didn't use
per-act seeds keep the original history screen.

Collapse the panel to play a regular Custom Run. Multiplayer lobbies hide
the panel, and the mod leaves multiplayer runs alone.

**1.0.3 highlights**

- Fixed a bug that could give you the wrong rooms, bosses or Ancients in later acts when two seeds picked different regions for Act 1.
- Card rarity and potion drop odds now carry over when you change acts.
- The mod now rolls back a failed room replay correctly. Continuing a run that only stitched maps no longer resets the RNG streams.
- The per-act panel appears only in singleplayer Custom Run with Standard mode selected. Blitz and Dread keep the original seed field.

**1.0 highlights**

* At startup, the mod checks for required hooks, the private field it uses
  to set the root seed and a supported game version. If a check fails, the
  mod disables itself, explains why on screen and logs the reason.
* If the room check fails at the start of a run, only maps use the per-act
  seeds. The panel explains why. The mod saves that result with the run,
  so the same restriction applies when you select Continue.
* If the mod loses access to the root seed during play, the panel immediately
  switches to a banner showing that the mod is disabled.
* Continue checks the version of the saved seed record before using it.
* The interface supports English, 简体中文 and 繁體中文.
* Each Steam account keeps its own seed files, even on a shared PC.

**What it does not do**

* The mod never regenerates Act 1. You keep your relic rewards, card reward
  odds and the list of events you've already seen.
* Shops and rewards in Acts 2 and 3 can differ from a fresh run with the
  same seed. That run would have drawn from the relic queue during Act 1.
  Treasure chests still draw from the run's shared relic bag.
* Multiplayer is not supported.
* To match rooms exactly, both profiles need the same unlocks. Otherwise,
  the same seed can give you different rooms.
* Only Slay the Spire 2 v0.115.0 has been tested. Newer builds can run the
  mod but are unverified. Older builds disable it.

## Long description (简体中文)

**在单人自定义对局中，你可以给每一幕单独设置种子。**

选择标准模式，点种子输入框上方的小箭头。面板展开后，在 ACT1 / ACT2 / ACT3 三行里分别填入种子，再开始游戏。

第一幕照常使用本局种子。比如，你想玩另一个种子的第二幕，把那个种子填进 ACT2 就行。第三幕也一样。

* 地图由游戏的 `act_N_map` 随机流生成。
* 你会按相同的顺序遇到相同的事件。
* 普通遭遇和精英遭遇也按这一幕的种子生成。
* 首领由该幕种子决定，A10 的第二个首领也一样。
* 你会遇到同一位先古之民。
* 商店和遗物奖励改用该幕种子的遗物队列，不再接着用上一幕剩下的队列。
* 根种子也会随之切换，影响事件结果、遭遇中的怪物组合和怪物 AI。

对局结束后，打开历史记录，就能在每一幕的左侧看到实际用过的种子。第一幕和留空的幕都显示本局种子。没有使用分幕种子的对局仍按原版显示。

想按原版规则玩，开局前收起面板即可。多人模式下不显示面板，模组也不会改动对局。

**1.0.3 主要改进**

- 修复了跨地区拼接时后续房间、首领和先古之民可能与目标种子不符的问题。
- 进入下一幕时，保留已累积的卡牌稀有度修正和药水掉落概率。
- 房间重放失败时，模组会恢复原来的状态。如果本局只拼地图，读档后也不会再意外重置随机流。
- 分幕面板只在单人自定义对局的标准模式下显示。极速和恐惧模式沿用原版的单种子输入框。

**1.0 主要改进**

* 启动时，模组会检查必需的钩子、写入根种子用的私有字段和游戏版本。缺少钩子或字段、游戏版本不受支持时，模组会停用，并在界面和日志里说明原因。
* 如果开局时重放的房间与原版不符，本局就只拼地图。面板会显示原因，读档后仍然只拼地图。
* 如果游戏中途无法写入根种子，面板会立即显示停用提示。
* 继续游戏前，模组会检查存档里的分幕种子记录版本。
* 界面支持英文、简体中文和繁体中文。
* 即使共用一台电脑，不同 Steam 账号也会分别保存种子文件。

**不做什么**

* 模组不会重新生成第一幕。第一幕的遗物奖励、卡牌奖励稀有度和已见过的事件都会保留。
* 第二、三幕各自使用对应种子的遗物队列。如果从头用这个种子开局，第一幕就会用掉队列中的一部分遗物，所以商店和奖励里的遗物可能对不上。宝箱仍用本局的共享遗物包。
* 不支持多人模式。
* 想让房间完全一致，两个存档的解锁进度也要相同。进度不同，用同一个种子也可能遇到不同的房间。
* 仅在 Slay the Spire 2 v0.115.0 上验证过。更新的版本可以运行，但会标记为未验证。旧版本会停用模组。

## Workshop change notes (1.0.3)

- Fixed a bug that could give you the wrong rooms, bosses or Ancients in later acts when two seeds picked different regions for Act 1.
- Card rarity and potion drop odds now carry over when you change acts.
- The mod now rolls back a failed room replay correctly. Continuing a run that only stitched maps no longer resets the RNG streams.
- The per-act panel appears only in singleplayer Custom Run with Standard mode selected. Blitz and Dread keep the original seed field.

- 修复了跨地区拼接时后续房间、首领和先古之民可能与目标种子不符的问题。
- 进入下一幕时，保留已累积的卡牌稀有度修正和药水掉落概率。
- 房间重放失败时，模组会恢复原来的状态。如果本局只拼地图，读档后也不会再意外重置随机流。
- 分幕面板只在单人自定义对局的标准模式下显示。极速和恐惧模式沿用原版的单种子输入框。

## Tags / metadata

* Singleplayer
* Custom Run
* Seeds
* Quality of Life
* Modifiers

## Required assets

* Use `docs/preview-512.png` as the **512×512 Workshop cover**. When the
  artwork changes, export a 512×512 PNG under 1 MB to the same path.
  Check that `STITCH THE SPIRE 2` and `one seed per act`
  are readable at 200 px wide.

  From the repository root, copy the cover into the uploader workspace.

  ```powershell
  Copy-Item -LiteralPath .\docs\preview-512.png -Destination .\.uploader\StitchtheSpire2\image.png -Force
  ```

* Include **three screenshots** in this order.
  1. Show the expanded panel on the Custom Run screen.
  2. Show Act 2's map or boss and the seed readout as Act 2 starts.
  3. Collapse the panel to show the original single-seed screen.

  Keep the cursor, overlays, Steam nickname and account ID out of the frame.
  Use the English interface for the main set and include one extra shot in Chinese.

* License: MIT (see `LICENSE`).
* Release notes: write them directly in the GitHub Release.

## Install instructions (for the description)

Unzip `StitchtheSpire2` into `Slay the Spire 2/mods/` so the folder contains
`StitchtheSpire2.dll` and `StitchtheSpire2.json`, then enable mods in game.
