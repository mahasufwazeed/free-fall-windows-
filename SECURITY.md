# Security

Freefall can see a screen and use a mouse and a keyboard, so holes in it matter.

**Report one**

Please do not describe it in a public issue. If the **Security** tab of this repository offers *Report a vulnerability*, use that. If not, open an [issue](https://github.com/mahasufwazeed/free-fall-windows-/issues) that says only that you found something, and you get a private way to send the rest.

Only the [latest release](https://github.com/mahasufwazeed/free-fall-windows-/releases/latest) gets repairs. Holes in the agent itself (the "brain") belong to the [original project](https://github.com/walidboulanouar/freefall/security).

**What counts**

- Something on the screen, in a website or in a mail makes Freefall do what the person did not ask for, without a question.
- A risky step happens without a yes.
- Somebody without a paired phone reaches the PC, or a relay can read or change what is sent.
- Keys, passwords or text from password fields end up in a file, in the log or with a company.
- The locks for the display, the keyboard and the mouse can be passed in a way that [is not described](docs/phone.md#lock-the-pc-but-not-for-your-phone).

**How it is protected**

- Keys are in Windows Credential Manager and in the Android Keystore, never in a file.
- Phone and PC talk with P-256 and AES-256-GCM, with new keys for each connection. The code for pairing is good for five minutes and one phone.
- An update is installed only when it is the file that GitHub describes, by its SHA-256.
- The files are not signed with a certificate. Compare the SHA-256 on the release page if you want to be sure.
