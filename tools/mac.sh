#!/bin/sh
# Builds Raptra for macOS on a Mac. Usage: tools/mac.sh <output folder>
#   libraptra.dylib for both kinds of Mac, then the C# part next to it.
set -e
here=$(cd "$(dirname "$0")/.." && pwd); out=${1:-$here/out/mac}; mkdir -p "$out/lib"
for cpu in arm64 x86_64; do
  swiftc -O -swift-version 5 -parse-as-library -emit-library -module-name RaptraNative -target $cpu-apple-macos14.0 -Xlinker -install_name -Xlinker @rpath/libraptra.dylib \
    -o "$out/lib/$cpu.dylib" "$here"/src/Raptra.Mac.Base/Swift/*.swift 2> "$out/swift-$cpu.txt" &
done
wait
for cpu in arm64 x86_64; do grep "error:" "$out/swift-$cpu.txt" | sort -u | sed "s|$here/||" | head -40; done
lipo -create "$out/lib/arm64.dylib" "$out/lib/x86_64.dylib" -output "$out/libraptra.dylib"
codesign -s - -f "$out/libraptra.dylib"
