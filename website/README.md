# Raptra's website

Plain files, no build step and no libraries. See it on your own computer:

```
node website/serve.mjs
```

and open http://localhost:8080. Only your own computer can reach it. Any static host can serve this folder as it is.

| File | What it does |
| --- | --- |
| `index.html` | The front page |
| `manual.html`, `manual.css`, `js/manual.js` | The manual: how to use Raptra, with a search and a version for paper |
| `site.css` | The look of both: ink, bone and Volt, two opposite corners cut off |
| `js/crest.js` | The steel raptor (WebGL 2) and its wings |
| `js/words.js` | What an order to this page means, in English and Tamil |
| `js/order.js` | The bar at the bottom: the flight, the question, the microphone |
| `films/` | The two videos. They are loaded only when somebody presses play. Their first pictures are `pictures/film-*.webp` |
| `js/new.js` | The four scenes of "New in 1.4" |
| `js/flows.js` | The workflows of a day |
| `js/downloads.js` | Which device this is, and the newest version on GitHub |
| `js/site.js` | Puts everything together |
| `404.html` | Shown for a wrong address. Its button leads to `/` |
| `vercel.json`, `publish.mjs` | How it gets online |

## A new version

Nothing has to be done. The buttons lead to `releases/latest/download/`, and the page asks GitHub for number, sizes and SHA-256. What is written in `index.html` and `manual.html` is shown when GitHub does not answer, so bring it up to date now and then. The four files must keep their names:

`RaptraSetup.exe`, `Raptra-Android.apk`, `Raptra-Mac-Apple.zip`, `Raptra-Mac-Intel.zip`

The iPhone gets no file: the code in the download part (`pictures/iphone-code.svg`) opens https://mahasufwazeed.github.io/raptra/, which has to stay where it is. `pictures/android-code.svg` leads to the newest Android file.

## Putting it online with Vercel

The website has to be in `main` on GitHub first. Then, once:

1. Sign in at https://vercel.com/new with GitHub and choose **Import** next to `raptra`. If it is not in the list, **Adjust GitHub App Permissions** lets Vercel see it.
2. **Project Name:** `raptra`. The address becomes `raptra.vercel.app` if it is still free.
3. **Root Directory:** `website`. Everything else comes from `vercel.json`.
4. **Deploy.**

From then on, each change in `main` goes online by itself, and no other branch does. `publish.mjs` copies only what visitors need and writes the full address into both pages, which WhatsApp and LinkedIn need for the picture. The manual is at `/manual`. With an address of your own, deploy once more after adding it in Vercel.

Any other host works, too: `node website/publish.mjs your-address.com`, then upload `website/out`.

## Tests

```
node --test tests/website.test.mjs
```

## Fonts

Parts of Roboto Flex and Noto Sans Tamil, both under the SIL Open Font License: `fonts/OFL.txt`.
