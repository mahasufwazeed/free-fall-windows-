#!/bin/sh
# Builds Raptra for macOS on a Mac. Usage: tools/mac.sh <output folder>
#   libraptra.dylib for both kinds of Mac, then the C# part next to it.
set -e
here=$(cd "$(dirname "$0")/.." && pwd); out=${1:-$here/out/mac}; mkdir -p "$out/lib"
pids=""
rm -f "$out/libraptra.dylib" "$out/lib/arm64.dylib" "$out/lib/x86_64.dylib"
for cpu in arm64 x86_64; do
  swiftc -O -swift-version 5 -parse-as-library -emit-library -module-name RaptraNative -target $cpu-apple-macos14.0 -Xlinker -install_name -Xlinker @rpath/libraptra.dylib \
    -o "$out/lib/$cpu.dylib" "$here"/src/Raptra.Mac.Base/Swift/*.swift 2> "$out/swift-$cpu.txt" &
  pids="$pids $!"
done
failed=0
for pid in $pids; do wait "$pid" || failed=1; done
if [ "$failed" = 1 ]; then
  for cpu in arm64 x86_64; do cat "$out/swift-$cpu.txt"; done
  exit 1
fi
lipo -create "$out/lib/arm64.dylib" "$out/lib/x86_64.dylib" -output "$out/libraptra.dylib"
lipo -verify_arch arm64 x86_64 "$out/libraptra.dylib"
codesign -s - -f "$out/libraptra.dylib"
codesign --verify --strict "$out/libraptra.dylib"
