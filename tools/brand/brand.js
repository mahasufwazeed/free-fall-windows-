// Raptra's mark and lettering, on a field of 100 x 100. Everything that shows them is drawn from here (make.mjs); the
// Windows app has the same shapes in UI/Theme.xaml, the phone app in Look.kt.
export const VOLT = "#c8ff2e", INK = "#0a0c0f", BONE = "#f2f5ec", SHADE = "#b9c0b2";
export const MARK = {
    // Wings and beak in one piece, two eyes, two cheeks. The eyes have the colour of what Raptra does.
    wing: "M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 L44 80 L41 62 L45.5 50.5 L30 42 L12 36 Z",
    eyes: "M14.5 40 L30 46 L41.5 52 L38 58.5 L25.5 56 Z M85.5 40 L70 46 L58.5 52 L62 58.5 L74.5 56 Z",
    cheeks: "M17 49.5 L25 60 L37.5 63 L40 79 L27 68 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z",
    // The right half, in shade.
    shade: "M50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z",
};
/// For 24 pixels and less: no cheeks, larger eyes.
export const SMALL = {
    wing: "M0 12 L31 20 L45 34 L50 31 L55 34 L69 20 L100 12 L87 36 L70 42 L56 51 L61 66 L50 99 L39 66 L44 51 L30 42 L13 36 Z",
    eyes: "M12 42 L30 48 L41 55 L36 68 L22 62 Z M88 42 L70 48 L59 55 L64 68 L78 62 Z",
};
const path = (d, fill, more = "") => `<path d="${d}" fill="${fill}" ${more}/>`;
/// The mark inside another drawing: `x`, `y` is its middle, `w` how wide it is.
export function mark(x, y, w, { head = BONE, eye = VOLT, shade = "", small = false, glow = 0 } = {}) {
    const s = small ? SMALL : MARK, k = w / 100;
    return `<g transform="translate(${x - w / 2} ${y - 56.5 * k}) scale(${k})">${path(s.wing, head)}${small ? "" : path(s.cheeks, head)}${shade && !small ? path(s.shade, shade) : ""}${glow ? path(s.eyes, eye, `filter="url(#glow)"`) : ""}${path(s.eyes, eye)}</g>`;
}
export const GLOW = `<filter id="glow" x="-50%" y="-80%" width="200%" height="260%"><feGaussianBlur stdDeviation="2.6"/></filter>`;

const LETTERS = {
    R: [80, "M0 0 H60 L78 18 V44 L64 58.5 L80 100 H55.5 L41.5 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z"],
    A: [88, "M32 0 H56 L88 100 H64.5 L44 33 L23.5 100 H0 Z"],
    P: [78, "M0 0 H60 L78 18 V46 L60 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z"],
    T: [82, "M0 0 H82 L75 20 H52 V91 L41 100 L30 91 V20 H7 Z"],
};
const NEXT = { RA: 5, AP: 11, PT: 7, TR: 9 };
/// The name, drawn: no font has it. 100 high.
export const WORD = (() => {
    let x = 0; const parts = [], s = "RAPTRA";
    for (let i = 0; i < s.length; i++) { parts.push([x, LETTERS[s[i]][1]]); x += LETTERS[s[i]][0] + (NEXT[s.slice(i, i + 2)] ?? 0); }
    return { w: x, parts };
})();
export const word = (x, y, h, fill = BONE) => `<g transform="translate(${x} ${y}) scale(${h / 100})" fill="${fill}" fill-rule="evenodd">${WORD.parts.map(([at, d]) => `<path transform="translate(${at} 0)" d="${d}"/>`).join("")}</g>`;
/// The shape of everything in the apps: two corners cut off.
export const cut = (x, y, w, h, c) => `M${x} ${y} H${x + w - c} L${x + w} ${y + c} V${y + h} H${x + c} L${x} ${y + h - c} Z`;
export const svg = (w, h, body) => `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}"><defs>${GLOW}<linearGradient id="steel" x1="0" y1="0" x2=".5" y2="1"><stop offset="0" stop-color="#262d34"/><stop offset="1" stop-color="#0a0c0f"/></linearGradient><radialGradient id="air" cx=".5" cy=".42" r=".75"><stop offset="0" stop-color="#262f1b"/><stop offset=".55" stop-color="#12161a"/><stop offset="1" stop-color="#0a0c0f"/></radialGradient></defs>${body}</svg>`;
