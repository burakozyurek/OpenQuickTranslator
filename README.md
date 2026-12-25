# OpenQuickTranslator (QuickTranslate TR)

A lightweight, native **Windows** and **macOS** overlay translator that translates copied text into Turkish when you press **`C` twice while holding `Ctrl` (Windows) or `⌘` / `⌃` (macOS)** — with zero external runtime dependencies.

---

## Quick Install (New Users)

Grab the latest prebuilt installer for your OS from the [**Releases**](https://github.com/burakozyurek/OpenQuickTranslator/releases/latest) page:

### Windows
- **Graphical Installer (Recommended)**: Download **`QuickTranslateTR-Setup.exe`** and double-click it.
  - Installs per-user into `%LocalAppData%\Programs\QuickTranslateTR` (**no Administrator / UAC prompt required**).
  - Lets you choose Start Menu shortcut, Desktop shortcut, **Start with Windows**, and **Show startup notification**.
  - Registers cleanly in **Windows Settings → Apps → Installed Apps** for one-click uninstall.
- **Portable Single-File**: Download **`QuickTranslateTR-Portable.exe`** and run it from any folder without installing.

### macOS (macOS 12+)
- **Disk Image (Recommended)**: Download **`QuickTranslateTR.dmg`**, open it, and drag **`QuickTranslateTR.app`** into **`Applications`**.
  - Launch **QuickTranslate TR** from `/Applications`.
  - When prompted on first launch, grant **Accessibility** permission in **System Settings → Privacy & Security → Accessibility** so the global `⌘ + C + C` shortcut can be detected (`TR!` in the menu bar switches to `TR` once active).
  - *(If Gatekeeper warns about an unsigned app on first open, right-click `QuickTranslateTR.app` → **Open**, or run `xattr -cr /Applications/QuickTranslateTR.app`.)*

---

## How to Use

1. Highlight any word or sentence in any app.
2. **Windows**: Hold **`Ctrl`** and press **`C`** twice quickly.  
   **macOS**: Hold **`⌘`** (or **`⌃`**) and press **`C`** twice quickly.
3. The Turkish translation overlay pops up near your mouse cursor:
   - **Single word** → Queries **Tureng** (falling back to Google Dictionary if Cloudflare challenges automated HTTP requests) and lists alternative Turkish meanings grouped by part of speech/category, plus an **Open on Tureng ↗** button.
   - **Multiple words** → Translates into Turkish via **Google Translate**.
   - **Biology / Medical / Physiology terms** → Automatically highlighted with an emerald accent border, category badge (`★ BIOLOGY • MEDICAL • PHYSIOLOGY`), and prioritized meaning cards.
4. Overlay controls:
   - **`Explain`** — Generates a concise AI explanation using your own LLM API key (**Gemini**, **OpenAI**, **Anthropic**, or any **OpenAI-Compatible** endpoint). By default, sends only the original text to the LLM and translates the explanation into Turkish.
   - **`−` / `+` & Drag Edges** — Resize and zoom the popup (`75%–160%`).
   - **`Copy`** — Copies the Turkish translation to your clipboard.
   - **`Pin`** — Keeps the overlay pinned on top; when unpinned, clicking outside after 5 seconds (or pressing **`Esc`** anytime) closes it.
   - **`⚙`** — Opens **Settings** directly from the overlay.

---

## Settings & Startup Options

Open **Settings** anytime from the **`TR`** system tray / menu bar icon, from the **`⚙`** button in the overlay, or by re-launching the app when the tray/menu bar icon is hidden:

- **Start automatically with Windows / Start at Login** — Launches quietly in the background when you sign in.
- **Show startup notification** — Toggle the launch notification banner/balloon tip on or off (also toggleable directly from the tray/menu bar menu).
- **Hide system tray / menu bar icon** — Stealth mode with zero tray/menu bar clutter (use **`⚙`** in any translation overlay or relaunch the app shortcut to reopen Settings or Quit).
- **AI Explanation (Optional LLM API)** — Configure provider, API key (or use `GEMINI_API_KEY` / `OPENAI_API_KEY` / `ANTHROPIC_API_KEY` environment variables), model, whether original or translated text is sent to the LLM, and whether explanations are translated into Turkish.

---

## Uninstalling

- **Windows**: Uninstall directly from **Windows Settings → Apps → Installed Apps → QuickTranslate TR**, or run:
  ```powershell
  .\install.ps1 -Uninstall
  ```
- **macOS**: Delete `/Applications/QuickTranslateTR.app` (and `~/Library/LaunchAgents/com.burakozyurek.openquicktranslator.plist` if Start at Login was enabled), or run from the repo:
  ```bash
  ./macos/install.sh --uninstall
  ```

---

## Build & Install from Source

### Windows (No External SDKs Required)

Uses the `.NET Framework 4.x` C# compiler (`csc.exe`) built into Windows:

```powershell
git clone https://github.com/burakozyurek/OpenQuickTranslator.git
cd OpenQuickTranslator

# Build portable app (dist\QuickTranslateTR.exe) + installer (dist\QuickTranslateTR-Setup.exe)
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Or build and launch the graphical installer in one step (pass -Silent for unattended install)
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

### macOS (Xcode Command Line Tools Only)

Requires macOS 12+ and `xcode-select --install`:

```bash
git clone https://github.com/burakozyurek/OpenQuickTranslator.git
cd OpenQuickTranslator

# Build macos/build/QuickTranslateTR.app, QuickTranslateTR.dmg, and QuickTranslateTR-macOS.zip
chmod +x macos/build.sh macos/install.sh
./macos/build.sh

# Or build, install directly into /Applications, and launch in one step
./macos/install.sh
```
