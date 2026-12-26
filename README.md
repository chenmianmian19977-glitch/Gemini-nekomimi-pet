<div align="center">

<img src="preview/hero-banner.png" width="100%" alt="Gemini 彩虹星伴小猫桌宠 — 首页头图" />

# Gemini 彩虹星伴小猫桌宠 (`gemini-cat-pet`)

零入侵的 Windows 桌面宠物 / Antigravity 状态联动挂饰。  
原生逐像素透明置顶悬浮窗 + 官方只读 Hooks 联动，内置 **8 套共 384 帧**逐帧循环动画与独立漂浮彩虹星伴。

![Version](https://img.shields.io/badge/version-v2.0.0-9680dc?style=flat-square)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-6ea8e6?style=flat-square)
![Runtime](https://img.shields.io/badge/.NET%20Framework-4.x-76b8a6?style=flat-square)
![Privacy](https://img.shields.io/badge/network-0%20requests-54ba90?style=flat-square)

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
- **原生轻量悬浮窗**：基于 Windows `UpdateLayeredWindow` 逐像素透明渲染，C# WinForms 编写，无浏览器内核、无额外运行时依赖。
- **8 套 48 帧循环动画**（共 384 帧）：待机眨眼蹬脚、打盹 `Zzz`、左右交替迈步、歪头思考、元气比耶、拎起漂浮、摸头蹭手。
- **独立彩虹星伴**：跟随小猫位置弹性漂浮，伴随星尘粒子与状态发光反馈。
- **Antigravity 状态联动**：通过官方只读 `hooks.json` 监听对话开始、思考中、工具执行、完成与报错，自动切换姿势与气泡。
- **奶油薰衣草圆角调试面板**：集中管理快捷动作、联动预览、体型缩放（80%–140%）、散步范围（280–960px）、跟随窗口 / 始终置顶、气泡开关与互动音效。

## 安全与隐私边界
- 不修改 Antigravity 客户端安装包、不开启调试端口（CDP）、不注入任何 DOM / JS。
- `plugin/hooks.json` 仅注册 `SessionStart`、`PreInvocation`、`PostToolUse`、`PostInvocation`、`Stop`（**不注册 `PreToolUse`**，不会跳过权限确认弹窗）。
- `GeminiCatHook.exe` 仅解析 `hookEventName`（及 `Stop` 的 `terminationReason`），通过本地 UDP 回环包发往 `127.0.0.1:47829`；**不读取、不保存、不转发任何对话内容、提示词或文件路径，无外网请求**。

## 使用方法

### 1. 直接启动
双击仓库根目录的 `start.bat`，或直接运行 `plugin\bin\GeminiCatPet.exe`。

### 2. 作为 Antigravity 插件安装
将 `plugin/` 目录整体复制（或安装）到你的 Antigravity 插件目录，命名为 `gemini-cat-pet`，重启客户端后即可启用只读 Hooks 状态联动。

### 3. 互动操作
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
├── src/                    # C# 源码（悬浮窗主程序 + 只读 Hook 转发器）
├── plugin/                 # 可直接使用的 Antigravity 插件包
│   ├── plugin.json         # 插件清单
│   ├── hooks.json          # 只读状态联动 Hook 配置
│   ├── README.md           # 插件说明
│   ├── bin/                # 编译后的可执行文件
│   └── assets/             # logo、静态姿态图与 8×6 动画序列帧表
├── preview/                # 首页头图、动画 GIF、状态联动/面板演示图与姿态总览
├── start.bat               # 相对路径启动脚本
├── build.bat               # 一键本地编译脚本
└── .gitignore              # 排除本地截图、隐私文件与原始制作素材
```

> 说明：本仓库仅包含干净的插件、源码与无隐私展示图，不包含原始制作中间帧、测试录屏、壁纸包或任何个人对话记录。
