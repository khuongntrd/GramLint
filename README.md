<p align="center">
  <img src="src/GramLint/Assets/app.png" width="128" alt="GramLint logo">
</p>

# GramLint

A small, Grammarly-style grammar fixer for **Windows and macOS** that lives in the system tray / menu bar
and runs a **local AI model** (no cloud, no account).

**Select text in any app → press the hotkey → pick one of 3 rewrites → it replaces your selection.**

| Option | What it does |
|---|---|
| **1 · Fixed** | Minimal edits: grammar, spelling and punctuation only |
| **2 · Clearer** | Fixed and lightly reworded so it reads naturally |
| **3 · Formal** | Fixed and rewritten in a concise, professional tone |

Default hotkey: **Ctrl+Alt+G** (Windows) · **⌘⇧G** (macOS). To change it, choose **Change shortcut…** in the tray menu. Press `1`/`2`/`3` or click to pick; `Esc` cancels.

## Stack

| Concern | Library | Why |
|---|---|---|
| UI, tray / menu bar | [Avalonia 12](https://avaloniaui.net) (.NET 10) | Cross-platform XAML with a built-in `TrayIcon`. .NET MAUI has no tray support, and on macOS it runs through Mac Catalyst, where global hotkeys and keystroke simulation are impractical. |
| Local AI | [LLamaSharp](https://github.com/SciSharp/LLamaSharp) (llama.cpp) | Runs GGUF models on the CPU, and on the GPU through Metal on Apple Silicon |
| Model | Qwen2.5-1.5B-Instruct Q4_K_M (~1.1 GB) | A good balance of speed and quality for grammar. You can swap it in the settings. |
| Global hotkey, Ctrl/⌘+C/V simulation | [SharpHook](https://github.com/TolikPylypchuk/SharpHook) (libuiohook) | Works on both Windows and macOS |
| Clipboard | [TextCopy](https://github.com/CopyText/TextCopy) | |

The model's output is constrained with a **GBNF grammar** to an exact JSON shape
(`{"fixed": …, "clearer": …, "formal": …}`). Because of this, even a tiny model always returns 3 parseable options.

## How it works

1. The hotkey fires (the global hook suppresses it so the focused app never sees it).
2. GramLint remembers the focused app, waits for you to release the modifier keys, and saves your clipboard. It then simulates **Copy** to grab the selection.
3. A popup near the cursor shows the 3 suggestions from the local model.
4. When you pick one, GramLint gives focus back to the original app, puts the replacement on the clipboard, and simulates **Paste**. It then restores your clipboard.

## Run (development)

```bash
dotnet run --project src/GramLint
```

When it first starts, it offers to download the model into:

- macOS: `~/Library/Application Support/GramLint/models/`
- Windows: `%LOCALAPPDATA%\GramLint\models\`

To test the model without the UI:

```bash
dotnet run --project src/GramLint -- --check "she dont like apples and i has two cat"
```

### macOS permission

macOS requires **Accessibility** permission (System Settings → Privacy & Security → Accessibility) for the
global hotkey and for simulating ⌘C/⌘V. GramLint asks for it at startup.
When you run from a terminal, macOS asks for the permission for the **terminal app**, not for GramLint.
Use the packaged `.app` to get its own permission entry.

## Package

```bash
# macOS → artifacts/osx-arm64/GramLint.app   (use osx-x64 for Intel Macs)
build/package-macos.sh osx-arm64

# Windows (PowerShell) → artifacts\win-x64\GramLint-win-x64.zip
build\package-windows.ps1 -Rid win-x64
```

The macOS script ad-hoc signs the app. To distribute it to other people, sign it with a Developer ID certificate and notarize it.
On Windows, you can add the exe to `shell:startup` so it launches at login.

## Settings

Choose **Edit settings…** in the tray menu. GramLint reads the settings at startup, so restart it after you change them.

```jsonc
{
  "Hotkey": "Ctrl+Alt+G",          // modifiers: Ctrl, Alt/Option, Shift, Cmd/Win; key: A–Z, 0–9, Space, F1…
  "ModelFile": "qwen2.5-1.5b-instruct-q4_k_m.gguf",   // file in models folder, or absolute path
  "ModelUrl": "https://huggingface.co/…",            // used by "Download model…"
  "GpuLayers": 99,                 // 99 = everything on GPU (Metal on Mac); 0 = CPU only
  "ContextSize": 4096,
  "MaxSelectionChars": 2000,
  "Temperature": 0.3
}
```

Other models (any instruct GGUF with a chat template works):

| Model | Size | Notes |
|---|---|---|
| `Qwen2.5-0.5B-Instruct` Q4_K_M | ~0.5 GB | Fastest. Fine for typos, weaker at rewrites. |
| `Qwen2.5-1.5B-Instruct` Q4_K_M | ~1.1 GB | **Default** |
| `Qwen2.5-3B-Instruct` / `Phi-3.5-mini` Q4_K_M | ~2 GB | Better rewrites, slower on CPU |

## Known limitations (kept simple on purpose)

- Only **text** on the clipboard is preserved. If your clipboard holds an image, the image is lost after a fix.
- Rich text formatting in the selection (bold, links) is replaced with plain text.
- In apps where Copy doesn't work (some terminals, password fields, a few games), GramLint shows "Select some text first".
- The default 1.5B model works well for **English**. For other languages (for example Vietnamese without diacritics), it tends to translate into English or invent text. In that case, use a 3B+ model.
- The **Windows build has not been run yet**. Only the macOS build has been tested so far.

## Project layout

```
src/GramLint/
  Program.cs                 entry point, single-instance, --check mode
  App.axaml(.cs)             tray menu + hotkey → suggest → replace flow
  AppSettings.cs             settings.json
  Services/GrammarEngine.cs  LLamaSharp model, prompt, GBNF-constrained JSON
  Services/InputService.cs   global hotkey, mouse position, Ctrl/⌘+C/V simulation
  Services/SelectionService.cs  copy selection / paste replacement, clipboard restore
  Services/FocusHelper.cs    return focus to the original app (Win32 / AppKit)
  Services/MacPermissions.cs Accessibility check / prompt
  Views/ShortcutWindow       record a new shortcut
  Services/ModelDownloader.cs
  Views/SuggestionWindow     the popup
build/                       packaging scripts, Info.plist
```
