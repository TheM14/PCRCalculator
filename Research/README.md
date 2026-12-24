# 服务端研究版

TheM14 维护。按上游 [LICENSE](../LICENSE) 第 4、5、7 条公开对应源码，沿用原许可证。此目录和本仓库历史中的 [上游源码 773f346a](https://github.com/TheM14/PCRCalculator/tree/773f346a1bb4a0bc0b5ba505e8ae15c3ca9fb06c) 组成归档版 `research-20261224`。

2026 年 12 月 25 日起，默认研究构建同时使用 [上游 #41](https://github.com/cc004/PCRCalculator/pull/41) 合入时的 [UnitActionController.cs](https://github.com/cc004/PCRCalculator/blob/35ad85f16abccd951a780f343bf372ed46004f63/Assets/Scrips/Elements/UnitActionController.cs#L774)。zeokim1145 的修复让普通攻击的强化倍率在取整前保留双精度。对照旧结果时请记录构建选项。

## 从源码构建

需要 [Git](https://git-scm.com/downloads)、[Python 3.10 或更新版本](https://www.python.org/downloads/) 和支持 net8.0 的 [.NET SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。脚本只用 Python 标准库。服务端依赖版本见 [项目文件](../PCRCalculatorServer/PCRCalculatorServer.csproj)，首次构建通过 NuGet 还原。以下示例使用 Windows PowerShell 和项目虚拟环境。

```powershell
git clone https://github.com/TheM14/PCRCalculator.git
Set-Location PCRCalculator
py -3.12 -m venv Research/out/venv
$python = (Resolve-Path Research/out/venv/Scripts/python.exe).Path
& $python -B Research/build.py check
& $python -B Research/build.py build replay
# 仅在复现 research-20261224 时使用
& $python -B Research/build.py build replay --archived
```

请保留 Git 历史。若使用浅克隆，可执行 `git fetch --unshallow`。每次构建都会在 `Research/out/` 中创建独立目录，打印源码和二进制路径。脚本从本仓库读取固定提交，应用 [通用接入补丁](patches/hooks.patch) 和所选配置的增量补丁，再放入 [SetPlan.cs](src/SetPlan.cs) 与对应的 `Timing.cs`。修改 [src](src) 或 [patches](patches) 后重新构建即可。

`check` 对每个配置分别应用补丁，核对 [参考校验值](sources.json)。计算范围包含 7 个涉及改动的上游文件和 2 个新增 C# 文件，统一换行并忽略 UTF-8 BOM 和文件末尾空行。另按字节比较两个固定提交的普攻控制器，确认只变更了 #41 涉及的倍率表达式。该检查无需游戏数据，只验证源码内容。自行改动后指纹会变化。

`build` 和 `viewers` 都支持 `--archived`。构建日志中的 `Attack multiplier` 会标明选用了 `upstream #41` 还是 `research-20261224`。已生成的二进制文件需重新构建才能使用修复。

## 本机运行

准备有权使用的匹配版本数据库及资源缓存。可沿用自己的 MZQ 数据目录，包含对应的数据库、清单和 `.ABExt2` 缓存。参考 [版本配置示例](version.example.json) 修改版本号，数据路径和版本字段见 [原接口说明](../PCRCalculatorServer/API.md)。数据库、账号、实战输入和素材不随补丁发布。

```powershell
$env:PCRCALC_PERSISTENT_DATA_PATH = (Resolve-Path 'D:/MZQ-data').Path
$env:PCRCALC_VERSION_DATA = Get-Content ./Research/version.example.json -Raw
$env:DOTNET_PROCESSOR_COUNT = '4'
# 将下面的路径替换成构建脚本输出的 Server 路径
Set-Location 'Research/out/replay-XXXXXXXX/bin'
dotnet PCRCalculatorServer.dll --server --host 127.0.0.1 --port 8080
```

只使用可信的本机输入。历史实验配置直接读取指定下标，缺少数组或槽位可能导致请求失败。对外提供服务前请阅读上游许可中的非商业、源码提供和接入条款。

## 常规回放

建议从 `replay` 开始。向 `POST /simulate` 提交 JSON 数组。保留[原请求](../PCRCalculatorServer/API.md)的队伍、敌组、练度和固定种子，按需向数组中的每个对象加入以下字段。示例只展示扩展字段和相关设置。

```json
{
  "IsSetMode": false,
  "IsAutoMode": false,
  "SetToggles": [true, false, false, false, false],
  "CalcStats": 3,
  "NeedOnceResult": true,
  "RecordCuts": true,
  "AnimationTaps": [[0, 1, 16, 1]],
  "ClockSwitches": [[600, 32]]
}
```

- 槽位 0 至 4 按引擎排好站位后的顺序编号。第一个例子在 0 号位第 1 次 UB 开始后 16 个引擎更新帧，切换 1 号位的 SET。演出期间更新帧继续走，战斗帧可以暂停。
- `AnimationTaps` 每行为 `[触发者, UB序号, 更新帧偏移, 按钮]`。触发者 5 代表敌方，按钮 5 代表 AUTO。序号从 1 开始，每行切换一次。
- `ClockSwitches` 每行为 `[战斗帧, 翻转掩码]`，按帧升序排列。低五位控制五个 SET，32 控制 AUTO。示例在战斗帧到达 600 时切换 AUTO。
- [SetPlan](src/SetPlan.cs) 可按我方角色第几次 UB 设置或取消队员的 SET。`InputDelay` 是该规则的更新帧延迟，常规使用取非负整数。诊断和特殊搜索配置对这一字段有独立约定。
- [常规回放](src/replay/Timing.cs) 的 `Cuts` 每行记录事件、战斗帧、更新帧。正值事件表示 UB 的单位 ID。按键事件为负值，演出按键记作 `-1-按钮`，定时翻转记作负掩码，两者可能重号，需结合原输入辨认。`EndHp`、`PlanTrace`、`PlanErrors` 分别记录结束血量、规则轨迹和错误。
- 核对 `Success`、`BattleFrames`、`Stats.UBTime` 及存活状态。完整回放取 `OnceResult.exceptDamage` 作为期望伤害，`Stats.TotalDamage` 为该种子的实伤。若使用上游默认编译常量 `DONT_USE_EX`，期望值退化为采样值。

## 历史版本索引

将命令中的 `replay` 换成表内配置名。每次只选一个配置，专用格式不能交叉使用。编译常量和文件选择在 [build.py](build.py) 中列出。

| 配置 | 历史用途与入口 |
| --- | --- |
| [replay](src/replay/Timing.cs) | 完整逐键回放。与 buttons 共用源码，构建时去掉 DONT_USE_EX。 |
| [events](src/events/Timing.cs)、buttons | 早期事件控制版和逐键版。events 尚无 AnimationTaps。 |
| [pilot](src/pilot/Timing.cs)、[planner](src/planner/Timing.cs) | InputDelay 取 -963 时，AnimationTaps 首行为随 UB 推进的 SET 状态掩码，后续行为帧与掩码。planner 另支持触发者、次数与掩码三元组。 |
| [observe](patches/observe.patch) | 扩展技能与命中时的攻击、防御、暴伤及 TP 记录。 |
| [diagnostic](DIAGNOSTICS.md) | D5 专用机制对照。单独构建，禁止把更改条件的结果当作实战伤害。 |
| [guide](src/guide/Timing.cs) | 普通输入用于回放。InputDelay 取 -1313 时启用计划，要求 RecordCuts 为 true。首行为初始掩码、容差、尾段掩码和唤醒帧，后续行为槽位、模式、参考帧。模式 0 为 SET，1 为 AUTO，大于 1 表示指定战斗帧。 |
| [beam](src/beam/Timing.cs)、[beam-seals](src/beam-seals/Timing.cs)、[beam-boss](src/beam-boss/Timing.cs) | 共享[提前停止逻辑](patches/beam.patch)。AnimationTaps 首行为停止帧、尾段掩码、详细记录起点、开始观测的 UB 次数。后续行为目标掩码、启用帧。后两版扩展印记、BOSS 能量等快照。提前结束的记录只适合分段分析。 |
| meter05、meter06、meter08、meter08tp、meter18、meter19、meter20、meter21、meter21eyes、meter23、meter28 | [动作采样](patches)各自保留当时的单位过滤与取样区间，结果写到标准输出。meter08tp 比 meter08 多记录 TP。 |

events、buttons、pilot、planner、observe、diagnostic 使用原项目的编译常量。其余配置保留期望伤害。上游普通构建不自动加载此目录。

## 动作读取工具

`& $python -B Research/build.py viewers` 会构建 buttons 服务端及 [10 个历史动作读取项目](viewers)。它们直接引用服务端程序集。请在脚本打印的工作目录下运行，保持 `engine3/`、`round*/` 的相对位置，并在自己的 `data/.ABExt2/jp10067700/` 放置获准使用的对应资源。模型采样只用于辅助辨认时机。

- round4 使用固定模型，首个参数是动作名。round5 起前四个参数依次为动作 ID、模型 ID、基础 ID 和通用动作 ID，无通用动作时填 `none`。
- round5、6、8、18 可继续传入动作名及要读取的整数帧。round6、8、18 还需把对应 meter 的输出保存为 `roundN/cues/poll.out`。
- round19、20、21、23、28 读取各自 `roundN/work/times.json`，格式为以完整动作名为键、采样秒数数组为值的 JSON 对象。提供第 5 个参数进入采样分支。
