# Agent 编程说明

完整说明优先阅读：

```text
docs/AGENT.md
```

本项目是独立的小狗桌宠原型，当前不接 AgentDesk，也不接 AI 后端。

当前版本结论：

- 技术栈：Electron + electron-vite + Vue 3 + TypeScript + PixiJS v8。
- 默认渲染器：`LayeredDogRenderer`。
- 当前采用“粗略初始化、观感优先”的分层小狗版本。
- 正在使用的分层素材目录：`src/renderer/src/assets/dog/layered/`。
- 源素材目录：`Photo/layered/`、`Photo/material/`。
- 对外公开素材副本：`public/assets/dog/`、`public/assets/dog/layered/`。
- 失败实验 `layered_v2` 已删除，不要再自动接回。
- 不要删除 PixiJS / Electron CSP 修复：`import 'pixi.js/unsafe-eval'` 和 `loadTextures.config.preferWorkers = false`。
- 不要把 AgentDesk 类型直接写进 `PetController` 或 `PetRenderer`；未来通信通过 Adapter 接入。

常用命令：

```bash
npm run dev
npm run typecheck
npm run build
```
