# Raptra on a Mac

**This is a preview.** It is built and tested on the Macs that GitHub rents out, and one person has tried it on their own, with an M4. Please [say what does not work](../../../issues). [Back to the front page](../README.md)

The same deck, the same stances, the same questions before anything risky, and the same link to an [Android phone](phone.md) or an [iPhone](iphone.md).

## Start it the first time

1. Unpack `Raptra-Mac-Apple.zip` (M1 or newer) or `Raptra-Mac-Intel.zip`, and move Raptra into *Applications*. Which one you have is in the Apple menu > *About This Mac*.
2. Open it. macOS says that it cannot check who made it, because this app is not registered with Apple. Close that message.
3. System Settings > *Privacy & Security* > scroll down > **Open Anyway**.
4. Raptra asks for what it needs, one after the other, before anything else. **Microphone** and **Speech Recognition** (its ears): choose *Allow*. **Accessibility** (its hands) and **Screen & System Audio Recording** (its eyes): macOS lets only you switch these on. Raptra opens the right list, you turn on the switch beside *Raptra*, and the page goes on by itself as soon as it is on.

After an update macOS can ask for some of it again. Then Raptra shows this page once more.

## What is different from Windows

| | On a Mac |
| --- | --- |
| Where it sits | The raptor in the menu bar |
| What you say is written down by | macOS, always on the Mac itself, in the languages it can do that in. Or Google or OpenAI, if you choose them |
| Keys are kept in | The Keychain |
| Settings, history, memory and the log | `~/Library/Application Support/Raptra` |
| The way out of the seal | `Control+Command+Q`, then sign in |
| "Hey Raptra" | macOS writes down what is said between two silences, on the Mac, and Raptra acts only on what begins with its name. There is no model of its own for that as on Windows |
| A new version | *Look for a new version* opens its page. It does not install itself yet |

## Where it ends

- It cannot act in the password windows of macOS.
- With an Indian, Chinese or Japanese input method in front, letters that Raptra types can go through that method. Switch to a Latin keyboard for long texts.
- Needs macOS 14 or newer.

## Personal development build

On a Mac with Xcode Command Line Tools, Python 3.11+ and the .NET 11 SDK:

```sh
sh tools/mac.sh out/mac
sh tools/mac_app.sh out/mac
open out/mac/Raptra.app
```

The same build produces a ZIP for the current CPU. The preview is ad-hoc signed, not notarized by Apple. Do not grant Accessibility or Screen Recording to a build you have not verified. On GitHub Actions, check the run conclusion and test logs before using the artifacts. The Mac build is separate from the existing Windows release; it does not publish or overwrite that release. Real hardware permissions, microphone and AI provider connectivity must be tested personally.
