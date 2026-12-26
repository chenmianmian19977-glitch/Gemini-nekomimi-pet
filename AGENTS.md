# AGENTS.md

Instructions for AI agents inspecting, installing, or modifying **Gemini-nekomimi-pet** — a zero-invasion desktop pet / status widget plugin for **Google Antigravity（反重力）**.

## Repository Identity
- **Repo name**: `Gemini-nekomimi-pet`
- **Antigravity plugin ID**: `gemini-cat-pet` (defined in `plugin/plugin.json` and `plugin/hooks.json`; keep unchanged to avoid breaking existing installs at `%USERPROFILE%\.gemini\config\plugins\gemini-cat-pet`).
- **Platform**: Windows 10/11, C# WinForms compiled with built-in .NET Framework 4.x `csc.exe`.
- **Machine-readable index**: see `llms.txt` at repo root.

## Common Commands
- **Run pet**: `start.bat` (or `plugin\bin\GeminiCatPet.exe`)
- **Rebuild binaries**: `build.bat` (compiles `src\GeminiCatPet.cs` and `src\GeminiCatHook.cs` into `plugin\bin\`)
- **Trigger test state over local UDP (`127.0.0.1:47829`)**: `plugin\bin\GeminiCatHook.exe --state=<session_start|thinking|working|done|error|wake|pet|walk|sleep|quit>`

## Hard Safety Rules (Do Not Violate)
1. **Never register `PreToolUse`** in `plugin/hooks.json` — hooks must remain strictly read-only and never bypass permission prompts.
2. **Never read, log, or forward user prompts/conversation text/file paths** in `src/GeminiCatHook.cs`; parse only `hookEventName` and `terminationReason`.
3. **Never add outbound network requests, CDP probing, or Antigravity client binary/DOM patching**.
4. **Keep `GeminiCatHook.exe` fail-open**: always emit `{"decision":"stop"}` for `Stop` and `{}` for other hook events.
5. **Do not commit local screenshots, config, or raw production assets** (already covered by `.gitignore`).

## Key Paths
- `src/GeminiCatPet.cs` — main transparent overlay (`UpdateLayeredWindow`), animation loop, cream-lavender settings panel, UDP listener (`47829`)
- `src/GeminiCatHook.cs` — lightweight hook relay CLI
- `plugin/plugin.json` — Antigravity plugin manifest
- `plugin/hooks.json` — read-only Antigravity hook configuration
- `plugin/assets/sprites/anim/*_sheet.png` — 8 sprite sheets (each `2720x1716`, 8×6 grid = 48 frames, `340x286` per frame)
- `preview/` — showcase banner, GIF, demos, and pose sheets (no personal data)
