# Stitch the Spire 2 v1.1.1

## Fixes

* Continue leaves up-to-date files alone. It checks both copies
  before repairing a missing or outdated record.
* If only one v1.1.0 file reached Act 2 before an exit, you can load
  the Act 1 save and play forward again without losing the new shuffle.
  If the two old records disagree about a relic fallback and neither
  has stronger evidence, the mod keeps both files.
* If only one copy saves an act change, Continue can use it to repair
  the other. An unrelated backup stays intact and no longer prevents
  a verified primary from recording the next act.
* If a read-only file missed an upgrade from v1.0.0–v1.0.3, Continue
  keeps the recorded act outcome when both copies fit the save.
* Continue now checks when you left an act even for runs without an ID.
  If a v1.1.0 record and its upgraded copy disagree on the starting
  options, or the other file belongs to a new run with an ID, the mod
  leaves both files intact.
* Before upgrading or moving files, release any locks and open the
  old build in the original folder. Use Continue for a pending act
  change. For pending history, open Run History in the same profile,
  select the run and wait for the pending file to disappear.
* For v1.0.3 runs, Continue and Run History check which copy matches
  the player's saved random stream when the two switch masks disagree.
* If another mod skips player seed initialization, changes the seed or
  interrupts the call, only the map switches. The mod restores the
  original streams and reward odds without calling the initializer again.
* If another mod skips the room or shared Ancient update, the mod
  restores the original rooms and candidates. The history file records
  the fallback for that act.
* The panel ignores late edits after leaving a supported lobby. Moving
  up from the characters in a multiplayer lobby returns to the mode
  dropdown when it's visible.
* The mod leaves history files with duplicate keys untouched. You can
  still view other unambiguous runs in the same list.
* The three seed fields now stay in memory until you exit. Relaunching
  clears the fields and keeps your panel preference. The mod ignores
  any old `run_seeds.json` and leaves it in place. Continue still reads
  the active run records.
* ACT2 and ACT3 now use ACT1's length limit. From the mode dropdown,
  move right to reach the visible seed field or the stream policy.
  With a panel button focused, Esc closes Settings and returns focus
  to its button. Run History marks spaces-only input as **Blank**.
* The seed panel now expands upward so it leaves the ascension text
  and arrow visible. When editing ACT1 or the single seed, press Left
  at the start of the field with no text selected to return to the
  mode dropdown.
* Switching between Standard and Dread keeps the panel open if it was
  open. If the settings file was locked at launch, the run uses the options
  you saw in Settings. If you never opened Settings, the mod tries
  reading the file again when you start. Edits during the fade
  apply to the next run.
* Spoils Map now uses the displayed Act 2 seed even when only the map
  switches. Hover over the top-right seed to see a failed opening room
  check. **Avoid repeat Ancients** also checks the original rooms after
  a failed switch when the mod can verify them against the opening seed.
* If the game closes while entering Act 3, Continue uses the act in
  the game save. Before resuming Act 2, it checks the saved rooms
  against any room list recorded on departure.
  With **Continue and restore**, the mod keeps one copy
  of the opening streams per file if you switch seeds in Act 2. Act 3
  with `1 / 19 / blank` or `1 / 19 / 1` resumes the same shuffle even
  when both saves have the same timestamp.
* Stitching follows Act 1 → Act 2 → Act 3. A forced skip or return stops
  stitching for that run and leaves the last seed records on disk.
* Abandoning a v1.0.x or v1.1.0 run from the menu before loading it
  in v1.1.1 leaves the old records intact. Run History can show the
  seeds if the start time and player RNG match the save. For v1.1.0,
  both copies must also be identical and pass the old checksum.
* If only one copy upgraded, abandoning from the menu can still add
  the seeds to Run History. Both records must agree on the starting
  plan, and the upgraded copy must match the save. Both files stay intact.
* After both copies upgrade, a later act change can still reach only
  one file. If the records link the two visits and the newer one matches
  the save, abandoning from the menu keeps both files and records the
  correct seeds in Run History.
* New stitched runs have an ID. The mod checks both progress and
  starting options before restoring a snapshot. If two records match
  the same seed, mode and start time but have different IDs, the mod
  keeps both files and stops stitching. Restore the matching game save
  and records from one backup.
* Abandoning an ordinary run leaves previous stitched records alone.
  An older run without an ID no longer triggers a false save warning.
  For current records, the mod keeps both after a win or abandonment if the
  game is still saving or either the game save or its backup remains.
* The mod checks pending changes the next time it reads or saves
  that file. It no longer runs background retries or creates numbered
  pending files. If neither copy can be updated or staged, quitting
  can lose the latest act change.
* Loading a restored save ignores deletion requests left by older
  builds. If one copy goes missing during play, the other can still
  record the next act.
* If a previous run's primary survived a failed opening write, Continue
  can use the matching backup after verifying both run IDs and start
  times. If an exclusive lock blocked v1.1.0 from reading the old
  primary, a matching pending record can confirm the backup. Only
  the backup receives updates, so the mod still reports a save error.
* Settings and history edits require a readable original. The mod
  ignores older edits that recorded only the file size and timestamp.
  Incomplete pending history entries can no longer overwrite a
  complete entry when you open Run History or finish another run.
* Settings merge by option and history entries by run start time.
  A damaged setting or an unknown game mode in history no longer
  blocks unrelated updates.
* If Continue reports **Record in use**, release the lock and reload.
  Continue can repair a truncated file when the other copy matches
  and the readable fields don't conflict.
* The startup guard checks each callback and its Harmony owner.
  `verify.ps1 -Sts2Dir` uses the same game directory for both builds
  and the test run, including when called outside the repository.
  An invalid explicit `STITCH_MOD_DLL` or `STITCH_MANIFEST` stops
  verification. Packaging checks both checksum lines, prepares the ZIP
  and its digest in temporary files and tries to restore the old files
  if replacement fails.

## Upgrading and testing

Use one game instance in **Singleplayer → Custom → Standard** or **Dread**.
Multiplayer keeps the game's own seed field and leaves solo records alone.
Close the game before editing or replacing saves or mod files. The mod
can't resolve conflicting changes from other programs or directories.

Back up your game save, both `active_run<N>` files and matching
`.pending*` files before upgrading. The act records and checksums changed.
To roll back, restore all of these files together from the same backup.

All 1,519 offline checks passed on Windows with the v0.115.0 game assemblies.
The [in-game checks](../TEST-MATRIX.md) covered the seed panel at 900p,
1080p and 1440p in English, Simplified Chinese and Traditional Chinese.
We checked keyboard navigation and simulated controller input. We
haven't tested a physical controller or pasting from the Windows clipboard.
Some runs used automated kills to reach later acts.

**SHA-256** `5c72dd451b33c13f07fc3721147be3751f9b9d300d2c3cf4daed290b1e0e1d33  StitchtheSpire2-1.1.1.zip`

## 本次修复

* “继续游戏”会先核对两份分幕记录，再补齐缺失或落后的那份。内容已经正确且没有待处理写入的文件会保持原样。
* 如果退出前只有一份 v1.1.0 分幕记录写到了第二幕，从第一幕存档重新推进后，模组会保留新的洗牌进度。如果两份旧记录对遗物替换结果的记载不同，又无法判断哪份可信，模组会保留两份文件。
* 转幕时只写成功一份，“继续游戏”可以用它修复另一份。备份属于旧局时，模组保留旧备份，已确认属于本局的主记录仍能保存后续进度。
* 从 v1.0.0 至 v1.0.3 升级时，如果一份分幕文件只读，另一份已记下实际转幕结果，且两份都与存档相符，“继续游戏”会采用实际结果。
* 对于没有对局编号的旧档，模组也会核对离开上一幕时的进度。如果 v1.1.0 记录与升级后的副本开局设置不一致，或另一份文件属于有编号的新对局，模组会保留两份文件。
* 三个种子输入框的草稿现在只保存在内存里。重启后输入框会清空，面板仍会记住上次的展开或收起状态。旧版留下的 `run_seeds.json` 会保留在原处，模组不再读写它。继续游戏时仍会读取本局的分幕记录。
* 第二幕和第三幕的种子输入框现在与第一幕有相同的长度上限。从模式下拉框向右移动焦点，可以到达当前显示的种子输入框或随机流按钮。在设置页选中面板按钮时，按 Esc 会关闭设置页，焦点回到“设置”按钮。只填了空格的输入在历史记录里会提示“留空”。
* 种子面板改为向上展开，不再遮挡进阶说明和箭头。编辑第一幕种子或收起面板后的单个种子时，如果光标已在开头且没有选中文字，按一次左方向键就能回到模式下拉框。
* 切换标准和恐惧模式时，已展开的面板会保持展开。启动时如果设置文件被占用，打开过“设置”就按看到的选项开局，否则模组会在开局时重试读取。确认开局后、画面淡出期间的改动留给下一局。
* 只拼地图时，Spoils Map 也会使用右上角显示的第二幕种子。将鼠标悬停在种子上可查看开局自检失败的提示。如果拼接失败，且原来的房间仍与开局种子相符，“避免先古之民重复”也会检查这些房间。
* 进入第三幕时如果游戏中断，点“继续游戏”就能从存档所在的幕接着玩。恢复第二幕存档前，模组会核对离开第二幕时记下的房间列表。选择“延续并恢复”并在第二幕切换种子时，每份分幕文件只保留一份开局随机流快照。使用 `1 / 19 / 留空` 或 `1 / 19 / 1` 时，即使转幕前后的存档时间相同，进入第三幕后的洗牌顺序也一致。
* 模组只支持从第一幕依次推进到第三幕。控制台或其他模组强制跳幕、退幕时，模组会停止本局拼接，保留上一次的分幕记录。
* 升级后，直接从主菜单放弃尚未读过的 v1.0.x 或 v1.1.0 存档，模组会保留旧版分幕记录。开局时间和玩家随机流等信息与存档相符时，历史记录会显示各幕种子。v1.1.0 还要求主记录和备份内容完全一致，且通过旧版校验。
* 如果只有一份分幕记录升级成功，从主菜单放弃时也能补全历史。两份记录的开局设置和种子输入必须一致，升级后的记录还要与存档相符。两份文件都会保留。
* 如果两份记录都升级成功，之后转幕时只有一份写入成功，从主菜单放弃时会核对两份记录的前后进度。确认属于同一局且新记录与存档相符后，模组会补全历史并保留两份文件。
* 新开的拼接对局都有独立编号。恢复快照前，模组会核对进度和开局设置。即使同一秒开局、种子和模式相同，只要两份有效记录的对局编号不同，模组就会保留两份文件并停止拼接。请从同一次备份中恢复游戏存档和分幕记录。
* 放弃普通自定对局时，上一局留下的无编号旧记录会保留，也不会再误报“分幕写入失败”。对于新版记录，获胜或放弃后，只有游戏已结束保存并删除存档和存档备份，模组才会清理对应的分幕记录。
* 模组会在下次读写时核对暂存记录，不再后台重试，也不再创建带编号的暂存文件。如果两份文件都无法更新，也无法暂存，退出游戏可能会丢失最近的转幕记录。
* 读档时会忽略旧版留下的删除请求。游戏中如果一份分幕记录丢失，另一份仍能保存下一幕的进度。
* 如果新局开局时主文件没能写入，模组会核对两局的编号和开始时间。确认主记录属于较早的一局后，可以从匹配的备份继续游戏。v1.1.0 因文件被独占而读不到旧主记录时，暂存内容与备份一致也能恢复。这时只更新备份，仍会提示“分幕写入失败”。
* 暂存设置和历史改动前必须能读取原件。旧版暂存如果只有文件大小和修改时间，模组不会自动合并。打开历史记录或结束下一局时，残缺的历史暂存条目也不会覆盖完整记录。
* 设置按选项合并，历史记录按开局时间合并。某个选项损坏或一条历史记录的游戏模式无法识别时，其他改动仍能保存。
* 看到“分幕记录被占用”时，请等占用解除后再读档。文件被截断时，如果另一份记录与存档匹配，且能读出的字段没有冲突，模组可以尝试修复。
* 升级或迁移前，请先解除文件占用，在原目录打开旧版。分幕记录有暂存时，点“继续游戏”核对幕次。历史记录有暂存时，请在对应存档槽打开“历史记录”，选中那一局，等暂存文件消失后再退出。
* 读取 v1.0.3 的存档时，如果主备记录对哪些幕切换过种子的记载不一致，继续游戏和历史记录会选用与玩家随机流匹配的那份。
* 如果其他模组跳过或打断玩家种子初始化，或改用了其他种子，本幕只切换地图。模组会直接恢复原来的随机流和奖励概率，避免再次调用出错的方法。
* 如果其他模组跳过了房间或共享先古之民候选列表的更新，模组会恢复原来的房间和候选列表，历史文件也会记录实际结果。
* 退出单人自定模式后，迟到的输入事件不会再改动种子和设置。联机大厅显示模式下拉框时，从角色按钮向上移动焦点会回到下拉框。
* 历史文件出现重复键时，模组会保留原文件。列表中其他能明确识别的对局仍可查看。
* 启动时会逐项核对补丁回调及其 Harmony ID。在仓库外运行 `verify.ps1 -Sts2Dir`，两次构建和测试运行也会使用同一个游戏目录。显式指定的 `STITCH_MOD_DLL` 或 `STITCH_MANIFEST` 路径无效时，校验器会立即报错。打包脚本会先检查两行校验值，在临时文件中准备压缩包和校验值，再替换原有发布文件。如果替换失败，脚本会尝试还原旧文件。

## 升级与验证

仅支持单人单开。进入“单人模式 → 自定模式”，选择标准模式或恐惧模式。多人联机房间沿用原版种子框，不会改动单人记录。请先退出游戏，再编辑或替换存档和模组数据。其他程序或目录中的改动有冲突时，模组无法自动处理。

本次更新改动了转幕记录和校验方式。升级前请备份游戏存档、两份 `active_run<N>` 文件及对应的 `.pending*` 暂存文件。需要退回旧版时，请一起还原同一次备份里的全部文件。

使用 Windows 版游戏 v0.115.0 的程序集，1519 项离线检查全部通过。
[游戏内检查](../TEST-MATRIX.md)覆盖了英文、简中和繁中界面，分别在 900p、1080p 和 1440p 下检查了种子面板。
键盘导航和模拟手柄输入均通过，实体手柄和 Windows 剪贴板粘贴尚未验证。部分对局用自动击杀推进到后续幕。

**SHA-256** `5c72dd451b33c13f07fc3721147be3751f9b9d300d2c3cf4daed290b1e0e1d33  StitchtheSpire2-1.1.1.zip`
