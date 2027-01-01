<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/banner-dark.png">
    <source media="(prefers-color-scheme: light)" srcset="assets/banner-light.png">
    <img src="assets/banner-light.png" alt="Raptra. Sees. Dives. Strikes." width="640">
  </picture>
</p>

<p align="center"><b>Tell your PC what you want. Raptra finds the spot on the screen and does it for you.</b><br>On Windows, from your Android phone or iPhone, and as a preview on the Mac. Free and open source.</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/mahasufwazeed/raptra?label=RELEASE&style=flat-square&labelColor=14181d&color=c8ff2e" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/WINDOWS-10%20%7C%2011-c8ff2e?style=flat-square&labelColor=14181d" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/ANDROID-8%2B-c8ff2e?style=flat-square&labelColor=14181d" alt="Android 8 or newer">
  <a href="LICENSE"><img src="https://img.shields.io/badge/LICENSE-MIT-c8ff2e?style=flat-square&labelColor=14181d" alt="License: MIT"></a>
</p>

<p align="center">
  <img src="assets/dive.gif" alt="Raptra at work. You say: “Hey Raptra, write the price of the table lamp into the note”. It sees the shop, dives to the price and strikes: 49 € stands in the note. Then the same on a phone." width="820">
</p>

<p align="center">
  <a href="#get-it"><b>Get it</b></a> &nbsp;/&nbsp; <a href="#first-strike"><b>First strike</b></a> &nbsp;/&nbsp; <a href="#four-stances"><b>Stances</b></a> &nbsp;/&nbsp; <a href="#nothing-risky-without-you"><b>Safety</b></a> &nbsp;/&nbsp; <a href="#in-your-pocket"><b>Phone</b></a> &nbsp;/&nbsp; <a href="#what-leaves-your-pc"><b>Privacy</b></a> &nbsp;/&nbsp; <a href="#the-handbook"><b>Handbook</b></a>
</p>

## Get it

| | Windows | Android |
| --- | --- | --- |
| **Download** | [**RaptraSetup.exe**](../../releases/latest/download/RaptraSetup.exe) | [**Raptra-Android.apk**](../../releases/latest/download/Raptra-Android.apk) |
| **Size** | 230 MB, about 435 MB installed | 44 MB |
| **Needs** | Windows 10 (version 2004) or 11, 64-bit | Android 8 or newer, and Raptra on your PC |
| **Good to know** | Installs for you only, without administrator rights. The file is not signed: if Windows does not know the publisher, choose **More info**, then **Run anyway** | It is not from the Play Store, so Android asks whether your browser may install apps |

| | iPhone and iPad | Mac (preview) |
| --- | --- | --- |
| **Get it** | Nothing to download. On the PC: Settings > Phone > **Connect a phone** > **iPhone**, then point the camera at the code | [**Raptra-Mac-Apple.zip**](../../releases/latest/download/Raptra-Mac-Apple.zip) for M1 or newer, [**Raptra-Mac-Intel.zip**](../../releases/latest/download/Raptra-Mac-Intel.zip) for older ones |
| **Needs** | iOS 16.4 or newer, and Raptra on your PC | macOS 14 or newer |
| **Good to know** | A page on your home screen, not an app from the App Store. It works while it is open. [More](docs/iphone.md) | Tested on GitHub's Macs and tried on one M4, and not registered with Apple: allow it once under *Privacy & Security*. [More](docs/mac.md) |

<details>
<summary><b>Check a download, update, remove</b></summary>
<br>

**Check.** The [release page](../../releases/latest) shows a SHA-256 beside each file. This must print the same one:

```powershell
(Get-FileHash RaptraSetup.exe -Algorithm SHA256).Hash
```

**Update.** Settings > About > **Look for a new version**. Raptra downloads the setup, checks that it is the file GitHub describes, closes for about a minute and comes back. The same button in the phone app opens the download. Neither of them ever looks by itself.

**Remove.** Windows Settings > Apps > Installed apps > Raptra.
</details>

<details>
<summary><b>You had "Freefall for Windows" from this page?</b></summary>
<br>

That was the name of this app until December 2026. Run `RaptraSetup.exe` once: your settings, keys, memory, workflows and connected phones come along, and the old program is removed. The old program's own button for a new version does not find Raptra.

On the phone, Raptra is a new app. Install it, connect it once with the code from Settings > Phone, and then remove the old one.
</details>

## First strike

1. **Pick a brain.** *Demo* needs nothing, *Local* runs on your own graphics card with Ollama, and with a key of your own you can use Gemini, OpenAI, Anthropic and others.
2. **Hold `Ctrl` `Shift` `Space`**, say "open Calculator", and let go.
3. **Press `Esc` twice** if you want it to stop. That works at any moment.

<p align="center">
  <img src="assets/deck.png" alt="Left the deck of Raptra on the PC, at work on “Write the price of the table lamp into the note”, with its plan and its steps. Right the phone, which shows the same screen live." width="100%">
</p>

That window is the **deck**. It opens with a click on the raptor by the clock, or with `Ctrl` `Alt` `R`.

## What you can send it after

| Say this | And this happens |
| --- | --- |
| "Open YouTube", "click Save", "volume 40", "next tab" | Done at once, on your PC, without a model |
| "Find the three cheapest flights to Berlin and put them in a table" | It makes a plan, does it part by part, and finds another way when something fails |
| "Remember that I use Edge" | It keeps that on your PC and thinks of it the next time |
| "Message Anna on WhatsApp: I am on my way" | It finds Anna in your contacts, writes the message, and asks before it is sent |
| "Save this as a workflow called invoices" | From now on "run invoices" is enough, or it runs by itself every weekday at 8:30 |
| A photo, a film or a PDF from your phone, with "how much is this bill?" or "put the names into the open sheet" | It reads what you sent, and answers or gets to work with it |
| "Send the newest download to my phone" | The file goes to your phone, encrypted, wherever you are |
| "Tell me when the export is done, then shut down" | It keeps an eye on it, rings on the PC and on your phone, and does the rest |
| "Set a timer for ten minutes", "what is 15 percent of 240?" | Answered without a model and without the internet |
| "சென்னைக்கு அடுத்த ரயில் எப்போது?" | You ask in Tamil, it answers in Tamil. Hindi, Telugu, Malayalam, Kannada and others work, too |
| "Watch me", you do it once, "do that for every row in Contacts" | It has learned it, asks once, and does it for each row of your table, without a model |
| "Go through all invoices in Downloads and make a table" | Every file gets a helper of its own, many at the same time, and you get an Excel table |
| "Show numbers", then "12" | Everything that can be pressed has a number, also icons without a name |
| The same thing every morning | It notices, and offers to do it by itself |
| "Seal the PC" | The display is blurred, keyboard and mouse are off, and you work on from your phone |

With a Gemini or OpenAI key you can also just talk back and forth with it, live, and interrupt it.

## Four stances

<p align="center">
  <img src="assets/stances.png" alt="Scout circles above and shows every step it would take, and touches nothing. Shadow works inside apps, unseen, and your mouse stays yours. Strike takes your real mouse and keyboard, and is off until you allow it. Coach draws on your screen and shows you how." width="100%">
</p>

Start with **Scout** if you want to see first what it would do. **Shadow** is for every day. Some games and a few other apps do not react to Shadow; for them there is **Strike**.

## Its eyes tell you

<p align="center">
  <img src="assets/eyes.png" alt="The eyes of the raptor in seven colours: ready is green-yellow, listening blue, thinking violet, working green-yellow with a trail, waiting amber, trouble red, done green." width="100%">
</p>

## Nothing risky without you

<p align="center">
  <img src="assets/asks.png" alt="Raptra has stopped beside the Send button of a mail and asks: Press Send? Cancel, or Do it now." width="100%">
</p>

- **It asks before it sends, deletes or pays**, before it closes, restarts or shuts down anything. Say "do it now" or "no", or click. No answer means no.
- **It reads the name of the button right before the click.** A model that aims wrong is stopped, too. Your yes is for that one button: if something else is there by then, it asks again.
- **Passwords, signing in and payments need your own click.** Anyone in the room could say yes.
- **`Esc` `Esc` stops everything.** In Strike, moving the mouse is enough to take over.

## Say its name

<p align="center">
  <img src="assets/hey.png" alt="Say Hey Raptra. Left: the raptor spreads its wings at the bottom of the screen and writes along what you say. Right: it answers, 15% of 240 = 36." width="100%">
</p>

Switch it on once in Settings > Voice > **Hey Raptra**. A small model on your PC listens for the name and for nothing else. [More about it](docs/hey-raptra.md)

## In your pocket

<p align="center">
  <img src="assets/phone.png" alt="Four screens of Raptra for Android: a photo of a bill goes along with the order “Add it to my expenses”, the live view of the PC, a question with No and Do it now, and the sealed PC." width="100%">
</p>

1. Install [Raptra-Android.apk](../../releases/latest/download/Raptra-Android.apk) on the phone.
2. On the PC: Settings > Phone > **Connect a phone**.
3. On the phone: **Scan the code**. When both show the same four digits, choose **Allow** on the PC.

With an iPhone: choose **iPhone** in step 2, and [go on here](docs/iphone.md).

It works from any network to any other, at any distance, and nothing has to be changed in your router. The PC has to be on and signed in; if it is not there, the phone says why. Phone and PC meet at a relay on the internet; everything is encrypted before it leaves either of them, and the relay never sees what is said or shown. [All about the phone](docs/phone.md)

## From your words to the strike

<p align="center">
  <img src="assets/path.png" alt="The way of an order in five steps. You: say it, type it or use the phone. Ear: clear orders are understood on the PC. Brain: the model you picked plans the rest. Guard: reads the button and asks before anything risky. Strike: it clicks and types, then looks again. Esc Esc stops everything." width="100%">
</p>

## Pick a brain

| Brain | What it needs |
| --- | --- |
| **Demo** | Nothing. It only plans |
| **Local** | [Ollama](https://ollama.com) on this PC. Free, and nothing leaves it. How fast it is depends on your graphics card |
| **Gemini, OpenAI, Anthropic, OpenRouter** and others | Your own API key, kept in Windows Credential Manager. You pay that company for what you use |

Talking live needs a Gemini or OpenAI key.

## What leaves your PC

| | |
| --- | --- |
| **To the company of your model** | Your request and pictures of the screen, only after you agreed to that company by name. With *Local*: nothing |
| **To Google or OpenAI, as sound** | Only if you choose one of them to write down what you say, or while you talk live |
| **To the relay** | Only with a connected phone, and only encrypted. Files between phone and PC go the same way |
| **To Apple, Google or Mozilla** | Only when you allowed messages on an iPhone or in a browser: that something came, encrypted for that phone alone |
| **To Cloudflare or Google** | Only with a connected phone, and only when your network does not find the free relays: the question where they are |
| **To GitHub** | Only when you press "Look for a new version", and only the name of the program |
| **Never** | Password fields and password managers: they are black in every picture. The sound while Raptra waits for its name |

Settings, history, memory, contacts, workflows and the log stay in `%APPDATA%\Raptra`, where you can read and delete them. *One app (Private)* in Settings > Privacy shares the windows of a single app and nothing else.

## Where it ends

- Raptra cannot act in apps that run as administrator, or answer the permission prompt of Windows.
- English is written down on your PC by a model of its own. For other languages Windows' own speech recognition is less accurate; Google or OpenAI understand more, if you let them.
- When it is not sure what you said, it shows you the words or asks again. It never acts on a guess.
- It is built and tested on Windows 11. The Mac version is a preview.

## The handbook

| Page | What is in it |
| --- | --- |
| [Orders](docs/orders.md) | What you can say, keeping watch, files, long tasks, memory, contacts, workflows, languages, stances, live |
| [Hey Raptra](docs/hey-raptra.md) | Everything without a key, on the PC and on the phone |
| [Raptra for Android](docs/phone.md) | Connecting, sending files both ways, the live view, shortcuts, the seal, what the relay sees |
| [Raptra on an iPhone](docs/iphone.md) | To the home screen, linking, what an iPhone does not allow |
| [Raptra on a Mac](docs/mac.md) | The preview: the first start, what is different |
| [Build it yourself](docs/build.md) | All apps, the tests, the logo and the pictures of this page |
| [Contributing](CONTRIBUTING.md) and [Security](SECURITY.md) | How to help, and how to report a hole |

## Credits

Raptra is open source under the [MIT License](LICENSE). The part that plans the steps, the brain, is [Freefall](https://github.com/walidboulanouar/freefall) 0.3.1 by the Freefall contributors, also under the MIT License and used unchanged. Raptra is not made or endorsed by them.

The name is heard by [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache License 2.0) with its small model for names. English is written down by NVIDIA's [Parakeet TDT-CTC 110M](https://huggingface.co/nvidia/parakeet-tdt_ctc-110m) (CC BY 4.0), converted by the sherpa-onnx project. The installed app also brings Python and Microsoft's .NET; their licenses are in its `brain` and `runtime` folders. [All notices](phone/app/src/main/assets/hear/NOTICES.txt)

Google, Gemini, OpenAI, Anthropic, Microsoft, Windows, Android, Apple, iPhone and Mac are names of their owners. This project has nothing to do with them.
