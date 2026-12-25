#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_NAME="QuickTranslateTR"
BUNDLE_ID="com.burakozyurek.openquicktranslator"
LAUNCH_AGENT="${HOME}/Library/LaunchAgents/${BUNDLE_ID}.plist"

if [ "${1:-}" = "--uninstall" ]; then
  echo "Uninstalling ${APP_NAME}..."
  pkill -x "${APP_NAME}" >/dev/null 2>&1 || true
  rm -f "${LAUNCH_AGENT}"
  rm -rf "/Applications/${APP_NAME}.app" "${HOME}/Applications/${APP_NAME}.app"
  if command -v tccutil >/dev/null 2>&1; then
    tccutil reset Accessibility "${BUNDLE_ID}" >/dev/null 2>&1 || true
  fi
  echo "${APP_NAME} has been uninstalled."
  echo "(Saved settings in ~/Library/Application Support/QuickTranslateTR were kept; delete that folder if no longer needed.)"
  exit 0
fi

chmod +x "${SCRIPT_DIR}/build.sh"
"${SCRIPT_DIR}/build.sh"

BUILT_APP="${SCRIPT_DIR}/build/${APP_NAME}.app"
if [ -w "/Applications" ]; then
  DEST_DIR="/Applications"
else
  DEST_DIR="${HOME}/Applications"
  mkdir -p "${DEST_DIR}"
fi

DEST_APP="${DEST_DIR}/${APP_NAME}.app"
echo "Installing to ${DEST_APP}..."
rm -rf "${DEST_APP}"
cp -R "${BUILT_APP}" "${DEST_APP}"
xattr -cr "${DEST_APP}" >/dev/null 2>&1 || true

if command -v tccutil >/dev/null 2>&1; then
  tccutil reset Accessibility "${BUNDLE_ID}" >/dev/null 2>&1 || true
fi

echo "Launching ${DEST_APP}..."
open "${DEST_APP}"
echo "Installed! Enable QuickTranslateTR when macOS prompts for Accessibility permission."
