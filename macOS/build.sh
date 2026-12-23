#!/bin/bash
set -euo pipefail
app=Shiyi.app
mkdir -p "$app/Contents/"{MacOS,Resources}
cp src/LearningPrompt.txt LICENSE "$app/Contents/Resources/"
mkdir Shiyi.iconset
for n in 16 32 128 256 512; do
  sips -z "$n" "$n" assets/icon.png --out "Shiyi.iconset/icon_${n}x${n}.png" >/dev/null
  sips -z "$((2*n))" "$((2*n))" assets/icon.png --out "Shiyi.iconset/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil -c icns Shiyi.iconset -o "$app/Contents/Resources/Shiyi.icns"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>Shiyi</string>
<key>CFBundleIdentifier</key><string>org.phaseaxis.Shiyi</string>
<key>CFBundleName</key><string>Shiyi</string>
<key>CFBundleDisplayName</key><string>拾译</string>
<key>CFBundleIconFile</key><string>Shiyi</string>
<key>CFBundleVersion</key><string>1</string>
<key>CFBundleShortVersionString</key><string>0.1.0</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
plutil -lint "$app/Contents/Info.plist"
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -target "$arch-apple-macosx13.0" -O macOS/main.swift -o "$arch"
done
lipo -create arm64 x86_64 -output "$app/Contents/MacOS/Shiyi"
lipo "$app/Contents/MacOS/Shiyi" -verify_arch arm64 x86_64
codesign --force --sign - "$app"
codesign --verify --strict "$app"
ditto -c -k --keepParent "$app" Shiyi-macOS.zip
ditto -x -k Shiyi-macOS.zip test
codesign --verify --strict "test/$app"
"test/$app/Contents/MacOS/Shiyi" --self-test
