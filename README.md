# Antigravity Pet (Desktop Companion)

A lightweight, native Windows desktop companion app for **Google Antigravity**, inspired by the "Pets" feature in OpenAI's Codex app.

The companion floats unobtrusively on top of your screen as a transparent, draggable widget with a lively glowing orb (ready to be swapped with pixel-art sprites). It mirrors Antigravity's real-time state and lets you approve or deny tool executions directly from the overlay without switching back to the IDE.

---

## ✨ Features

- **Floating & Transparent**: Borderless, per-pixel alpha transparency, always-on-top, and draggable anywhere on screen.
- **Dynamic State Visuals**:
  - 💤 **Idle**: Calm, breathing cyan/lavender glow.
  - ⚡ **Working**: Energetic electric-blue pulse with a continuous orbital satellite particle spinning around the orb.
  - ⚠️ **Needs Approval**: Attention-demanding warm amber/golden pulse with the speech bubble expanded.
  - ✅ **Task Finished**: Emerald-green celebration bloom, auto-fading back to idle after a few seconds.
  - ❌ **Task Error**: Crimson alert pulse indicating an issue.
- **Speech Bubble with Project Subtitle**:
  - Displays the task name (e.g. `Run Command?` or `Writing File`).
  - Displays the **current workspace/project name** as a subtitle (e.g. `📁 pod`) with full path tooltip.
  - Monospace code/path preview box for exact commands or edited files.
- **Direct 1-Click Approval**:
  - **`✓ Accept`** grants approval immediately to the Antigravity agent.
  - **`✕ Deny`** cancels the action.
  - Safe fallback: If the pet app is closed or times out, requests automatically fall back to the native Antigravity IDE prompt.
- **Global Integration**: Configured globally in `~/.gemini/config/hooks.json` so it works automatically across all your projects and workspaces.

---

## 🚀 Getting Started

### 1. Launching the Pet Companion
Run the executable directly:
```powershell
& "$env:LOCALAPPDATA\AgyPet\AgyPet.exe"
```
Or from the project build folder:
```powershell
dotnet run
```

### 2. Installing Global Hooks
You can install the global Antigravity hooks in one command:
```powershell
& "$env:LOCALAPPDATA\AgyPet\AgyPet.exe" install
```
*(You can also right-click on the pet orb anytime to toggle Install/Uninstall!)*

### 3. Uninstalling Global Hooks
```powershell
& "$env:LOCALAPPDATA\AgyPet\AgyPet.exe" uninstall
```

---

## 🖱️ Controls & Gestures

- **Reposition**: Left-click and drag the pet orb anywhere on your screen. The app automatically remembers your custom position across restarts (stored in `%APPDATA%\AgyPet\config.json`).
- **Interactive Menu**: Right-click the pet orb to open the context menu:
  - **Test: Working State** (simulate an agent task)
  - **Test: Approval Request** (test Accept/Deny buttons)
  - **Test: Done State** (simulate completion bloom)
  - **Test: Idle State**
  - **Install / Uninstall Global Hooks**
  - **Reset Position** (snaps to bottom-right corner)
  - **Exit**

---

## 🏗️ Architecture

```
Antigravity Agent (IDE / CLI)
       │ (JSON via stdin)
       ▼
`AgyPet.exe hook <status|approve|done>`
       │ (Newline-delimited JSON over Windows Named Pipe `\\.\pipe\agy-pet`)
       ▼
`AgyPet.exe` (WPF Overlay Daemon)
       │
       ├─► State Manager (`PetStateManager`)
       ├─► Pet Renderer (`GlowingCirclePet` -> swappable with Pixel Art)
       └─► Interactive Speech Bubble (`SpeechBubble`)
```

### Future Sprite / Pixel-Art Replacement
The sprite rendering is encapsulated inside `Controls/GlowingCirclePet.xaml` / `.xaml.cs`. Replacing the circle with animated pixel-art sprites or multiple selectable pets in the future only requires loading sprite-sheet frames into this control!
