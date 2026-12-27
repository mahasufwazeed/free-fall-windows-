#!/bin/sh
# Puts together what hears "Hey Freefall" and writes down English on the PC and on the phone (sherpa-onnx, see README.md).
# Usage: sh tools/hear.sh <folder for the downloads> <folder for the PC's models>
# What is already in the first folder is used; the rest, about 165 MB in all, comes from github.com/k2-fsa/sherpa-onnx.
set -e
dl="${1:?folder for the downloads}"; to="${2:?folder for the models}"; here="$(cd "$(dirname "$0")/.." && pwd)"
U=https://github.com/k2-fsa/sherpa-onnx/releases/download
mkdir -p "$dl" "$to"
get() { # <address> <sha256>
  f="$dl/$(basename "$1")"
  [ -f "$f" ] || curl -fL --retry 3 -o "$f" "$1"
  echo "$2 *$f" | sha256sum -c --quiet - || { echo "$f is not the file it should be"; exit 1; }
}
K=sherpa-onnx-kws-zipformer-gigaspeech-3.3M-2024-01-01; A=sherpa-onnx-nemo-parakeet_tdt_ctc_110m-en-36000-int8; W=sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-no-tts-lib; L=sherpa-onnx-static-link-onnxruntime-2.0.4.aar
get $U/kws-models/$K.tar.bz2 f170013b4716e41b62b9bfd809687c207cef798ef9bc6534d524e17af9b6561a
get $U/asr-models/$A.tar.bz2 17f945007b52ccd8b7200ffc7c5652e9e8e961dfdf479cefcabd06cf5703630b
get $U/v2.0.4/$W.tar.bz2 cb82aa455d4058ab68b64ba0db79f35aabc407c93b679608116555ea1b6a18ae
get $U/v2.0.4/$L 0a8a733aeec4da28f0a22375606ee1c7d8b9c7125babd707a9a0d4e3a3975087
# Each archive is unpacked once, all three at the same time.
mkdir -p "$dl/open"
for a in $K $A $W; do [ -f "$dl/open/$a.done" ] || { tar -xjf - -C "$dl/open" < "$dl/$a.tar.bz2" && touch "$dl/open/$a.done"; } & done
wait
out() { [ -f "$dl/open/$1.done" ] || { echo "$1 could not be unpacked"; exit 1; }; cp "$dl/open/$1/$2" "$3"; }
P=epoch-12-avg-2-chunk-16-left-64
out $K encoder-$P.int8.onnx "$to/name-encoder.onnx"; out $K decoder-$P.onnx "$to/name-decoder.onnx"; out $K joiner-$P.int8.onnx "$to/name-joiner.onnx"; out $K tokens.txt "$to/name-tokens.txt"
out $A model.int8.onnx "$to/sentence.onnx"; out $A tokens.txt "$to/sentence-tokens.txt"
out $W lib/onnxruntime.dll "$to/onnxruntime.dll"; out $W lib/sherpa-onnx-c-api.dll "$to/sherpa-onnx-c-api.dll"
phone="$here/phone/app"
cp "$phone/src/main/assets/hear/name-words.txt" "$to/"
mkdir -p "$phone/libs"; cp "$dl/$L" "$phone/libs/sherpa-onnx.aar"
cp "$to"/name-encoder.onnx "$to"/name-decoder.onnx "$to"/name-joiner.onnx "$to"/name-tokens.txt "$phone/src/main/assets/hear/"
ls "$to"
