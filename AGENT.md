# 小耳朵开发说明

仓库只维护 Windows x64 原生版。先读 [使用和验收说明](docs/NATIVE_WINDOWS.md) 与 [场景表](docs/SCENE_WORK_EXPANSION.md)。

## 代码和资源

- 入口为 `native/Program.cs`。桌面生命周期、托盘和交互在 `PetApplication.cs`、`Windows.cs`、`Popups.cs`。绘制、采样和资源释放在 `native/Rendering/`，WinForms 工具页在 `native/Tools/`。
- `native/Assets/catalog.json` 统一管理场景、动作、关键帧和道具映射。新增场景时同步调整构建校验、测试和场景表。构建脚本从目录生成 `native/Assets/prompt.txt` 中的 `{scenes}`、`{actions}`，运行时才替换 `{limit}`。
- 打包的 PNG 在 `native/Assets/dog/`。保留 `Photo/` 的原始素材和参考图。常驻 10 张基础图，动态道具最多缓存 2 张。隐藏或锁屏时释放绘图资源。
- 自动模式尊重免打扰、动作保护期、播放结束与最近三次动作去重。手动选择可以切换动作。工作主题仅表达陪伴，不采集屏幕、输入内容或麦克风。

## 数据与配置

- 保留 `data/` 下的历史数据，正式版使用 `%APPDATA%\XiaoErduo\`。开发记录在 `docs/daily/`，不作为用户记忆。
- 私人配置位于项目或 EXE 旁的 `config/model.local.json`。不要记录、提交或公开分发私人配置、用户数据及测试输出。编译仅嵌入无密钥模板。
- 模型动作须经本地目录校验。记事本感知按用户开关提供有限摘要，自动陪伴只读，手动写入需用户确认并校验文件版本。

## 验证

从仓库根目录运行 `.\native\check.ps1` 构建并执行离线自测和窗口联调。修改渲染或缓存后可用 `.\native\check.ps1 -Measure -SkipBuild` 单独测量内存。检查会创建隔离目录，避免用真实用户数据测试。短时采样不能证明长时间运行的内存上限。
