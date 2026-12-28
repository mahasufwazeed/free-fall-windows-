<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/logo-light.png">
    <img src="assets/logo-light.png" alt="Freefall for Windows and Android" width="380">
  </picture>
</h1>

<p align="center">
  <a href="https://github.com/mahasufwazeed/free-fall-windows-/releases/latest"><img src="https://img.shields.io/github/v/release/mahasufwazeed/free-fall-windows-?label=release&color=ff6233" alt="Latest release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2ea44f" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/Android-8%2B-3DDC84?logo=android&logoColor=white" alt="Android 8 or newer">
  <img src="https://img.shields.io/badge/models-any-555555" alt="Works with any model">
</p>

<p align="center"><b>Talk. It clicks. The open-source agent for your Windows PC, and for your phone.</b></p>

<p align="center">
  <img src="assets/talk.gif" alt="Freefall in motion: you say “Hey Freefall, find Priya in Contacts”. The orange drop flies to the search field, types the name and finds her. Then the same from a phone." width="640">
</p>

Hold a key, or just say "Hey Freefall", and tell it what you want. Freefall looks at your screen and does it: it clicks, types, scrolls, opens apps, draws on the screen to show you things, and answers questions about what you see. With **Freefall for Android** you do the same from your phone, at home or on the way.

> [!NOTE]
> This is an independent Windows and Android app for the open-source [Freefall](https://github.com/walidboulanouar/freefall) agent by Walid Boulanouar and contributors. It is not their official app. The agent inside is theirs, unchanged; the Windows app and the phone app are new. Download it only from the [Releases page](https://github.com/mahasufwazeed/free-fall-windows-/releases) of this repository.

## Quickstart

1. **Install.** Download [FreefallSetup.exe](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/FreefallSetup.exe) and run it.
2. **Set it up.** Pick a model: **Demo** (no key), **Local** (Ollama, free and private) or a company with your own key. Say yes to what is sent, and to whom.
3. **Use it.** Hold `Ctrl+Shift+Space`, say "open Calculator", and let go. `Esc` `Esc` stops it at any time.

## Install

<p>
  <a href="https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/FreefallSetup.exe"><img src="https://img.shields.io/badge/Download-Freefall%20for%20Windows-0078D4?style=for-the-badge" alt="Download Freefall for Windows (EXE)"></a>
  <a href="https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/Freefall-Android.apk"><img src="https://img.shields.io/badge/Download-Freefall%20for%20Android-3DDC84?style=for-the-badge&logo=android&logoColor=white" alt="Download Freefall for Android (APK)"></a>
</p>

**Windows** (229 MB). It installs for you only, needs no administrator rights, and brings everything it needs (about 435 MB). You need Windows 10 version 2004 or newer, 64-bit; it is built and tested on Windows 11. The file is not signed, so Windows may say that it does not know the publisher: choose **More info**, then **Run anyway**.

**Android** (44 MB, Android 8 or newer). Open the file on the phone. Android asks whether your browser may install apps, because this one is not from the Play Store. Then [connect it to your PC](#your-pc-from-your-phone).

**Check a download.** The [release page](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest) shows a SHA-256 beside each file. This must print the same one:

```powershell
(Get-FileHash FreefallSetup.exe -Algorithm SHA256).Hash
```

**Update.** Settings > About > **Look for a new version**. It downloads the setup, checks that it is the file GitHub describes, and then Freefall closes for about a minute and comes back. Your settings and your memory stay. The same button in the settings of the phone app opens the download. Neither of them ever looks by itself.

**Remove.** Windows Settings > Apps > Installed apps > Freefall for Windows.

## How it works

<p align="center">
  <img src="assets/how-it-works.png" alt="How it works: you talk at your PC or from your phone. Clear commands run at once on the PC. Any model plans the rest. Everything goes through a safety check before it clicks, and fresh pictures of the screen go back to the model." width="100%">
</p>

```mermaid
flowchart TD
    you["You at the PC: voice, keys, typing"] --> app["Freefall for Windows"]
    phone["Your phone"] <-->|"encrypted, through a relay"| app
    app -->|"clear command"| check{"Safety check"}
    app -->|"anything else"| brain["Freefall brain, on your PC"]
    model["The model you picked"] <-->|"words and pictures"| brain
    brain -->|"next step"| check
    check -->|"risky"| ask["Asks you first"]
    check -->|"fine"| act["Clicks, types, opens"]
    ask -->|"do it now"| act
    act -.->|"fresh picture of the screen"| brain
```

## Features

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/hero-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/hero-light.png">
    <img src="assets/hero-light.png" alt="Talk, it clicks. The orange drop on its way to the search field of a Contacts window, and the same PC on a phone." width="100%">
  </picture>
</p>

- **Say it and it happens.** "Open YouTube", "click Save", "volume 40", "next tab": clear commands need no model and are done the moment you let go of the keys. [The list](docs/what-it-can-do.md#say-it-and-it-happens)
- **"Hey Freefall"** without a key, on the PC and on the phone, with timers, reminders and sums. [More](docs/hey-freefall.md)
- **Your PC from anywhere**: see its screen live on the phone and talk with it, over any network. [More](docs/phone.md)
- **Live conversation** with Gemini Live or OpenAI Realtime: talk, interrupt, and watch it work. [More](docs/what-it-can-do.md#talk-to-it-live)
- **Long tasks**: it makes a plan, does it part by part, finds another way when something fails, and goes on after a restart. [More](docs/what-it-can-do.md#long-tasks)
- **Memory and workflows**: "remember that I use Edge", "run good morning". They stay on your PC, and you can read and delete them. [More](docs/what-it-can-do.md#memory)
- **Your language**: ask in Tamil and it answers in Tamil. Hindi, Telugu, Malayalam, Kannada, English and others work, too. [More](docs/what-it-can-do.md#it-answers-in-your-language)
- **A lock for everyone but you**: blur the display and switch keyboard and mouse off, while you work on from the phone. [More](docs/phone.md#lock-the-pc-but-not-for-your-phone)

## The Windows app

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/app-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/app-light.png">
    <img src="assets/app-light.png" alt="Left: the panel of Freefall while it works on a request with three parts. Right: the first page of the setup, Pick your agent." width="100%">
  </picture>
</p>

Freefall lives by the clock. Click the orange drop, or:

| Do this | Keys |
| --- | --- |
| Talk (hold, speak, let go) | `Ctrl+Shift+Space` |
| Open the panel and type | `Ctrl+Alt+F` |
| Stop everything, at any time | `Esc` `Esc` |

You can change the first two in Settings > Shortcuts. Or use no keys at all:

<p align="center">
  <img src="assets/hey-freefall.png" alt="Hey Freefall. Left: a light at the bottom of the screen, and your words while you talk. Right: the answer, 15% of 240 = 36." width="100%">
</p>

Switch it on once in Settings > Voice > **Hey Freefall**. The name is heard on your PC by a small model of its own, and nothing is recorded or sent while nobody says it. ["Hey Freefall" in detail](docs/hey-freefall.md)

## Your PC from your phone

<p align="center">
  <img src="assets/phone.png" alt="Four screens of the phone app: shortcuts and the lock, the live picture of the PC with an answer, a question with Do it now and No, and the locked PC." width="100%">
</p>

**Connect them once**

1. Install [Freefall-Android.apk](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/Freefall-Android.apk) on the phone.
2. On the PC: Settings > Phone > **Connect a phone**.
3. On the phone: **Scan the code**. Both show the same four digits. Choose **Allow** on the PC.

Nothing has to be changed in your router. Both meet at a relay on the internet, and everything is encrypted on the phone and on the PC; the relay never sees what is said or shown. You can use a relay of your own. [Everything about the phone app](docs/phone.md)

## Four modes

<p align="center">
  <img src="assets/modes.png" alt="Dry run shows the steps and clicks nothing. Background works inside apps and leaves your mouse alone. Drive uses your real mouse and keyboard. Guide draws on the screen and never clicks." width="100%">
</p>

- **Dry run** plans every step and does nothing.
- **Background** works inside apps and leaves your mouse alone, even in a window behind the one you are using.
- **Drive** uses your real mouse and keyboard, for apps that ignore Background. It is off until you allow it. Move the mouse to take over.
- **Guide** draws on your screen to show you how, and never clicks.

## You stay in charge

<p align="center">
  <img src="assets/asks.png" alt="Freefall has stopped at the Send button of a mail and asks: Press Send? Cancel, or Do it now." width="100%">
</p>

- **It asks before it sends, deletes, pays** or types a password, and before it closes, restarts or shuts down anything. Say "do it now" or "no", or click. No answer means no.
- **It reads the name of the button** under the pointer right before every click, so a model that aims wrong is stopped, too. A yes is for the button it was about: if something else is there by then, it asks again.
- **Passwords, signing in and payments need your click.** A spoken yes is not enough, because anyone in the room could say it.
- **`Esc` `Esc` stops everything**, at any time.

**The drop shows what Freefall is doing**

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/states-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/states-light.png">
    <img src="assets/states-light.png" alt="The drop in seven states: ready, listening, thinking, working, waiting for you, needs a look, done." width="100%">
  </picture>
</p>

## Models

| Pick | What it needs |
| --- | --- |
| **Demo** | Nothing. It only plans |
| **Local** | [Ollama](https://ollama.com) on this PC: free, and nothing leaves it. How fast it is depends on your graphics card |
| **OpenRouter, OpenAI, Anthropic, Gemini** and others | Your own API key, kept in Windows Credential Manager |

Live conversation needs a Gemini or OpenAI key.

## Freefall compared

<p align="center">
  <img src="assets/compare.png" alt="Freefall for Windows: open source, a full Windows app, an Android app, any model, free. The original Freefall: open source, a Mac app, Windows and Linux in preview, any model, free. OpenAI Skydive: not open source, Mac only, OpenAI models, with ChatGPT Pro or Business Premium." width="100%">
</p>

<sub>As of December 2026. Sources: [the original Freefall](https://github.com/walidboulanouar/freefall), [OpenAI on Skydive](https://help.openai.com/en/articles/20001745-using-skydive). Something wrong or out of date? Please [open an issue](https://github.com/mahasufwazeed/free-fall-windows-/issues).</sub>

## Your privacy

- Nothing is sent to a company until you agree to that company by name.
- Password fields and password managers are black in the screenshots.
- *One app (Private)* in Settings > Privacy shares a single app's windows and nothing else.
- Without a connected phone there is no connection to a relay, and nothing can reach this PC from outside.
- Your voice is turned into text on this PC, unless you choose Google or OpenAI for longer sentences. "Hey Freefall" is listened for on this PC only, and on the phone only on the phone. Freefall does not change your Windows speech profile.
- The memory goes along only with your own requests, to the model you picked, and only the part that fits. Off means that nothing new is kept and nothing goes along.
- GitHub is asked for a newer version only when you press the button for it. It gets the name of the program and nothing else.
- Settings, history, memory, workflows and the log are in `%APPDATA%\Freefall`. Text that Freefall types is not written there, unless you put it into a workflow or tell the memory. The log says what Live searched, did and why it stopped, what was asked and answered, and why Freefall was closed.

## Good to know

- Freefall cannot act in apps that run as administrator, or answer the Windows permission prompt.
- Some apps (many games, and a few that draw their own controls) ignore Background mode. Use Drive there.
- Speech to text uses a model of its own for English, and the speech recognition that is part of Windows for the other languages installed there, which is less accurate. When it is unsure, it shows you the words first, or asks you to say it again.
- Windows recognises spoken commands in English. With a noisy room or an unusual name on a button, use the keys and say it again, or type it.

## More to read

| Page | What is in it |
| --- | --- |
| [What it can do](docs/what-it-can-do.md) | Commands, long tasks, memory, workflows, languages, models, Live |
| ["Hey Freefall"](docs/hey-freefall.md) | Everything you can say without a key, on the PC and on the phone |
| [Freefall for Android](docs/phone.md) | Connecting, live picture, shortcuts, the lock, what the relay sees |
| [Build it yourself](docs/build.md) | Building both apps, the tests, and the pictures on this page |
| [Contributing](CONTRIBUTING.md) and [Security](SECURITY.md) | How to help, and how to report a hole |

## Credits

Freefall is made by the [Freefall contributors](https://github.com/walidboulanouar/freefall) and is under the [MIT License](LICENSE). The agent inside this app (the "brain") is their version 0.3.1, unchanged. Four small start files teach it Windows (`freefall_windows.py`, `freefall_windows_live.py`), long tasks (`freefall_windows_agent.py`) and to answer in your language (`freefall_windows_tongue.py`).

The installed app includes that brain with Python, and Microsoft's .NET; their licenses are in the `brain` and `runtime` folders. "Hey Freefall" is heard by [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache License 2.0) with its small model for names, and English is written down by NVIDIA's [Parakeet TDT-CTC 110M](https://huggingface.co/nvidia/parakeet-tdt_ctc-110m) (CC BY 4.0), converted by the sherpa-onnx project. [All notices](phone/app/src/main/assets/hear/NOTICES.txt).

Skydive and ChatGPT are names of OpenAI. This project has nothing to do with OpenAI, Google, Microsoft or Anthropic.
