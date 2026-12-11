# Workshop / release copy

## Title

Stitch the Spire 2 — per-act seeds

## Short description (one line)

Give each act of a singleplayer Custom Run its own seed: Act N's map, events,
encounters, boss and Ancient all come from seed N.

## Long description (English)

**Per-act seed stitching for singleplayer Custom Run.**

Open Custom Run and click the small arrow above the seed field. The box expands
into three rows: ACT1 / ACT2 / ACT3. Fill in a different seed for each act and
start the run. Act 1 uses the normal Custom Run seed; when Act 2 or Act 3
starts, the mod installs exactly what a run with that act's seed would have
generated for that act:

* the act map (the game's own `act_N_map` stream);
* the events, in order;
* normal and elite encounters;
* the boss (including the A10 second boss);
* the Ancient;
* the relic queue, so that act's shops and relic rewards draw from seed N
  instead of continuing the previous act's leftovers;
* the root seed, so event outcomes, encounter monster line-ups and monster AI
  follow the act too.

After a stitched run ends, Run History labels each act's row with the seed that
act actually used (Act 1 is the run seed; a blank act shows the run seed it fell
back to). Normal and never-stitched runs keep the vanilla history screen.

Collapse the box for a completely vanilla Custom Run. The box is hidden in
multiplayer lobbies, and multiplayer runs are never modified.

**1.0.2 highlights**

* Run History now shows each act's effective seed on the left of that act's row.
* Verified against Slay the Spire 2 **v0.115.0**. Newer game builds stay enabled
  as unverified (hooks and fields are still checked); only builds older than
  v0.115.0 are disabled.
* An in-progress run started with mod 1.0.x on v0.115.0+ still Continues with its
  Act 2/3 seeds. A record made on an older game build is refused instead of
  guessed at.

**1.0 highlights**

* Startup integrity guard: if a required hook is missing, if the private field
  the mod reflects on for the root seed is gone, or if the game build is not
  supported, the mod disables itself and says so on screen instead of
  half-working (the reason is always logged too).
* If the room-replay self-check fails, the run falls back to map-only stitching
  and the panel says so. That verdict is saved with the run, so Continue stays
  map-only instead of re-trusting the replay.
* A failure that happens mid-session (the root seed becomes unwritable) switches
  the live panel to the disabled banner immediately.
* Saved per-act runs are version-checked before Continue uses them.
* English, 简体中文 and 繁體中文 UI.
* Account-scoped seed files, so two Steam accounts on one PC do not share them.

**What it does not do**

* Act 1 is not regenerated, so Act 1's relic rewards, card-reward odds and
  already-seen events still follow the run's history.
* Act 2/3 relic queues follow their seed, but not down to the relic: a real
  seed-N run's Act 1 would have consumed part of the same queue. Treasure chests
  keep the run's shared relic bag.
* Multiplayer is not supported.
* Exact room matching assumes the same unlocks; a seed shared between profiles
  with different unlocks can roll different rooms.
* Only tested against Slay the Spire 2 v0.115.0; newer builds are allowed as
  unverified, older builds are disabled.

## Long description (简体中文)

**单人自定义模式的「分幕种子」。**

打开自定义模式，点种子输入框上方的小箭头，面板展开成三行：ACT1 / ACT2 / ACT3。
给每一幕填不同的种子再开始。第一幕仍是本局种子；进入第二、三幕时，模组会装入
「用该幕种子开一局时，游戏为这一幕生成的内容」：

* 该幕地图（游戏自己的 `act_N_map` 流）；
* 事件及其顺序；
* 普通与精英遭遇；
* 首领（含 A10 双首领）；
* 先古之民；
* 遗物队列，因此该幕的商店进货与遗物奖励来自种子 N，而不是接着上一幕的队列；
* 根种子，因此事件结果、遭遇内怪物阵容、怪物 AI 也跟随该幕。

拼接对局结束后，历史记录会在每一幕对应行的左侧显示该幕实际使用的种子（第一幕为本局种子；没有独立种子的幕显示它回退到的本局种子）。普通对局和从未拼接过的对局保持原版历史界面。

收起面板就是完全原版的自定义模式；多人模式下不显示面板，也不会改动任何东西。

**1.0.2 主要改进**

* 历史记录现在会在每一幕对应行的左侧显示该幕实际使用的种子。
* 已在 Slay the Spire 2 **v0.115.0** 上验证。更新的游戏构建会放行并标记为未验证（hook 与字段仍会校验）；
  低于 v0.115.0 的构建才会停用模组。
* 在 v0.115.0+ 上用模组 1.0.x 开始、尚未结束的对局，继续时仍会保留第二/三幕的拼接种子；
  由更旧游戏版本写下的记录会被拒绝，而不是猜测继续。

**1.0 主要改进**

* 启动完整性检查：必需 hook 缺失、模组反射的根种子后备字段不存在、或游戏版本不受支持时，
  模组会整体停用并在界面上说明，而不是「只生效一半」（原因同时写入日志）。
* 房间回放自检失败时，本局回退为「只拼地图」，面板会显示原因；这个结论会随存档保存，
  继续游戏时不会重新信任那次重放。
* 运行中途才发生的失败（根种子写不进去）会立刻把当前面板切成停用横幅。
* 继续游戏前会校验存档中的分幕记录版本。
* 界面支持英文、简体中文、繁体中文。
* 种子文件按 Steam 账号隔离，同一台电脑上的两个账号不再共用。

**不做什么**

* 不重新生成第一幕，所以第一幕的遗物奖励、卡牌奖励稀有度、已见过事件仍受本局历史影响。
* 第二、三幕的遗物队列跟随各自种子，但不会精确到逐件一致：真正用种子 N 开的一局，
  它的第一幕已经消耗过同一个队列。宝箱沿用本局自己的共享遗物包。
* 不支持多人。
* 精确匹配房间要求解锁进度一致；不同解锁进度的存档之间分享同一个种子可能抽到不同房间。
* 仅验证过 Slay the Spire 2 v0.115.0；更新的构建会放行并标记为未验证，更旧的构建会停用。

## Workshop change notes (1.0.2)

Short text for the Workshop "Change Notes" field.

English:

```text
1.0.2
- Run History now shows each act's effective seed on the left of that act's row.
  Act 1 is the run seed; an act without its own seed shows the run seed it falls
  back to. Only stitched runs get labels; normal runs and older histories stay
  vanilla, and the game's own history files are never modified.
- Updated for Slay the Spire 2 v0.115.0. Newer builds stay enabled as unverified;
  only builds older than v0.115.0 are disabled.
- Mod 1.0.x Continue records made on v0.115.0+ still keep Act 2/3 stitched.
  Records from older game builds are refused, so restart that run.
- 208 offline checks pass.
```

简体中文：

```text
1.0.2
- 历史记录会在每一幕对应行的左侧显示该幕实际使用的种子。第一幕是本局种子；
  没有独立种子的幕显示它回退到的本局种子。只有拼接过的对局显示标签，普通对局
  和旧版本留下的历史记录保持原版；游戏自己的历史文件不会被修改。
- 适配 Slay the Spire 2 v0.115.0。更新的构建会放行并标记为未验证，只有低于
  v0.115.0 的构建会停用模组。
- 在 v0.115.0+ 上用模组 1.0.x 写下的继续游戏记录仍能保持第二/三幕拼接；由更旧
  游戏版本写下的记录会被拒绝，需要重新开始那一局。
- 208 项离线检查通过。
```

## Tags / metadata

* Singleplayer
* Custom Run
* Seeds
* Quality of Life
* Modifiers

## Required assets

* **Preview image, 512×512.** Generated by `scripts/make-preview.py`, not
  hand-assembled — the same layout every release:

  ```bash
  python scripts/make-preview.py shots/custom-run.png \
      --crop 610,330,700,300 --highlight 0.35 --out docs/preview-512.png
  ```

  `--crop x,y,w,h` is the ACT1/ACT2/ACT3 panel inside the screenshot (the only
  part that survives being shown at ~200 px in the Workshop grid);
  `--highlight` puts the gold band on the ACT2 row. `--template` writes an
  empty frame for compositing by hand.

  The thumbnail copy is fixed, so the image, the item description and the
  README cannot drift apart: title `STITCH THE SPIRE 2`, subtitle
  `one seed per act`, caption `Act 2's map, events, boss and Ancient`.

* **Three body screenshots**, in this order:
  1. the expanded panel on the Custom Run screen;
  2. Act 2 starting from its own seed (its map or boss, plus the seed readout);
  3. the collapsed panel — the vanilla single-seed screen, i.e. proof that
     nothing is forced on the player.

  No mouse cursor, no overlay, no Steam nickname or account id in frame;
  English UI for the main set, one Chinese UI shot as a bonus.

* License: MIT (see `LICENSE`).
* Release notes: write them directly in the GitHub Release.

## Install instructions (for the description)

Unzip `StitchtheSpire2` into `Slay the Spire 2/mods/` so the folder contains
`StitchtheSpire2.dll` and `StitchtheSpire2.json`, then enable mods in game.
