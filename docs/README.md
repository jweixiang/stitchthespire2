# Stitch the Spire 2 文档 / Documentation

## 使用指南 / Player guides

- 简体中文 · [安装与使用](../README.zh-CN.md) · [设置](../README.zh-CN.md#设置) · [备份与迁移存档](../README.zh-CN.md#种子文件) · [排查拼接问题](../README.zh-CN.md#拼接失败时先看这里)
- English · [Install and set per-act seeds](../README.md) · [Settings](../README.md#settings) · [Back up or move a save](../README.md#seed-files) · [Troubleshoot stitching](../README.md#where-to-look-first-if-it-does-not-stitch)

## 开发与发布 / Development and publishing

| 简体中文 | English |
|---|---|
| [从源码构建](../README.zh-CN.md#构建) · [架构](ARCHITECTURE.md) · [添加钩子](ARCHITECTURE.md#adding-a-hook) | [Build from source](../README.md#build) · [Architecture](ARCHITECTURE.md) · [Add a hook](ARCHITECTURE.md#adding-a-hook) |
| [离线验证](../tests/README.md) · [实机测试矩阵](TEST-MATRIX.md) · [解读日志](TEST-MATRIX.md#how-to-read-the-log) | [Offline checks](../tests/README.md) · [In-game test matrix](TEST-MATRIX.md) · [Read the log](TEST-MATRIX.md#how-to-read-the-log) |
| [发布检查清单](TEST-MATRIX.md#release-checklist) · [创意工坊文案](WORKSHOP.md) · [封面](preview-512.png) | [Release checklist](TEST-MATRIX.md#release-checklist) · [Workshop copy](WORKSHOP.md) · [Cover image](preview-512.png) |

## 发布说明 / Release notes

| 版本 / Version | 主要改动 | Highlights |
|---|---|---|
| [1.1.1-r1](releases/RELEASE-1.1.1-r1.md) | 修正版恢复存档时不再调用 Windows 原生接口，模组版本号仍为 1.1.1 | Removed the native Windows call from save recovery. The mod still reports 1.1.1. |
| [1.1.1](releases/RELEASE-1.1.1.md) | 修复分幕记录恢复、转幕和种子面板导航问题 | Fixed seed record recovery, act transitions and seed panel navigation |
| [1.1.0](releases/RELEASE-1.1.0.md) | 可设置随机流延续规则，也可避免先古之民重复 | Added random stream settings and an option to avoid repeat Ancients |
| [1.0.5](releases/RELEASE-1.0.5.md) | 恐惧模式支持分幕种子，读档和查看历史时会核对模式 | Added per-act seeds in Dread and mode checks in Continue and Run History |
| [1.0.4](releases/RELEASE-1.0.4.md) | 新增分幕记录备份，换种子时不再放回特效移除的遗物 | Added seed record backups and kept relics removed by modifiers out of the pool |
| [1.0.3](releases/RELEASE-1.0.3.md) | 修复跨地区拼接，转幕时保留卡牌稀有度修正和药水掉落概率 | Fixed cross-region stitching and preserved card rarity and potion odds between acts |
| [1.0.2](releases/RELEASE-1.0.2.md) | 历史记录显示各幕种子 | Added each act's seed to Run History |
| [1.0.1](releases/RELEASE-1.0.1.md) | 商店和遗物奖励按当幕种子更新遗物顺序 | Shops and relic rewards now use the current act's seed |
| [1.0.0](releases/RELEASE-1.0.0.md) | 单人自定模式支持为每一幕指定种子 | Introduced per-act seeds in singleplayer Custom Mode |
