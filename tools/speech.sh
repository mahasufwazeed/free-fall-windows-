#!/bin/sh
# Builds the speech helper with the C# compiler that is part of Windows. Usage: sh tools/speech.sh <output folder>
# HEAR=<folder>: the listening models (made by tools/hear.sh) are put next to it. Without them only Windows listens.
cd "$(dirname "$0")/.."
F=/c/Windows/Microsoft.NET/Framework64/v4.0.30319
"$F/csc.exe" -nologo -optimize+ -target:exe -lib:"$(cygpath -w $F/WPF)" -r:System.Speech.dll -r:System.Core.dll -out:"$(cygpath -w "$1")\\FreefallSpeech.exe" "$(cygpath -w src/Speech/FreefallSpeech.cs)" "$(cygpath -w src/Speech/Sherpa.cs)"
if [ -n "$HEAR" ]; then mkdir -p "$1/hear" && cp "$HEAR"/* "$1/hear/"; fi
