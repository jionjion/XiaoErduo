# Agent 编程说明

这个文件用于给后续接手项目的 GPT、Claude 或其他编程 Agent 快速对齐上下文，避免误删关键修复或把架构方向改偏。

## 当前项目定位

本项目是独立的小狗桌宠原型，项目名为 `XiaoErduo`。

当前阶段：

- 不依赖 AgentDesk。
- 不接 AI 后端。
- 先实现桌宠窗口、状态机、图片渲染和基础交互。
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

桌宠渲染实现。当前默认实现是 `LayeredDogRenderer`，`StaticDogRenderer` 保留为整图 fallback。

```text
src/renderer/src/pet/adapters/
```

未来通信适配层。当前是 `MockPetAdapter`，以后可以新增 `AgentDeskPetAdapter`、`WebSocketPetAdapter` 等。

```text
Photo/material/
```

源素材目录。用户整理好的小狗图片素材放这里。

```text
public/assets/dog/
```

对外公开的素材副本。

```text
src/renderer/src/assets/dog/
```

运行时真正使用的素材目录。`StaticDogRenderer.ts` 会从这里静态导入图片，让 Vite 生成稳定的资源 URL。

```text
src/renderer/src/assets/dog/layered/
```

分层小狗运行时素材目录。`LayeredDogRenderer.ts` 从这里静态导入部件图片。

## 小狗图片命名

核心状态图：

```text
idle.png
happy.png
sleepy.png
thinking.png
working.png
error.png
```

备用动作图：

```text
wave.png
touch.png
jump.png
run.png
play.png
play_bow.png
bone.png
shy.png
yawn_sleepy.png
```

如果替换图片，请保持文件名稳定，并同步更新两个目录：

```text
public/assets/dog/
src/renderer/src/assets/dog/
```

注意：应用实际运行时通过 `src/renderer/src/assets/dog/` 静态导入图片，不是直接从 `public` 动态猜路径。

## PixiJS / Electron CSP 注意事项

不要删除 [StaticDogRenderer.ts](../src/renderer/src/pet/renderers/StaticDogRenderer.ts) 里的 PixiJS CSP 修复。

必须保留：

```ts
import 'pixi.js/unsafe-eval'
```

并且在加载纹理前设置：

```ts
loadTextures.config.preferWorkers = false
```

原因：

Electron Renderer 的 [index.html](../src/renderer/index.html) 使用了严格 CSP：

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

如果 `npm run dev` 后看到占位狗，而不是真实小狗图片，优先检查这个修复是否被删掉。

## 架构边界

请保持这些边界：

- Electron 窗口、托盘、系统能力：放在 `src/main/`。
- 安全桥接 API：放在 `src/preload/`。
- 状态机和行为调度：放在 `src/renderer/src/pet/core/`。
- 图片、Sprite、Live2D 等具体显示方式：放在 `PetRenderer` 实现里。
- 未来 AI、AgentDesk、WebSocket 通信：放在 `PetAdapter` 实现里。

不要把 AgentDesk 相关类型直接写进：

```text
PetController
PetRenderer
StaticDogRenderer
```

未来对接 AgentDesk 时，新增 Adapter 即可，不要重写桌宠核心。

## 当前状态

当前已经具备：

- Electron 透明桌宠窗口。
- PixiJS 小狗图片渲染。
- `LayeredDogRenderer` 分层渲染：眨眼、尾巴摇、耳朵摆动、头部轻微跟随鼠标、点击反应。
- 小狗状态机。
- 动作图片系统：`PetAction` 会临时覆盖状态图，结束后恢复当前 `PetState`。
- 点击触发 happy/tap 反应。
- 双击打开小输入框。
- Mock Adapter 启动时只发一次欢迎动作，不再定时乱跳状态。
- 托盘和窗口基础能力。

当前已验证：

```text
npm run typecheck
npm run build
```

需要后续单独验证：

```text
打包后的 file:// 产物
```
