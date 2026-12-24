#!/bin/sh
# Developer build. Usage: sh tools/build.sh <artifacts folder> [extra dotnet args]
out="$1"; shift
cd "$(dirname "$0")/.." && dotnet build src/Freefall/Freefall.csproj --artifacts-path "$out" --nologo "$@" 2>&1 | grep -E "error|warning|Elapsed|Error\(s\)" | sed -E 's/ \[[A-Z]:.*$//; s/^.*[\\/](src|UI|Agent|Core|Native)[\\/]//' | sort -u | cut -c1-260 | head -50
