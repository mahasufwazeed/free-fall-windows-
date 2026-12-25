# Freefall for Windows

Talk. It clicks. Hold a key, say what you want, and Freefall looks at your screen and does it: it clicks, types, scrolls, opens apps, draws on the screen to show you things, and answers questions about what you see.

This is a Windows desktop app for the open-source [Freefall](https://github.com/walidboulanouar/freefall) agent, which has its desktop app on the Mac. The agent itself (the "brain") is the original, unchanged, version 0.3.1; two small start files (`freefall_windows.py`, `freefall_windows_live.py`) teach it Windows: the commands this app has, and the names Windows gives to buttons, fields, lists and tick boxes. Everything you see and everything that touches Windows is new.

## Install

[**Download FreefallSetup.exe**](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/FreefallSetup.exe) (115 MB) and run it. It installs for you only, needs no administrator rights, and brings everything it needs (about 270 MB). Windows may say it does not know the publisher, because the file is not signed: choose **More info**, then **Run anyway**.

To remove it: Windows Settings > Apps > Installed apps > Freefall for Windows.

Needs Windows 10 version 2004 or newer, 64-bit. Built and tested on Windows 11.

## Use it

Freefall lives by the clock. Click the orange drop, or:

| Do this | Keys |
| --- | --- |
| Talk (hold, speak, let go) | `Ctrl+Shift+Space` |
| Open the panel and type | `Ctrl+Alt+F` |
| Stop everything, at any time | `Esc` `Esc` |

You can change the first two in Settings > Shortcuts.

**Say it and it happens** (new in 0.4.0, the Master Edition)

Clear commands need no model and no internet. Windows understands them on this PC, and Freefall does them the moment you let go of the keys:

| | For example |
| --- | --- |
| Apps and websites | "open Notepad", "switch to WhatsApp", "open YouTube", "search YouTube for piano" |
| In the app in front | "click Save", "press Enter", "type hello", "scroll down", "select all", "copy", "undo" |
| In the browser | "new tab", "next tab", "close tab", "go back", "refresh" |
| Windows | "maximise this window", "snap left", "take a screenshot", "lock the screen", "open Wi-Fi settings" |
| Sound and screen | "volume 40", "mute", "brightness 60", "next song", "pause" |

"Click Save" works with the names of the buttons, links and fields in the window in front. Anything that is not a clear command goes to your model as before. The commands are in English. Settings > Voice has the whole list, and you can type them too.

- **It asks first** before it closes a window or an app, sends, deletes, restarts, shuts down or signs out. Say "do it now" or "yes" to go ahead, "no" to leave it. "Restart the computer, do it now" skips the question.
- **Passwords, signing in and payments need your click.** A spoken yes is not enough, because anyone in the room could say it.
- **Hands free** (Settings > Voice, off at first): say "Freefall, next tab" without touching a key. The microphone stays open, and Windows listens for the name on this PC.
- **Longer sentences** can be written down by Google or OpenAI instead of Windows (Settings > Voice). They understand more. They get nothing before you agree. Commands that Windows recognises stay on this PC; one it does not recognise counts as a sentence and goes to them.

**Four ways to work**

- **Dry run** plans every step and does nothing.
- **Background** works inside apps and leaves your mouse alone, even in a window behind the one you are using.
- **Drive** uses your real mouse and keyboard, for apps that ignore Background. It is off until you allow it. Move the mouse to take over.
- **Guide** draws on your screen to show you how, and never clicks.

**Pick a model** in Settings > Models

- **Demo** needs nothing and only plans.
- **Local** uses [Ollama](https://ollama.com) on this PC: free, and nothing leaves it. Settings shows the models you have that can see pictures. How fast it is depends on your graphics card, and the first answer after a pause is the slowest.
- **OpenRouter, OpenAI, Anthropic, Gemini** and others need your own API key. Keys are kept in Windows Credential Manager.

**Talk to it live** (Settings > Models, with a Gemini or OpenAI key): *Live conversation* in the panel. In lists it picks several items, ticks or unticks boxes by their real state, and then presses the button. When one of these steps does not work, it does not press the button.

## Your privacy

- Nothing is sent to a company until you agree to that company by name.
- Password fields and password managers are black in the screenshots.
- *One app (Private)* in Settings > Privacy shares a single app's windows and nothing else.
- It asks before it sends, deletes, pays or types a password, and before it closes, restarts or shuts down anything. Right before every click it also reads the name of the button under the pointer, so a model that aims wrong is stopped too. No answer means no.
- Your voice is turned into text by Windows on this PC, unless you choose Google or OpenAI for longer sentences. Hands free listens for "Freefall" on this PC only. Freefall does not change your Windows speech profile.
- Settings, history and the log are in `%APPDATA%\Freefall`. Text that Freefall types is not written there. The log says what Live searched, did and why it stopped, what was asked and answered, and why Freefall was closed.

## What is different from the Mac app

- Speech to text uses the speech recognition that is part of Windows. It knows the languages installed in Windows and is less accurate than the Mac app's own voice models, which are not included. When it is unsure, it shows you the words first.
- Freefall cannot act in apps that run as administrator, or answer the Windows permission prompt.
- Commands are recognised in English. With a noisy room or an unusual name on a button, use the keys and say it again, or type it.
- Some apps (many games, and a few that draw their own controls) ignore Background mode. Use Drive there.

## Build it yourself

You need the .NET 11 SDK and Git Bash. Nothing else is downloaded.

```sh
sh tools/build.sh out            # build the app
sh tools/speech.sh out/bin/Freefall/debug
sh tools/package.sh work dist    # make dist/FreefallSetup.exe
```

Packaging takes the brain from an installed Freefall (`C:\Program Files\Freefall\brain`), or from the folder in `BRAIN`.

Tests are in `tests/Freefall.Tests`:

```
Freefall.Tests [lines_cases.json]        the parts without a screen; the file is from the Freefall repository
Freefall.Tests pc                        the same, and volume, brightness and windows on this PC (it puts them back)
Freefall.Tests capture <folder>          what a screenshot contains
Freefall.Tests looks <folder>            a picture of every window, light and dark
Freefall.Tests e2e <Freefall.exe> <folder> [background,drive,private,guide,asks,covered,live,closing,tools,flows,direct,web,enter,sentences]
Freefall.Tests e2e <Freefall.exe> <folder> real qwen3.5:4b
python -B tests/live_search.py <folder with the freefall package>
```

`e2e` runs the real app and brain against a small test window. It plays the model itself, so it needs no AI service; only `real` uses a model in Ollama. It waits until nobody is using the PC.

## Credits

Freefall is made by the Freefall contributors and is under the MIT License (see `LICENSE`). The installed app includes the Freefall brain with Python, and Microsoft's .NET; their licenses are in the `brain` and `runtime` folders.
