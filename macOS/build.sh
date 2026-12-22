#!/bin/bash
# The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
# Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
# The Original Code is Codex Switch.
# 
# The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

set -euo pipefail
cd "$(dirname "$0")"
version="1.15.0"
mkdir -p build/arm64 build/x86_64 dist
sdk="$(xcrun --sdk macosx --show-sdk-path)"
for arch in arm64 x86_64; do
  swiftc -swift-version 5 -parse-as-library -O -sdk "$sdk" -target "$arch-apple-macos13.0" Sources/*.swift -o "build/$arch/Codex Switch" -framework WebKit -framework SwiftUI -framework AppKit -framework Security -framework ServiceManagement -framework UserNotifications
done
app="build/Codex Switch.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
lipo -create 'build/arm64/Codex Switch' 'build/x86_64/Codex Switch' -output "$app/Contents/MacOS/Codex Switch"
zstd=build/zstdnet-1.5.7.zip
if [[ ! -f "$zstd" ]]; then
  curl -fsSL --retry 3 https://api.nuget.org/v3-flatcontainer/zstdnet/1.5.7/zstdnet.1.5.7.nupkg -o "$zstd"
fi
echo "ab7bfbebd1bd50081bc8be6a881ee2a3fd949f035e98845a2f00c4c7d1be5442  $zstd" | shasum -a 256 -c -
mkdir -p "$app/Contents/Frameworks"
unzip -oq "$zstd" 'runtimes/osx-*/native/libzstd.dylib' runtimes/LICENSE LICENSE -d build/zstd
lipo -create build/zstd/runtimes/osx-{arm64,x64}/native/libzstd.dylib -output "$app/Contents/Frameworks/libzstd.dylib"
codesign --force --sign - "$app/Contents/Frameworks/libzstd.dylib"
cp build/zstd/runtimes/LICENSE "$app/Contents/Resources/Zstandard.LICENSE"
cp build/zstd/LICENSE "$app/Contents/Resources/ZstdNet.LICENSE"
cp Resources/Mind.html "$app/Contents/Resources/Mind.html"
cp Resources/Mind.bin Resources/MindAtlas.txt "$app/Contents/Resources/"
cp Resources/AppIcon.png "$app/Contents/Resources/AppIcon.png"
cp Resources/ATTRIBUTION.txt "$app/Contents/Resources/ATTRIBUTION.txt"
mkdir -p build/AppIcon.iconset
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" Resources/AppIcon.png --out "build/AppIcon.iconset/icon_${size}x${size}.png" >/dev/null
  double=$((size * 2))
  sips -z "$double" "$double" Resources/AppIcon.png --out "build/AppIcon.iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns build/AppIcon.iconset -o "$app/Contents/Resources/AppIcon.icns"
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Codex Switch</string>
<key>CFBundleDisplayName</key><string>Codex Switch</string>
<key>CFBundleExecutable</key><string>Codex Switch</string>
<key>CFBundleIdentifier</key><string>to.swixhub.codex-switch</string>
<key>CFBundleVersion</key><string>$version</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>NSHighResolutionCapable</key><true/>
<key>NSPrincipalClass</key><string>NSApplication</string>
<key>LSApplicationCategoryType</key><string>public.app-category.developer-tools</string>
</dict></plist>
PLIST
chmod +x "$app/Contents/MacOS/Codex Switch"
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
lipo -info "$app/Contents/MacOS/Codex Switch"
ditto -c -k --sequesterRsrc --keepParent "$app" dist/Codex.Switch.macOS.zip
mkdir -p build/dmg
ditto "$app" 'build/dmg/Codex Switch.app'
ln -s /Applications build/dmg/Applications
hdiutil create -volname 'Codex Switch' -srcfolder build/dmg -ov -format UDZO dist/Codex.Switch.macOS.dmg
shasum -a 256 dist/*
