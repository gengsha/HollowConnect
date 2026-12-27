# HollowConnect 0.3.6-rc1 预发布版

想和队友共享能力与资源，又想各自挑战 Boss 和竞技场？房主现在可以保留「共享永久进度」，在开房前关闭「共享 Boss 击败进度」和「共享连战与试炼通关」。**两项默认开启。** 共享会写入当前存档，关闭开关不会撤销已有进度。建议先备份存档。

## 下载与升级

| 《空洞骑士》游戏版本 | Windows 安装包（含 Steam 模块） |
|---|---|
| 1.5.78.11833（Legacy） | [HollowConnect-0.3.6-rc1-windows.zip](https://github.com/gengsha/HollowConnect/releases/download/v0.3.6-rc1/HollowConnect-0.3.6-rc1-windows.zip) |
| 1.5.12620（Unity6） | [HollowConnect-0.3.6-rc1-unity6-windows.zip](https://github.com/gengsha/HollowConnect/releases/download/v0.3.6-rc1/HollowConnect-0.3.6-rc1-unity6-windows.zip) |

关闭游戏，完整解压对应的 Windows 包，运行 `一键安装.exe`，选择「安装 / 更新」。全员升级到 **0.3.6-rc1** 后重新开房。`source.zip` 供开发者使用。需要稳定版可下载 [0.3.5](https://github.com/gengsha/HollowConnect/releases/tag/v0.3.5)。

## 两项开关分别管什么？

- **共享 Boss 击败进度**：补齐指定世界 Boss、失败冠军、灵魂暴君、失落近亲和七位梦战士的击败记录。关闭后，进度匹配的队友仍可同场合作。神居通关、束缚成绩和个人重复挑战次数保持独立。
- **共享连战与试炼通关**：补齐 8 处封门连战和竞技场三档试炼的通关记录。护符槽、苍白矿石仍按来源共享，已经花掉的矿石不会退回，吉欧各自获得。
- 如果收到队友的旧记录时自己还在对应房间，会等离开房间、恢复操作后再补齐进度，保留当前战斗。两项开关均需开启「共享永久进度」才生效。[查看共享范围和前置条件](https://github.com/gengsha/HollowConnect/blob/v0.3.6-rc1/docs/SHARED-PROGRESS.md#击败记录)

## 战斗与断线处理

- 调整竞技场断线重连和队友接管时的刷怪、领奖动作与出口恢复，减少同一波重复出怪、领奖中断和出口仍被拦住的情况。
- 为假骑士已触发战斗却仍在休眠的情况增加唤醒处理。此前 Unity6 迟到进场时出现的问题仍待实机复验。
- 团灭重试或个人回椅等待超过 30 秒时，可继续等待，或按 **Ctrl + F6** 断开本机联机。已经开始的原版死亡流程会继续，其他队友不会被强制放行。

## 验证范围

核心检查 **383/383**、安装器检查 **19/19** 通过。Legacy 隔离双端 **4/4** 组通过，覆盖两个开关的全部组合，包括旧存档进度、奖励去重、战斗中延后补齐进度和粪虫防御者同场合作。各组均检查了房主与客机的完成记录和运行日志。

Unity6 完成构建与包校验，未做实机回归。本次未重跑完整房间矩阵、竞技场断线接管和 Steam 跨机器双账号联机。[已知问题与反馈方法](https://github.com/gengsha/HollowConnect/blob/v0.3.6-rc1/docs/KNOWN-ISSUES.md)
