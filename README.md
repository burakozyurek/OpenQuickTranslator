# QuickTranslate TR

A lightweight, native Windows overlay translator that translates copied text into Turkish when you **hold `Ctrl` and press `C` twice**.

## Features

- **Strict `Ctrl + C + C` trigger**: Uses a low-level Windows keyboard hook (`WH_KEYBOARD_LL`). Normal single `Ctrl + C` copy operations are untouched; releasing `Ctrl` or pressing another key resets the sequence.
- **Smart routing**:
  - **Single word** → Queries **Tureng** (`tureng.com`) and lists other possible meanings grouped by category/part of speech. If Tureng presents a Cloudflare browser verification challenge to automated HTTP requests, it automatically falls back to Google Dictionary meanings and provides a one-click **Open on Tureng ↗** link in the overlay.
  - **Multi-word text** → Translates via **Google Translate** into Turkish.
- **Biology / Medical / Physiology emphasis**: Highlights translations belonging to Biology, Medical, or Physiology with a distinct accent border, badge, and prioritized meaning cards.
- **AI Explain button**: Click **Explain** in the overlay to get a concise Turkish explanation of the word or sentence (meaning, nuance, usage, and example) using your own LLM API key (**Gemini**, **OpenAI**, **Anthropic**, or any **OpenAI-Compatible** endpoint). Configure your key via **Tray icon → LLM API Settings...** (or automatically via `GEMINI_API_KEY` / `OPENAI_API_KEY` / `ANTHROPIC_API_KEY` environment variables).
- **Modern dark overlay**: Appears near your mouse cursor, stays within screen bounds on multi-monitor setups, supports **Explain**, **Copy**, **Pin**, **Esc**, and **click outside to dismiss after 5 seconds**.
- **System tray app**: Runs quietly in the Windows notification area with a right-click menu (**Translate Clipboard Now**, **LLM API Settings...**, **Start with Windows**, **Exit**).

## Running

Double-click `QuickTranslateTR.exe` (or run it from PowerShell). It starts minimized to the system tray.

1. Highlight any word or sentence in any app.
2. Hold **`Ctrl`** and press **`C`** twice quickly.
3. The Turkish translation overlay appears near your cursor.

## Rebuilding

No external SDKs or packages are required — it compiles using the `.NET Framework 4.x` C# compiler built into Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
