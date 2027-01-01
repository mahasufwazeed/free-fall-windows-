#!/bin/sh
# Makes RaptraSetup.exe. Usage: sh tools/package.sh <work folder> <output folder>
# Needs: the .NET 11 SDK, the Windows brain (from an installed Raptra, or set BRAIN to a folder with python\python.exe),
# and what hears "Hey Raptra": set HEAR to the folder that tools/hear.sh made.
# Nothing is downloaded: the .NET runtime comes from the SDK on this PC.
set -e
work="${1:?work folder}"; out="${2:?output folder}"; here="$(cd "$(dirname "$0")/.." && pwd)"
BRAIN="${BRAIN:-/c/Program Files/Freefall/brain}"
DOTNET="${DOTNET:-/c/Program Files/dotnet}"
RT="${RT:-$(ls "$DOTNET/shared/Microsoft.WindowsDesktop.App" | grep '^11\.' | sort -V | tail -1)}"
CSC=/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe
stage="$work/stage"
[ -f "$BRAIN/python/python.exe" ] || { echo "No brain at $BRAIN"; exit 1; }
[ -f "$HEAR/sentence.onnx" ] && [ -f "$HEAR/name-encoder.onnx" ] || { echo "Set HEAR to the folder that tools/hear.sh made"; exit 1; }
export HEAR
[ -n "$RT" ] || { echo "No .NET 11 desktop runtime found"; exit 1; }
# Windows shows the version of the setup in its list of apps, so it has to be the one of the app.
app="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$here/src/Raptra/Raptra.csproj")"
[ "$(grep -c "\"$app\.0\"\|Version = \"$app\"" "$here/setup/Setup.cs")" = 3 ] || { echo "setup/Setup.cs does not say $app in all three places"; exit 1; }
rm -rf "${work:?}/stage"; mkdir -p "$stage/runtime/host/fxr" "$stage/runtime/shared/Microsoft.NETCore.App" "$stage/runtime/shared/Microsoft.WindowsDesktop.App" "$out"

cd "$here"
dotnet publish src/Raptra/Raptra.csproj -c Release --no-self-contained --artifacts-path "$work/build" -o "$(cygpath -w "$stage")" --nologo -v q
sh tools/speech.sh "$stage"
cp -r "$DOTNET/host/fxr/$RT" "$stage/runtime/host/fxr/"
cp -r "$DOTNET/shared/Microsoft.NETCore.App/$RT" "$stage/runtime/shared/Microsoft.NETCore.App/"
cp -r "$DOTNET/shared/Microsoft.WindowsDesktop.App/$RT" "$stage/runtime/shared/Microsoft.WindowsDesktop.App/"
cp "$DOTNET/LICENSE.txt" "$DOTNET/ThirdPartyNotices.txt" "$stage/runtime/"
cp -r "$BRAIN" "$stage/brain"
cp LICENSE "$stage/LICENSE.txt"; cp README.md "$stage/README.md"; cp phone/app/src/main/assets/hear/NOTICES.txt "$stage/hear/NOTICES.txt"
rm -f "$stage"/*.pdb "$stage"/*.dev.json

# The same program without files inside is the uninstaller.
S="$(cygpath -w setup/Setup.cs)"; I="$(cygpath -w src/Raptra/Assets/raptra.ico)"; M="$(cygpath -w setup/setup.manifest)"
REF="-r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:Microsoft.CSharp.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll"
"$CSC" -nologo -optimize+ -target:winexe -win32icon:"$I" -win32manifest:"$M" $REF -out:"$(cygpath -w "$stage/Uninstall.exe")" "$S"
"$BRAIN/python/python.exe" -I -X utf8 - "$(cygpath -w "$stage")" "$(cygpath -w "$work/files.zip")" <<'PY'
import os, sys, zipfile
root, to = sys.argv[1:]
n = size = 0
with zipfile.ZipFile(to, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
    for d, _, fs in os.walk(root):
        for f in sorted(fs):
            p = os.path.join(d, f)
            z.write(p, os.path.relpath(p, root)); n += 1; size += os.path.getsize(p)
print(f"{n} files, {size/1e6:.0f} MB, packed {os.path.getsize(to)/1e6:.0f} MB")
PY
"$CSC" -nologo -optimize+ -target:winexe -platform:x64 -win32icon:"$I" -win32manifest:"$M" $REF -resource:"$(cygpath -w "$work/files.zip")",files.zip -out:"$(cygpath -w "$out/RaptraSetup.exe")" "$S"
ls -la "$out/RaptraSetup.exe"
