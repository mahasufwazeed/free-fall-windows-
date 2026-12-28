#!/bin/sh
# Builds Raptra.app for the kind of Mac this runs on. Usage: tools/mac_app.sh <output folder>
# Needs the .NET 11 SDK and Xcode's command line tools; the brain and its Python are fetched (tools/mac_brain.py).
set -e
here=$(cd "$(dirname "$0")/.." && pwd); mkdir -p "${1:-$here/out/mac}"; out=$(cd "${1:-$here/out/mac}" && pwd)
case $(uname -m) in arm64) kind=arm64; name=Apple;; *) kind=x64; name=Intel;; esac
app="$out/Raptra.app"; rm -rf "$app" "$out/publish"; rm -f "$out/Raptra-Mac-$name.zip"; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
python3 "$here/tools/mac_brain.py" "$app/Contents/Resources/brain" &
brain_pid=$!
trap 'kill "$brain_pid" 2>/dev/null || true' EXIT HUP INT TERM
[ -f "$out/libraptra.dylib" ] || sh "$here/tools/mac.sh" "$out"
dotnet publish "$here/src/Raptra.Mac" -c Release -r osx-$kind --self-contained -p:PublishSingleFile=true -o "$out/publish" --nologo -v q
wait "$brain_pid"
trap - EXIT HUP INT TERM
version=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$here/src/Raptra.Mac/Raptra.Mac.csproj")
cp "$out/publish/Raptra" "$out/publish"/*.dylib "$out/libraptra.dylib" "$app/Contents/MacOS/"
sed "s/VERSION/$version/" "$here/src/Raptra.Mac/Info.plist" > "$app/Contents/Info.plist"
cp "$here/src/Raptra.Mac/raptra.icns" "$here/LICENSE" "$here"/src/Raptra/raptra_windows*.py "$app/Contents/Resources/"
# Signed for this Mac only, without an Apple account: the first start needs "Open Anyway" in System Settings.
codesign -f -s - "$app/Contents/MacOS"/*.dylib 2> /dev/null
codesign -f -s - "$app" 2> /dev/null
codesign --verify --strict --deep "$app" && plutil -lint "$app/Contents/Info.plist" > /dev/null
ditto -c -k --keepParent "$app" "$out/Raptra-Mac-$name.zip"
echo "Raptra $version for Macs with $name chips: $(du -sh "$app" | cut -f1), packed $(du -h "$out/Raptra-Mac-$name.zip" | cut -f1)"
