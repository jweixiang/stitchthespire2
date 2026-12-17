# Workshop / release copy

## Title

Stitch the Spire 2 — per-act seeds

## Short description (one line)

Choose a seed for each act in singleplayer Custom Mode. Supports Standard and Dread.

## Long description (English)

```text
[h1]Stitch the Spire 2[/h1]

Ever found a godly seed that falls apart halfway through Act 2?

Stitch the Spire 2 lets you take your favorite acts from different seeds and stitch them together into a single run. If you like the opening of one seed, the second act of another and the final boss of a third, you can play all three in the same run.

[h2]How to use[/h2]

Go to [b]Singleplayer → Custom[/b], select [b]Standard[/b] or [b]Dread[/b] and click the arrow above the seed field.

[list]
[*] Enter your starting seed in [b]ACT1[/b], or leave it blank to let the game pick one at random.
[*] You can set separate seeds for [b]ACT2[/b] and [b]ACT3[/b]. If you leave a field blank, that act uses the starting seed.
[/list]

To play with the usual Custom Mode rules, collapse the panel before starting your run.

[h2]What changes between acts?[/h2]

Each act gets its map, events and their order, encounters, boss (including both bosses on A10) and Ancient from its own seed. The game's RNG switches over when you enter the act, so monster behavior, event outcomes, shop inventory and relic rewards follow that seed too.

You keep your deck, relics, gold and the card rarity and potion drop odds you've built up along the way.

Once the run ends, you can look up each act's seed in Run History.

[h2]A few things to keep in mind[/h2]

[list]
[*] Only singleplayer Custom Runs in Standard or Dread use per-act seeds. Blitz, Daily, multiplayer and runs started outside Custom are unaffected.
[*] If you and a friend have different unlocks, the same seed can give you different rooms.
[*] Relics you've already collected or seen can affect what turns up in shops and rewards. Don't expect everything to match a fresh run with the same seed.
[/list]

[hr][/hr]

[url=https://github.com/jweixiang/stitchthespire2]Source Code[/url]  |  [url=https://github.com/jweixiang/stitchthespire2/releases]Release Notes[/url]  |  [url=https://github.com/jweixiang/stitchthespire2/issues]Bug Reports[/url]
```

## Long description (简体中文)

```text
[h1]杀戮尖塔 2 种子拼接器 - Stitch the Spire 2[/h1]

好不容易刷到一个天胡开局的种子，结果到了第二阶段就开始坐牢？

看中了一个种子的开局，又想打另一个种子的第二阶段，第三阶段还有个特别想打的 Boss？用这个模组，就能把这三个种子拼成一局。

想从头爽到尾，倒也不必非得刷出一个完美的神种。

[h2]怎么用？[/h2]

进入 [b]单人模式 → 自定模式[/b]，选择[b]标准模式[/b]或[b]恐惧模式[/b]，点击种子输入框上方的小箭头。

[list]
[*] 在[b]第1幕[/b]一栏填入开局种子，留空就由游戏随机生成。
[*] [b]第2幕[/b]和[b]第3幕[/b]可以分别设置种子。哪一栏留空，对应的阶段就沿用开局种子。
[/list]

想按原版规则玩，开局前把面板收起来就行。

[h2]换了种子，哪些东西会变？[/h2]

每个阶段的地图、事件及其顺序、普通战斗、精英战斗、Boss（包括进阶10的“双重Boss”）、先古之民都由这一阶段的种子决定。

进入下一阶段时，游戏的随机数流也会跟着切换，怪物行动、事件结果、商店进货和遗物奖励都会受到新种子的影响。

上一阶段攒下来的牌组、遗物和金币照常保留，已经累积的卡牌稀有度修正和药水掉落概率也不会重置。

打完一局后，可以在历史记录里查看每个阶段用过的种子。

[h2]几点说明[/h2]

[list]
[*] 只有单人自定模式里的标准模式和恐惧模式支持分幕种子。极速模式、每日挑战、多人联机和从其他入口开始的对局都不受影响。
[*] 如果你和朋友的存档解锁进度不同，即使用了同一个种子，也可能遇到不同的房间。
[*] 之前拿过或见过的遗物会影响后续商店和遗物奖励，所以拼出来的结果可能和直接用这个种子开局有些出入。
[/list]

[hr][/hr]

[url=https://github.com/jweixiang/stitchthespire2]项目源码[/url]  |  [url=https://github.com/jweixiang/stitchthespire2/releases]更新日志[/url]  |  [url=https://github.com/jweixiang/stitchthespire2/issues]问题反馈[/url]
```

## Workshop change notes (1.0.5)

- Dread now supports per-act seeds under Singleplayer → Custom. The game applies the Dominion for the new boss when you enter the act.
- Continue and Run History check the game mode. Older records still work in Standard.
- Removed the result labels from the top-right readout and Run History. Save warnings and original inputs on hover are still available.

- 在“单人模式 → 自定模式”中选择恐惧模式，即可按幕设置种子。进入下一幕时，游戏会按新 Boss 应用对应效果。
- 继续游戏和查看历史记录时，模组会核对游戏模式。旧版记录仍可在标准模式下使用。
- 去掉了对局右上角和历史记录中的拼接结果提示。存档异常仍会提醒，悬停在历史种子上仍能查看原始输入。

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
  1. Show the expanded panel on the Custom Mode screen.
  2. Show Act 2's map or boss and the seed readout as Act 2 starts.
  3. Collapse the panel to show the original single-seed screen.

  Keep the cursor, overlays, Steam nickname and account ID out of the frame.
  Use the English interface for the main set and include one extra shot in Chinese.

* License: MIT (see `LICENSE`).
* Release notes: write them directly in the GitHub Release.

## Install instructions (for the description)

Close the game and extract the `StitchtheSpire2` folder into
`Slay the Spire 2/mods/`. Check that the folder contains
`StitchtheSpire2.dll` and `StitchtheSpire2.json`, then launch the game
and enable the mod.
