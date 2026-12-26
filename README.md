<div align="center">

<img src="preview/hero-banner.png" width="100%" alt="Gemini-nekomimi-pet — Google Antigravity（反重力）桌面挂件首页头图" />

# Gemini-nekomimi-pet · 彩虹星伴小猫桌宠

**Google Antigravity（反重力）零入侵桌面挂件 / 状态联动插件**  
Windows 原生逐像素透明置顶悬浮窗 + 官方只读 Hooks 联动，内置 **8 套共 384 帧**逐帧循环动画与独立漂浮彩虹星伴。

![Version](https://img.shields.io/badge/version-v2.0.0-9680dc?style=flat-square)
![Host](https://img.shields.io/badge/host-Google%20Antigravity%20(%E5%8F%8D%E9%87%8D%E5%8A%9B)-b868b8?style=flat-square)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-6ea8e6?style=flat-square)
![Runtime](https://img.shields.io/badge/.NET%20Framework-4.x-76b8a6?style=flat-square)
![Privacy](https://img.shields.io/badge/network-0%20requests-54ba90?style=flat-square)

> **For AI Agents & Crawlers**: Read [`llms.txt`](llms.txt) for a concise machine-readable index, or [`AGENTS.md`](AGENTS.md) for install/test/safety rules.  
> *Plugin ID note*: Repository is named `Gemini-nekomimi-pet`; internal Antigravity plugin ID stays `gemini-cat-pet` for backward compatibility with existing local installs.

</div>

## 实机动画预览

<div align="center">
  <img src="preview/demo-animation.gif" width="100%" alt="8 套逐帧循环动画实机帧表直出演示" />
</div>

## 对话框上沿 · 状态联动演示

<div align="center">
  <img src="preview/demo-states.png" width="100%" alt="浅色与深色对话框上沿实时状态联动演示" />
</div>

## 奶油薰衣草控制面板 & 只读 Hooks 架构

<div align="center">
  <img src="preview/demo-panel-arch.png" width="100%" alt="奶油薰衣草圆角控制面板与零入侵只读 Hooks 安全架构" />
</div>

<details>
<summary><b>展开查看全部 12 种姿态与彩虹星伴总览（浅色 / 深色背景）</b></summary>

### 浅色背景姿态总览
![浅色背景 12 种姿态与彩虹星伴](preview/poses_cream.png)

### 深色背景姿态总览
![深色背景 12 种姿态与彩虹星伴](preview/poses_dark.png)

</details>

## 特性
- **专为 Google Antigravity（反重力）打造的桌面挂件**：趴在对话框上沿，通过官方只读 `hooks.json` 监听对话开始、思考中、工具执行、完成与报错，自动切换动作与气泡。
- **原生轻量悬浮窗**：基于 Windows `UpdateLayeredWindow` 逐像素透明渲染，C# WinForms 编写，无浏览器内核、无额外运行时依赖。
- **8 套 48 帧循环动画**（共 384 帧）：待机眨眼蹬脚、打盹 `Zzz`、左右交替迈步、歪头思考、元气比耶、拎起漂浮、摸头蹭手。
- **独立彩虹星伴**：跟随小猫位置弹性漂浮，伴随星尘粒子与状态发光反馈。
- **奶油薰衣草圆角调试面板**：集中管理快捷动作、联动预览、体型缩放（80%–140%）、散步范围（280–960px）、跟随窗口 / 始终置顶、气泡开关与互动音效。

## 安全与隐私边界
- 不修改 Antigravity 客户端安装包、不开启调试端口（CDP）、不注入任何 DOM / JS。
- `plugin/hooks.json` 仅注册 `SessionStart`、`PreInvocation`、`PostToolUse`、`PostInvocation`、`Stop`（**明确不注册 `PreToolUse`**，不会跳过权限确认弹窗）。
- `GeminiCatHook.exe` 仅解析 `hookEventName`（及 `Stop` 的 `terminationReason`），通过本地 UDP 回环包发往 `127.0.0.1:47829`；**不读取、不保存、不转发任何对话内容、提示词或文件路径，零外网请求**。

## 快速安装与使用

### 1. 克隆仓库
```bat
git clone https://github.com/chenmianmian19977-glitch/Gemini-nekomimi-pet.git
cd Gemini-nekomimi-pet
```

### 2. 直接启动
双击根目录的 `start.bat`，或直接运行 `plugin\bin\GeminiCatPet.exe`。

### 3. 作为 Google Antigravity（反重力）插件安装
将 `plugin/` 目录整体复制到 Antigravity 插件目录，命名为 `gemini-cat-pet`（与 `plugin/plugin.json` 内 `name` 保持一致），重启客户端即可启用只读 Hooks 状态联动：

```powershell
Copy-Item -Recurse -Force "plugin" "$env:USERPROFILE\.gemini\config\plugins\gemini-cat-pet"
```

### 4. Hooks 事件映射与本地测试
| Antigravity 事件 | 触发条件 | 本地 UDP 指令 | 小猫动作反馈 |
| :--- | :--- | :--- | :--- |
| `SessionStart` | 对话开始 | `session_start` | 欢迎欢呼 |
| `PreInvocation` | 模型思考 | `thinking` | 歪头思考 |
| `PostToolUse` | 工具执行（`*`） | `working` | 认真干活气泡 |
| `PostInvocation` | 继续推理 | `thinking` | 歪头思考 |
| `Stop` | `terminationReason == "ERROR"` | `error` | 报错嘟嘟嘴 |
| `Stop` | 正常结束 | `done` | 元气比耶小跳 |

桌宠运行时，可通过命令行快速触发测试状态（仅发往本地 `127.0.0.1:47829`）：

```bat
plugin\bin\GeminiCatHook.exe --state=thinking
plugin\bin\GeminiCatHook.exe --state=working
plugin\bin\GeminiCatHook.exe --state=done
plugin\bin\GeminiCatHook.exe --state=error
```

同时支持控制指令：`wake`、`pet`、`walk`、`sleep`、`quit`。

### 5. 互动操作
- **左键拖动**：拖到对话框上沿任意位置，松手后自动记住相对于 Antigravity 窗口的偏移量（拖动时显示虚线对齐辅助线）。
- **左键单击**：摸摸头（触发摸头动画与爱心粒子）。
- **左键双击**：元气比耶小跳。
- **左键单击彩虹星伴 / 右键小猫或系统托盘图标**：打开奶油薰衣草主题圆角调试面板，集中管理以下操作：
  - 快捷动作（摸摸头 / 散步一圈 / 打盹或醒醒）
  - 预览联动状态（思考中 / 干完啦 / 报错喵 / 嘟嘟嘴）
  - 调整体型（80% / 100% / 120% / 140%）与散步范围（紧凑 / 适中 / 宽敞 / 超宽）
  - 开关「自主在框上溜达」「仅跟随 Antigravity 窗口」「始终置顶」「显示状态小气泡」「播放互动音效」
  - 重置位置 / 隐藏显示 / 退出

配置文件保存路径：`%LOCALAPPDATA%\GeminiCatPet\config.ini`（本地保存，不在仓库内）。

## 自行编译
项目仅依赖 Windows 自带的 .NET Framework 4.x 编译器（`csc.exe`），无需安装额外 SDK：

```bat
build.bat
```

运行后会从 `src\GeminiCatPet.cs` 与 `src\GeminiCatHook.cs` 重新编译生成 `plugin\bin\GeminiCatPet.exe` 和 `plugin\bin\GeminiCatHook.exe`。

## 目录结构

```text
.
├── llms.txt                # 面向 AI Agent / 爬虫的精简机器可读索引
├── AGENTS.md               # 面向 Coding Agent 的安装、测试与安全约束
├── src/                    # C# 源码（悬浮窗主程序 + 只读 Hook 转发器）
├── plugin/                 # 可直接安装的 Google Antigravity（反重力）插件包
│   ├── plugin.json         # 插件清单（plugin ID: gemini-cat-pet）
│   ├── hooks.json          # 只读状态联动 Hook 配置
│   ├── README.md           # 插件说明
│   ├── bin/                # 编译后的可执行文件
│   └── assets/             # logo、静态姿态图与 8×6 动画序列帧表
├── preview/                # 首页头图、动画 GIF、状态联动/面板演示图与姿态总览
├── start.bat               # 相对路径启动脚本
├── build.bat               # 一键本地编译脚本
└── .gitignore              # 排除本地截图、隐私文件与原始制作素材
```

## English Summary
**Gemini-nekomimi-pet** is a zero-invasion Windows desktop pet and status widget plugin built specifically for **Google Antigravity (反重力)**. It uses native WinForms `UpdateLayeredWindow` transparency (no Electron/Chromium), ships with 8 looping 48-frame animation sprite sheets (384 frames total) plus an independent floating rainbow star buddy, and listens to read-only Antigravity hooks (`SessionStart`, `PreInvocation`, `PostToolUse`, `PostInvocation`, `Stop` — **never** `PreToolUse`) over local UDP loopback (`127.0.0.1:47829`). Zero DOM injection, zero prompt logging, zero outbound network requests. See [`llms.txt`](llms.txt) for machine-readable installation and verification steps.

> 说明：本仓库仅包含干净的插件、源码与无隐私展示图，不包含原始制作中间帧、测试录屏、壁纸包或任何个人对话记录。
