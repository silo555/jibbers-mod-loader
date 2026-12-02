#!/bin/bash
# Builds JibbersCore + the manager and packages dist/Jibbers Mod Manager.app with the loader payload inside.
set -euo pipefail
P="$(cd "$(dirname "$0")/.." && pwd)"
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
APP="$P/dist/Jibbers Mod Manager.app"
REL="$P/downloads/melonloader/x"                                   # MelonLoader-AppleSilicon v0.7.4-hotfix5 release
ML_BUILD="$P/loader/MelonLoader/Output/Release/osx-arm64/MelonLoader/net6"   # our patched build

dotnet build "$P/loader/JibbersCore" -c Release -v q -nologo | grep -E "error|Warn" || true
(cd "$P/manager" && swift build -c release 2>&1 | tail -1)

rm -rf "$APP"; mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources/payload/Mods"
cp "$P/manager/.build/release/JibbersModManager" "$APP/Contents/MacOS/"
PAY="$APP/Contents/Resources/payload"
ditto "$REL/MelonLoader" "$PAY/MelonLoader"
cp "$ML_BUILD/MelonLoader.dll" "$ML_BUILD/MelonLoader.pdb" "$PAY/MelonLoader/net6/"
cp "$REL/MelonLoader.Bootstrap.dylib" "$PAY/"
sed 's#PATCH_SCRIPT="${MELONLOADER_PATCH_SCRIPT-$HOME/Documents/Coding/BTD6-Mods/MelonLoader-AppleSilicon/patch_mac_mods.sh}"#PATCH_SCRIPT="${MELONLOADER_PATCH_SCRIPT-}"#' \
    "$REL/melonloader-launch.sh" > "$PAY/melonloader-launch.sh"; chmod +x "$PAY/melonloader-launch.sh"
grep -q 'PATCH_SCRIPT="${MELONLOADER_PATCH_SCRIPT-}"' "$PAY/melonloader-launch.sh"
cp "$P/loader/JibbersCore/bin/Release/net6.0/JibbersCore.dll" "$PAY/Mods/"
# Bundle the mod index + packages so Browse works without reading ~/Documents (no privacy prompt needed)
if [ -f "$P/index/mods.json" ]; then ditto "$P/index" "$APP/Contents/Resources/index"; fi

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Jibbers Mod Manager</string>
  <key>CFBundleDisplayName</key><string>Jibbers Mod Manager</string>
  <key>CFBundleIdentifier</key><string>local.silas.JibbersModManager</string>
  <key>CFBundleExecutable</key><string>JibbersModManager</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>0.1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
codesign --force --deep --sign - "$APP" >/dev/null 2>&1
du -sh "$APP"; echo "Packaged: $APP"
