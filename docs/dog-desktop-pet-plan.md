# 小狗桌宠项目计划

## 目标

先独立实现一个小狗桌宠，不依赖 AgentDesk。第一版重点是能稳定运行、可交互、后续容易接入 AgentDesk 或其他 AI 服务。

核心原则：

- 先做桌宠本体，不先做复杂 AI。
- 先做状态机，不绑定某一种动画技术。
- 先做一张图能跑，再逐步升级到多姿态图、少量核心序列帧、Live2D。
- 第一版不追求真连续帧，优先使用“姿态图 + 程序动效”降低素材成本。
- 通信层只预留接口，不一开始接 AgentDesk。

## 当前计划：低成本素材路线

桌宠第一版不做完整 AI 动画流水线，也不为每个动作生成连续帧。核心路线是：

```text
固定角色形象 + 少量动作姿态图 + 程序控制状态切换和动效
```

第一阶段先准备一套白底或透明底动作姿态图，从动作表里切出独立 PNG。每张图表达一个状态或动作，程序负责让它“活起来”。

优先素材：

```text
idle.png       坐着 / 待机
walk_01.png    走路姿态 1
walk_02.png    走路姿态 2
sleep.png      趴着睡觉
happy.png      开心
touch.png      点击撒娇
drag.png       被拖拽
angry.png      生气
bored.png      发呆 / 无聊
```

程序动效优先实现：

- 待机时上下浮动 2px 到 4px，模拟呼吸。
- 待机时轻微缩放，避免完全静止。
- 偶尔切换眨眼图或用遮罩做眨眼。
- 点击时短暂缩放、弹跳或轻微摇晃。
- 拖拽时切换 `drag.png`，并让身体按拖拽方向倾斜。
- 睡觉时使用 `sleep.png`，叠加 Zzz 飘字。
- 鼠标靠近时切换 `happy.png` 或触发小幅动作。

暂时不做：

```text
ComfyUI 完整动画流
ToonCrafter / Kling 图生视频
每个动作都补帧
每个状态都做连续帧
```

真正需要连续帧的动作后移，只保留给少数核心动作：

```text
walk
run
jump
touch
```

## 推荐技术栈

第一版建议使用：

```text
Electron + Vite + TypeScript + Vue 3 + PixiJS
```

职责划分：

```text
Electron Main
  透明窗口、置顶、托盘、拖拽、快捷键、本地配置

Renderer
  Vue UI、气泡、输入框、设置面板

Pet Core
  小狗状态机、动作调度、事件分发

Pet Renderer
  小狗渲染实现，第一版用 PNG，后续可替换为 Sprite / Live2D

Adapter
  通信适配层，第一版用本地 mock，后续接 WebSocket / AgentDesk
```

## 不推翻架构的关键

从第一天开始就把动画实现隔离在 `PetRenderer` 后面。

```ts
export type PetState =
  | "idle"
  | "happy"
  | "sleepy"
  | "thinking"
  | "working"
  | "error"

export type PetAction =
  | "tap"
  | "jump"
  | "wave"
  | "play"
  | "playBow"
  | "sleep"
  | "run"
  | "bone"
  | "shy"

export interface PetRenderer {
  load(): Promise<void>
  setState(state: PetState): void
  playAction(action: PetAction): void
  destroy(): void
}
```

第一版可以实现：

```text
StaticDogRenderer
```

后续逐步替换：

```text
SpriteDogRenderer
Live2DDogRenderer
SpineDogRenderer
```

只要外部调用 `setState()` 和 `playAction()`，动画技术怎么变都不会影响桌宠主逻辑。

## 阶段 0：项目初始化

目标：搭好最小工程。

任务：

- 初始化 Electron + Vite + TypeScript 项目。
- 选择 Vue 3 作为 Renderer UI。
- 引入 PixiJS。
- 建立基础目录结构。
- 配置开发启动脚本。

建议目录：

```text
src/
  main/
    index.ts
    window/
      petWindow.ts
    tray/
      tray.ts
    config/
      store.ts
  preload/
    index.ts
  renderer/
    main.ts
    App.vue
    pet/
      core/
        petState.ts
        petController.ts
      renderers/
        PetRenderer.ts
        StaticDogRenderer.ts
      adapters/
        PetAdapter.ts
        MockPetAdapter.ts
    assets/
      dog/
```

验收标准：

- 能运行开发环境。
- 能打开一个 Electron 窗口。
- 工程有明确的 main / preload / renderer 分层。

## 阶段 1：透明桌宠窗口

目标：桌面上出现一个独立小狗窗口。

任务：

- 创建透明、无边框、置顶窗口。
- 设置窗口尺寸，例如 `240x240`。
- 隐藏默认菜单。
- 支持拖拽移动。
- 支持保存和恢复窗口位置。
- 支持右键菜单：隐藏、退出、设置。
- 支持托盘图标恢复窗口。

验收标准：

- 小狗窗口没有系统边框。
- 背景透明。
- 可以拖动。
- 重启后位置保持。
- 隐藏后可以从托盘恢复。

## 阶段 2：静态小狗渲染

目标：用一张小狗 PNG 跑通桌宠渲染。

任务：

- 准备一张透明背景小狗 PNG。
- 使用 PixiJS 渲染图片。
- 实现 idle 呼吸动画：轻微上下浮动和缩放。
- 实现点击反馈：弹跳或轻微摇晃。
- 实现气泡文字：短句提示当前状态。

第一版需要的素材：

```text
src/renderer/assets/dog/idle.png
```

验收标准：

- 小狗能显示在透明窗口里。
- 小狗有轻微待机动画。
- 点击小狗有反馈。
- 气泡不会遮挡小狗主体。

## 阶段 3：状态机

目标：小狗有明确状态，而不是散落的动画判断。

任务：

- 定义 `PetState`。
- 建立 `PetController`。
- 状态变化只通过 `setState()`。
- 动作触发只通过 `playAction()`。
- 加入状态自动回落，例如 `happy` 3 秒后回到 `idle`。

基础状态：

```text
idle      空闲
happy     开心
sleepy    困
thinking  思考中
working   工作中
error     出错
```

验收标准：

- 状态变化可预测。
- 点击小狗能触发 `happy` 或 `tap`。
- 临时状态结束后能自动回到 `idle`。

## 阶段 4：多姿态图片

目标：不做复杂连续帧，也能明显表达不同情绪和动作。

任务：

- 从动作姿态表里切出独立 PNG。
- 增加多张状态图和动作图。
- `StaticDogRenderer.setState()` 根据状态换图。
- `StaticDogRenderer.playAction()` 根据动作临时换图。
- 每个状态保留轻微代码动画，例如呼吸、浮动、缩放、倾斜。
- 没有透明底素材时，先允许白底素材跑通流程，后续再统一抠透明。

建议素材：

```text
idle.png
happy.png
sleepy.png
thinking.png
working.png
error.png
touch.png
jump.png
wave.png
run.png
play.png
play_bow.png
bone.png
shy.png
yawn_sleepy.png
```

验收标准：

- 不同状态有不同视觉表现。
- 没有素材的状态能回退到 `idle.png`。
- 图片切换不闪烁。
- 即使只有单张姿态图，也能通过程序动效表现“活着”的感觉。

## 阶段 5：本地交互

目标：桌宠开始有实用交互，但仍不接 AI。

任务：

- 单击：触发小狗反应。
- 双击：打开迷你输入框或设置面板。
- 右键：打开菜单。
- 快捷键：显示 / 隐藏桌宠。
- 低打扰模式：降低置顶干扰或隐藏气泡。

验收标准：

- 常用操作不需要打开开发工具。
- 桌宠不会频繁遮挡用户工作。
- 所有主动提示都可以关闭或降低打扰。

## 阶段 6：通信适配层

目标：提前留好未来对接入口，但不绑定 AgentDesk。

任务：

- 定义 `PetAdapter`。
- 第一版实现 `MockPetAdapter`。
- 后续实现 `WebSocketPetAdapter`。
- 所有外部事件都转成统一 `PetEvent`。

建议协议：

```ts
export type PetEvent =
  | { type: "pet.state"; state: PetState }
  | { type: "pet.action"; action: PetAction }
  | { type: "message"; text: string }
  | { type: "task.started"; title?: string }
  | { type: "task.completed"; title?: string }
  | { type: "task.failed"; reason?: string }

export interface PetAdapter {
  connect(): Promise<void>
  disconnect(): void
  onEvent(handler: (event: PetEvent) => void): void
  sendMessage(text: string): Promise<void>
}
```

验收标准：

- 没有后端时，mock 事件也能驱动小狗状态变化。
- 以后接 AgentDesk 时，只新增 Adapter，不改 Pet Core。

## 阶段 7：序列帧动画

目标：只为少数核心动作从“换图”升级到真正动画。

任务：

- 为高频、最需要运动感的动作生成序列帧。
- 实现 `SpriteDogRenderer`。
- 优先支持 walk、run、jump、touch。
- 后续把序列帧合成 sprite sheet。
- 保留 `StaticDogRenderer`，低成本素材仍可继续运行。

建议顺序：

```text
walk: 4-6 帧
run: 4-6 帧
jump: 3-6 帧
touch: 3 帧
drag: 2 帧
```

验收标准：

- 可以在不改 Pet Core 的情况下切换到 `SpriteDogRenderer`。
- 序列帧播放流畅。
- CPU/GPU 占用可接受。
- 未制作序列帧的动作继续使用姿态图和程序动效。

## 阶段 8：AI 或 AgentDesk 对接

目标：桌宠开始接入外部智能体。

可选路线：

```text
路线 A：接 AgentDesk WebSocket / SSE
路线 B：接本地 LLM 服务
路线 C：接云端 API
```

优先接入的能力：

- 收到任务开始事件，切换到 `thinking` 或 `working`。
- 收到输出片段，显示短气泡。
- 收到任务完成，切换到 `happy`。
- 收到错误，切换到 `error`。
- 从桌宠输入一句话，发送给外部服务。

验收标准：

- 对接逻辑只存在于 Adapter。
- Pet Core 不依赖 AgentDesk 类型。
- 断线后桌宠仍可本地运行。

## 阶段 9：Live2D 或更高级动画

目标：在基础体验稳定后，再升级表现力。

任务：

- 评估 Live2D 模型来源和授权。
- 实现 `Live2DDogRenderer`。
- 将 `PetState` 映射到 expression。
- 将 `PetAction` 映射到 motion。
- 保留 `StaticDogRenderer` 作为低配 fallback。

验收标准：

- Live2D 只是一个 Renderer 实现。
- 没有 Live2D 资源时，桌宠仍能用 PNG 模式运行。
- 不影响通信层和状态机。

## 素材策略

第一版最低只需要：

```text
idle.png
```

推荐逐步增加：

```text
walk_01.png
walk_02.png
happy.png
sleep.png
touch.png
drag.png
thinking.png
working.png
error.png
angry.png
bored.png
```

AI 可以辅助：

- 生成同一角色的动作姿态表。
- 生成白底或透明底小狗图。
- 生成同一角色的不同表情和动作姿态。
- 后期只为 walk、run、jump、touch 生成简单序列帧草稿。
- 生成气泡文案。

需要注意：

- 先保持角色一致性，不追求复杂动作。
- 图片尺寸统一，例如 `512x512`。
- 优先透明背景；如果暂时只有白底，可以先接入程序，后续统一抠透明。
- 文件名使用英文小写，方便代码引用。
- 每张姿态图尽量让角色大小、朝向、画风一致，避免切换时跳动明显。

素材制作流程：

1. 继续生成“小耳朵”动作姿态表。
2. 从动作表里切出独立 PNG。
3. 先用白底或透明底接入程序。
4. 稳定后统一抠透明、裁边、对齐锚点。
5. 再挑 2 到 3 个核心动作做连续帧。

## 第一轮最小可交付版本

建议第一轮只做这些：

```text
Electron 透明置顶窗口
一张小狗 PNG
PixiJS 渲染
待机呼吸动画
点击弹跳
右键菜单
托盘恢复
位置保存
PetRenderer 接口
MockPetAdapter
```

暂时不做：

```text
AgentDesk 对接
Live2D
语音
复杂走路连续帧
完整 AI 视频生成流
复杂聊天窗口
数据库
用户系统
```

## 后续执行顺序

1. 初始化 Electron 工程。
2. 建立目录结构和 Renderer 接口。
3. 创建透明桌宠窗口。
4. 加载一张小狗图片。
5. 实现 idle 呼吸动画。
6. 实现点击反馈。
7. 加状态机。
8. 继续生成“小耳朵”动作姿态表。
9. 切出独立 PNG，接入多姿态图片。
10. 用程序动效实现呼吸、点击、拖拽、睡觉、Zzz。
11. 加 mock 通信事件。
12. 再挑 walk、run、jump、touch 做少量连续帧。
13. 再评估是否对接 AgentDesk。
