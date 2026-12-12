# 小耳朵 XiaoErduo

Windows x64 原生桌宠。双击 [XiaoErduo.exe](release/native/XiaoErduo.exe) 启动。桌宠用 GDI+ 和 Win32 分层窗口绘制，记事本、专注和设置使用 Windows Forms。构建与运行均无需 Node.js、Electron 或 WebView。

- 单击摸摸，按住拖动，双击聊天。右键打开 [22 个场景和 119 个动作](docs/SCENE_WORK_EXPANSION.md)，也能进入记事本、专注与提醒、设置。
- 用 `Ctrl + Shift + D` 切换显隐，右键托盘图标退出。
- 记事本与桌面设置保存在 `%APPDATA%\XiaoErduo\`。模型配置可选，程序从同级的 `config\model.local.json` 读取。含私人配置的目录请勿外发。

## 构建与验证

Windows x64 需要 .NET Framework 4.8。开发机还需要 PowerShell 5.1 或更高版本和带 Roslyn 的 Visual Studio Build Tools（C# 7.3 或更高版本）。在仓库根目录执行以下命令。

```powershell
.\native\build.ps1
.\native\check.ps1 -SkipBuild
.\native\check.ps1 -Measure -SkipBuild
```

`build.ps1` 默认生成 `release\native\XiaoErduo.exe`。加 `-Private` 可将根目录下的本地模型配置复制到尚无私人配置的目标目录。已有配置会保留。需要分享程序时，用 `-OutputDirectory release\native-clean` 指向新的空目录。

详见 [使用说明与验收报告](docs/NATIVE_WINDOWS.md) 和 [开发说明](AGENT.md)。
