# Steam 联机 UI 交接文档

- 更新时间：2026-12-20
- 适用源码：`0.3.4-rc1`，Unity 6 Steam 模块
- 状态：功能流程已接入；视觉方案尚未定稿

## 交接摘要

当前 Steam 联机页面已经脱离 Hollow Knight 的原生 `MenuButton` 页面，改为 Unity UGUI Canvas。它能承载公开大厅列表、好友房间、创建房间和密码加入弹窗，但视觉仍是第一版功能布局。

用户对现状的明确反馈是：**“现在的 steam 联机部分 ui 太丑太有 ai 味了”**。下一轮工作的重点应是重新建立视觉方向和信息层级，不要继续给现有深蓝色矩形面板加装饰或渐变来掩盖问题。功能行为要保留，页面外观可以重新组织。

这份文档记录当前实现和边界，供后续 UI 重做接手。

## 云端获取

当前 Steam UI 源码和本交接文档已推送到 GitHub 分支 `codex/steam-room-ui-handoff`。云端工作区可从仓库根目录运行：

```powershell
git fetch origin codex/steam-room-ui-handoff
git switch --track origin/codex/steam-room-ui-handoff
```

该分支基于 `v0.3.4-rc1`，包含尚未合并到 `master` 的 Steam UI、公开房间浏览和密码加入改动。后续视觉重做应在这个分支或从它派生的工作分支上继续，避免只从 release tag 读取源码。

## 当前 UI 架构

- `SteamMod.cs` 提供 Mod 菜单入口“Steam 联机（F10）”。游戏标题页另有 Steam 入口。
- `SteamRoomRuntime.cs` 管 Steam API、房间和连接状态，也保留 Hollow Knight `MenuScreen` 作为标题页／暂停页导航外壳。
- `SteamRoomUi.cs` 是 Runtime 的 partial，建立和更新 `SteamRoomCanvasUi`，管理公开大厅和好友房间列表。
- `SteamRoomCanvasUi.cs` 创建可见页面。它挂在 HKMP 的 `UiManager.UiGameObject` 下，使用独立的 `ScreenSpaceOverlay` Canvas，sorting order 为 120；原生 `MenuScreen` 本身只放隐藏的生命周期占位控件。

所以后续重画外观时，通常以 `SteamRoomCanvasUi.cs` 为主要入口；房间数据、Steam 状态和页面打开／关闭行为仍由 Runtime partial 提供。不要把 UGUI 页面误认为原生菜单构建器生成的页面。

## 当前画面组成

设计尺寸以 1920×1080 为参考，CanvasScaler 使用 `ScaleWithScreenSize`，当前主面板为 1500×860。

- 页面标题和 Steam 玩家／说明文字
- 左侧房间浏览区：公开大厅、好友房间两个页签，房间数、刷新按钮和 ScrollRect
- 右侧操作区：房间名、创建密码、创建公开房间、待处理邀请操作，以及房间内的邀请／离开操作
- 底部状态文字和返回按钮
- 房间卡片目前是纵向排列的整行按钮，内容为房间名、房主、人数上限和 `[密码]`／`[开放]`

第一版主要采用大块深蓝底、同色矩形按钮和居中的主面板。这种通用管理面板观感正是用户反馈“AI 味”的主要风险；后续视觉方案不应把这套分区和配色当成设计定稿。

## 已实现交互

### Steam 未就绪

Steam 初始化、登录状态或 App ID 不满足时，状态区显示 Steam 不可用原因。创建、刷新和房间页签按 `ready` 状态禁用。直接运行隔离版游戏而没有 Steam 客户端时，看到空列表和不可用按钮是预期结果，不能代表通过真实 Steam 后端验收。

### 公开大厅

公开列表通过 Steam `RequestLobbyList` 搜索。当前过滤条件包括本模组标记、协议版本、HKMP 版本、房间 ready 状态、至少一个空位和 worldwide 距离。结果请求大厅数据后生成房间摘要。

### 好友房间

好友列表只收集**当前正在玩同一个 App（Hollow Knight）且能解析出 lobby ID** 的好友房间，不是完整 Steam 在线好友名单。房间 ID 从好友游戏信息读取，必要时回退到好友 Rich Presence 的 `connect` 字段。公开房间和好友房间复用同一批列表卡片。

### 加入房间与密码弹窗

- 开放房间卡片：在主菜单空闲时直接进入加入流程。
- 带密码房间卡片：打开遮罩和居中密码弹窗，显示房间名、房主、人数、遮蔽输入框、“取消”和“加入房间”。空密码会在弹窗内提示；取消会清除待加入状态。
- 密码在 Steam 大厅元数据中只公布是否设密码，不写入密码内容。实际密码继续用于桥接握手。
- 收到外部 Steam 邀请时也进入同一 `QueueJoin` 路径；若 Steam 元数据已经可读，应显示密码弹窗。外部邀请的大厅数据可能仍在异步加载，需在真实流程中留意 `HasPassword` 是否被过早读成 false。
- 当前面板仍保留“创建房间”区里的创建密码框；新弹窗使用单独输入控件，避免创建密码框兼做加入密码框。

### 创建房间

创建动作保存房间名和可选密码，然后走 HollowConnect 房主配置页、确认配置、原生存档选择、启动 HKMP 房主／本机桥接，最后创建并发布 Steam 公开大厅与 Rich Presence。公开大厅不是点击创建按钮后立即出现；它会等本机游戏服务器连接成功。

## 重要源码入口

| 文件 | 当前职责 |
|---|---|
| `src/HollowConnect.Steam/SteamRoomCanvasUi.cs` | Canvas、卡片、房间列表、创建表单、密码弹窗、按钮与输入控件 |
| `src/HollowConnect.Steam/SteamRoomUi.cs` | 页面生命周期、UI 刷新、公开／好友房间数据和好友状态 |
| `src/HollowConnect.Steam/SteamRoomRuntime.cs` | Steam ready、大厅搜索与加入、`QueueJoin`、密码确认、房主存档流程和桥接状态 |
| `src/HollowConnect.Steam/SteamMod.cs` | Mod 菜单入口及版本 |
| `tests/Smoke/ConnectionMenuProbe.cs` | 标题入口及菜单相关检查；部分断言描述的是旧原生菜单实现，修改 UI 后要先核对适用性 |
| `tests/Smoke/SteamNativeProbe.cs` | Steam SDK／大厅相关自动检查；目前不能替代真实双账号视觉和联机验收 |
| `docs/STEAM-MULTIPLAYER.md` | Steam 使用说明；其中“页面及控件均使用原生菜单组件”等 UI 描述与当前 Canvas 实现不一致，后续需要同步更新 |

## 视觉重做约束

1. 先明确视觉方向，再动布局。Hollow Knight 的世界观可以作为材料、字体、留白和边线的来源，但用户之前已经明确页面不必全套照搬原生 Hollow Knight 菜单组件。
2. 避免通用 SaaS／后台仪表盘语法：巨型居中标题、整屏深蓝大矩形、每项都做成同权重按钮、无意义装饰线和发光描边。
3. 房间浏览是主要任务，应先让玩家看懂“谁开的、几个人、是否需要密码、能否加入”。创建房间是次要操作，布局要为列表和状态留出明确空间。
4. 空列表、Steam 未就绪、搜索中、搜索失败、加入中、待返回主菜单等状态要有各自清晰反馈，不能只靠按钮变暗。
5. 保持鼠标操作可用，并检查游戏菜单输入／键盘焦点。当前 `SelectDefault()` 只把焦点设到刷新按钮或返回按钮，列表卡片和弹窗的完整键盘导航仍需要验证。
6. 至少考虑常见 16:9 游戏分辨率以及窗口化 1280×720。现有参考尺寸缩放需要实机截图确认，不能只凭 RectTransform 数值判断。
7. 不要在功能验证中自动创建公开大厅、发真实好友邀请或输入真实账号密码。展示空状态和假房间卡片应使用隔离、可重复且不会触发真实 Steam 写入的预览方式。

## 验证记录与限制

本次新增密码弹窗后执行了：

```powershell
.\scripts\Build.ps1 -GameVersion Unity6 -Target Steam
```

结果：0 个错误、0 个警告。产物为 `src/HollowConnect.Steam/bin/Unity6/Release/net472/HollowConnect.Steam.dll`，本次 SHA-256：

```text
F50F655F8A94FB67BD39C649F0B8F410F33308757BBD34431D5CC03FC47A4A22
```

本次没有运行测试套件，也没有用真实 Steam 后端在游戏内展示新密码弹窗。之前隔离预览确认过页面空状态能显示，但那时 Steam 未就绪；因此不要把 UI build 结果写成真实 Steam 流程已验收。

此前跑测／预览过程中用户观察到角色持续收到上、攻击、跳跃、左方向等异常输入，用户后来表示似乎已经自行解决。根因未确认。接手者如果需要再次启动游戏，应先核对当前测试进程和输入来源，不要把这个现象归咎于 Steam Canvas，也不要继续跑长测试来观察视觉。

## 建议的下一步

1. 先做一轮视觉方案：定义面板层级、房间行结构、房间状态标识、密码弹窗样式和分辨率下的密度；确认方向后再动 UI。
2. 主要修改 `SteamRoomCanvasUi.cs`；仅在需要时调整 `SteamRoomUi.cs` 的展示状态或 `SteamRoomRuntime.cs` 的房间选择状态，保持 Steam 协议与连接流程不变。
3. 增加一个纯显示预览入口或可控假数据注入，能展示空列表、多个公开房间、多个好友房间、密码弹窗和禁用状态；预览不能创建真实 lobby 或发邀请。
4. 先用 Unity6 Steam 增量构建确认编译，再用隔离副本截图检查 1280×720 和 1920×1080。测试套件和双账号 Steam 验收按单独范围安排，不由视觉改造自动触发。
5. UI 重做后同步修正 `docs/STEAM-MULTIPLAYER.md` 中过期的原生菜单描述，并更新相关 Smoke 断言或明确标注它们验证的是生命周期外壳。
