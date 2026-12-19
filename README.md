# HollowConnect

和朋友一起探索圣巢、挑战 Boss，在倒地时互相救援。

HollowConnect 是面向《空洞骑士》一代的协作联机模组，提供怪物与 Boss 同步、可选的进度共享、队友定位和暗影救援，并附带 Windows 一键安装器。

**当前候选版 0.3.4-rc1（预览版）** · Windows 10 / 11 · **1.5.78.11833（Legacy）** 和 **1.5.12620（Unity6）**

0.3.4-rc1 修复 Steam 房间菜单返回后无法再次打开、中文输入和毛里克门闸问题；房主开房前可检查模组规则，Steam 房间支持自设密码与好友“加入游戏”。F3 按随机顺序依次传送到队友，灵活索敌的换目标等待缩短为 1.5 秒。[0.3.4-rc1 更新说明](docs/UPDATE-0.3.4-rc1.md)

**安装方式：** [一键安装器](#安装与开房) · [PowerShell 脚本安装](#脚本安装无需安装器) · [手动安装](#手动安装无需安装器)

**Languages:** [English installation guide](docs/INSTALL-EN.md) · [日本語インストールガイド](docs/INSTALL-JA.md)

## 可以一起做什么

| 功能 | 游玩体验 |
|---|---|
| 协作战斗 | 和队友一起迎战怪物与 Boss，也可结伴挑战神居。 |
| 共享进度 | 可共享移动能力、法术、护符及指定资源，分头探索也能一起成长。房主也可关闭共享，各自推进世界与剧情。 |
| 暗影救援 | 队友倒地后，用骨钉击破救援暗影，帮他恢复一格血；救人者获得 33 点灵魂。 |
| 队友定位 | 在地图上查看队友位置，通过屏幕边缘提示找到同房队友，查看跨房间队友所在的房间。 |
| 自选挑战规则 | 房主可调整救援次数、动态 Boss 血量、索敌模式，并开启 Boss 伤害占比榜。 |
| 队友互动 | 用梦之钉命中队友补充灵魂，在聊天框输入 `/tp 队友名` 传送，按住 F5 查看死亡排行榜。 |

## 安装与开房

下载匹配游戏版本的完整预览包：[Legacy / 1.5.78](https://github.com/gengsha/HollowConnect/releases/download/v0.3.4-rc1/HollowConnect-0.3.4-rc1-windows.zip) 或 [Unity6 / 1.5.12620](https://github.com/gengsha/HollowConnect/releases/download/v0.3.4-rc1/HollowConnect-0.3.4-rc1-unity6-windows.zip)。源码包、校验文件与候选版说明见 [0.3.4-rc1 GitHub Release](https://github.com/gengsha/HollowConnect/releases/tag/v0.3.4-rc1)。上一正式版仍是 [0.3.3](https://github.com/gengsha/HollowConnect/releases/tag/v0.3.3)。GitHub 的 “Code → Download ZIP” 提供的是源码。

1. 关闭游戏，把安装包完整解压。
2. 双击 **一键安装.exe**，选择游戏后点击 **安装 / 更新**。安装器会自动查找 Steam 游戏库；也可点击 **选择游戏…**，手动找到 `hollow_knight.exe`。
3. 启动游戏，房主在 **选项 → 模组 → HollowConnect** 中设置本次联机规则。
4. IP 方式：主菜单选择 **局域网联机**，输入玩家名和 UDP 端口（例如 `26950`），房主选择 **主持游戏**，在开房配置页确认规则后选择存档。
5. 队友在 **局域网联机** 填写房主地址和相同端口，选择 **加入游戏**，选择自己的存档，再选择 **确认加入**。该入口也支持直连和内网穿透。

所有玩家须使用**同一版本的完整包**，更新后重新开房。本包已包含修改后的 HKMP 引擎和所需依赖，直接使用包内版本即可。

Steam 方式：主菜单选择 **Steam 联机**，可选填房间密码；房主确认模组配置后创建好友房间。好友可通过邀请、好友列表或 Steam 的 **加入游戏** 进入，并输入相同密码（若房间设置了密码）。游戏内按 F10 打开房间菜单，详见 [Steam 联机说明](docs/STEAM-MULTIPLAYER.md)。真实双账号邀请与跨机器连接仍待实测。

安装器会备份原游戏文件、已有 HKMP 和存档。请保留解压后的配套文件；安装无需 .NET SDK 或命令行操作。

## 皮肤管理器（0.3.3）

1. 在游戏主菜单或暂停菜单进入 **模组 → HKMP → 客户端设置 → 皮肤管理器**。
2. 点击 **打开皮肤目录**，将每套 PNG 皮肤解压成独立文件夹，例如 `hollow_knight_Data/Managed/Mods/HKMP/SkinPacks/死亡细胞/Knight.png`。
3. 点击 **重新扫描**，在 **本机皮肤** 一行左右切换。首次使用显示 **原版外观**。选择会保存在本机，单人游戏也能换装。
4. 联机时，双方保留相同的皮肤文件夹名。**查看队友皮肤** 默认开启，装有队友所用的皮肤包就能看到对应外观。游戏通过皮肤标识匹配各自本机的文件，缺少皮肤包时会显示原版外观。

[旧版皮肤、Custom Knight 和图集格式说明](docs/SKIN-COMPATIBILITY.md)

## 脚本安装（无需安装器）

下载匹配游戏版本的 **Windows 完整包**并完整解压，关闭游戏，在解压目录运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1 -GamePath "E:\SteamLibrary\steamapps\common\Hollow Knight"
```

脚本同样会校验配套 API、备份并安装。卸载用同目录的 `Uninstall.ps1 -GamePath "游戏目录"`，保留当前存档。

## 手动安装（无需安装器）

1. 关闭游戏，备份存档、`hollow_knight_Data/Managed` 中将被替换的文件以及已有 `Mods/HKMP`。
2. 解压匹配 Windows 包的 `dependencies/` 中 **Modding API ZIP**，把内部文件放入 `hollow_knight_Data/Managed`，保留目录结构并覆盖同名 API 文件。Legacy 用 v77；Unity6 必须用该包自带的固定 Unity6 API。
3. 把包内整个 **`payload/HKMP` 文件夹**放到 `hollow_knight_Data/Managed/Mods/HKMP`。更新时先移走旧 HKMP 文件夹，再放入完整新文件夹，避免残留；必须复制所有依赖。
4. 启动游戏。所有队友使用匹配各自游戏版本的同版模组完整包。手动安装没有安装脚本的自动备份链；卸载时移走新 HKMP 文件夹并恢复自己备份的文件。

模组界面支持简体中文、English 和日本語，跟随游戏语言。其他游戏语言使用英文。安装器有独立的语言选项。

## 房主设置

在 **选项 → 模组 → HollowConnect** 中调整。房主规则在开房时确定，修改后重新开房生效；队友透明度、名字配色等本机显示设置可随时调整。

| 选项 | 默认值 | 说明 |
|---|---|---|
| 共享永久进度 | 开启 | 共享指定能力、资源和永久进度；关闭后各自探索，保留匹配的同房 Boss 合作及队友位置。 |
| 共享护符 | 开启 | 在共享永久进度开启时，共享护符获得状态，装备搭配各自决定。 |
| 暗影救援 | 开启 | 队友用骨钉击破暗影即可救起。救援次数默认不限，可设置为每人 1／2／3／5／10 次，坐椅子恢复次数。 |
| Boss击败后解除暗影 | 开启 | 本场 Boss 被击败后，在存活参战队友处复活本场暗影玩家，不消耗救援次数。 |
| 入场免伤 | 开启 | 进入房间并恢复操作后，提供 1.5 秒反应时间。 |
| 动态 Boss 血量 | 关闭 | 根据同房人数增加 Boss 等效血量，适合希望提高挑战的队伍。 |
| Boss 增血参数 | 60% | 开启动态血量后生效；可输入 0–400。例如 80 时，两人 180%、三人 244%。 |
| Boss 索敌模式 | 灵活（0.3.3） | 适配的 Boss 优先锁定最近的同房存活玩家，在空闲或追逐时可以换目标。房主可在开房前选择「原版」。已保存的选择会被沿用。 |
| Boss 伤害占比榜 | 关闭 | 普通 Boss 按单场统计，神居一至五门按整门累计。 |
| 救援耗尽后观战（Beta） | 关闭 | 可在 Boss 战中跟随存活队友观战，也可提前返回自己的复活点。 |
| 队友状态条（本机） | 关闭 | 在右上角显示名字、到房间服务器的延迟和当前面具，使用游戏原版面具图样。可独立于伤害榜开关。开启共享血量时停用队友状态条。 |
| 主动观战（Beta，本机） | 关闭 | 本机开启后，F4 观看同房存活队友，F7 切换，F4 返回德特茅斯长椅并保持联机。本体隐藏且退出战斗；无可观看队友时自动回椅，暂停只打开菜单。[说明](docs/OBSERVATION.md) |
| 共享血量（Beta） | 关闭 | 位于配置底部的独立分组，需同时开启进度和护符共享。全房间共用普通生命，蓝血各自独立；暗影救援和死亡观战无效，主动观战可用。[玩法说明](docs/LINKED-HEALTH.md) |
| 　额外面具 | 2 | 属于共享血量模式，可设为 0–10 格临时普通生命，与永久面具碎片进度分开。 |

共享范围包括移动能力、法术等级、护符、地图购买状态、护符槽、面具与容器碎片、苍白矿石、幼虫和梦境 Boss 首次精华奖励。简单钥匙与四种特殊钥匙（含城市纹章）按来源共享、各自消费；接收共享资源时有左下角提示。**吉欧、梦之树及其他零散精华、骨钉升级、装备和地图探索各自独立**。完整名单见[共享进度说明](docs/SHARED-PROGRESS.md)。

共享会写入所选存档，关闭后已获得的进度会保留。使用已有存档联机前，建议先备份。钢魂存档保留原版死亡规则，不应用暗影救援。

## 常用按键

| 按键 | 操作 |
|---|---|
| **F1** | 显示／隐藏 Boss 伤害占比榜，需房主先开启该功能。 |
| **F4** | 主动观战／返回德特茅斯长椅，需先在本机菜单开启 Beta 功能。 |
| **按住 F5** | 查看死亡排行榜。 |
| **F6** | 放弃等待救援：开启“救援耗尽后观战”时转入死亡观战，否则按原版返回复活点；死亡观战中再次按下可提前返回。 |
| **F7** | 循环选择观战目标。 |
| **聊天命令** | 输入 `/tp 队友名` 传送。队友名含空格时写作 `/tp "队友 名"`。房间默认允许传送，满足条件时自动放行。 |
| **F9** | 打开诊断面板，可导出诊断信息用于反馈。 |

| **Ctrl + Alt + F12** | 紧急回椅：断开本机联机，返回德特茅斯长椅并自动保存，不扣吉欧。 |

聊天框打开后，按 ↑ / ↓ 浏览本次游戏已提交的消息和命令。输入 `/` 会看到半透明的命令提示，按 Tab 补全。在 `/tp ` 后可以用 Tab 补全在线队友名，多人匹配时连续按 Tab 切换。按回车才会发送。

房主可在退出游戏后编辑 `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight\CoopMod.GlobalSettings.json`，将 `AllowTeleport` 设为 `true`（开）或 `false`（关），重启游戏并重新开房后生效。

紧急回椅需先载入存档，并能正常接收按键。部分按键可在游戏关闭后通过 `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight\CoopMod.GlobalSettings.json` 调整。

## 远程联机怎么连接

HollowConnect 使用**一个 UDP 端口**，房主与队友按自己的网络条件选择：

- **同一局域网**：填写房主的局域网 IP 和开房端口。
- **ZeroTier / Tailscale 等虚拟局域网**：加入同一虚拟网络，填写房主在该网络中的 IP 和开房端口。
- **公网端口映射或 FRP**：将公网 UDP 端口转发到房主的开房端口，队友填写公网地址和映射后的端口。[FRP 配置示例](docs/frpc.example.toml)
- [用樱花内透网联机示例](https://www.bilibili.com/video/BV1pRn36oEGB/?buvid=XX649BA63488E83DC4FE64A800695885D6CEC&is_story_h5=false&mid=DqgU2LpeiSC2Uo0%2Btgw82g%3D%3D&plat_id=240&share_from=ugc&share_medium=android&share_plat=android&share_source=QQ&share_tag=s_i&spmid=dt.space-dt.0.0&timestamp=1793097243&unique_k=maFZjhZ&up_id=501517129)

请确保防火墙允许游戏和所用 UDP 端口，内网穿透服务支持 **UDP 转发**。房主在游戏内开房即可。

## 更新、卸载与反馈

**更新**时先关闭游戏，再完整解压新版安装包并点击 **安装 / 更新**。0.3.3 安装器会对带原始备份记录的安装原地更新包内文件，保留本地皮肤。所有队友更新到同一模组版本后重新开房。

**卸载**：在安装器中选择游戏，点击 **卸载并恢复**。安装器会恢复最初安装前的游戏文件，保留当前存档；备份位于游戏目录的 `.HollowConnectBackups`。

安装时遇到写入权限不足，可右键安装器选择“以管理员身份运行”。安装日志位于 `%LOCALAPPDATA%\HollowConnect\Installer`。

遇到问题或有功能建议，欢迎提交 [Issue](https://github.com/gengsha/HollowConnect/issues)。反馈时附上模组版本、人数、所在场景、复现步骤和 F9 导出的诊断信息，方便定位。版本变更见 [历史版本](docs/CHANGELOG.md)。

## 开发与许可

<details>
<summary>开发者资料（点击展开）</summary>

欢迎参与开发。源码包含修改后的 HKMP 引擎、协作模块、核心模型、测试和构建脚本。构建需要 .NET SDK 9 或更新版本，准备自己的游戏后运行 `scripts/Build.ps1`；详细步骤见[开发指南](docs/DEVELOPMENT.md)，架构见[设计说明](docs/DESIGN.md)，验证范围见[验证文档](docs/VERIFICATION.md)。完整入口见[文档目录](docs/README.md)，旧版说明见[历史版本](docs/CHANGELOG.md)。

</details>

HollowConnect 自有代码采用 [GNU GPL v3.0（GPL-3.0-only）](LICENSE)。基于 [HKMP](https://github.com/Extremelyd1/HKMP) 的修改部分延续 [LGPL-2.1-or-later](HKMP-LICENSE)，其他依赖保留各自许可，详见[第三方来源与许可](THIRD-PARTY.md)。《空洞骑士》及游戏资源的权利属于 Team Cherry。

## 对作者的支持
https://afdian.com/a/starain
如果您觉得本mod不错的话来支持一下我吧


