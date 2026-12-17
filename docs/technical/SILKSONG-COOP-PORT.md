# 从 HollowConnect Legacy 0.3.3 到丝之歌联机

源码基线为 `v0.3.3`，提交 `ecb3c70f026f77a3619b5c3ad4cf46b06bef8fcd`，发行提交日期为 2026 年 11 月 25 日。Legacy 指 Windows《空洞骑士》`1.5.78.11833`，配套 Modding API v77 与修改版 HKMP `3.0.0-hc13`。本文以标签内源码为准，丝之歌部分列出可迁移的设计和目标版本的验证任务。表中的源码链接用于导航，复核发行时的精确行为可用 `git show v0.3.3:<路径>`。[0.3.3 更新](../UPDATE-0.3.3.md) · [版本定义](../../src/HKMP/Version.cs) · [依赖与许可](../../THIRD-PARTY.md)

## 1. 系统分层与权威归属

```mermaid
flowchart LR
    A["客户端 A · 本场景权威"] -->|"敌人 AI 结果、HP、生成与死亡"| S["HKMP 服务端 · 成员、场景路由、快照缓存"]
    B["客户端 B · 同场景副本"] -->|"玩家动作与限定的场景请求"| S
    S -->|"角色动作与实体快照"| B
    S -->|"玩家动作"| A
    A <-->|"进度 Offer / Grant、房间事件"| C["CoopServerAddon · 规则、账本、队伍结算"]
    B <-->|"进度 Offer / Grant、房间事件"| C
    PA["A 的存档 · 个人状态与领取回执"] <--> A
    PB["B 的存档 · 个人状态与领取回执"] <--> B
```

| 层 | 0.3.3 的职责与入口 | 迁移判断 |
|---|---|---|
| 联机引擎 | `HkmpMod` 接入原生加载器。`ClientManager`、`PlayerManager`、`ServerManager` 管连接、角色、房间与同场景路由。`Networking` 处理 UDP/DTLS、应答、重发和分片。[入口](../../src/HKMP/HkmpMod.cs) · [客户端](../../src/HKMP/Game/Client/ClientManager.cs) · [服务端](../../src/HKMP/Game/Server/ServerManager.cs) · [网络](../../src/HKMP/Networking/) | 复用生命周期和传输设计。角色动画、地图、存档与菜单适配需独立评估。 |
| 协作层 | `CoopMod` 管全局配置和每存档数据。HKMP 的 `AddonLoader` 发现客户端／服务端插件。`CoopClientAddon` 创建常驻的 `CoopRuntime`，接入 Unity 主线程钩子和消息。`CoopServerAddon.Receive` 处理房间规则、队伍状态和服务端账本。[客户端](../../src/HollowConnect/CoopRuntime.cs) · [服务端](../../src/HollowConnect/CoopServerAddon.cs) · [入口及配置](../../src/HollowConnect/CoopMod.cs) | 保留房间服务与游戏适配的分工。当前实现大量依赖 `HeroController`、`PlayerData`、PlayMaker、Unity 对象和钩子。 |
| 实体层 | `EntityManager` 发现原生对象，`EntityInitializer` 和 `EntityRegistry` 登记支持类型，`EntitySpawner` 创建动态副本。`EntityHooks`、`Component/`、`Action/` 观察、序列化与回放原生行为。[实体目录](../../src/HKMP/Game/Client/Entity/) · [支持清单](../SUPPORTED-ENTITIES.md) | 同步顺序和对象生命周期可沿用。类型表、预制体、状态动作和引用必须按丝之歌重新登记。 |
| 纯规则 | `HollowConnect.Core` 是 `netstandard2.0` 项目，包含队伍状态、账本、伤害榜和共享血量等规则。部分目录仍硬编码一代的进度键、资源和机制。[Core](../../src/HollowConnect.Core/) | `DamageRanking`、序号去重、队伍状态转换和入场保护窗口优先拆出游戏无关部分。 |
| 可选接入与交付 | `HollowConnect.Steam` 将好友大厅、邀请和桥接接到现有房间。`Build.ps1` 负责构建，`Package.ps1` 显式产出交付包，安装器处理游戏文件和备份。[Steam](../STEAM-MULTIPLAYER.md) · [构建与验证](../DEVELOPMENT.md) | Steam 可作为后续传输适配。安装器、游戏引用和签入的配置按目标游戏设计。 |

房主的房间服务端持有规则和共享账本。每个场景由当前场景权威客户端模拟敌人，首位进场者在实体同步路径上获得该场景角色，离开后由留在该场景的客户端接管。每个人的存档保存自己的实际领取、装备、消费和复活位置。大厅主持者、场景权威和实际攻击者是三个可不同的身份。[服务端场景进入与移交](../../src/HKMP/Game/Server/ServerManager.cs) · [存档模型](../../src/HollowConnect.Core/DeathStatistics.cs)

### 消息寿命与传输

| 数据类 | Legacy 做法 | 丝之歌应保留的约束 |
|---|---|---|
| 高频表现 | 位置、动画及 `Presence` / `Roster` 走可被更新覆盖的快速路径。部分攻击同步也使用不可靠更新，历史弱网记录有漏攻击。 | 临时表现可丢。会改变战斗结果的攻击必须有可去重的交付或结果补偿，单端播放动画不能作为命中证据。 |
| 可靠状态与事件 | 协作 `Message` 由 `Wire.CreateCollection` 装入 HKMP 集合，除了 `Presence` / `Roster` 都标记可靠。实体层有独立可靠更新，包含版本化的关键状态。 | 可靠送达之外仍需业务去重、版本拒绝和重新入房基线。新协议可用独立消息类型表达字段，避免沿用 `Aux`、`Key`、`BossPlan` 等多用途字段。 |
| 生命周期边界 | 协作层使用 `Session` 和 `Round`。实体层用场景名、进场 `Visit`、重试 `Epoch` 拒绝旧包。连接／开服另有生命周期代数。资源领取等跨重试业务有明确例外。 | 传输会话、队伍重试、场景访问、动态实体生命周期及存档身份分别建模。旧包在真正应用到游戏对象之前再核验一次。 |
| 传输层 | 单 UDP 端口中的 DTLS 应用数据报，`DatagramFraming` 支持 HCF2 分片和 HCF3 有条件压缩，单片 1200 字节，逻辑消息最多 1 MiB。 | 选定传输实现后单测丢包、乱序、重复、迟入大快照和断线重连。协议版本与目标游戏版本分别标识。 |

[协作消息](../../src/HollowConnect/Wire.cs) · [分片](../../src/HKMP/Networking/DatagramFraming.cs) · [网络与场景设计](../DESIGN.md) · [弱网记录](../KNOWN-ISSUES.md)

## 2. 共享永久进度

```mermaid
sequenceDiagram
    participant A as 玩家 A 的原生游戏
    participant C as A 的 CoopRuntime
    participant S as 房主 CoopServerAddon
    participant B as 玩家 B 的游戏适配
    A->>C: 原生标记变化或成功领取一个已知来源
    C->>S: ProgressOffer 或 ResourceOffer
    S->>S: 白名单合并或来源去重，更新房主账本
    S-->>B: ProgressGrant 或 ResourceGrant
    B->>B: 等待存档与原生交互就绪
    B->>B: 合并字段或补发并记本档回执
    Note over C,B: 迟入或重连时重发账本，并要求在线成员审计本档
```

1. **永久能力按字段合并。** `CoopRuntime.CheckProgress` 约每 0.5 秒核对允许共享的字段，也重试较早到达的授权。`ProgressCatalog` 定义白名单、取值范围和合并规则。布尔按 OR，等级取合法较高值，复合项如国王之魂用专用规则。服务端接受 `ProgressOffer` 后更新 `SharedProgress`，客户端通过 `ApplyProgress` 和对应服务落地并刷新原生状态。[采集与落地](../../src/HollowConnect/CoopRuntime.cs) · [进度规则](../../src/HollowConnect.Core/ProgressLedger.cs)
2. **可消费奖励按来源结算。** 碎片、矿石、钥匙、幼虫和指定精华奖励有独立来源 ID。`Resources` 记录当前存档已领取的来源，`SharedResources` 记录房主已知的团队来源，`NativePickups` 记录玩家亲自经历的原生拾取。这样能保留本地动画、剧情和消费，补发不会因为钥匙或矿石已经用掉而重新支付一次。旧档按可确认的原生标记和回执补齐来源。[回执模型](../../src/HollowConnect.Core/DeathStatistics.cs) · [来源目录](../../src/HollowConnect.Core/ResourceClaims.cs) · [共享清单](../SHARED-PROGRESS.md)
3. **补发有原生流程门槛。** `ResourceShareService` 等待原生流程空闲和本地领取结束，再核对本档回执。一次补发先应用数值再登记回执，失败时回滚受影响的字段并延后重试，通知在登记之后处理。`Hello` 触发历史补发和 `:join-audit`，有助于补齐先前漏记的来源。[资源服务](../../src/HollowConnect/ResourceShareService.cs) · [服务器握手](../../src/HollowConnect/CoopServerAddon.cs) · [审计专项](../../tests/Smoke/ProgressAuditChecks.cs)
4. **策略决定世界隔离。** 房主关闭共享永久进度时，普通怪、机关、奖励与剧情保持本地，匹配的同房 Boss 仍可合作。护符共享是独立开关，装备始终个人决定。地图购买可共享，地图探索、货币余额、骨钉升级费用与个人复活点独立。[房间规则](../../src/HollowConnect/CoopMod.cs) · [共享清单](../SHARED-PROGRESS.md) · [隔离检查](../../tests/Smoke/LocalWorldChecks.cs)

丝之歌首批只登记一个确认为单调的永久解锁和一个可验证来源的奖励。每条登记记录游戏版本、触发点、持久字段、专用合并规则、原生续接、领取后的个人消费和一条双端复现路径。工具库存、纹章装备、丝量、愿望阶段、门锁和版本变化分别验证。有不同路线或阶段的愿望应明确前置条件和合法迁移，不能直接比较两个整数谁大。丝与工具、愿望属于目标游戏机制，具体游戏对象和存档字段留待目标版本探查。[Team Cherry 的系统介绍](https://www.teamcherry.com.au/blog/post-e3-wrap-silksong-systems-update) · [官方玩法概览](https://www.teamcherry.com.au/blog/hollow-knight-silksong-revealed)

## 3. 同场景敌人、Boss 与权威交接

```mermaid
flowchart TD
    A["进场 · 新 Visit / 当前 Epoch"] --> B["服务端确定场景权威并返回基线"]
    B --> C["生成角色、解析实体身份、提交初始快照"]
    C --> D["回放等待中的更新，开放实时同步"]
    D --> E["权威运行 AI，副本回放状态并保留必要碰撞"]
    E --> F{"权威离开"}
    F -->|"场景仍有人"| G["候选者先应用生成、组件、FSM 和 HP 快照"]
    G --> H["恢复原生模拟 · 成为新权威"]
    H --> E
    F -->|"场景无人"| I["清除临时实体缓存，保留原生持久化"]
```

| 环节 | 实现与关键细节 |
|---|---|
| 身份 | `EntityIdentity.Static` 以原生场景名、层级路径、同名兄弟序号、类型及排序后的 FSM 名称生成 64 位 ID，并存下本次原生对象生命期的首次身份。动态对象使用独立 ID 空间，每轮池化获得新 ID。注册表必须能区分本地存档导致的布局差异。[身份](../../src/HKMP/Game/Client/Entity/EntityIdentity.cs) · [持久化身份检查](../../tests/Smoke/PersistenceIdentityChecks.cs) |
| 角色与伤害 | `PlayerManager` 管同场景远端玩家，攻击所有权来自远端动作生成时的标记及原生来源识别。场景权威处理实际敌人伤害，副本保留必要的命中反馈与碰撞。`BossDamageScaling` 在原生扣血路径取得有效伤害，避免副本在收到 HP 快照后再次扣血。[角色](../../src/HKMP/Game/Client/PlayerManager.cs) · [攻击归属](../../src/HKMP/Animation/AttackOwnership.cs) · [生命组件](../../src/HKMP/Game/Client/Entity/Component/HealthManagerComponent.cs) · [扣血钩子](../../src/HKMP/Game/Client/Entity/BossDamageScaling.cs) |
| 生成、更新、迟入 | 服务端校验当前场景、访问编号、重试轮次与权威，快照和实时转发共用场景状态。生成描述携带生成来源与本机可解析的预制体等信息。副本停止自主 AI，保留必要的碰撞和显示。先创建依赖、提交基线，再重放等待中的包。可靠通道也承载少量经专门校验的非权威请求。[实体管理](../../src/HKMP/Game/Client/Entity/EntityManager.cs) · [生成](../../src/HKMP/Game/Client/Entity/EntitySpawner.cs) · [快照依赖](../../src/HKMP/Game/Server/EntitySnapshotGraph.cs) · [服务端验证](../../src/HKMP/Game/Server/ServerManager.cs) |
| 血量、阶段与退役 | HP 用带版本号的绝对值。明确区分阶段切换、最终死亡、临时召唤物退役和显式重置。旧包无法复活已终结的实体。迟入重放死亡记录时不再发本地击杀奖励。[生命组件](../../src/HKMP/Game/Client/Entity/Component/HealthManagerComponent.cs) · [场景快照](../../tests/SceneSnapshotProbe.cs) · [Boss 同步说明](BOSS-SYNCHRONIZATION.md) |
| 权威接管 | `ServerManager.BuildAuthoritySnapshot` 提供缓存，`ClientManager` 先应用生成、实时类和可靠类基线，再调用 `CompleteSceneSnapshot` 和 `BecomeSceneHost`。关联对象、弹幕、阶段变量、FSM 引用和终结记录一起检查。[服务端](../../src/HKMP/Game/Server/ServerManager.cs) · [接管客户端](../../src/HKMP/Game/Client/ClientManager.cs) · [实体管理](../../src/HKMP/Game/Client/Entity/EntityManager.cs) |
| 原生战斗控制 | `BossRoomSynchronizer`、`BossIntroCamera`、`BossGateCompletion`、`BossDefeatSignals` 处理原生开场、门、镜头和结束信号。`BossTravel`、`RadianceTravel` 与 `BossVictoryRescue` 处理连战、特殊转场和结算等待。组合 Boss、附加场景和脚本战斗要按实际 encounter 完成事件推进，再核实双方能领奖和走出出口。[同步目录](../../src/HKMP/Game/Client/Entity/) · [行程](../../src/HollowConnect/BossTravel.cs) · [结算](../../src/HollowConnect/BossVictoryRescue.cs) |

丝之歌先挑一间支持双方正常进出的普通场景和一种有明确唤醒、受击、死亡与复位流程的敌人。再选一个有原生关门、明确终结信号和可步行出口的 Boss。阶段、附加场景、召唤和特殊胜利信号按独立适配登记。场景标识、实体 ID 与进度来源 ID 各自使用自己的作用域。[原生流程测试参考](../../tests/Smoke/Run-Boss-Victory-Suite.ps1) · [房间套件](../../tests/Smoke/Run-Room-Suite.ps1)

## 4. 伤害榜、队友状态与聊天

| 功能 | 事件到 UI 的实现 | 丝之歌适配点 |
|---|---|---|
| Boss 伤害占比 | `HealthManagerComponent` 把 Boss 实际扣血通过 `CoopContext.BossDamage` 交给 `DamageRankingRuntime`。按攻击来源认领玩家，扣血受原生结算和剩余 HP 限制，未识别来源可跳过。`DamageRankingServer` 只接收当前场景权威本次访问的报告，`DamageRanking.Add` 按报告者和序号去重。普通战斗和神居连战分别绑定榜单，接管可续用尚未结束的榜。服务端发带修订号的 `DamageSnapshot`，UI 以队伍已归因伤害为分母，F1 切换显示。房主默认关闭，榜单仅存房间内存。[采集](../../src/HollowConnect/DamageRankingRuntime.cs) · [聚合](../../src/HollowConnect/DamageRankingServer.cs) · [规则](../../src/HollowConnect.Core/DamageRanking.cs) · [显示](../../src/HollowConnect/DamageRankingView.cs) | 先验证实际扣血、无敌、过量伤害和攻击归属。给投掷物、持续伤害和间接伤害保留来源标记。新协议可用 `EncounterId + HitId` 识别同一次命中，以独立玩家 ID 认领贡献。 |
| 队友状态条 | 客户端每 0.1 秒发送 `Presence`，个人白血和蓝血打包在 `Target`。`CoopServerAddon` 每 0.1 秒中继 `Roster`，附网络更新器测得的 RTT 和新鲜度。`TeammateStatusRuntime` 约每 0.1 秒读取本机和远端状态，标记倒地、观战或离线。菜单、切图、暂停、单人及共享血量时隐藏。开关在本机，默认关闭。[打包](../../src/HollowConnect/TeammateStatusData.cs) · [中继](../../src/HollowConnect/CoopServerAddon.cs) · [状态](../../src/HollowConnect/TeammateStatusRuntime.cs) · [显示](../../src/HollowConnect/TeammateStatusView.cs) | 用明确的玩家状态字段和加载、失联标记。先做只读 HUD，再决定是否展示丝量、临时生命等目标游戏状态。 |
| 聊天和命令 | `ChatInputComponent` 处理输入显示、草稿、上／下键历史、Tab 补全。`ChatKeyboardField` 在输入法组字时避免让命令键接管。`ChatBox` 提交给 `ClientManager.OnChatInput`，先交命令管理器，未被消费的输入在已连接时发送到房间。客户端命令提供补全入口，普通聊天和命令可独立测试。[输入框](../../src/HKMP/Ui/Component/ChatInputComponent.cs) · [键盘](../../src/HKMP/Ui/Component/ChatKeyboardField.cs) · [提交](../../src/HKMP/Game/Client/ClientManager.cs) · [命令](../../src/HKMP/Game/Command/Client/ClientCommandManager.cs) | 命令解析与历史可脱离 UI 测试。重绑目标 UI 的聚焦、输入法和控制恢复。首个命令可用只读房间信息验证完整链路。 |
| `/tp` | `TeammateTeleportCommand` 支持 `/teleport`、队友名补全和引号。`WarpRequests` 发送带序号的目标请求。`ReplyToWarpRequest` 检查开关、两人状态、冷却和目标近期位置，加载中的目标允许有限重试。跨区交给原生转场接入，落点还要处理碰撞、安全出生点、相机与战斗上下文。[命令](../../src/HollowConnect/TeammateTeleportCommand.cs) · [请求](../../src/HollowConnect/WarpRequests.cs) · [落点](../../src/HollowConnect/WarpCollision.cs) · [转场设计](../DESIGN.md#定位与传送) | 在目标游戏验证原生入场／退出、存档点和镜头恢复后接入。战斗和剧情限制逐类开放。 |
| 定位、外观与本地诊断 | `MapManager`、`CoopRuntime` 和 `PlayerManager` 负责地图投影、屏外方位、跨房间提示与远端角色。`SkinManager` / `LocalAtlasSkin` 将本机皮肤标识映射到本地资源。F9 和 `/hc_debug` 可查看、导出诊断，后者的临时状态恢复有二次确认。[地图](../../src/HKMP/Game/Client/MapManager.cs) · [皮肤](../../src/HKMP/Game/Client/Skin/) · [诊断命令](../../src/HollowConnect/CoopDebugCommand.cs) | 房间名和诊断日志可先上线。地图图块、角色外观和 UI 样式由目标版本提供，诊断面板与玩法权限分开。 |

## 5. 其余协作功能与原生依赖

| 功能 | 0.3.3 的实现路径 | 迁移时机 |
|---|---|---|
| 倒地、救援与全队重试 | `CoopRuntime`、`ShadeService` 和 `Party` 处理倒地、救援暗影、救援次数、个人返回和全队重试。满足全队重试条件后提升轮次，以 `Wipe → Ready → Release` 屏障等待原生加载。`BossVictoryRescue` 另有 Boss 结算与复活。[队伍模型](../../src/HollowConnect.Core/Party.cs) · [暗影](../../src/HollowConnect/ShadeService.cs) · [详细规则](../DESIGN.md#救援与全队重试) | 先跑通个人死亡、重试与断线。按丝之歌的丝茧与原生复活流程设计救援。[Team Cherry 的机制介绍](https://www.teamcherry.com.au/blog/post-e3-wrap-silksong-systems-update) |
| 主动／死亡观战、紧急返回 | 主动观战通过 `VoluntaryObservation` 接入队伍状态与原生镜头，死亡观战来自倒地状态。观战者退出碰撞、索敌和战斗计数。`EmergencyBenchRecovery` 提供断开后回德特茅斯长椅并保存的路径。[观战](../OBSERVATION.md) · [紧急恢复](../../src/HollowConnect/EmergencyBenchRecovery.cs) | 需要目标游戏的相机局部控制、原生返回入口和明确的存档副作用。 |
| 独立受击与 Boss 平衡 | `IndependentHitEvasion` 处理按攻击者的受击间隔，避免一人的攻击挡掉队友的命中。`BossHealthScale`、`BossTargeting` 和 `BossTargetCommitment` 管动态增血、灵活索敌和接管时的目标承诺。房间规则由房主定义。[受击规则](../HIT-EVASION-0.2.8.md) · [索敌承诺](../../src/HKMP/Game/Client/Entity/BossTargetCommitment.cs) · [房间设置](../../src/HollowConnect/CoopMod.cs) | 原生命中、动作承诺、无敌窗口和场景人数准确后逐项引入。 |
| 共享血量 Beta | `LinkedHealth` / `LinkedRest` 管团队正常生命、额外容量和全员休息。房主存档提供初始基线。蓝血个人独立，队友同步只更新状态与 HUD。保存和退出时恢复个人基线，有单独的钢魂与全队死亡流程。[规则](../LINKED-HEALTH.md) · [模型](../../src/HollowConnect.Core/LinkedHealth.cs) · [客户端](../../src/HollowConnect/LinkedHealthRuntime.cs) · [休息](../../src/HollowConnect/LinkedRestServer.cs) | 后置到个人存档、受伤、治疗、休息和重试都稳定之后。它与上节的只读状态条是两条路径。 |
| 死亡榜、梦之钉互动 | 死亡计数按存档统计并合并到房间榜单，F5 查看。`TeammateDreamNail` 检测挥击与当前同场存活队友身体的接触，0.3.3 支持移动目标。[死亡模型](../../src/HollowConnect.Core/DeathStatistics.cs) · [梦之钉](../../src/HollowConnect/TeammateDreamNail.cs) | 死亡榜可在目标游戏的死亡事件稳定后实现。队友补充资源属于玩法规则，由目标游戏机制决定。 |
| 世界专项、扩展兼容与本地化 | 地图购买、鹿角虫、竞技场、梦境胜利与格林奖励都有专用服务。Benchwarp、QoL 和皮肤兼容分别限制干预范围。共享翻译表覆盖简中、英语和日语。[共享项目](../SHARED-PROGRESS.md) · [Boss 专项](BOSS-SYNCHRONIZATION.md) · [翻译表](../../src/Shared/Translations.tsv) | 优先复用兼容层的检测和回退思路。地图、旅行、剧情、皮肤和原生 UI 按需单独适配。 |

## 6. 丝之歌开发顺序与验收门槛

下表把可脱离原生对象的规则与目标版本待验证的接口对应起来。沿用源码时按 [项目许可说明](../../THIRD-PARTY.md) 区分 HollowConnect 自有 GPL-3.0-only 代码、修改后的 HKMP 和独立 Steam 桥接模块。原生引用、程序集与资源按各自来源管理。

| 阶段 | 实现入口 | 达成条件 |
|---|---|---|
| 0 · 锁定目标版本 | 记录丝之歌版本、平台、运行时、模组加载器、游戏程序集哈希和隔离测试存档。先用只读探针记录角色、存档槽、场景进入／退出、原生事件与卸载。 | 两个隔离客户端能分别正常加载、切换存档并退出。能透过日志区分连接代数、场景访问和当前档位。 |
| 1 · 房间与队友 | 房间成员、连接代数、角色位置／朝向、场景访问、聊天和只读命令。 | 双端均可见、可发言。单方换房、回来或重连后，旧访问消息无法让角色留在上一个场景。 |
| 2 · 共享敌人 | 普通敌人白名单、场景权威、动态生成、HP 同步、死亡、迟入基线与接管。 | 双方先入各跑一次。客机用实际攻击使敌人扣血。迟入者看到正确的死亡或当前 HP。权威切房或断线后，留场者继续战斗。重复和乱序不能造成多扣、旧实体复活或幽灵弹幕。 |
| 3 · 共享永久进度 | 永久解锁目录、资源来源目录、本地回执、房主账本和原生补发入口。 | 已消费的来源不可补领。同一来源并发领取、重连、换房和切档都能核对回执。共享关闭时各自原生世界状态正确。 |
| 4 · Boss、榜单和状态条 | 单个原生 Boss 流程、实际伤害归属、可去重榜单事件、只读队友状态。 | 双方能正常开场、交战、结算、领奖并步行通过出口。一次命中只计一次贡献，换权威榜单可续用。菜单焦点、输入法、掉线状态与 HUD 显示正常。 |
| 5 · 扩展玩法 | 按需求增加安全传送、主动观战、救援、共享血量、皮肤、Steam、复杂 Boss 和世界专项。 | 每项有独立开关、原生生命周期验证及相关回归。Steam 邀请、高延迟与断线恢复按真实部署环境另做验收。 |

建议首批目标版本适配提供四组边界。**角色与场景**提供原生就绪、当前场景和角色姿态。**战斗**提供实体标识、生成／退役、已结算伤害和明确的遭遇完成事件。**进度与存档**提供档位身份、允许共享的状态、来源回执及可恢复操作。**表现输入**提供队友模型、只读 HUD、聊天焦点和诊断。房间协议与这些边界交互，由纯规则测试覆盖旧版本拒绝、重复消息及修订号排序。

### SSMP 作为丝之歌底层的候选

Extremelyd1 的 SSMP 项目公开了 BepInEx 接入、房间、聊天命令和本地选档流程。上游文档将 `fullSynchronisation` 设置标为暂未使用，可先用一个最小扩展验证它是否提供双端进出场事件、可靠协作消息、远端攻击来源标记及场景权威变更接口。能稳定接入的部分用于角色和房间底层，HollowConnect 提供共享进度、实体生命周期与协作规则的设计。目标版本、落点 API 与扩展边界由阶段 0 的探针结果决定。[SSMP 上游说明](https://github.com/Extremelyd1/SSMP)

### 可复用的验收用例

| 产品风险 | 参考 Legacy 测试 |
|---|---|
| 重复及乱序、重连代数、快照与实时竞争 | [DatagramProbe](../../tests/DatagramProbe.cs) · [SelectiveAckProbe](../../tests/SelectiveAckProbe.cs) · [ClientSessionProbe](../../tests/ClientSessionProbe.cs) · [SceneSnapshotProbe](../../tests/SceneSnapshotProbe.cs) |
| 个人消费、同源领取、审计和世界隔离 | [ResourceClaimsTests](../../tests/ResourceClaimsTests.cs) · [ProgressAuditChecks](../../tests/Smoke/ProgressAuditChecks.cs) · [ShopShardRaceChecks](../../tests/Smoke/ShopShardRaceChecks.cs) · [LocalWorldChecks](../../tests/Smoke/LocalWorldChecks.cs) |
| 务必从真实入口验证接管和完赛 | [BossTargetCommitmentTests](../../tests/BossTargetCommitmentTests.cs) · [Boss 专项脚本](../../tests/Smoke/Run-Boss-Victory-Suite.ps1) · [房间矩阵](../../tests/Smoke/Run-Room-Suite.ps1) |
| UI、输入与伤害归因 | [DamageRankingTests](../../tests/DamageRankingTests.cs) · [TeammateStatusChecks](../../tests/Smoke/TeammateStatusChecks.cs) · [ChatCompletionTests](../../tests/ChatCompletionTests.cs) · [TeammateTeleportCommandProbe](../../tests/Smoke/TeammateTeleportCommandProbe.cs) |

0.3.3 发行记录有 10 项核心检查、19 项安装器检查、5 组双端验证。Legacy 的三组实机是移动队友梦之钉、运行时语言切换与菜单指针。完整房间矩阵和 Steam 真实双账号超出这次发行验证范围。旧弱网漏攻击、部分 Boss 接管和奖励收尾的报告可用于选取迁移回归用例。仓库记录按生产 DLL、游戏依赖、测试逻辑和双方日志追溯，本次交接使用源码与已有记录。[发行验证](../evidence/development-validation-0.3.3.json) · [0.3.3 问题账本](../evidence/runtime-blockers-0.3.3.json) · [开发流程](../DEVELOPMENT.md)
