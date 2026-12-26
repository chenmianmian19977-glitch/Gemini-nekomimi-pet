# Gemini 彩虹星伴小猫桌宠 (`gemini-cat-pet`)

零入侵的 Antigravity 桌宠插件：Windows 原生逐像素透明悬浮窗 + 官方只读 `hooks.json` 状态联动。

## 安全边界
- 不修改 Antigravity 安装包、不开启调试端口（CDP）、不注入 DOM/JS。
- Hooks 仅监听 `SessionStart` / `PreInvocation` / `PostToolUse` / `PostInvocation` / `Stop`（**不注册 `PreToolUse`**，不会跳过你的权限确认弹窗）。
- `GeminiCatHook.exe` 仅提取事件类型名，以本地 UDP 回环包发给 `127.0.0.1:47829`，不读取、不保存、不转发任何对话内容或文件路径，无外网请求。

## 使用方法
- 双击 `bin\GeminiCatPet.exe` 启动小猫（或在聊天里让我帮你启动）。
- **左键拖动**：将小猫拖到对话框上沿任意位置，松手后自动记住相对于 Antigravity 窗口的位置（拖动时会出现虚线对齐辅助线）。
- **左键单击**：摸摸头（出现摸头小手与爱心）。
- **左键双击**：触发比耶欢呼小跳。
- **右键小猫 / 系统托盘图标**：调整体型（80%–140%）、散步范围、自主溜达、跟随窗口 / 始终置顶、小气泡开关、预览联动动画、重置位置或退出。
- **配置保存路径**：`%LOCALAPPDATA%\GeminiCatPet\config.ini`
