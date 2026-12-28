# Contributing

Thank you for helping. Two things are useful:

**Say what does not work.** Open an [issue](https://github.com/mahasufwazeed/free-fall-windows-/issues) with your version (Settings > About), the version of Windows, what you said or typed, and what happened instead. The log is in `%APPDATA%\Freefall\freefall.log`. Keys and the words you say are not in it, but names of buttons and windows can be, so read it before you attach it.

**Change something.** [Build it yourself](docs/build.md) says how to build both apps and run the tests. Then:

1. For anything larger than a repair, open an issue first, so nobody works for nothing.
2. Keep one change in one pull request, and say what it does for the person who uses it.
3. Run the tests without a screen (`Freefall.Tests`), and those with a screen that touch your change.
4. When a window looks different, add a picture of it, light and dark (`Freefall.Tests looks <folder>`).

**Things to keep**

- Nothing goes to a company or a relay before the person said yes to it.
- Whatever sends, deletes, pays or signs in asks first. No answer means no.
- `Esc` `Esc` stops everything, always.
- The brain stays the original. What Windows needs goes into the four `freefall_windows*.py` files. Changes to the brain itself belong in the [original project](https://github.com/walidboulanouar/freefall).

By contributing you agree that your work is under the [MIT License](LICENSE).
