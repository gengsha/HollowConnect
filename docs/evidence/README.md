# 发布所需记录

0.3.6-rc1：[发布授权](release-authorization-0.3.6-rc1.json) · [构建和验证](development-validation-0.3.6-rc1.json) · [双端用例](runtime-room-0.3.6-rc1.json) · [问题账本](runtime-blockers-0.3.6-rc1.json)。Legacy 完成两项共享设置的四种组合，Unity6 仅构建与包校验。

0.3.4-rc1 的发布请求、验证范围与阻塞项见 [授权](release-authorization-0.3.4-rc1.json)、[开发验证](development-validation-0.3.4-rc1.json)、[实机范围](runtime-room-0.3.4-rc1.json) 和 [问题账本](runtime-blockers-0.3.4-rc1.json)。本候选版的 Legacy 范围为生产构建和核心检查；现有隔离游戏副本仅有 Unity6。


[0.3.2 验证记录](development-validation-0.3.2.json)

这里只保留当前版本打包／验证脚本直接使用的 JSON、既有 49 项机制审计，以及旧版套件汇总仍读取的两份基线账本。JSON 原始内容与 SHA-256 关系保持不变；记录中的历史路径是当时的来源，不表示这些文件仍随安装包提供。

0.3.2-rc2 的发布请求、运行范围及最终哈希记录见 [发布授权](release-authorization-0.3.2-rc2.json)、[开发验证](development-validation-0.3.2-rc2.json)、[实机范围](runtime-room-0.3.2-rc2.json) 和 [问题账本](runtime-blockers-0.3.2-rc2.json)。

| 文件 | 用途 |
|---|---|
| [release-authorization-0.2.9.json](release-authorization-0.2.9.json) | 0.2.9 双版本本地打包请求；Legacy 最终哈希与完整矩阵省略范围 |
| [package-request-0.2.9-unity6.json](package-request-0.2.9-unity6.json) | Unity6 本地包、固定 API 与最终哈希约束 |
| [development-validation-0.2.9.json](development-validation-0.2.9.json) | Legacy 三组最终哈希专项与 17 项核心检查 |
| [development-validation-0.2.9-unity6.json](development-validation-0.2.9-unity6.json) | Unity6 三组专项、游戏依赖与底座限制 |
| [runtime-room-0.2.9.json](runtime-room-0.2.9.json) | 本版交付范围，未重跑完整 12 项矩阵 |
| [runtime-blockers-0.2.9.json](runtime-blockers-0.2.9.json) | 全部继承发现；水晶感知修复不关闭历史布局问题 |
| [release-authorization-0.2.8.json](release-authorization-0.2.8.json) | 0.2.8 正式发布请求与交付哈希约束 |
| [runtime-room-0.2.8.json](runtime-room-0.2.8.json) | 当前版本的交付哈希、升版未重跑游戏标记及范围 |
| [development-validation-0.2.8.json](development-validation-0.2.8.json) | 显示同步与原生菜单两阶段的原始哈希和验证结果 |
| [runtime-blockers-0.2.8.json](runtime-blockers-0.2.8.json) | 继承的完整问题状态和当前覆盖边界 |
| [playtest-authorization-0.2.6-rc3.json](playtest-authorization-0.2.6-rc3.json) | 先前本地候选版请求、原交付哈希及待验证项 |
| [arena-lag-nailarts-development-2026-11-03.json](arena-lag-nailarts-development-2026-11-03.json) | rc3 升版前验证：93 项核心通过，双端 17 组通过、1 组失败；保留原哈希 |
| [playtest-authorization-0.2.6-rc2.json](playtest-authorization-0.2.6-rc2.json) | 上一候选版请求与交付哈希 |
| [development-validation-0.2.6-rc2.json](development-validation-0.2.6-rc2.json) | Steam／IP 开发验证摘要，保留升版前原哈希 |
| [runtime-room-0.2.6.json](runtime-room-0.2.6.json) | 上一正式版二进制与交付范围 |
| [runtime-blockers-0.2.6.json](runtime-blockers-0.2.6.json) | 完整问题状态，不因精简而关闭 |
| [development-validation-0.2.6.json](development-validation-0.2.6.json) | 升版前验证摘要及原哈希 |
| [release-authorization-0.2.6.json](release-authorization-0.2.6.json) | 本版既有发布请求与哈希约束 |
| [audit-remediation-0.1.7.md](audit-remediation-0.1.7.md) | 历史机制审计，供发布脚本校验 49 个条目；不代表当前完整 Boss 实机认证 |

早期日志、账本和逐轮结果见 [固定历史提交](https://github.com/gengsha/HollowConnect/tree/c1a6d16fb5cf14b1f8470bf8c8b18b8f74349a2b/docs/evidence)。维护者另保留原文件本地归档。新测试的原始输出放 `.analysis/` 或 `.test-results/`；需要进入发布流程时，仅提交带版本、哈希、覆盖范围和限制的摘要。旧版专项脚本中保留的证据路径仍用于原专项，不是当前打包依赖。
