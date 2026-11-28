# OpenQuickTranslator (QuickTranslate TR)

A lightweight, native **Windows** and **macOS** overlay translator that translates copied text into Turkish when you press **`C` twice while holding `Ctrl` (Windows) or `⌘` / `⌃` (macOS)**.

## Features

- **Strict double-copy trigger**:
  - **Windows**: Hold `Ctrl` and press `C` twice (`WH_KEYBOARD_LL`).
  - **macOS**: Hold `⌘` (Command) — or `⌃` (Control) — and press `C` twice (`CGEventTap`).
  - Normal single copy (`Ctrl + C` / `⌘ + C`) works untouched; releasing the modifier or pressing another key resets the sequence.
- **Smart translation routing**:
  - **Single word** → Queries **Tureng** (`tureng.com`) and lists alternative Turkish meanings grouped by category/part of speech. If Tureng presents a Cloudflare browser verification challenge, it automatically falls back to Google Dictionary meanings and shows a one-click **Open on Tureng ↗** button.
  - **More than one word** → Translates into Turkish via **Google Translate**.
- **Biology / Medical / Physiology emphasis**: Highlights translations belonging to Biology, Medical, or Physiology with an emerald accent border, category badge, and prioritized meaning cards.
- **AI Explain button**: Click **Explain** in the overlay to get a concise explanation using your own LLM API key (**Gemini**, **OpenAI**, **Anthropic**, or any **OpenAI-Compatible** endpoint).
  - By default, sends only the **original text** to the LLM and **translates the explanation into Turkish** (both options are configurable in **LLM API Settings...**).
  - Automatically picks up `GEMINI_API_KEY`, `OPENAI_API_KEY`, or `ANTHROPIC_API_KEY` environment variables if no key is saved yet.
- **Resizable modern dark overlay**: Appears near your cursor, stays within screen bounds on multi-monitor setups, supports **drag-to-resize**, **`−` / `+` zoom buttons**, **Copy**, **Pin**, **`⚙` Settings**, **`Esc` to close**, and **click outside to close after 5 seconds**.
- **Auto-start & Stealth Tray/Menu Bar Mode**: Both **Windows** and **macOS** support **Start at Login / Start with Windows** and **Hide System Tray / Menu Bar Icon** (configurable from the tray/menu bar or `⚙` Settings in the overlay).

---

## Build from Source

### Windows (Zero External SDKs Required)

Windows includes the `.NET Framework 4.x` C# compiler (`csc.exe`) out of the box — no Visual Studio or .NET SDK download needed.

1. Clone the repository:
   ```powershell
   git clone https://github.com/burakozyurek/OpenQuickTranslator.git
   cd OpenQuickTranslator
   ```
2. Compile `QuickTranslateTR.exe`:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
3. Run the app:
   ```powershell
   .\QuickTranslateTR.exe
   ```
   It starts quietly in the Windows system tray (`TR` icon). Right-click the tray icon for **Translate Clipboard Now**, **LLM API Settings...**, **Start with Windows**, and **Exit**.

### macOS (Zero External Packages Required)

Requires **macOS 12+** and Apple's **Xcode Command Line Tools** (`swiftc`).

1. Install Xcode Command Line Tools if you don't already have them:
   ```bash
   xcode-select --install
   ```
2. Clone the repository:
   ```bash
   git clone https://github.com/burakozyurek/OpenQuickTranslator.git
   cd OpenQuickTranslator
   ```
3. Build `macos/QuickTranslateTR.app`:
   ```bash
   chmod +x macos/build.sh
   ./macos/build.sh
   ```
4. Launch the app (or drag `macos/QuickTranslateTR.app` into `/Applications`):
   ```bash
   open macos/QuickTranslateTR.app
   ```
5. **Grant Accessibility Permission**: On first launch, macOS prompts for **Accessibility** permission so the global `⌘ + C + C` shortcut can be detected across apps. Enable **QuickTranslateTR** in **System Settings → Privacy & Security → Accessibility** (the menu bar shows `TR!` if permission is needed, and `TR` when active).
   > **Note after rebuilding**: Because `./macos/build.sh` ad-hoc signs the app, rebuilding changes the binary signature. If `⌘ + C + C` stops responding after an update, remove `QuickTranslateTR` (with `−`) and re-add it in **System Settings → Privacy & Security → Accessibility**.

---

## Usage

1. Highlight any word or sentence in any app.
2. **Windows**: Hold **`Ctrl`** and press **`C`** twice quickly.  
   **macOS**: Hold **`⌘`** (or **`⌃`**) and press **`C`** twice quickly.
3. The Turkish translation overlay appears near your cursor.
4. Click **Explain** for an AI explanation, **`−` / `+`** or drag edges to resize, **Pin** to keep open, or press **`Esc`** / click outside after 5 seconds to dismiss.
