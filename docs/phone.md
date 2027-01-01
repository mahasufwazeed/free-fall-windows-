# Raptra for Android

Give the order on your phone, and Raptra strikes on your PC, in the same Wi-Fi or in any other network. For Android 8 or newer. [Back to the front page](../README.md)

<img src="../assets/phone.png" alt="Four screens of Raptra for Android: a photo of a bill goes along with the order “Add it to my expenses”, the live view of the PC, a question with No and Do it now, and the sealed PC." width="100%">

## Link them once

1. On the phone, download [**Raptra-Android.apk**](../../../releases/latest/download/Raptra-Android.apk) and open it. Android asks whether your browser may install apps, because this one is not from the Play Store.
2. On the PC: Settings > Phone > **Connect a phone**.
3. On the phone: **Scan the code**. Both show the same four digits. Choose **Allow** on the PC.

## What it does

- **Say "Hey Raptra"**: your phone listens for the name, too. [More about it](hey-raptra.md#on-the-phone).
- **Talk or type**, in English, Tamil or another language, and change it from one sentence to the next. "Open YouTube", "click Save" or a long task: everything you can ask for on the PC.
- **Send photos, films and papers** with the **+** beside the text, and get files from the PC. [More about it](#send-photos-films-and-papers).
- **It tells you when something has happened**: "tell me when the download is finished", and put the phone away. [More about it](#it-tells-you-when-it-has-happened).
- **Live view**: you see the screen of the PC as it moves, and talk with it like on a call. Say something, watch it happen, hear the answer, say the next thing. The microphone stays ready, without a tap and without a beep.
- **Talk with the Live model**: with a Gemini or OpenAI key on the PC, Gemini Live or OpenAI Realtime answers in the live view, with its own voice. It sees the screen of the PC and works on it, just as with *Live talk* on the PC.
- **Shortcuts on the first page**: put the apps of your PC there and open each with one tap. [More about it](#open-an-app-of-the-pc-with-one-tap).
- **Write while you are live**: the live view has a text bar above the microphone. Talk and type in the same conversation, whichever suits you at the moment.
- **It talks to you**, in the language you just spoke: the answer, what became of a request, each part of a long task, and its questions. After a question it listens for a few seconds, so you can just say "do it now" or "no". There are 50 seconds to answer, and when only part of the answer was heard, it asks again.
- **It asks you on the phone** before anything risky: **Do it now** or **No**. You have a minute. No answer means no. With the phone in your pocket the question comes as a notification.
- **Seal the PC**: one button blurs its display and switches its keyboard and mouse off. You see everything clearly on the phone, and work on. [More about it](#seal-the-pc-but-not-for-your-phone).
- **Stop** ends the task.

## Send photos, films and papers

Tap **+** beside the text: **Photos and videos**, **Files**, **Camera** or **Film**. Or tap *Share* in any other app and choose Raptra. Then write or say what is to become of it.

| Send this | With these words | And this happens |
| --- | --- | --- |
| A photo of a bill | "How much is it?" | The answer is on your phone |
| A PDF or a Word file | "Fill this into the form that is open" | Raptra reads it and works on the PC |
| Anything | "Put it on the desktop", "open it", "print it", "copy it" | Done at once, without a model |
| Anything | No words at all | It is in *Downloads > Raptra* on the PC |
| A photo, during a live talk | "What is this?" | The Live model looks at it |

- It reads pictures, PDF, Word, Excel and PowerPoint files, text and tables. Of a film it sees a few still pictures, not the sound. What it reads goes to your model, as the screen does.
- Up to 300 MB a file over the free relays, up to 4 GB over your own. Up to 20 at a time, and a line shows how far each is.
- How long it takes is up to your network and the relays. Measured over the free ones on a phone's hotspot: 20 to 120 KB a second. A photo is there in seconds, and 100 MB of film takes a quarter of an hour at best. Orders go ahead of files meanwhile.
- When the line breaks, it goes on where it was. **Take it back** ends it.
- Files that are programs open on the PC only after a yes.
- *Take files from it* in Settings > Phone on the PC switches this off.

**From the PC to the phone:** say "send the newest download to my phone", or right-click a file on the PC, **Send to**, **My phone (Raptra)**. It appears on the first page, with **Open** and **Share**, and it is kept in the photos or the Downloads of the phone. A copied link or text comes with **Copy**. [All the ways to say it](orders.md#files-and-your-phone)

## It tells you when it has happened

Say "tell me when the download is finished", "tell me when the export is done, then shut down", or "tell me when the battery is at 80 percent", and put the phone away. A card shows what is watched and what was seen last, and **End** stops it. The phone stays in touch with the PC, with a quiet notification, and rings when it has happened. Timers, alarms and reminders of the PC ring on the phone, too. [What it can watch](orders.md#keep-watch)

## With the Live model

| Say or do this | What happens |
| --- | --- |
| Just talk, in any language | It answers in the same one, and does what you ask for on the PC |
| Talk while it speaks, or tap the microphone | It stops and listens |
| Tap the microphone while it is silent | It does not hear you until the next tap |
| Type something and send it | It counts like something you said. If the model is speaking, it stops for it |
| Type "do it now" or "no" while a question is open | That is your answer to the question |
| Before anything risky | The phone reads out the question of the PC. Say "do it now" or "no" in your language, or tap |
| Leave the app, or switch the screen off | The conversation goes on, like a call. A notification shows it, with *End* |
| **End the talk**, or close the page | It is over. So it is after ten quiet minutes, and when the PC does not hear the phone for 20 seconds |

Only the microphone and the loudspeaker are those of the phone. The model talks with the PC, and the key stays there. The phone uses its loudspeaker, or your headset when one is connected. When Live already runs on the PC it goes on with the phone, and the microphone of the PC closes. Sound takes about 20 KB a second while somebody talks (up to 90 MB an hour), and next to nothing in silence. With keys for both companies you choose the model in the settings of the app; there you can also switch *Live agent* off.

## The live view without a Live model

| Say or do this | What happens |
| --- | --- |
| "Open YouTube", "what is on the screen?" | It does it, or answers |
| Something else while it works | It does that next. With "no, ..." or "actually, ..." at once |
| "Stop" | It stops |
| "Stop listening", or a tap on the microphone | The conversation pauses, as it does by itself after five quiet minutes. Another tap goes on |
| Tap while it talks | It is quiet and listens. While it talks it does not hear you |
| Two fingers, or tap twice on the picture | Closer. While the PC works, the picture then follows the pointer |

The picture is about half a second behind. Only what changes on the screen is sent: at most 200 KB a second, and at most 60 KB (about 200 MB an hour) on mobile data. Password fields and password managers stay black. Whoever sits at the PC sees a note that your phone is looking, and *Show it the screen* in Settings > Phone switches it off. On a slow connection it gets coarser instead of stopping.

## Open an app of the PC with one tap

1. On the first page of the phone app, under *Apps of the PC*: **Add apps**. The phone gets the list of the apps in your PC's Start menu, with their icons.
2. Tick what you want, up to 24. The search field finds them by any part of the name.
3. Tap an icon, and the app opens on the PC. A line there says what became of it. Hold an icon, or tap **Change**, to change your choice.

It needs no AI, and what else is on the page stays there. Nothing is opened while the PC is locked with Windows' own lock, in the stance Coach, while only one app is shared, while Raptra asks you something, or while a task is running, because the new window would come between it and its next click. The phone can only name apps from that list, never a file or a command. An app that asks for administrator rights waits for a yes at the PC itself.

**Typing without the microphone:** the text bar in the live view also works when the app may not use the microphone. The answer is then still spoken and shown. That conversation ends when you leave the app.

## Seal the PC, but not for your phone

For when the PC stands somewhere else and other people can get at it.

| Sealed | At the PC | On your phone |
| --- | --- | --- |
| **Display** | The picture is blurred on every display. While the Start menu or a message of Windows is open, the display is plain grey, because Windows draws those above everything | Everything is as clear as before |
| **Keyboard and mouse** | Keys, clicks and movements do nothing | Works as before: talk, type, go live |
| **Both** | Nobody can read or touch anything | As before |

**To seal it**: *Seal the PC* on the first page of the phone app, or the lock at the top of the live view. At the PC: *Lock both* in the deck, in the menu of the raptor by the clock, or in Settings > Phone. The display alone, or keyboard and mouse alone, are beside it. Or say "seal the PC", "lock the display", "lock the keyboard and mouse".

**To open it**: tap *Sealed* on the phone, or say "unseal the PC" there. Without the phone, at the PC: press `Ctrl+Alt+Del`, choose **Lock**, and sign in to Windows. That works even if Raptra or the phone does not. Nothing else at the PC opens it, not even your voice.

What you should know:

- *Lock the computer* and *lock the screen* still mean the lock of Windows itself. That one shuts the phone out, too.
- Keyboard and mouse can only be locked when a phone is connected in Settings > Phone. When you remove the last phone, they are free again.
- When Raptra is closed while something is locked, Windows locks itself. After a restart of the PC the locks are off.
- With only the display locked, the keyboard still works, so use both when somebody is at the desk.
- This is against people at the desk, not against somebody who knows your Windows password or takes the PC apart. Windows keeps `Ctrl+Alt+Del` and the power button for itself. Who opens a window with administrator rights that way finds Windows locked. If Raptra crashes, its locks are gone. On a display in HDR mode the Start menu and messages of Windows stay readable above the blur. A touch screen still takes fingers, and some gestures with three fingers on a touchpad may still work.

## Your languages

In the settings of the app, under *I speak*, tick up to three. The app hears by itself which one it was. This needs Android 13; on an older phone you choose one with the button beside the microphone.

## Its voice

It speaks with the voice of your phone. In the settings of the app: only when you spoke, or also when you typed; Indian, American or British; slow or fast; and whether it may talk out loud while the app is closed (otherwise only with headphones). The loudspeaker at the top switches it off.

## What it needs

- The PC is on and somebody is signed in, and Raptra is running. With the first phone Raptra switches on *Start with Windows*, so it is there again after a restart, as soon as you have signed in. Plugged in, the PC does not fall asleep either. Both are in Settings > Phone, under *Found from anywhere*, and can be switched off.
- A locked PC can be reached, but does only what needs no screen, such as "mute". *Never sleep or lock by itself* keeps it open.
- Both are on the internet, each on whatever network it likes: another Wi-Fi, a hotspot, mobile data, another country. Where a network lets only web pages through, as in some companies, hotels and mobile networks, the two meet over port 443. Where it does not answer names, as happens with hotspots, they find the relays by the addresses that worked before, or ask elsewhere.
- The PC needs a network that stays with it. A PC that is online through your phone's hotspot is offline as soon as you leave with the phone, and nothing can reach it then. Settings > Phone says so when it looks like that.
- Your voice becomes text with the speech service of the phone. With Google's, that can happen at Google. In the live view only sentences go there, not the silence in between (Android 13 or newer; older phones beep now and then, and pause after a minute of silence).
- With the Live model your voice goes from the phone, encrypted, to your PC, and from there to Google (Gemini) or OpenAI, together with one picture of the screen a second, as when you talk at the PC. That costs what Live costs there. Only the answer to a question of the PC is heard by the speech service of the phone.
- The camera is only for the code. The app reads it on the phone, keeps no picture and sends nobody statistics. Without the camera you can paste the code.

## When the PC is not there

The phone then says why, since when, and what to do, usually within a few seconds: it was shut down or restarted, went to sleep, Raptra was closed, is being updated, or phones were switched off there. If the PC lost its power or its internet, it could not say so; then the phone knows since about when it has been out of reach. As soon as the PC is back, the two link again by themselves.

For a PC or a Mac with Raptra 1.4.1 or newer, and the app 2.3.1 or newer.

## How they find each other

The two meet at a relay on the internet, so nothing has to be changed in your router. Without a setting these are two free public ones, `broker.emqx.io` and `broker.hivemq.com` (port 8883, or 8084 and 8884 where that is blocked). The PC also listens at `public.cloud.shiftr.io` and `demo.tbmq.io`, which can be reached on port 443; a phone goes there when it does not find its PC within a few seconds. Nobody guarantees that they are always there; one of the four is enough. You can use your own MQTT relay instead (Settings > Phone > Your own relay), such as `user:password@relay.example.com:8883`.

- Everything is encrypted on the phone and on the PC (P-256, AES-256-GCM, new keys for each connection). A relay sees that something is sent, how much, when and from which address, never what.
- So that the phone can say why a PC is not there, the PC leaves a note at the relays: that it is there, or sleeps, was shut down or closed, and when. Only your phone can read it. It is written anew every two and a half minutes, and **Remove** deletes it.
- The relays are found by their names, as everything on the internet. When your network does not know them, or what it says leads nowhere, Raptra asks Cloudflare (1.1.1.1) or Google (8.8.8.8) where these four free relays are. They see that somebody asks for them, and from which address. Nobody is asked about a relay of your own. Whoever answers has to show the certificate of the relay.
- The code on the PC is good for five minutes and one phone. After that the phone has a secret of its own, in the Android Keystore; the PC keeps its copy in Windows Credential Manager.
- A phone that is connected can ask for anything you can ask for at the PC. If you lose it, choose **Remove** in Settings > Phone.
