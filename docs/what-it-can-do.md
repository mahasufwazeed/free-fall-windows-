# What it can do

[Back to the front page](../README.md)

## Long tasks

Ask for something with several parts, such as "find the three cheapest flights to Berlin, put them in a table and mail it to Anna". Freefall works through it by itself. Two or three things in a row it simply does. A larger task gets a plan that you see in the panel; it does it part by part and looks at the result at the end.

- **When something does not work**, it looks at the screen and at what it has done, and plans the rest another way. After four such tries it stops and says why. A busy model or a lost connection is waited for.
- **When it stops in the middle**, because of you, a crash or a restart, the panel offers to go on, or say "continue the task". What is done is not done again.
- **When it has a question**, answer it in the panel or by voice, and the task goes on.
- It works by itself for up to 20 minutes (Settings > General), then it pauses. What asks first still asks.
- Planning, repairing and the last look are extra calls to your model: usually two for a large task, one for each repair, none for a simple one. They cost what your model costs.

## Memory

*Settings > Memory*

Freefall keeps what you asked for, how it went, and what you tell it: "remember that I use Edge", "what do you remember?", "forget about the old address", "what did I do yesterday?". Only what fits a request goes along with it to your model, with the way that worked the last time.

- It is on this PC, in plain text that you can read, and you can delete one thing or all of it.
- Each thing is on the disk the moment it happens. A line that a power cut damages comes back from the copy of that day's first start, or is left out; the rest is not touched.
- Passwords, codes, card numbers and keys are not kept.
- If you had Freefall before, it is off until you say yes in the panel.

## Workflows

*Settings > Workflows*

Several things under one name: "run good morning". Write the steps yourself, one a line, or do something once and say "save this as a workflow called invoices". Steps that are clear commands are done at once on this PC; the rest is done by your model. A workflow can run by itself, such as every weekday at 8:30, while Freefall is on and the PC is not locked. You see it 10 seconds before, and `Esc` `Esc` stops it.

## Say it and it happens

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
- **Without a key**: "Hey Freefall, next tab". [More about it](hey-freefall.md).
- **Longer sentences** can be written down by Google or OpenAI instead of Windows (Settings > Voice). They understand more. They get nothing before you agree. Commands that Windows recognises stay on this PC; one it does not recognise counts as a sentence and goes to them.

## It answers in your language

Ask in Tamil and the answer is in Tamil; ask in English and it is in English. That goes for what it shows and what it says, for its questions and for the parts of a long task, on the PC and on the phone, and it may change from one sentence to the next. Tamil in Latin letters ("indha window la enna iruku") is understood as Tamil. Hindi, Telugu, Malayalam, Kannada and others work the same way; a few short notes stay in English there. The buttons and the settings are in English.

- **To hear it on the PC**, Windows needs a voice for the language. For Tamil: Windows Settings > Time & language > Speech > Add voices > Tamil. Without one, Freefall shows the answer and says once what is missing. Live has its own voice and speaks every language.
- **To speak it on the PC**, use Live, or let Google or OpenAI write down what you say (Settings > Voice). The speech recognition of Windows has no Tamil.

## Four ways to work

- **Dry run** plans every step and does nothing.
- **Background** works inside apps and leaves your mouse alone, even in a window behind the one you are using.
- **Drive** uses your real mouse and keyboard, for apps that ignore Background. It is off until you allow it. Move the mouse to take over.
- **Guide** draws on your screen to show you how, and never clicks.

## Pick a model

*Settings > Models*

- **Demo** needs nothing and only plans.
- **Local** uses [Ollama](https://ollama.com) on this PC: free, and nothing leaves it. Settings shows the models you have that can see pictures. How fast it is depends on your graphics card, and the first answer after a pause is the slowest.
- **OpenRouter, OpenAI, Anthropic, Gemini** and others need your own API key. Keys are kept in Windows Credential Manager.

## Talk to it live

With a Gemini or OpenAI key in Settings > Models: *Live conversation* in the panel. In lists it picks several items, ticks or unticks boxes by their real state, and then presses the button. When one of these steps does not work, it does not press the button.
