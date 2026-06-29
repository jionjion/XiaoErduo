# Agent 编程说明

这个文件用于给后续接手项目的 GPT、Claude 或其他编程 Agent 快速对齐上下文，避免误删关键修复或把架构方向改偏。

## 当前项目定位

本项目是独立的小狗桌宠原型，项目名为 `XiaoErduo`。

当前阶段：

- 不依赖 AgentDesk。
- 不接 AI 后端。
- 先实现桌宠窗口、状态机、图片渲染、分层动画和基础交互。
- 后续如果要接 AgentDesk、WebSocket、本地模型或云端 API，应通过 Adapter 层接入。

## 当前技术栈

```text
Electron
electron-vite
Vue 3
TypeScript
PixiJS v8
```

常用命令：

```bash
npm run dev
npm run typecheck
npm run build
```

最近验证状态：

- `npm run typecheck` 已通过。
- `npm run build` 已通过。

## 关键目录

```text
src/main/
```

Electron 主进程。负责桌宠窗口、托盘、IPC、本地配置、窗口位置保存等桌面能力。

```text
src/preload/
```

安全暴露 `window.petAPI`。Renderer 不应直接访问 Node.js 或 Electron 主进程能力。

```text
src/renderer/src/pet/core/
```

桌宠核心状态机和控制器，例如 `PetState`、`PetAction`、`PetController`。

```text
src/renderer/src/pet/renderers/
```

桌宠渲染实现。当前默认实现是 `LayeredDogRenderer`，`StaticDogRenderer` 保留为整图 fallback 和参考实现。

```text
src/renderer/src/pet/adapters/
```

未来通信适配层。当前是 `MockPetAdapter`，以后可以新增 `AgentDeskPetAdapter`、`WebSocketPetAdapter` 等。

```text
Photo/material/
```

用户整理的小狗整图素材目录。

```text
Photo/layered/
```

当前保留的小狗分层源素材目录。

```text
public/assets/dog/
public/assets/dog/layered/
```

对外公开的素材副本。

```text
src/renderer/src/assets/dog/
src/renderer/src/assets/dog/layered/
```

运行时真正使用的素材目录。渲染器应从这里静态导入图片，让 Vite 生成稳定资源 URL。

## 当前小狗素材结论

当前采用“粗略初始化、观感优先”的分层版本。

正在使用：

```text
src/renderer/src/assets/dog/layered/
```

对应源素材：

```text
Photo/layered/
```

当前 `LayeredDogRenderer.ts` 使用这些部件：

```text
body.png
head.png
left_ear.png
right_ear.png
eyes_open.png
eyes_closed.png
mouth_idle.png
mouth_happy.png
tail.png
shadow.png
```

已放弃并删除：

```text
Photo/layered_v2/
src/renderer/src/assets/dog/layered_v2/
public/assets/dog/layered_v2/
```

原因：

- `layered_v2` 虽然拆得更细，但小狗观感不如上一版。
- 耳朵失去“小耳朵”的角色特点。
- 腮红不需要。
- 独立前脚突兀。
- 尾巴方向和位置不自然。

不要在没有明确需求的情况下重新接入 `layered_v2`。如果以后继续做伪 Live2D，应优先在当前更好看的 `layered` 版本上逐步拆分和修图。

`Photo/generated/` 中可能保留 AI 生成过程图和预览图，仅作为过程记录，不是当前运行时素材。

## 当前渲染状态

当前默认入口：

```text
src/renderer/src/App.vue
```

使用：

```ts
new LayeredDogRenderer(...)
```

当前已经具备：

- Electron 透明桌宠窗口。
- PixiJS 分层小狗渲染。
- 头部轻微跟随鼠标。
- 呼吸起伏。
- 眨眼。
- 嘴型切换。
- 尾巴轻微摇动。
- 耳朵轻微摆动。
- 点击触发 happy/tap 反应。
- 双击打开小输入框。
- Mock Adapter 启动时只发一次欢迎动作，不再定时乱跳状态。
- 托盘和窗口基础能力。

当前顶部状态气泡已移除，不再显示 `Ready`、`Woof!` 之类标签。

## PixiJS / Electron CSP 注意事项

不要删除 `LayeredDogRenderer.ts` 或 `StaticDogRenderer.ts` 里的 PixiJS CSP 修复。

必须保留：

```ts
import 'pixi.js/unsafe-eval'
```

并且在加载纹理前设置：

```ts
loadTextures.config.preferWorkers = false
```

原因：

Electron Renderer 的 `src/renderer/index.html` 使用严格 CSP：

```text
script-src 'self'
```

PixiJS v8 默认会：

- 通过 `blob:` Web Worker 解码图片。
- 使用 eval 生成代码。

在当前 CSP 下，这会导致图片纹理加载失败，最终回退到 `Graphics` 画出来的占位小狗。

典型错误：

```text
Failed to load dog asset
Using fallback dog drawing
Refused to create a worker
unsafe-eval
Cannot read properties of undefined (reading 'width')
```

如果 `npm run dev` 后看到占位狗，而不是真实小狗图片，优先检查这两个修复是否被删。

## 托盘图标注意事项

不要用 SVG 作为托盘图标。

Electron 在 Windows 上的 `nativeImage` 不支持 SVG。

如果用：

```ts
nativeImage.createFromDataURL('data:image/svg+xml,...')
```

会得到一个空图像，托盘区图标显示为空白（右下角看起来“没有图标 / 没有缩略图”）。

当前正确做法：

- 托盘图标是位图 PNG，放在：

```text
resources/icon.png
```

- 在 `src/main/tray/tray.ts` 用运行时路径加载，而不是 `import ... ?asset`：

```ts
function resolveTrayIconPath(): string {
  if (app.isPackaged) {
    return join(process.resourcesPath, 'resources', 'icon.png')
  }
  return join(app.getAppPath(), 'resources', 'icon.png')
}
nativeImage.createFromPath(resolveTrayIconPath())
```

为什么不用 `?asset` 导入：

- `?asset` 在用 `@resources` 别名时只会生成一个指向源 `resources/` 的运行时路径，图标不进 `out/main`。
- 打包成 exe 后代码进入 `app.asar`，`__dirname` 相对路径会失效。
- 改用 `app.isPackaged` + `process.resourcesPath` 同时兼容 dev 和打包，最稳。

dev 模式下 `app.getAppPath()` 是项目根，所以读 `<root>/resources/icon.png`。
打包后 `resources/` 通过 electron-builder 的 `extraResources` 复制到 `process.resourcesPath/resources/`。

如果托盘区图标空白，优先检查是不是又被改回了 SVG。

## 打包成 exe（Portable 免安装）

打包工具是 electron-builder，产物是 Windows Portable 单 exe（免安装、不写注册表）。

命令：

```bash
npm run build:win
```

它会先 `npm run build`（typecheck + electron-vite build 到 `out/`），再用 electron-builder 打包。

产物在：

```text
release/XiaoErduo-<version>-portable.exe
```

关键配置文件：`electron-builder.yml`

- `target: portable` —— 单 exe 免安装。
- `extraResources` 把 `resources/icon.png` 复制进打包产物的 `resources/`，供托盘图标运行时读取。
- `win.icon: resources/icon.ico` —— exe 和窗口的应用图标（256×256 ico）。
- `files` 只打包 `out/**` 和 `package.json`。

图标素材：

- `resources/icon.png` —— 32×32 托盘图标。
- `resources/icon.ico` —— 256×256 应用图标（exe 图标）。

注意：

- 首次打包会下载 Electron / winCodeSign 二进制，需要联网，较慢。
- `release/` 已在 `.gitignore` 里忽略。
- 没有代码签名，Windows SmartScreen 首次运行可能提示“未知发布者”，点“仍要运行”即可。

## 架构边界

请保持这些边界：

- Electron 窗口、托盘、系统能力：放在 `src/main/`。
- 安全桥接 API：放在 `src/preload/`。
- 状态机和行为调度：放在 `src/renderer/src/pet/core/`。
- 图片、Sprite、伪 Live2D 等具体显示方式：放在 `PetRenderer` 实现里。
- 未来 AI、AgentDesk、WebSocket 通信：放在 `PetAdapter` 实现里。

不要把 AgentDesk 相关类型直接写进：

```text
PetController
PetRenderer
LayeredDogRenderer
StaticDogRenderer
```

未来对接 AgentDesk 时，新增 Adapter 即可，不要重写桌宠核心。

## 后续建议

下一步不要急着重新生成全套素材。

更稳的顺序：

1. 保持当前小狗观感。
2. 微调 `LayeredDogRenderer.ts` 里的 `layoutParts()`，让头、耳朵、尾巴的位置更自然。
3. 在当前好看的素材基础上，单独修眼睛、嘴、尾巴，而不是整套重生成。
4. 如果要继续伪 Live2D，优先增加小幅动作参数，不要一次性重做所有部件。
5. 真要做高质量素材，建议用 Photoshop/Firefly 做局部修图和抠图，而不是完全依赖一次性 AI 生成。

需要单独验证但还没做完：

```text
打包后的 file:// 产物
```
