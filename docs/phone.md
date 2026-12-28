# Freefall for Android

Say on your phone what the PC should do, and it does it, in the same Wi-Fi or in any other network. For Android 8 or newer.

[Back to the front page](../README.md)

<img src="../assets/phone.png" alt="Four screens of the phone app: shortcuts and the lock, the live picture of the PC with an answer, a question with Do it now and No, and the locked PC." width="100%">

## Connect them once

1. On the phone, download [**Freefall-Android.apk**](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest/download/Freefall-Android.apk) and open it. Android asks whether your browser may install apps, because this one is not from the Play Store.
2. On the PC: Settings > Phone > **Connect a phone**.
3. On the phone: **Scan the code**. Both show the same four digits. Choose **Allow** on the PC.

## What it does

- **Say "Hey Freefall"** (new in 1.6.0): your phone listens for its name, too. [More about it](hey-freefall.md#on-the-phone).
- **Talk or type**, in English, Tamil or another language, and change it from one sentence to the next (new in 1.2.0). "Open YouTube", "click Save" or a long task: everything you can ask for on the PC.
- **Go live**: you see the screen of the PC as it moves, and talk with it like on a call. Say something, watch it happen, hear the answer, say the next thing. The microphone stays ready, without a tap and without a beep.
- **Talk with the Live model** (new in 1.3.0): with a Gemini or OpenAI key on the PC, Gemini Live or OpenAI Realtime answers on the live page, with its own voice. It sees the screen of the PC and works on it, just as in *Live conversation* on the PC.
- **Shortcuts on the first page** (new in 1.5.0): put the apps of your PC there and open each with one tap. [More about it](#open-an-app-of-the-pc-with-one-tap).
- **Write while you are live** (new in 1.5.0): the live page has a text bar above the microphone. Talk and type in the same conversation, whichever suits you at the moment.
- **It talks to you**, in the language you just spoke (new in 1.2.0): the answer, what became of a request, each part of a long task, and its questions. After a question it listens for a few seconds, so you can just say "do it now" or "no". There are 50 seconds to answer, and when only part of the answer was heard, it asks again.
- **It asks you on the phone** before anything risky: **Do it now** or **No**. You have a minute. No answer means no. With the phone in your pocket the question comes as a notification.
- **Lock the PC for everyone else** (new in 1.4.0): one button blurs its display and switches its keyboard and mouse off. You see everything clearly on the phone, and work on. [More about it](#lock-the-pc-but-not-for-your-phone).
- **Stop** ends the task.

## With the Live model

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

## On the live page without a Live model

| Say or do this | What happens |
| --- | --- |
| "Open YouTube", "what is on the screen?" | It does it, or answers |
| Something else while it works | It does that next. With "no, ..." or "actually, ..." at once |
| "Stop" | It stops |
| "Stop listening", or a tap on the microphone | The conversation pauses, as it does by itself after five quiet minutes. Another tap goes on |
| Tap while it talks | It is quiet and listens. While it talks it does not hear you |
| Two fingers, or tap twice on the picture | Closer. While the PC works, the picture then follows the pointer |

The picture is about half a second behind. Only what changes on the screen is sent: at most 200 KB a second, and at most 60 KB (about 200 MB an hour) on mobile data. Password fields and password managers stay black. Whoever sits at the PC sees a note that your phone is looking, and *Show it the screen* in Settings > Phone switches it off. On a slow connection it gets coarser instead of stopping (new in 1.2.0). The live picture needs Freefall 0.7.0 on the PC; answers in your language need 0.8.0.

## Open an app of the PC with one tap

New in 1.5.0, with Freefall 0.11.0 on the PC.

1. On the first page of the phone app: **Shortcuts > Add apps**. The phone gets the list of the apps in your PC's Start menu, with their icons.
2. Tick what you want, up to 24. The search field finds them by any part of the name.
3. Tap an icon, and the app opens on the PC. The line above the icons says what became of it. Hold an icon, or tap **Change**, to change your choice.

It needs no AI, and what else is on the page stays there. Nothing is opened while the PC is locked with Windows' own lock, in Guide mode or Private mode, while Freefall asks you something, or while a task is running, because the new window would come between it and its next click. The phone can only name apps from that list, never a file or a command. An app that asks for administrator rights waits for a yes at the PC itself.

**Typing without the microphone:** the text bar on the live page also works when the app may not use the microphone. The answer is then still spoken and shown. That conversation ends when you leave the app.

## Lock the PC, but not for your phone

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

## Your languages

In the settings of the app, under *I speak*, tick up to three. The app hears by itself which one it was. This needs Android 13; on an older phone you choose one with the button beside the microphone.

## Its voice

It speaks with the voice of your phone. In the settings of the app: only when you spoke, or also when you typed; Indian, American or British; slow or fast; and whether it may talk out loud while the app is closed (otherwise only with headphones). The loudspeaker at the top switches it off.

## What it needs

- The PC is on, awake and unlocked, and Freefall is running. *Keep this PC awake* is in Settings > Phone. A locked PC does only what needs no screen, such as "mute".
- Both are on the internet and may use port 8883. Some company and hotel networks block it.
- Your voice becomes text with the speech service of the phone. With Google's, that can happen at Google. On the live page only sentences go there, not the silence in between (Android 13 or newer; older phones beep now and then, and pause after a minute of silence).
- With the Live model your voice goes from the phone, encrypted, to your PC, and from there to Google (Gemini) or OpenAI, together with one picture of the screen a second, as when you talk at the PC. That costs what Live costs there. Only the answer to a question of the PC is heard by the speech service of the phone.
- The camera is only for the code. The app reads it on the phone, keeps no picture and sends nobody statistics. Without the camera you can paste the code.

## How they find each other

The two meet at a relay on the internet, so nothing has to be changed in your router. Without a setting these are two free public ones, `broker.emqx.io` and `broker.hivemq.com`. Nobody guarantees that they are always there; one of them is enough. You can use your own MQTT relay instead (Settings > Phone > Your own relay), such as `user:password@relay.example.com:8883`.

- Everything is encrypted on the phone and on the PC (P-256, AES-256-GCM, new keys for each connection). A relay sees that something is sent, how much, when and from which address, never what.
- The code on the PC is good for five minutes and one phone. After that the phone has a secret of its own, in the Android Keystore; the PC keeps its copy in Windows Credential Manager.
- A phone that is connected can ask for anything you can ask for at the PC. If you lose it, choose **Remove** in Settings > Phone.
