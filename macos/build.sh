#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_NAME="QuickTranslateTR"
APP_BUNDLE="${SCRIPT_DIR}/${APP_NAME}.app"
CONTENTS_DIR="${APP_BUNDLE}/Contents"
MACOS_DIR="${CONTENTS_DIR}/MacOS"
RESOURCES_DIR="${CONTENTS_DIR}/Resources"

echo "Building ${APP_NAME}.app for macOS..."

# Stop any running instance before replacing the app bundle
pkill -x "${APP_NAME}" >/dev/null 2>&1 || true

rm -rf "${APP_BUNDLE}"
mkdir -p "${MACOS_DIR}" "${RESOURCES_DIR}"

swiftc \
  -O \
  -framework Cocoa \
  -framework CoreGraphics \
  -framework Foundation \
  "${SCRIPT_DIR}/Sources/KeyboardMonitor.swift" \
  "${SCRIPT_DIR}/Sources/TranslationService.swift" \
  "${SCRIPT_DIR}/Sources/LlmSettings.swift" \
  "${SCRIPT_DIR}/Sources/LlmService.swift" \
  "${SCRIPT_DIR}/Sources/SettingsWindow.swift" \
  "${SCRIPT_DIR}/Sources/OverlayWindow.swift" \
  "${SCRIPT_DIR}/Sources/AppDelegate.swift" \
  "${SCRIPT_DIR}/Sources/main.swift" \
  -o "${MACOS_DIR}/${APP_NAME}"

cat > "${CONTENTS_DIR}/Info.plist" << 'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleExecutable</key>
    <string>QuickTranslateTR</string>
    <key>CFBundleIdentifier</key>
    <string>com.burakozyurek.openquicktranslator</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>QuickTranslateTR</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.1.0</string>
    <key>CFBundleVersion</key>
    <string>2</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF

# Ad-hoc sign so macOS allows running locally without Xcode provisioning
codesign --force --deep --sign - "${APP_BUNDLE}" >/dev/null 2>&1 || true

# Clear any stale Accessibility TCC entry from a previous ad-hoc build so macOS prompts cleanly
if command -v tccutil >/dev/null 2>&1; then
  tccutil reset Accessibility com.burakozyurek.openquicktranslator >/dev/null 2>&1 || true
fi

echo "Build succeeded: ${APP_BUNDLE}"
