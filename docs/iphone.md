# Raptra on an iPhone

Give the order on your iPhone or iPad, and Raptra strikes on your PC, in the same Wi-Fi or in any other network. It is a page that lives on your home screen like an app: nothing from the App Store, no account. [Back to the front page](../README.md)

## Link them once

1. On the PC: Settings > Phone > **Connect a phone** > **iPhone**.
2. Point the camera of the iPhone at the code, and open the page.
3. Tap **Share** (on newer iPhones it is inside **•••**), then **Add to Home Screen**. Raptra now has its own icon and the whole screen.
4. Open it from there and tap **Link**. Both show the same four digits. Choose **Allow** on the PC.

Without step 3 it works in Safari, too. But Safari forgets the pages you do not visit for a week, and the link with them.

## What it does

- **Talk or type.** Tap the microphone and say it. It notices when you have finished.
- **Send photos, films and papers** with the **+** beside the text, and say what is to become of them. Files from the PC come to the same page. It is the same as [on Android](phone.md#send-photos-films-and-papers), but keep the page open until they are there.
- **It tells you when something has happened**: "tell me when the download is finished". See [below](#a-message-while-it-is-closed).
- **Live view.** You see the screen of the PC as it moves. With a Gemini or OpenAI key on the PC you talk with the Live model there, like on a call.
- **It asks you** before anything risky: **Do it now** or **No**. No answer means no.
- **It talks to you**, with the voice of your phone and in the language you just spoke.
- **Apps of the PC** with one tap, and the **seal**: display, keyboard and mouse of the PC locked for everybody but you.

What each of these does is the same as [on Android](phone.md).

## A message while it is closed

Say "tell me when the export is done". The card that appears has a button, **Also tell me while Raptra is closed**. Tap it once and allow messages. From then on what you waited for, timers, reminders, questions of the PC and results come as a message of the iPhone, also when Raptra is closed.

This needs Raptra on the home screen; a page in Safari may not do it. The message goes from your PC through Apple's push service. It is encrypted for your iPhone, so Apple sees that something came, not what. Settings > *While Raptra is closed* switches it off.

## What an iPhone does not allow a page

- It works while it is open. In your pocket it hears nothing. A question of the PC can come as a message, but the answer needs the page open. After the time for it, the PC takes that as a no.
- It does not listen for "Hey Raptra". The PC does.
- iPhones ask for the microphone again now and then.

## What it needs

- iOS 16.4 or newer.
- The PC is on and signed in, and Raptra is running there. With the first phone it starts with Windows from then on, and does not sleep while plugged in; both are in Settings > Phone. When the PC is not there, the page says [why and since when](phone.md#when-the-pc-is-not-there).
- Both are on the internet, each on whatever network it likes. The iPhone uses the ports 8084 and 8884, and 443 where a network blocks them. Names are looked up by the iPhone itself: in a network that answers none, no web page opens, and this one cannot link either. Then mobile data helps. A PC that is online through your phone's hotspot is offline as soon as you leave with the phone.

## What leaves the phone

- **The page itself** comes from GitHub, which sees that somebody opened it. The code of your PC stands behind the `#` of the address, and a browser never sends that part.
- **What you say** goes encrypted to your PC and is written down there, by the service you chose in Settings > Voice. If that is Google or OpenAI, it goes there from the PC.
- **Everything else** goes encrypted through the same relays as [on Android](phone.md#how-they-find-each-other). They see that something is sent, how much, when and from which address, never what.
- The secret of the link is kept by the browser in a form that not even this page can read out. **Cut the link** in its settings, or **Remove** in Settings > Phone on the PC, ends it.

## As a real app, for people with a Mac

The folder [`ios`](../ios) holds the same Raptra as an app of its own, with a scanner for the code and a place among your apps. It is not in the App Store: to put it on your iPhone you need a Mac with Xcode and an Apple account. The page above does the same without either.

1. On a Mac with Xcode, open `ios/Raptra.xcodeproj`. Select the target **Raptra**, then **Signing & Capabilities**, and choose your own team. If Xcode asks for it, change the bundle identifier.
2. Connect the iPhone, trust the Mac, choose the iPhone at the top and press **Run**. iOS asks once for its Developer Mode.
3. On the PC or Mac: Settings > Phone > **Connect a phone** > **iPhone**. On the iPhone: **Scan the code**, tap **Link**, compare the four digits, and allow it.

Needs iOS 16.4 or newer. The camera looks only for the code, and no picture is kept or sent. The microphone is used while you talk to Raptra. It has been tested on simulated iPhones only: the camera, the microphone and the loudspeaker of a real one have not been tried yet.
