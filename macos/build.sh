#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_NAME="QuickTranslateTR"
BUILD_DIR="${SCRIPT_DIR}/build"
APP_BUNDLE="${BUILD_DIR}/${APP_NAME}.app"
CONTENTS_DIR="${APP_BUNDLE}/Contents"
MACOS_DIR="${CONTENTS_DIR}/MacOS"
RESOURCES_DIR="${CONTENTS_DIR}/Resources"

echo "Building ${APP_NAME}.app (v1.2.0) for macOS..."

# Stop any running instance before replacing build artifacts
pkill -x "${APP_NAME}" >/dev/null 2>&1 || true

# Clean legacy litter and recreate build directory
rm -rf "${SCRIPT_DIR}/${APP_NAME}.app" "${BUILD_DIR}"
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

# Generate native AppIcon.icns programmatically using AppKit + iconutil
ICONSET_DIR="${BUILD_DIR}/AppIcon.iconset"
mkdir -p "${ICONSET_DIR}"
swift - "${ICONSET_DIR}" << 'SWIFT_ICON'
import Cocoa

let outDir = CommandLine.arguments[1]
let specs: [(String, Int)] = [
    ("icon_16x16.png", 16),
    ("icon_16x16@2x.png", 32),
    ("icon_32x32.png", 32),
    ("icon_32x32@2x.png", 64),
    ("icon_128x128.png", 128),
    ("icon_128x128@2x.png", 256),
    ("icon_256x256.png", 256),
    ("icon_256x256@2x.png", 512),
    ("icon_512x512.png", 512),
    ("icon_512x512@2x.png", 1024)
]

for (name, px) in specs {
    guard let rep = NSBitmapImageRep(
        bitmapDataPlanes: nil,
        pixelsWide: px,
        pixelsHigh: px,
        bitsPerSample: 8,
        samplesPerPixel: 4,
        hasAlpha: true,
        isPlanar: false,
        colorSpaceName: .deviceRGB,
        bytesPerRow: 0,
        bitsPerPixel: 0
    ) else { continue }

    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)

    let size = CGFloat(px)
    let pad = max(1.0, size * 0.08)
    let rect = NSRect(x: pad, y: pad, width: size - pad * 2, height: size - pad * 2)
    let radius = rect.width * 0.23
    let path = NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius)

    let grad = NSGradient(
        starting: NSColor(srgbRed: 0.141, green: 0.141, blue: 0.220, alpha: 1.0),
        ending: NSColor(srgbRed: 0.094, green: 0.094, blue: 0.145, alpha: 1.0)
    )
    grad?.draw(in: path, angle: -45)

    NSColor(srgbRed: 0.537, green: 0.706, blue: 0.980, alpha: 1.0).setStroke()
    path.lineWidth = max(1.0, size * 0.055)
    path.stroke()

    let font = NSFont.systemFont(ofSize: size * 0.38, weight: .bold)
    let paragraph = NSMutableParagraphStyle()
    paragraph.alignment = .center
    let attrs: [NSAttributedString.Key: Any] = [
        .font: font,
        .foregroundColor: NSColor.white,
        .paragraphStyle: paragraph
    ]
    let str = "TR" as NSString
    let textSize = str.size(withAttributes: attrs)
    let textRect = NSRect(
        x: 0,
        y: (size - textSize.height) / 2.0,
        width: size,
        height: textSize.height
    )
    str.draw(in: textRect, withAttributes: attrs)

    NSGraphicsContext.restoreGraphicsState()

    if let png = rep.representation(using: .png, properties: [:]) {
        try? png.write(to: URL(fileURLWithPath: "\(outDir)/\(name)"))
    }
}
SWIFT_ICON

iconutil -c icns "${ICONSET_DIR}" -o "${RESOURCES_DIR}/AppIcon.icns"
rm -rf "${ICONSET_DIR}"

cat > "${CONTENTS_DIR}/Info.plist" << 'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleExecutable</key>
    <string>QuickTranslateTR</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIdentifier</key>
    <string>com.burakozyurek.openquicktranslator</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>QuickTranslateTR</string>
    <key>CFBundleDisplayName</key>
    <string>QuickTranslate TR</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.2.0</string>
    <key>CFBundleVersion</key>
    <string>3</string>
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

# Package zip archive
ditto -c -k --sequesterRsrc --keepParent "${APP_BUNDLE}" "${BUILD_DIR}/${APP_NAME}-macOS.zip"

# Package drag-to-Applications DMG installer if hdiutil is available
if command -v hdiutil >/dev/null 2>&1; then
  DMG_STAGE="${BUILD_DIR}/dmg-stage"
  rm -rf "${DMG_STAGE}"
  mkdir -p "${DMG_STAGE}"
  cp -R "${APP_BUNDLE}" "${DMG_STAGE}/"
  ln -s /Applications "${DMG_STAGE}/Applications"
  hdiutil create \
    -volname "QuickTranslate TR" \
    -srcfolder "${DMG_STAGE}" \
    -ov \
    -format UDZO \
    "${BUILD_DIR}/${APP_NAME}.dmg" >/dev/null
  rm -rf "${DMG_STAGE}"
fi

echo "Build succeeded:"
echo "  App bundle : ${APP_BUNDLE}"
echo "  Zip archive: ${BUILD_DIR}/${APP_NAME}-macOS.zip"
if [ -f "${BUILD_DIR}/${APP_NAME}.dmg" ]; then
  echo "  DMG image  : ${BUILD_DIR}/${APP_NAME}.dmg"
fi
