# Steam 入房失败：双端日志对照

复现一次后，双方在重新启动游戏前保留 `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight\ModLog.txt`。记录谁开房、哪次重试、屏幕提示。优先分享含 `SteamTrace` 的行；完整日志还可能包含其他模块记录的玩家名和网络地址，不要公开发布。

1. 先按 `pair` 对齐房主与客机。它是大厅与客机组合的短摘要，不是身份凭据；重开房间会变化。同房重试时用 UTC、事件顺序和本机 `attempt` 区分。`attempt` 不是双端共享编号，`ms` 是各自从本次尝试开始的耗时，不能直接相减。`unknown` 不可作为匹配依据。
2. 客机看 `join-lobby → lobby-result → connect-p2p`，房主看 `incoming → admit`、`waiting-for-membership` 或 `reject`。`admit` 成功不代表已找到网络路径。看 `status` 的状态转换；只有成功取得延迟样本才有 `connected` 的 ping 和节点字段。
3. 客机 `bridge-ready` 表示桥接已接受，`game-connected` 表示游戏连接已就绪，不代表已经选档。结合 `Steam bridge` 的握手结果和收发计数判断卡在哪一步。
4. 失败时找第一条异常。`native-end` 保留 Steam 状态与数字原因码，`via=poll` 代表工作线程先观察到，`via=callback` 代表原生回调先到。`ClosedByPeer` 表示对端关闭，`ProblemDetectedLocally` 表示本机检测到故障，不等于本机一定有错。`hint` 只是对调试文本的分类，不是可信的根因。`info-unavailable` 表示无法读取原生连接信息。
5. `membership` 是大厅成员变化通知，`member-missing` 是模组检查时查不到成员。`local-close` 也可能只是收到断开后的清理。不要仅凭最后一行就断定是谁主动退出或网络有问题。
