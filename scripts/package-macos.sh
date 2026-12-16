#!/bin/bash
# Local, self-contained .app. Distribution still requires Developer ID and notarization.
set -euo pipefail
cd "$(dirname "$0")/.."
case "$(uname -sm)" in
  'Darwin arm64') rid=osx-arm64 ;;
  'Darwin x86_64') rid=osx-x64 ;;
  *) echo 'Run this script on macOS.' >&2; exit 1 ;;
esac
out="$PWD/bin/$rid"
mkdir -p "$out"
stage=$(mktemp -d "$out/.package.XXXXXX")
trap 'rm -rf "$stage"' EXIT
app="$stage/Awam.app"
mkdir -p "$app/Contents/Resources" "$stage/Awam.iconset"
dotnet publish src/Awam.App -c Release -r "$rid" --self-contained true -p:PublishTrimmed=false -p:DebugType=None -o "$app/Contents/MacOS"
for size in 16 32 128 256 512; do
  for scale in 1 2; do
    name="icon_${size}x${size}"
    if [[ $scale == 2 ]]; then name="${name}@2x"; fi
    sips -Z "$((size * scale))" src/Awam.App/Assets/awam-icon.png --out "$stage/Awam.iconset/$name.png" >/dev/null
  done
done
iconutil -c icns "$stage/Awam.iconset" -o "$app/Contents/Resources/Awam.icns"
version=$(dotnet msbuild src/Awam.App/Awam.App.csproj -getProperty:Version -nologo)
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>com.mrsealhh.awam</string>
<key>CFBundleName</key><string>Awam</string>
<key>CFBundleExecutable</key><string>Awam</string>
<key>CFBundleIconFile</key><string>Awam.icns</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>CFBundleVersion</key><string>$version</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
plutil -lint "$app/Contents/Info.plist"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
if [[ -e "$out/Awam.app" ]]; then mv "$out/Awam.app" "$stage/previous.app"; fi
mv "$app" "$out/Awam.app"
echo "$out/Awam.app"
