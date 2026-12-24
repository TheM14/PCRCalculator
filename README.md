# MZQ (PCRCalculator)

## TheM14 的服务端研究补丁

这是 [cc004/PCRCalculator](https://github.com/cc004/PCRCalculator) 的非官方 fork。研究补丁由 **TheM14** 维护。研究版基于上游 [`773f346a`](https://github.com/cc004/PCRCalculator/commit/773f346a1bb4a0bc0b5ba505e8ae15c3ca9fb06c)，默认包含 [zeokim1145 提交的上游修复 #41](https://github.com/cc004/PCRCalculator/pull/41)，用双精度计算普攻强化倍率。复现 `research-20261224` 时可按[构建说明](Research/README.md#从源码构建)加上 `--archived`。

**本 fork 根据上游许可证的要求公开修改版对应源码。本项目遵循上游 [MZQ Noncommercial and Source-Sharing License 1.0](LICENSE)，限非商业使用。** 上游许可证原文保留，第三方组件与资源各自适用原有授权。

### 这个 fork 改了什么

| 功能 | 修改内容 |
| --- | --- |
| 战斗操作 | 为 `/simulate` 加入按战斗帧、UB 次数和演出进度切换 SET、AUTO 的输入方式。 |
| 回放核对 | 记录 UB、按键时刻、结束血量和规则执行结果，可对照战斗计时与演出计时。 |
| 分段模拟 | 在指定帧结束候选回放，记录角色 TP、技能和 BOSS 状态。完整伤害需要整刀重放。 |
| 动作与命中观测 | 采样动作进度、技能命中时的攻防数据，辅助核对目押参考点。 |
| [机制诊断](Research/DIAGNOSTICS.md) | 单独的实验版本可临时降低指定 BOSS 的防御或屏蔽特定技能的减攻，量化机制影响。**会改变结算条件，实验数值不能作实战成绩。** |

补丁、各版本 C# 源文件、构建脚本和配置示例见 [Research 目录](Research/README.md)。普通构建保留上游行为，研究版在独立目录生成。默认研究配置 `replay` 不含改变攻防的诊断补丁。

浏览或下载本仓库即可获取源码。复现历史构建请使用完整 Git 克隆，以便读取仓库中固定版本的上游文件。运行所需的游戏数据库和资源请自行合法准备。

## License

采用 [MZQ Noncommercial and Source-Sharing License 1.0](LICENSE)：允许非商业学习、研究及二次开发，禁止商业使用。本体修改须公开源码；仅通过 API 开发的独立项目无需向公众公开源码，但对外提供服务时须向实际用户提供对应源码。具体以 LICENSE 为准。
