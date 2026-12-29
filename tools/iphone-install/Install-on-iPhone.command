#!/bin/bash
set -eu
cd "$(dirname "$0")"
if ! xcrun --find xcodebuild >/dev/null 2>&1 || ! xcrun --find devicectl >/dev/null 2>&1; then
    echo 'Install and launch Xcode, then open Raptra.xcodeproj and choose your iPhone.'
    open 'https://apps.apple.com/app/xcode/id497799835'
    exit 1
fi
exec xcrun python3 install.py "$@"
