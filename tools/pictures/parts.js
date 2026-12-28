// The parts the pictures are made of. The bird and its colours come from tools/brand/brand.js, like in the apps.
import { BONE, GLOW, INK, MARK, SHADE, VOLT, cut } from "../brand/brand.js";

const shots = new URLSearchParams(location.search).get("shots") ?? "";
/// A picture the app itself has drawn (`Raptra.Tests pictures <folder>`), or a screenshot of the phone.
export const shot = (name, style = "") => `<img src="${shots}${name}.png" style="${style}">`;
export const EYES = { ready: VOLT, hears: "#4fd8ff", thinks: "#a98bff", waits: "#ffc233", trouble: "#ff4d5e", done: "#3ef0a0" };
let ids = 0;
/// The bird. `trail`: how many echoes it leaves behind while it dives, from the upper left. `line`: a dark edge, on bright ground.
export function bird(size, { eye = VOLT, trail = 0, glow = true, line = false, head = BONE, shade = SHADE, turn = 0 } = {}) {
    const id = "g" + ++ids, echo = Array.from({ length: trail }, (_, i) => trail - i).map(i => `<path transform="translate(${-17 * i} ${-21 * i})" d="${MARK.wing}" fill="${eye}" opacity="${(.42 / i).toFixed(3)}"/>`).join("");
    return `<svg width="${size}" height="${size}" viewBox="0 6 100 100" style="overflow:visible;display:block${turn ? `;transform:rotate(${turn}deg)` : ""}"><defs>${GLOW.replace('"glow"', `"${id}"`)}</defs>${echo}${line ? `<path d="${MARK.wing}" fill="${INK}" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>` : ""}<path d="${MARK.wing}" fill="${head}"/><path d="${MARK.cheeks}" fill="${head}"/><path d="${MARK.shade}" fill="${shade}"/>${glow ? `<path d="${MARK.eyes}" fill="${eye}" filter="url(#${id})"/>` : ""}<path d="${MARK.eyes}" fill="${eye}"/></svg>`;
}
/// A plate with two corners cut off. `spark` colours its edge and the short stroke in the corner.
export const plate = (x, y, w, h, inside, { c = 26, fill = "#14181df2", edge = "#2b323a", spark = "", pad = "22px 26px" } = {}) => `<div class="plate" style="left:${x}px;top:${y}px;width:${w}px;height:${h}px"><svg width="${w}" height="${h}"><path d="${cut(.5, .5, w - 1, h - 1, c)}" fill="${fill}" stroke="${spark || edge}" stroke-width="${spark ? 1.6 : 1.2}"/>${spark ? `<path d="M${w - c - 5} 1L${w - 1} ${c + 5}" stroke="${spark}" stroke-width="6"/>` : ""}</svg><div style="padding:${pad}">${inside}</div></div>`;
/// The corners of a target.
export const brackets = (x, y, w, h, color = VOLT, k = 16, s = 3) => `<svg class="at" style="left:${x}px;top:${y}px;overflow:visible" width="${w}" height="${h}" fill="none" stroke="${color}" stroke-width="${s}"><path d="M0 ${k}V0H${k}M${w - k} 0H${w}V${k}M${w} ${h - k}V${h}H${w - k}M${k} ${h}H0V${h - k}"/></svg>`;
/// Slanted feathers, to the left and to the right of a point. `level` is how loud it is, 0 to 1.
export const feathers = (w, h, { level = i => 1 - i * .7, color = VOLT, n = 16, gap = 70, k = .9 } = {}) => {
    const step = (w / 2 - gap) / n, one = side => Array.from({ length: n }, (_, i) => { const t = i / n, l = h * Math.max(.06, level(t)), x = w / 2 + side * (gap + i * step), s = step * .62 * side; return `<path d="M${x} ${h}L${x + s} ${h}L${x + s + side * l * .5} ${h - l}L${x + side * l * .5} ${h - l}Z" fill="${color}" opacity="${(k * (1 - t * .86)).toFixed(3)}"/>`; }).join("");
    return `<svg width="${w}" height="${h}" style="display:block;overflow:visible">${one(-1)}${one(1)}</svg>`;
};
/// Behind everything: long feathers, hardly to be seen.
export const air = (w, h) => `<svg class="at" style="left:0;top:0" width="${w}" height="${h}">${Array.from({ length: 15 }, (_, i) => `<path d="M${w * .3 + i * w * .062} ${h}l${w * .028} 0l${h * .62} ${-h * (1.02 - i * .03)}l${-w * .028} 0Z" fill="#c8ff2e" opacity="${(.012 + i * .0022).toFixed(4)}"/>`).join("")}</svg>`;
export const field = (w, h, inside, cutBy = 54) => `<div class="field" style="--cut:${cutBy}px">${air(w, h)}${inside}</div>`;
const caps = `<div>${["M17 18h10", "M17 13.500h9v9h-9z", "M17 13.500l9.500 9.500M26.500 13.500L17 23"].map(d => `<svg viewBox="0 0 44 36" fill="none" stroke="#3a4147"><path d="${d}"/></svg>`).join("")}</div>`;
export const win = (title, inside, style, app = "#7d8a94") => `<div class="win" style="${style}"><div class="bar"><i style="background:${app}"></i>${title}${caps}</div><div class="in">${inside}</div></div>`;
// A shop that does not exist.
const lamps = [
    `<path d="M44 40h32l12 34H32Z" fill="#e8a33d"/><path d="M60 74v30M46 106h28" stroke="#3f474e" stroke-width="4"/>`,
    `<path d="M60 14v26" stroke="#3f474e" stroke-width="3"/><path d="M34 72a26 26 0 0 1 52 0Z" fill="#4f7f8f"/><circle cx="60" cy="76" r="8" fill="#ffd98a"/>`,
    `<path d="M40 106h34M56 106L42 62L74 38" stroke="#3f474e" stroke-width="4" fill="none"/><path d="M66 26l26 20l-20 14Z" fill="#c2553f"/>`,
];
const goods = [["Table lamp Ember", "49 €"], ["Hanging lamp Tide", "79 €"], ["Desk lamp Reed", "38 €"]];
export const shop = () => `<div class="shop"><h5>Lamps</h5><div class="goods">${goods.map(([n, p], i) => `<div><svg viewBox="0 0 120 118" fill="none">${lamps[i]}</svg>${n}<b>${p}</b></div>`).join("")}</div></div>`;
export const note = (typed = "", caret = false) => `<div class="note">For the living room\n\n- curtains   ordered\n- shelf      Friday\n- lamp       ${typed}${caret ? `<span class="caret"></span>` : ""}</div>`;
export const pointer = (x, y, k = 1) => `<svg class="at" style="left:${x}px;top:${y}px" width="${24 * k}" height="${26 * k}" viewBox="0 0 24 26"><path d="M4 2l0 18l4.600-4.200l3 7l3.300-1.400l-3-6.800l6.300-.4z" fill="#fff" stroke="#0a0c0f" stroke-width="1.600"/></svg>`;
export const phone = (name, width, style = "") => `<div class="phone" style="width:${width}px;${style}">${shot(name)}</div>`;
