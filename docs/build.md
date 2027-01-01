# Build it yourself

All apps, the tests, the logo and the pictures. [Back to the front page](../README.md)

You need the .NET 11 SDK and Git Bash.

```sh
sh tools/hear.sh downloads hear  # once: what hears "Hey Raptra", about 165 MB from github.com/k2-fsa/sherpa-onnx
sh tools/build.sh out            # build the app
HEAR=hear sh tools/speech.sh out/bin/Raptra/debug
HEAR=hear sh tools/package.sh work dist    # make dist/RaptraSetup.exe
```

Without the first step the app works, but only the speech recognition of Windows listens.

The brain, [Freefall](https://github.com/walidboulanouar/freefall) 0.3.1, is not in this repository. Packaging takes it from an installed one (`C:\Program Files\Freefall\brain`), or from the folder in `BRAIN`.

The Android app is in `phone`. It needs what `tools/hear.sh` puts there, the Android SDK and the Java of Android Studio: `gradlew :app:assembleRelease`, with `RAPTRA_PHONE_KEYS` set to a file with `store`, `password` and `alias` of your signing key.

The web app for the iPhone is in `web`: plain files, nothing to build. `node web/tests/serve.mjs 8123 pc` serves it on this PC, linked to a PC without a Raptra.

The Mac app is in `src/Raptra.Mac` (windows) and `src/Raptra.Mac.Base` (hands, eyes and ears). It shares the rest with Windows. On a Mac with Xcode's command line tools and the .NET 11 SDK:

```sh
sh tools/mac.sh out/mac          # the part in Swift
sh tools/mac_app.sh out/mac      # out/mac/Raptra.app with its brain, for the kind of Mac you are on
```

`.github/workflows/mac-preview.yml` does this, and all tests for the Mac and the iPhone, on GitHub's Macs. It starts by hand: Actions > Mac preview > Run workflow, or `gh workflow run mac-preview.yml --ref next`.

## Tests

Tests are in `tests/Raptra.Tests`:

```
Raptra.Tests [lines_cases.json]        the parts without a screen; the file is from the repository of the brain
Raptra.Tests part logic|phone|files|watch|sound|clock|update|live   a part of it; they can run at the same time
Raptra.Tests talk <folder> [part]      whole conversations with "Hey Raptra": computer voices, nothing is shown or played
Raptra.Tests apps                      the apps of this PC as the phone gets them
Raptra.Tests livespeed                 what a picture for the phone costs this PC
Raptra.Tests pc                        the same, and volume, brightness and windows on this PC (it puts them back)
Raptra.Tests capture <folder>          what a screenshot contains
Raptra.Tests curtain <folder>          the display lock on the real display, for a few seconds
Raptra.Tests looks <folder>            a picture of every window, light and dark
Raptra.Tests e2e <Raptra.exe> <folder> [background,drive,private,guide,asks,covered,live,closing,tools,flows,direct,web,enter,sentences,long,workflows,memory,tamil,phone,files,vigil,watch,call,locks]
Raptra.Tests e2e <Raptra.exe> <folder> real qwen3.5:4b
Raptra.Tests e2e <Raptra.exe> <folder> reallong qwen3.5:4b
Raptra.Tests e2e <Raptra.exe> <folder> android    the real Raptra for the Android app: the code is in <folder>/pair.png
Raptra.Tests host [relays] [picture.jpg]            a PC without a Raptra, to try the Android app with
Raptra.Tests far <word> <minutes>                    the same for a phone anywhere in the world: FarTest.kt with the word in RAPTRA_FAR
Raptra.Tests relay <port>                           a small relay on this PC
Raptra.Tests names                                  the four free relays, reached as from networks that answer no names, or wrong ones
Raptra.Tests found <Raptra.exe> <folder>            what a phone finds when Windows shuts down, sleeps or starts again; needs no screen
python -B tests/live_search.py <folder with the freefall package>
python -B tests/long_tasks.py <folder with the freefall package>
python -B tests/phone_files.py <folder with the freefall package>
python -B tests/keeping_watch.py <folder with the freefall package>
```

```
Raptra.Mac.Tests native | looks <folder> | app <Raptra.app> <folder> | part logic|phone|files|watch|clock|update|live
node --test web/tests/parts.test.mjs web/tests/files.test.mjs                                      the web app without a page
RAPTRA_TESTS=<Raptra.Tests> node --test web/tests/link.test.mjs           its link to the PC's own code
RAPTRA_TESTS=<Raptra.Tests> node --test web/tests/page.test.mjs web/tests/send.test.mjs web/tests/bells.test.mjs   the whole of it, in Chrome
RAPTRA_TESTS=<Raptra.Mac.Tests> node --test web/tests/iphone.test.mjs     the same in Safari on a simulated iPhone, on a Mac
```

`e2e` runs the real app and brain against a small test window. It plays the model itself, so it needs no AI service; only `real` and `reallong` (requests with several parts) use a model in Ollama. It waits until nobody is using the PC.

## The logo

The raptor and the letters are drawn in `tools/brand/brand.js`. One command makes the icons of both apps from it, and the banner of the front page:

```sh
node tools/brand/make.mjs assets
```

## The pictures of these pages

Everything that shows the app is the app itself: the test program draws its windows into files, without showing them. The screens of the phone are screenshots of the Android app, connected to `Raptra.Tests host`. The people, the shop and its lamps are invented. `tools/pictures` puts them together, with Chrome and, for the moving one, ffmpeg:

```sh
Raptra.Tests pictures shots                # the windows of the app, light and dark
node tools/pictures/make.mjs shots assets    # all pictures, or name the ones you want
```

The desktop on the phone is drawn, too: `node tools/pictures/make.mjs shots shots desktop`, and then `Raptra.Tests host <relays> shots/desktop.png`. Put the screens of the phone into `shots` as `phone-home.png`, `phone-live.png`, `phone-ask.png` and `phone-lock.png`.

## The iPhone app

`ios/Raptra.xcodeproj` packs the files of `web` into an app. [How to put it on your iPhone](iphone.md#as-a-real-app-for-people-with-a-mac).

```sh
xcodebuild -project ios/Raptra.xcodeproj -scheme Raptra -destination 'generic/platform=iOS Simulator' build
# With a simulated iPhone switched on, and the test program of the Mac built as above:
RAPTRA_TESTS="$PWD/out/tests/Raptra.Mac.Tests" IPHONE_ID="<udid>" node tools/ios_test.mjs
```

That test taps and types as a person does, in the app and in Safari: a wrong code, linking, the same digits on both sides, a question before something risky, sleep and a new start, and cutting the link. `web/tests/iphone.test.mjs` looks inside the page in Safari.
