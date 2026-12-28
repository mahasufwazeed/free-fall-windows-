// The parts the pictures are made of.
const shots = new URLSearchParams(location.search).get("shots") ?? "";
const shot = (name, style = "") => `<img src="${shots}${name}.png" style="${style}">`;
let ids = 0;
/// The drop, as the app draws it (DropMark in src/Freefall/UI/Overlay.cs).
const drop = (size, { color = "orange", mark = "", glow = true } = {}) => {
    const c = { orange: ["#FF8F61", "#FF6233", "#E34A1C"], green: ["#6BDDAA", "#2DB87F", "#168A5B"], amber: ["#FFD166", "#FFBB2E", "#E09A00"] }[color], id = "d" + ++ids;
    const marks = { check: `<path d="M12 16.4L15 19.4L20.2 13.4" fill="none" stroke="#fff" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/>`, pause: `<path d="M14 13V19M18.4 13V19" stroke="#fff" stroke-width="2.2" stroke-linecap="round"/>` };
    return `<svg width="${size}" height="${size}" viewBox="-2 -2 34 34" style="overflow:visible;display:block"><defs><linearGradient id="${id}" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${c[0]}"/><stop offset=".5" stop-color="${c[1]}"/><stop offset="1" stop-color="${c[2]}"/></linearGradient><radialGradient id="${id}g"><stop offset="0" stop-color="${c[1]}" stop-opacity=".45"/><stop offset="1" stop-color="${c[1]}" stop-opacity="0"/></radialGradient></defs>${glow ? `<circle cx="16" cy="18" r="21" fill="url(#${id}g)"/>` : ""}<path d="M3 3L18.43 7.34A9 9 0 1 1 7.34 18.43Z" fill="url(#${id})" stroke="#fff" stroke-width="3" stroke-linejoin="round" paint-order="stroke"/><ellipse cx="12.5" cy="12.5" rx="4.5" ry="3" fill="#fff" opacity=".4" transform="rotate(-45 12.5 12.5)"/>${marks[mark] ?? ""}</svg>`;
};
const icon = (d, size = 24, color = "var(--accent)", w = 1.8) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="${color}" stroke-width="${w}" stroke-linecap="round" stroke-linejoin="round">${d}</svg>`;
const icons = {
    mic: `<rect x="9" y="3" width="6" height="11" rx="3"/><path d="M5.5 11.5a6.5 6.5 0 0 0 13 0M12 18v3"/>`,
    phone: `<rect x="7" y="2.5" width="10" height="19" rx="2.4"/><path d="M10.8 18.4h2.4"/>`,
    screen: `<rect x="3" y="4.5" width="18" height="12" rx="1.8"/><path d="M9 20h6M12 16.5V20"/>`,
    bolt: `<path d="M13 3L5.5 13.5H12L11 21L18.5 10.5H12Z"/>`,
    shield: `<path d="M12 3l7.5 2.8v5.4c0 4.6-3 8-7.5 9.8c-4.500-1.800-7.500-5.200-7.500-9.800V5.800Z"/><path d="M8.800 12l2.300 2.300l4.200-4.600"/>`,
    lock: `<rect x="5" y="10.500" width="14" height="10" rx="2"/><path d="M8 10.500V7.500a4 4 0 0 1 8 0v3"/>`,
    hand: `<path d="M4 4l6.500 16l2.300-6.800L19.500 10.500Z"/>`,
    look: `<circle cx="10.500" cy="10.500" r="6"/><path d="M15 15l5 5"/>`,
};
const wave = (color = "#ff6233") => `<svg viewBox="0 0 30 24" stroke="${color}" stroke-width="2.6" stroke-linecap="round">${[6, 12, 18, 10, 16, 7].map((h, i) => `<path d="M${2.500 + i * 5} ${12 - h / 2}v${h}"/>`).join("")}</svg>`;
const caps = c => `<div class="caps">${["M18 19h10", "M18 14.500h9v9h-9z", "M18 14.500l9.500 9.500M27.500 14.500L18 24"].map(d => `<svg viewBox="0 0 46 38" fill="none" stroke="${c}" stroke-width="1"><path d="${d}"/></svg>`).join("")}</div>`;
const win = (title, inside, style, { dark = false, app = "#4a7fe0" } = {}) => `<div class="win ${dark ? "dark" : ""}" style="${style}"><div class="bar"><svg class="app" viewBox="0 0 16 16"><rect width="16" height="16" rx="4" fill="${app}"/><circle cx="8" cy="6.300" r="2.400" fill="#fff"/><path d="M3.500 13a4.500 4 0 0 1 9 0z" fill="#fff"/></svg>${title}${caps(dark ? "#dfe2ea" : "#24262e")}</div><div class="in">${inside}</div></div>`;
// Nobody real.
const people = [["Arun Selvam", "Engineer", "Northline", "#c8643f"], ["Clara Weiss", "Designer", "Kite & Co", "#5b7fc7"], ["David Okoye", "Sales", "Lumenfield", "#8a63b8"], ["Emi Tanaka", "Research", "Northline", "#3f9a7a"], ["Jonas Lind", "Finance", "Fieldbook", "#c79a3f"], ["Maya Haddad", "Product", "Kite & Co", "#b8567c"], ["Priya Raman", "Partnerships", "Lumenfield", "#d9622f"], ["Sofia Marin", "Operations", "Fieldbook", "#5a8f9e"]];
const contacts = ({ typed = "", focus = false, rows = 8, on = "", caret = false } = {}) => {
    const found = people.filter(p => p[0].toLowerCase().startsWith(typed.toLowerCase()) || !typed);
    return `<div class="contacts"><nav><div class="on"><i></i>All people<span>248</span></div><div><i></i>Favourites<span>12</span></div><div><i></i>Recently added<span>9</span></div><h6>Groups</h6><div><i></i>Team<span>31</span></div><div><i></i>Clients<span>86</span></div><div><i></i>Partners<span>40</span></div></nav><main><h5>Contacts<span>${typed ? found.length : 248} ${typed && found.length === 1 ? "person" : "people"}</span></h5><div class="search ${focus ? "on" : ""}">${icon(icons.look, 15, "#8a8e9a", 2)}${typed || (focus ? "" : "Search people")}${caret ? `<div class="caret"></div>` : ""}</div><div class="heads"><span>Name</span><span>Role</span><span>Company</span></div><div>${found.slice(0, rows).map(p => `<div class="person ${p[0] === on ? "on" : ""}"><u style="background:${p[3]}">${p[0].split(" ").map(x => x[0]).join("")}</u><b>${p[0]}</b><span>${p[1]}</span><span>${p[2]}</span></div>`).join("")}</div></main></div>`;
};
const phone = (name, width, style = "") => `<div class="phone" style="width:${width}px;border-radius:${Math.round(width * .068) + 9}px;${style}">${shot(name, `border-radius:${Math.round(width * .068)}px`)}</div>`;
const taskbar = `<div class="taskbar">${["#4a7fe0", "#f2b13c", "#37a06b", "#8a63b8"].map(c => `<i style="background:${c}"></i>`).join("")}${drop(30, { glow: false })}</div>`;
