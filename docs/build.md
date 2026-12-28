# Build it yourself

[Back to the front page](../README.md)

You need the .NET 11 SDK and Git Bash.

```sh
sh tools/hear.sh downloads hear  # once: what hears "Hey Freefall", about 165 MB from github.com/k2-fsa/sherpa-onnx
sh tools/build.sh out            # build the app
HEAR=hear sh tools/speech.sh out/bin/Freefall/debug
HEAR=hear sh tools/package.sh work dist    # make dist/FreefallSetup.exe
```

Without the first step the app works, but only the speech recognition of Windows listens.

Packaging takes the brain from an installed Freefall (`C:\Program Files\Freefall\brain`), or from the folder in `BRAIN`.

The Android app is in `phone`. It needs what `tools/hear.sh` puts there, the Android SDK and the Java of Android Studio: `gradlew :app:assembleRelease`, with `FREEFALL_PHONE_KEYS` set to a file with `store`, `password` and `alias` of your signing key.

## Tests

Tests are in `tests/Freefall.Tests`:

```
Freefall.Tests [lines_cases.json]        the parts without a screen; the file is from the Freefall repository
Freefall.Tests part logic|phone|sound|clock|update|live   a part of it; the six can run at the same time
Freefall.Tests talk <folder> [part]      whole conversations with "Hey Freefall": computer voices, nothing is shown or played
Freefall.Tests apps                      the apps of this PC as the phone gets them
Freefall.Tests livespeed                 what a picture for the phone costs this PC
Freefall.Tests pc                        the same, and volume, brightness and windows on this PC (it puts them back)
Freefall.Tests capture <folder>          what a screenshot contains
Freefall.Tests curtain <folder>          the display lock on the real display, for a few seconds
Freefall.Tests looks <folder>            a picture of every window, light and dark
Freefall.Tests e2e <Freefall.exe> <folder> [background,drive,private,guide,asks,covered,live,closing,tools,flows,direct,web,enter,sentences,long,workflows,memory,tamil,phone,watch,call,locks]
Freefall.Tests e2e <Freefall.exe> <folder> real qwen3.5:4b
Freefall.Tests e2e <Freefall.exe> <folder> reallong qwen3.5:4b
Freefall.Tests e2e <Freefall.exe> <folder> android    the real Freefall for the Android app: the code is in <folder>/pair.png
Freefall.Tests host [relays] [picture.jpg]            a PC without a Freefall, to try the Android app with
Freefall.Tests relay <port>                           a small relay on this PC
python -B tests/live_search.py <folder with the freefall package>
python -B tests/long_tasks.py <folder with the freefall package>
```

`e2e` runs the real app and brain against a small test window. It plays the model itself, so it needs no AI service; only `real` and `reallong` (requests with several parts) use a model in Ollama. It waits until nobody is using the PC.

## The pictures of these pages

Everything that shows the app is the app itself: the test program draws its windows into files, without showing them. The screens of the phone are screenshots of the Android app, connected to `Freefall.Tests host`. The people and companies in them are invented. `tools/pictures` puts them together, with Chrome and, for the moving one, ffmpeg:

```sh
Freefall.Tests pictures shots                # the windows of the app, light and dark
node tools/pictures/make.mjs shots assets    # all pictures, or name the ones you want
```

The desktop on the phone is drawn, too: `node tools/pictures/make.mjs shots shots desktop`, and then `Freefall.Tests host <relays> shots/desktop.png`. Put the screens of the phone into `shots` as `phone-home.png`, `phone-live.png`, `phone-ask.png` and `phone-lock.png`.
