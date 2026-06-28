# 项目架构

## 当前目标

这是一个独立小狗桌宠工程。当前阶段只实现桌宠基础架构，不接 AgentDesk，不接 AI 服务。

## 技术栈

```text
Electron
Vite
TypeScript
Vue 3
PixiJS
```

## 目录结构

```text
.
├─ public/
│  └─ assets/
│     └─ dog/                 # 小狗图片素材，先放 idle.png
├─ src/
│  ├─ main/                   # Electron 主进程
│  │  ├─ config/
│  │  │  └─ store.ts          # 本地配置，保存窗口位置等
│  │  ├─ ipc/
│  │  │  └─ petIpc.ts         # Renderer 与主进程通信
│  │  ├─ tray/
│  │  │  └─ tray.ts           # 系统托盘
│  │  ├─ window/
│  │  │  └─ petWindow.ts      # 透明置顶桌宠窗口
│  │  └─ index.ts             # 主进程入口
│  ├─ preload/
│  │  ├─ index.ts             # 安全暴露 petAPI
│  │  └─ index.d.ts
│  ├─ renderer/
│  │  ├─ index.html
│  │  └─ src/
│  │     ├─ App.vue           # 桌宠界面入口
│  │     ├─ main.ts
│  │     ├─ pet/
│  │     │  ├─ adapters/      # 未来对接 AgentDesk / AI 的位置
│  │     │  ├─ core/          # 状态机与控制器
│  │     │  └─ renderers/     # 小狗渲染实现
│  │     └─ styles/
│  └─ shared/
│     └─ petApi.ts            # main/preload/renderer 共享类型
├─ docs/
│  ├─ dog-desktop-pet-plan.md
│  └─ project-architecture.md
├─ electron.vite.config.ts
├─ package.json
├─ tsconfig.node.json
└─ tsconfig.web.json
```

## 分层说明

### Electron Main

负责桌面能力：

- 创建透明、无边框、置顶窗口。
- 系统托盘。
- 窗口显示、隐藏、退出。
- 拖拽窗口。
- 保存和恢复窗口位置。

### Preload

只暴露受控 API：

```ts
window.petAPI.window.show()
window.petAPI.window.hide()
window.petAPI.window.startDrag()
window.petAPI.window.stopDrag()
```

Renderer 不直接使用 Node.js 或 Electron 主进程能力。

### Pet Core

桌宠核心逻辑：

- `PetState`
- `PetAction`
- `PetController`
- 状态自动回落
- 外部事件转成状态变化

这层不关心小狗是 PNG、序列帧还是 Live2D。

### Pet Renderer

小狗怎么显示由 Renderer 决定。

当前实现：

```text
LayeredDogRenderer
```

后续可新增：

```text
SpriteDogRenderer
Live2DDogRenderer
```

只要继续实现同一个 `PetRenderer` 接口，就不用推翻主架构。

`StaticDogRenderer` 仍保留为整图 fallback；当前 `App.vue` 默认使用 `LayeredDogRenderer`。

当前动作系统规则：

```text
PetState   长期状态，例如 idle / happy / sleepy / thinking / working / error
PetAction  短暂动作，例如 tap / jump / wave / play / run
```

`setState()` 只更新长期状态图。`playAction()` 临时切到动作图，动作计时结束后自动恢复到最新状态图。

`LayeredDogRenderer` 使用分层 PNG 拼装小狗，并提供眨眼、尾巴摇、耳朵摆动、头部轻微跟随鼠标、点击反应等伪 Live2D 行为。

### Adapter

外部通信适配层。

当前实现：

```text
MockPetAdapter
```

后续可新增：

```text
WebSocketPetAdapter
AgentDeskPetAdapter
LocalLLMPetAdapter
```

Pet Core 只处理统一的 `PetEvent`，不直接依赖 AgentDesk。

## 当前运行方式

安装依赖：

```bash
npm install
```

开发运行：

```bash
npm run dev
```

类型检查：

```bash
npm run typecheck
```

构建：

```bash
npm run build
```

## 图片放置位置

第一版只需要：

```text
public/assets/dog/idle.png
```

后续可以加：

```text
public/assets/dog/happy.png
public/assets/dog/sleepy.png
public/assets/dog/thinking.png
public/assets/dog/working.png
public/assets/dog/error.png
```

如果没有图片，当前项目会显示一个 PixiJS 画出来的占位小狗，不影响开发。

## 已完成能力

- Electron 工程骨架。
- 透明、无边框、置顶桌宠窗口。
- 系统托盘。
- 自定义拖拽。
- 窗口位置保存。
- Vue Renderer。
- PixiJS 静态小狗渲染器。
- PNG 缺失时的 fallback 小狗。
- `PetRenderer` 接口。
- `PetController` 状态机。
- `MockPetAdapter` 通信占位层。
- 快速输入框占位交互。
