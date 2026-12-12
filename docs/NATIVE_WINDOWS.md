# 小耳朵 Windows 原生版

2026-12-12 · Windows x64 · 本机验收版

## 启动与操作

运行 [XiaoErduo.exe](../release/native/XiaoErduo.exe)。本版使用 C# 和 .NET Framework 4.8，桌宠通过 GDI+ 绘制，用 Win32 分层窗口合成。工具页用 Windows Forms。运行时只有一个应用进程，无需安装 Node、Electron、浏览器或 WebView。

- 初次启动在主屏右下角显示小狗。单击头、耳朵或胸口，连续点击可以看到不同回应。按住拖动可提起和放下。
- 双击打开聊天。回车发送，Shift + 回车换行，Esc 关闭并保留草稿。模型提出记事建议时，逐条选择是否保存，取消会跳过剩余建议。
- 右键按工作、日常、互动或基础动作选动作。选择具体场景或动作后进入手动模式，要恢复自动陪伴，在“播放模式”选择“自动”。
- “记事本”支持按日待办、工作记录、跨日长期记忆和感知开关。“专注与提醒”可暂停、恢复专注，处理到期待办。工作时段、问候、休息、免打扰、置顶和启动项在“设置”中。Ctrl + S 保存设置，Ctrl + Tab 切换页面。
- Ctrl + Shift + D 切换显示。托盘左键恢复，右键可打开工具页或退出。隐藏小狗或锁屏时停止绘图并释放画布和图层缓存。手动免打扰与暂停自动动作是两个独立设置。
- 重复启动会唤回已运行的原生实例。若其他位置仍安装了早期版本，请避免同时运行，以免两个程序同时写入同一份记事本。

## 数据与模型

打包版沿用 `%APPDATA%\XiaoErduo\`。记事本在 `companion\daily\YYYY-MM-DD.md` 和 `companion\memory.md`，桌面设置、专注、提醒与开机去重在 `desktop\`。窗口位置另存 `native-window.json`。旧版开发目录 `data\` 不自动导入。测试使用隔离数据，不访问真实记事本或修改系统启动项。

模型读取 EXE 旁边的 `config\model.local.json`。支持原有阿里云、DeepSeek 和 OpenAI 兼容接口，以及 `QINGRAIL_MODEL_BASE_URL`、`QINGRAIL_MODEL_API_KEY`、`QINGRAIL_MODEL_NAME` 环境变量覆盖。无有效配置时仍可使用本地动画和工具。已配置时自动模式会按配置进行低频网络请求。开启记事本感知会附带有上限的当日任务、工作记录及长期记忆摘要。关闭感知后不发送这些条目，系统时间、空闲时长等摘要仍随模型请求发送。自动陪伴不执行模型写入建议。手动建议仅允许添加或调整已知任务、添加工作记录和长期记忆，确认时再校验所读文件版本。

**本机验收目录内有明文私人模型配置，不要公开分发。** 密钥没有编入 EXE。对外构建时使用新的空目录，例如 `.\native\build.ps1 -OutputDirectory release\native-clean`。应用未签名。

## 构建和验证

开发机需要 Windows x64、.NET Framework 4.8、PowerShell 5.1 或更高版本和 Visual Studio Build Tools（Roslyn C# 7.3 或更高版本）。构建脚本通过 vswhere 定位编译器，也可用 `CSC_PATH` 指向 `csc.exe`。在仓库根目录运行以下命令。

```powershell
.\native\build.ps1
.\native\check.ps1 -SkipBuild
.\native\check.ps1 -Measure -SkipBuild
```

普通构建在 `release/native` 下生成程序和无密钥模板。`.\native\build.ps1 -Private` 仅在目标目录没有本地配置时复制项目的 `config/model.local.json`。两者都保留已有的目标私人配置，后续更换服务或密钥直接修改 EXE 旁的配置。构建前应退出同目录下正在运行的程序。

`check.ps1` 默认重新构建，随后在 `output/work-audit/native-<时间>/` 创建隔离目录。传入 `-SkipBuild` 可直接检查现有程序。默认执行离线自测和窗口联调，传入 `-Measure` 则单独采样内存。可见窗口会短暂出现后自动退出。验证模式不会连接公网模型。

## 实现入口

| 位置 | 职责 |
| --- | --- |
| `native/Program.cs`、`PetApplication.cs`、`Runtime.cs` | 单实例、托盘、点击与拖动、聊天、调度及提示优先级 |
| `native/Windows.cs`、`Popups.cs` | 热键、锁屏与全屏、显示器坐标、系统启动、菜单和气泡 |
| `native/Rendering/` | 原生画布、显示缩放、姿态插值、动画和资源回收 |
| `native/Behavior.cs` | 自动与手动选择、动作保护期、等待播放结束、最近三次动作去重 |
| `native/Services/` | Markdown、版本冲突保护、定时、作息和本地偏好 |
| `native/Tools/` | 记事本、专注、设置、待办提醒弹窗 |
| `native/Model.cs` | HTTPS、模型方言、取消与限流、动作校验、摘要和对话历史 |
| `native/build.ps1`、`Catalog.cs` | 校验场景和道具，生成系统提示，内嵌动作表与 34 张 PNG |
| `native/Assets/` | `catalog.json` 维护场景、动作关键帧与道具映射，`prompt.txt` 保存系统提示模板，`dog/` 存放运行素材 |

项目只保留 Windows 原生实现。构建时从场景表自动生成模型可用的动作列表。常驻 10 张适配屏幕分辨率的基础图，最多另存 2 张动态道具。切换动作使用 220 毫秒过渡，等待真实结束信号。9 个基础动作由 `PetMotion.cs` 实现。[场景一览](SCENE_WORK_EXPANSION.md) 列出了 22 个场景的 110 个动作。

## 本机测试结果

本次产物为 27,779,584 字节，SHA-256 为 `87D53756241B4D34802330BE81D5F0EE9B8D8A236FBF11C6E6BDD37D2FF8C03F`。

| 状态 | Electron 私有内存 | 原生私有内存 | 原生工作集 |
| --- | ---: | ---: | ---: |
| 默认自动，仅小狗 | 253.6 MiB | 37.3 MiB | 59.2 MiB |
| 手动专注，仅小狗 | 未测 | 38.8 MiB | 64.4 MiB |
| 打开记事本 | 293.4 MiB | 39.1 MiB | 67.1 MiB |
| 关闭记事本 | 253.5 MiB | 39.2 MiB | 68.2 MiB |
| 隐藏小狗 | 247.2 MiB | 38.6 MiB | 67.4 MiB |
| 66 次切换后回到专注 | 未测 | 41.2 MiB | 87.6 MiB |

同一台 Windows 11 电脑、隔离目录、离线运行，每阶段取 5 次相隔约 1 秒的进程合计中位数。私有内存取 Windows PrivateMemorySize64，工作集取 WorkingSet64。私有字节表示进程独占的提交量，工作集包含共享页。默认仅显示基础图时，四个 Electron 进程合计与单个原生进程相比，本轮私有内存下降约 85%。全屏免打扰会抑制自动动作，默认阶段两版都未加载场景道具。原生后续阶段切到手动专注，Electron 保持自动。原版记事本通过原 IPC 打开，测试显式调用 showInactive 确保可见。初次菜单脚本因弹窗关闭未完成，早期两次探针未确认记事本显示，表中采用最终完整的 Windows 采样。场景切换后仍有少量增长，短测无法排除长期泄漏。

- [历史对照采样](../output/work-audit/native-2026-12-12T05-51-04-555Z/baseline/windows.json) 与 [退出记录](../output/work-audit/native-2026-12-12T05-51-04-555Z/baseline/windows-cleanup.json)。
- [原生逐秒采样](../output/work-audit/native-2026-12-12T05-51-04-555Z/measure/samples.json) 与 [运行日志](../output/work-audit/native-2026-12-12T05-51-04-555Z/measure/run.log)。
- [自测日志](../output/work-audit/native-2026-12-12T05-50-36-934Z/self-test/run.log)、[119 动作联系表](../output/work-audit/native-2026-12-12T05-50-36-934Z/self-test/render/sheet.png)、[工具页截图](../output/work-audit/native-2026-12-12T05-50-36-934Z/self-test/tools/) 和 [窗口联调](../output/work-audit/native-2026-12-12T05-50-36-934Z/smoke/run.log)。原版场景相关 222 项测试通过。另用原 TS 与原生程序对同一批隔离样本双向读写，验证 Markdown、偏好及专注状态兼容。
- 渲染检查覆盖 119 动作、595 帧，独立比对 110 个场景动作各 101 个时刻的 15 个通道。联调通过窗口消息触发摸头、拖放、双击、快捷键显隐和右键菜单，逐项调用 119 个菜单动作。DPI、锁屏、开机和长时提醒使用模拟消息或注入采样。未做物理跨屏、系统重启、实际注册自启、真实模型对话、长时间挂机或逐帧人工验收。

## 清理后复验

2026-12-12 删除旧工程与依赖后，使用 Windows PowerShell 5.1 从原生源码重新构建。EXE 的 SHA-256 与上方验收版一致，原有本地配置保持不变。[离线自测](../output/work-audit/native-2026-12-12T06-56-40-656Z/self-test/run.log) 与 [窗口联调](../output/work-audit/native-2026-12-12T06-56-40-656Z/smoke/run.log) 均通过。以上链接指向本机验收记录，构建无需这些文件。

另一次 [内存采样](../output/work-audit/native-2026-12-12T06-57-11-158Z/measure/samples.json) 和 [切换检查](../output/work-audit/native-2026-12-12T06-57-11-158Z/measure/run.log) 也已完成。该次自动模式进入打盹场景，缓存 1 张道具，私有内存中位数为 71.4 MiB，工作集为 106.8 MiB。切换到专注时私有内存为 73.1 MiB，隐藏时为 69.7 MiB，连续切换 66 次后为 74.8 MiB。两轮启动时的场景和 GDI 对象数量不同，现有采样无法单独解释内存差异。上表的 37.3 MiB 只适用于当时的测量条件。
