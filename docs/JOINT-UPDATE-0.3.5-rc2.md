# HollowConnect 0.3.5-rc2 联合更新报告

## 死亡提示更新

- 黑魂倒地后显示简短的文字提示，明确当前可以执行的操作。
- 覆盖等待救援、放弃救援、主动观战和返回复活点等状态。
- 提示缓慢淡入；玩家没有操作时持续显示，状态结束后正常淡出。
- 仅保留文字与按键文字，减少遮挡和视觉违和感。

## 联机行为修正

修正远端玩家倒地、返回复活点和观战状态的显示，避免状态切换时出现悬空行走或错误模型。

## 验证结果

- Legacy 与 Unity6 生产构建通过。
- 普通黑魂倒地与救援流程通过。
- Unity6 rc2 包内容与生产 DLL 校验通过。
- 本次发布包未加入 HkmpPouch 或其它第三方 Mod。

## 发布物

- HollowConnect-0.3.5-rc2-windows.zip
- HollowConnect-0.3.5-rc2-unity6-windows.zip
- HollowConnect-0.3.5-rc2-unity6-source.zip

## Mod 兼容性

本次死亡提示更新已纳入 Legacy 与 Unity6 两套构建，保持与现有联机体系兼容；不依赖 HkmpPouch，也不将其加入发布包。
