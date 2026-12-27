# Freefall for Windows

Talk. It clicks. Hold a key, say what you want, and Freefall looks at your screen and does it: it clicks, types, scrolls, opens apps, draws on the screen to show you things, and answers questions about what you see.

With [Freefall for Android](#from-your-phone) you can do the same from your phone, at home or on the way: see the screen of your PC live, talk with Gemini Live or OpenAI Realtime about it, and hear the answers.

This is a Windows desktop app for the open-source [Freefall](https://github.com/walidboulanouar/freefall) agent, which has its desktop app on the Mac. The agent itself (the "brain") is the original, unchanged, version 0.3.1; four small start files teach it Windows (`freefall_windows.py`, `freefall_windows_live.py`: the commands this app has, and the names Windows gives to buttons, fields, lists and tick boxes), long tasks (`freefall_windows_agent.py`) and to answer in your language (`freefall_windows_tongue.py`). Everything you see and everything that touches Windows is new.

## Install

[**Download FreefallSetup.exe**](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/FreefallSetup.exe) (229 MB) and run it. It installs for you only, needs no administrator rights, and brings everything it needs (about 435 MB). Windows may say it does not know the publisher, because the file is not signed: choose **More info**, then **Run anyway**.

**Updates** (since 0.13.0): Settings > About > **Look for a new version**. It downloads the setup, checks that it is the file GitHub describes, and then Freefall closes for about a minute and comes back. Your settings and your memory stay. The same button in the settings of the phone app opens the download. Neither of them ever looks by itself.

To remove it: Windows Settings > Apps > Installed apps > Freefall for Windows.

Needs Windows 10 version 2004 or newer, 64-bit. Built and tested on Windows 11.

## Use it

Freefall lives by the clock. Click the orange drop, or:

| Do this | Keys |
| --- | --- |
| Talk (hold, speak, let go) | `Ctrl+Shift+Space` |
| Open the panel and type | `Ctrl+Alt+F` |
| Stop everything, at any time | `Esc` `Esc` |

You can change the first two in Settings > Shortcuts. Or use no keys at all:

### Say "Hey Freefall"

New in 0.12.0. Switch it on once in Settings > Voice > **Hey Freefall**. From then on just talk, from across the room:

| You say | What happens |
| --- | --- |
| "Hey Freefall, open YouTube" | It does it |
| "Hey Freefall", and then you wait | A soft tone and a light at the bottom of the screen: it listens. You see your words while you talk |
| "What is on my screen?" | It answers out loud, and on the screen |
| Something else, right after the answer | It listens for six more seconds, without the name |
| "Thanks", "never mind", or `Esc` | It is over |
| "Hey Freefall" while it talks | It is quiet and listens |

- **Timers and reminders**: "set a timer for ten minutes", "remind me at five to call Anna", "wake me up at 7", "how much time is left?", "cancel the timer". When one is due it rings for up to a minute, until somebody says "stop" or "snooze" (a reminder rings only for a moment). They ring while Freefall is running and the PC is awake; what was missed it says later.
- **Sums**: "what is 15 percent of 240?", "200 plus 10 percent", "ten miles in kilometres". Timers, reminders and sums need no model and no internet, and work with the keys and typed as well.
- **The name is heard on this PC**, by a small model of its own. Nothing is recorded or sent while nobody says it. English is then written down on this PC, too. To talk in Tamil or another language, choose Google or OpenAI in Settings > Voice; they get what you say after the name.
- **It never acts on a guess.** When it is not sure what you said, it asks you to say it again. What asks first with the keys asks first here, too.
- The microphone stays open as long as this is on. The tone, the spoken answer and the listening afterwards can each be switched off.

## From your phone

Say on your phone what the PC should do, and it does it, in the same Wi-Fi or in any other network. (For Android 8 or newer.)

**Connect them once**

1. On the phone, download [**Freefall-Android.apk**](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/Freefall-Android.apk) and open it. Android asks whether your browser may install apps, because this one is not from the Play Store.
2. On the PC: Settings > Phone > **Connect a phone**.
3. On the phone: **Scan the code**. Both show the same four digits. Choose **Allow** on the PC.

**What it does**

- **Say "Hey Freefall"** (new in 1.6.0): your phone listens for its name, too. [More about it](#hey-freefall-on-the-phone).
- **Talk or type**, in English, Tamil or another language, and change it from one sentence to the next (new in 1.2.0). "Open YouTube", "click Save" or a long task: everything you can ask for on the PC.
- **Go live**: you see the screen of the PC as it moves, and talk with it like on a call. Say something, watch it happen, hear the answer, say the next thing. The microphone stays ready, without a tap and without a beep.
- **Talk with the Live model** (new in 1.3.0): with a Gemini or OpenAI key on the PC, Gemini Live or OpenAI Realtime answers on the live page, with its own voice. It sees the screen of the PC and works on it, just as in *Live conversation* on the PC.
- **Shortcuts on the first page** (new in 1.5.0): put the apps of your PC there and open each with one tap. [More about it](#open-an-app-of-the-pc-with-one-tap).
- **Write while you are live** (new in 1.5.0): the live page has a text bar above the microphone. Talk and type in the same conversation, whichever suits you at the moment.
- **It talks to you**, in the language you just spoke (new in 1.2.0): the answer, what became of a request, each part of a long task, and its questions. After a question it listens for a few seconds, so you can just say "do it now" or "no". There are 50 seconds to answer, and when only part of the answer was heard, it asks again.
- **It asks you on the phone** before anything risky: **Do it now** or **No**. You have a minute. No answer means no. With the phone in your pocket the question comes as a notification.
- **Lock the PC for everyone else** (new in 1.4.0): one button blurs its display and switches its keyboard and mouse off. You see everything clearly on the phone, and work on. [More about it](#lock-the-pc-but-not-for-your-phone).
- **Stop** ends the task.

**With the Live model**

| Say or do this | What happens |
| --- | --- |
| Just talk, in any language | It answers in the same one, and does what you ask for on the PC |
| Talk while it speaks, or tap the microphone | It stops and listens |
| Tap the microphone while it is silent | It does not hear you until the next tap |
| Type something and send it (new in 1.5.0) | It counts like something you said. If the model is speaking, it stops for it |
| Type "do it now" or "no" while a question is open | That is your answer to the question |
| Before anything risky | The phone reads out the question of the PC. Say "do it now" or "no" in your language, or tap |
| Leave the app, or switch the screen off | The conversation goes on, like a call. A notification shows it, with *End* |
| **End**, or close the page | It is over. So it is after ten quiet minutes, and when the PC does not hear the phone for 20 seconds |

Only the microphone and the loudspeaker are those of the phone. The model talks with the PC, and the key stays there. The phone uses its loudspeaker, or your headset when one is connected. When Live already runs on the PC it goes on with the phone, and the microphone of the PC closes. Sound takes about 20 KB a second while somebody talks (up to 90 MB an hour), and next to nothing in silence. With keys for both companies you choose the model in the settings of the app; there you also switch *Live agent* off. This needs Freefall 0.9.0 on the PC.

**On the live page without a Live model**

| Say or do this | What happens |
| --- | --- |
| "Open YouTube", "what is on the screen?" | It does it, or answers |
| Something else while it works | It does that next. With "no, ..." or "actually, ..." at once |
| "Stop" | It stops |
| "Stop listening", or a tap on the microphone | The conversation pauses, as it does by itself after five quiet minutes. Another tap goes on |
| Tap while it talks | It is quiet and listens. While it talks it does not hear you |
| Two fingers, or tap twice on the picture | Closer. While the PC works, the picture then follows the pointer |

The picture is about half a second behind. Only what changes on the screen is sent: at most 200 KB a second, and at most 60 KB (about 200 MB an hour) on mobile data. Password fields and password managers stay black. Whoever sits at the PC sees a note that your phone is looking, and *Show it the screen* in Settings > Phone switches it off. On a slow connection it gets coarser instead of stopping (new in 1.2.0). The live picture needs Freefall 0.7.0 on the PC; answers in your language need 0.8.0.

### Hey Freefall on the phone

New in 1.6.0. In the settings of the app, switch on **Hey Freefall**. Then say "Hey Freefall, open YouTube" with the app open, and the PC does it. The answer is spoken, and then the phone listens for a moment more. "Thanks" ends it.

- **Also when the app is closed**, if you want: the microphone then stays open, a notification shows it, and *Stop* in it ends it. This needs more battery. After a restart of the phone, open the app once.
- **When the phone is locked** it asks you to unlock it first. You can allow it there, too; then anyone near the phone can ask your PC for something.
- **The assistant button**: *Choose the assistant* in the settings of the app opens the page of Android where you pick Freefall. Then the power button or the home button, held, opens Freefall, and it listens at once. Some makers keep that button for themselves.
- The name is heard on the phone, by a small model in the app. What you say after it goes to the speech service of the phone, as with the button. On Android 12 and older, say the name, wait for the tone, then talk.

### Open an app of the PC with one tap

New in 1.5.0, with Freefall 0.11.0 on the PC.

1. On the first page of the phone app: **Shortcuts > Add apps**. The phone gets the list of the apps in your PC's Start menu, with their icons.
2. Tick what you want, up to 24. The search field finds them by any part of the name.
3. Tap an icon, and the app opens on the PC. The line above the icons says what became of it. Hold an icon, or tap **Change**, to change your choice.

It needs no AI, and what else is on the page stays there. Nothing is opened while the PC is locked with Windows' own lock, in Guide mode or Private mode, while Freefall asks you something, or while a task is running, because the new window would come between it and its next click. The phone can only name apps from that list, never a file or a command. An app that asks for administrator rights waits for a yes at the PC itself.

**Typing without the microphone:** the text bar on the live page also works when the app may not use the microphone. The answer is then still spoken and shown. That conversation ends when you leave the app.

### Lock the PC, but not for your phone

New in 0.10.0. For when the PC stands somewhere else and other people can get at it.

| Lock | At the PC | On your phone |
| --- | --- | --- |
| **Display** | The picture is blurred on every display. While the Start menu or a message of Windows is open, the display is plain grey, because Windows draws those above everything | Everything is as clear as before |
| **Keyboard and mouse** | Keys, clicks and movements do nothing | Works as before: talk, type, go live |
| **Both** | Nobody can read or touch anything | As before |

**To lock**: *Lock both* in the panel of Freefall, in the menu of the drop by the clock, in Settings > Phone, or on the phone: on its first page, and behind the lock at the top of the live page. The two single locks are beside it. Or say "lock both", "lock the display", "lock the keyboard and mouse".

**To unlock**: tap *Unlock* on the phone, or say "unlock" there. Without the phone, at the PC: press `Ctrl+Alt+Del`, choose **Lock**, and sign in to Windows. That works even if Freefall or the phone does not. Nothing else at the PC unlocks it, not even your voice.

What you should know:

- *Lock the computer* and *lock the screen* still mean the lock of Windows itself. That one shuts the phone out, too.
- Keyboard and mouse can only be locked when a phone is connected in Settings > Phone. When you remove the last phone, they are free again.
- When Freefall is closed while something is locked, Windows locks itself. After a restart of the PC the locks are off.
- With only the display locked, the keyboard still works, so use both when somebody is at the desk.
- This is against people at the desk, not against somebody who knows your Windows password or takes the PC apart. Windows keeps `Ctrl+Alt+Del` and the power button for itself. Who opens a window with administrator rights that way finds Windows locked. If Freefall crashes, its locks are gone. On a display in HDR mode the Start menu and messages of Windows stay readable above the blur. A touch screen still takes fingers, and some gestures with three fingers on a touchpad may still work.

**Your languages**: in the settings of the app, under *I speak*, tick up to three. The app hears by itself which one it was. This needs Android 13; on an older phone you choose one with the button beside the microphone.

**Its voice** is the one of your phone. In the settings of the app: only when you spoke, or also when you typed; Indian, American or British; slow or fast; and whether it may talk out loud while the app is closed (otherwise only with headphones). The loudspeaker at the top switches it off.

**What it needs**

- The PC is on, awake and unlocked, and Freefall is running. *Keep this PC awake* is in Settings > Phone. A locked PC does only what needs no screen, such as "mute".
- Both are on the internet and may use port 8883. Some company and hotel networks block it.
- Your voice becomes text with the speech service of the phone. With Google's, that can happen at Google. On the live page only sentences go there, not the silence in between (Android 13 or newer; older phones beep now and then, and pause after a minute of silence).
- With the Live model your voice goes from the phone, encrypted, to your PC, and from there to Google (Gemini) or OpenAI, together with one picture of the screen a second, as when you talk at the PC. That costs what Live costs there. Only the answer to a question of the PC is heard by the speech service of the phone.
- The camera is only for the code. The app reads it on the phone, keeps no picture and sends nobody statistics. Without the camera you can paste the code.

**How they find each other**

The two meet at a relay on the internet, so nothing has to be changed in your router. Without a setting these are two free public ones, `broker.emqx.io` and `broker.hivemq.com`. Nobody guarantees that they are always there; one of them is enough. You can use your own MQTT relay instead (Settings > Phone > Your own relay), such as `user:password@relay.example.com:8883`.

- Everything is encrypted on the phone and on the PC (P-256, AES-256-GCM, new keys for each connection). A relay sees that something is sent, how much, when and from which address, never what.
- The code on the PC is good for five minutes and one phone. After that the phone has a secret of its own, in the Android Keystore; the PC keeps its copy in Windows Credential Manager.
- A phone that is connected can ask for anything you can ask for at the PC. If you lose it, choose **Remove** in Settings > Phone.

## More of what it can do

**Long tasks**

Ask for something with several parts, such as "find the three cheapest flights to Berlin, put them in a table and mail it to Anna". Freefall works through it by itself. Two or three things in a row it simply does. A larger task gets a plan that you see in the panel; it does it part by part and looks at the result at the end.

- **When something does not work**, it looks at the screen and at what it has done, and plans the rest another way. After four such tries it stops and says why. A busy model or a lost connection is waited for.
- **When it stops in the middle**, because of you, a crash or a restart, the panel offers to go on, or say "continue the task". What is done is not done again.
- **When it has a question**, answer it in the panel or by voice, and the task goes on.
- It works by itself for up to 20 minutes (Settings > General), then it pauses. What asks first still asks.
- Planning, repairing and the last look are extra calls to your model: usually two for a large task, one for each repair, none for a simple one. They cost what your model costs.

**Memory** (Settings > Memory)

Freefall keeps what you asked for, how it went, and what you tell it: "remember that I use Edge", "what do you remember?", "forget about the old address", "what did I do yesterday?". Only what fits a request goes along with it to your model, with the way that worked the last time.

- It is on this PC, in plain text that you can read, and you can delete one thing or all of it.
- Each thing is on the disk the moment it happens. A line that a power cut damages comes back from the copy of that day's first start, or is left out; the rest is not touched.
- Passwords, codes, card numbers and keys are not kept.
- If you had Freefall before, it is off until you say yes in the panel.

**Workflows** (Settings > Workflows)

Several things under one name: "run good morning". Write the steps yourself, one a line, or do something once and say "save this as a workflow called invoices". Steps that are clear commands are done at once on this PC; the rest is done by your model. A workflow can run by itself, such as every weekday at 8:30, while Freefall is on and the PC is not locked. You see it 10 seconds before, and `Esc` `Esc` stops it.

**Say it and it happens**

Clear commands need no model and no internet. Windows understands them on this PC, and Freefall does them the moment you let go of the keys:

| | For example |
| --- | --- |
| Apps and websites | "open Notepad", "switch to WhatsApp", "open YouTube", "search YouTube for piano" |
| In the app in front | "click Save", "press Enter", "type hello", "scroll down", "select all", "copy", "undo" |
| In the browser | "new tab", "next tab", "close tab", "go back", "refresh" |
| Windows | "maximise this window", "snap left", "take a screenshot", "lock the screen", "open Wi-Fi settings" |
| Sound and screen | "volume 40", "mute", "brightness 60", "next song", "pause" |

"Click Save" works with the names of the buttons, links and fields in the window in front. Anything that is not a clear command goes to your model as before. The commands are in English and in Tamil. Settings > Voice has the whole list, and you can type them too.

- **In Tamil**: "நோட்பேட் ஓபன் பண்ணு", "வால்யூம் 40 வை", "யூடியூப்ல இளையராஜா பாட்டு தேடு", or in Latin letters, "volume kammi pannu". Typed, they need nothing else. To speak them, let Google or OpenAI write your sentences down (Settings > Voice): Windows itself has no speech recognition for Tamil. They then get what you say in Tamil as sound; Freefall still carries out the command on this PC, without a model.
- **It asks first** before it closes a window or an app, sends, deletes, restarts, shuts down or signs out. Say "do it now" or "yes" to go ahead, "no" to leave it. "Restart the computer, do it now" skips the question.
- **Passwords, signing in and payments need your click.** A spoken yes is not enough, because anyone in the room could say it.
- **Without a key**: "Hey Freefall, next tab". [More about it](#say-hey-freefall).
- **Longer sentences** can be written down by Google or OpenAI instead of Windows (Settings > Voice). They understand more. They get nothing before you agree. Commands that Windows recognises stay on this PC; one it does not recognise counts as a sentence and goes to them.

**It answers in your language**

Ask in Tamil and the answer is in Tamil; ask in English and it is in English. That goes for what it shows and what it says, for its questions and for the parts of a long task, on the PC and on the phone, and it may change from one sentence to the next. Tamil in Latin letters ("indha window la enna iruku") is understood as Tamil. Hindi, Telugu, Malayalam, Kannada and others work the same way; a few short notes stay in English there. The buttons and the settings are in English.

- **To hear it on the PC**, Windows needs a voice for the language. For Tamil: Windows Settings > Time & language > Speech > Add voices > Tamil. Without one, Freefall shows the answer and says once what is missing. Live has its own voice and speaks every language.
- **To speak it on the PC**, use Live, or let Google or OpenAI write down what you say (Settings > Voice). The speech recognition of Windows has no Tamil.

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
- It asks before it sends, deletes, pays or types a password, and before it closes, restarts or shuts down anything. Right before every click it also reads the name of the button under the pointer, so a model that aims wrong is stopped too. A yes is for the button it was about: if something else is there by then, it asks again. No answer means no.
- GitHub is asked for a newer version only when you press the button for it. It gets the name of the program and nothing else.
- Without a connected phone there is no connection to a relay, and nothing can reach this PC from outside.
- Your voice is turned into text on this PC, unless you choose Google or OpenAI for longer sentences. "Hey Freefall" is listened for on this PC only, and on the phone only on the phone. Freefall does not change your Windows speech profile.
- The memory goes along only with your own requests, to the model you picked, and only the part that fits. Off means that nothing new is kept and nothing goes along.
- Settings, history, memory, workflows and the log are in `%APPDATA%\Freefall`. Text that Freefall types is not written there, unless you put it into a workflow or tell the memory. The log says what Live searched, did and why it stopped, what was asked and answered, and why Freefall was closed.

## What is different from the Mac app

- Speech to text uses a model of its own for English, and the speech recognition that is part of Windows for the other languages installed there, which is less accurate. When it is unsure, it shows you the words first, or asks you to say it again.
- Freefall cannot act in apps that run as administrator, or answer the Windows permission prompt.
- Windows recognises spoken commands in English. With a noisy room or an unusual name on a button, use the keys and say it again, or type it.
- Some apps (many games, and a few that draw their own controls) ignore Background mode. Use Drive there.

## Build it yourself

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

## Credits

Freefall is made by the Freefall contributors and is under the MIT License (see `LICENSE`). The installed app includes the Freefall brain with Python, and Microsoft's .NET; their licenses are in the `brain` and `runtime` folders. "Hey Freefall" is heard by [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache License 2.0) with its small model for names, and English is written down by NVIDIA's [Parakeet TDT-CTC 110M](https://huggingface.co/nvidia/parakeet-tdt_ctc-110m) (CC BY 4.0), converted by the sherpa-onnx project. [All notices](phone/app/src/main/assets/hear/NOTICES.txt).
