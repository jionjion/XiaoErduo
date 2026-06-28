# Agent 编程说明

完整说明请优先阅读：

```text
docs/AGENT.md
```

本项目是独立的小狗桌宠原型，当前不接 AgentDesk，也不接 AI 后端。

关键约束：

- 技术栈：Electron + electron-vite + Vue 3 + TypeScript + PixiJS v8。
- 小狗运行时图片从 `src/renderer/src/assets/dog/` 静态导入。
- 素材源文件在 `Photo/material/`。
- 对外公开素材副本在 `public/assets/dog/`。
- 不要删除 `StaticDogRenderer.ts` 里的 PixiJS / Electron CSP 修复。
- 不要把 AgentDesk 类型直接写进 `PetController` 或 `PetRenderer`。

常用命令：

```bash
npm run dev
npm run typecheck
npm run build
```
