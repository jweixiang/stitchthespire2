# Stitch the Spire 2 v1.1.1 修正版 (Revision 1)

## Revision 1

This build includes the [v1.1.1 fixes](https://github.com/jweixiang/stitchthespire2/releases/tag/v1.1.1) and removes the Windows native call `DeviceIoControl` from save recovery. The mod version stays at 1.1.1. Look for `loaded 1.1.1 (Revision 1)` in the startup log to confirm the update.

Continue still reads existing saves and checks both seed records. To write a pending edit, the mod now requires the original text to match the file on disk exactly. It skips old edits that contain only a file change number. A v1.1.0 opening record without the original text can still help verify a separate backup.

Close the game and back up your save, both seed records and any pending files together. If the old build has a pending edit, let it finish in the original folder before upgrading. Subscribe on the Workshop or extract the `StitchtheSpire2` folder into `Slay the Spire 2/mods/`. Keep only one copy.

All 1,525 offline checks passed on Windows, including a check for zero P/Invoke imports in the mod DLL. In-game tests on v0.115.0 covered new runs, continuing from v1.0.4, v1.0.5 and v1.1.0 saves, and restoring missing or damaged records.

**SHA-256** `73a86875aafc341575b669746d0c54f9e8980b88a3f47a54baf7117d431973c4  StitchtheSpire2-1.1.1-r1.zip`

## 修正版

本次更新保留了 [v1.1.1 的全部修复](https://github.com/jweixiang/stitchthespire2/releases/tag/v1.1.1)，移除了恢复存档时对 Windows 原生接口 `DeviceIoControl` 的调用。模组版本号仍为 1.1.1。启动日志中出现 `loaded 1.1.1 (Revision 1)` 就表示已加载修正版。

继续游戏时，模组仍会读取旧存档并核对两份分幕记录。写回暂存内容前，模组会逐字核对暂存记录中的原文与磁盘文件。旧记录如果只有文件变更编号，模组会跳过这次写入。v1.1.0 留下的部分开局暂存记录即使缺少原文，仍可用来核对独立备份。

更新前请先退出游戏，一并备份游戏存档、两份分幕记录和暂存文件。如有未完成的写入，请先在原目录用旧版处理完毕。可通过创意工坊订阅，也可将压缩包中的 `StitchtheSpire2` 文件夹解压到 `Slay the Spire 2/mods/`。只保留一份模组。

Windows 下的 1,525 项离线检查全部通过，模组 DLL 的 P/Invoke 导入数为零。游戏内测试使用 v0.115.0，覆盖新开局、从 v1.0.4、v1.0.5 和 v1.1.0 存档续局，以及主记录缺失或损坏时的备份恢复。

**SHA-256** `73a86875aafc341575b669746d0c54f9e8980b88a3f47a54baf7117d431973c4  StitchtheSpire2-1.1.1-r1.zip`
