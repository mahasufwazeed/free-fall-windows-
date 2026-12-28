# Raptra on an iPhone

**Not ready yet.** This page describes what is being built and tested. The page for iPhones is not online, and Raptra does not offer it yet.

Give the order on your iPhone or iPad, and Raptra strikes on your PC, in the same Wi-Fi or in any other network. It is a page that lives on your home screen like an app: nothing from the App Store, no account. [Back to the front page](../README.md)

## Link them once

1. On the PC: Settings > Phone > **Connect a phone** > **iPhone**.
2. Point the camera of the iPhone at the code, and open the page.
3. Tap **Share** (on newer iPhones it is inside **•••**), then **Add to Home Screen**. Raptra now has its own icon and the whole screen.
4. Open it from there and tap **Link**. Both show the same four digits. Choose **Allow** on the PC.

Without step 3 it works in Safari, too. But Safari forgets the pages you do not visit for a week, and the link with them.

## What it does

- **Talk or type.** Tap the microphone and say it. It notices when you have finished.
- **Live view.** You see the screen of the PC as it moves. With a Gemini or OpenAI key on the PC you talk with the Live model there, like on a call.
- **It asks you** before anything risky: **Do it now** or **No**. No answer means no.
- **It talks to you**, with the voice of your phone and in the language you just spoke.
- **Apps of the PC** with one tap, and the **seal**: display, keyboard and mouse of the PC locked for everybody but you.

What each of these does is the same as [on Android](phone.md).

## What an iPhone does not allow a page

- It works while it is open. In your pocket it hears nothing, and a question of the PC does not come as a notification. After the time for it, the PC takes that as a no.
- It does not listen for "Hey Raptra". The PC does.
- iPhones ask for the microphone again now and then.

## What it needs

- iOS 16.4 or newer.
- The PC is on, awake and unlocked, and Raptra is running. *Keep this PC awake* is in Settings > Phone.
- Both are on the internet, each on whatever network it likes. The iPhone uses the ports 8084 and 8884, and 443 where a network blocks them. A PC that is online through your phone's hotspot is offline as soon as you leave with the phone.

## What leaves the phone

- **The page itself** comes from GitHub, which sees that somebody opened it. The code of your PC stands behind the `#` of the address, and a browser never sends that part.
- **What you say** goes encrypted to your PC and is written down there, by the service you chose in Settings > Voice. If that is Google or OpenAI, it goes there from the PC.
- **Everything else** goes encrypted through the same relays as [on Android](phone.md#how-they-find-each-other). They see that something is sent, how much, when and from which address, never what.
- The secret of the link is kept by the browser in a form that not even this page can read out. **Cut the link** in its settings, or **Remove** in Settings > Phone on the PC, ends it.
