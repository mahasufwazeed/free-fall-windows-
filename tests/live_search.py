"""Checks what freefall_windows_live.py does without a screen: finding controls by their Windows names, and flows.

python -B tests/live_search.py <folder with the freefall package>
"""

import asyncio
import importlib.util
import pathlib
import sys

sys.path.insert(0, sys.argv[1])
here = pathlib.Path(__file__).resolve().parent.parent / "src" / "Freefall" / "freefall_windows_live.py"
spec = importlib.util.spec_from_file_location("freefall_windows_live", here)
live = importlib.util.module_from_spec(spec)
spec.loader.exec_module(live)
failed = passed = 0


def check(name, ok, got=""):
    global failed, passed
    passed, failed = passed + bool(ok), failed + (not ok)
    if not ok:
        print(f"FAILED {name}: {got}")


def el(role, title="", x=0, y=0, w=80, h=24, **more):
    return {"role": role, "title": title, "x": x, "y": y, "w": w, "h": h, "enabled": True, **more}


WINDOW = [
    el("button", "Save", 10, 10),
    el("button", "Save as copy", 100, 10),
    el("button", "Delete account", 200, 10),
    el("checkbox", "Agree", 300, 10, state="not checked"),
    el("text", "Email", 10, 60, 60),
    el("field", "", 80, 60, 200),
    el("field", "Name", 10, 90, 200),
    el("field", "Search", 300, 60, 200),
    el("combobox", "Country", 300, 90, 200),
    el("link", "Sign up", 10, 120),
    el("button", "Сохранить", 10, 150),
    el("button", "次へ", 100, 150),
    el("text", "Save your work before you leave", 10, 180, 300),
    *[el("row", f"Item {i}", 10, 200 + 24 * i, 300) for i in range(1, 13)],
    el("tab", "General", 400, 10),
    el("tab", "Advanced", 480, 10),
    el("menuitem", "File", 0, 0),
]


def name(found):
    return found and (found[0]["role"], live.name_of(found[0]) or f"at {found[0]['x']} {found[0]['y']}")


for want, expected in {
    "Save": ("button", "Save"),
    "Save button": ("button", "Save"),
    "the Save button": ("button", "Save"),
    '"Save" button': ("button", "Save"),
    "Save as copy": ("button", "Save as copy"),
    "Delete account button": ("button", "Delete account"),
    "Agree checkbox": ("checkbox", "Agree"),
    "the Agree check box": ("checkbox", "Agree"),
    "Agree tick box": ("checkbox", "Agree"),
    "Name field": ("field", "Name"),
    "name text box": ("field", "Name"),
    "Email field": ("field", "at 80 60"),
    "search field": ("field", "Search"),
    "the search box": ("field", "Search"),
    "Search bar": ("field", "Search"),
    "Country dropdown": ("combobox", "Country"),
    "Country drop-down list": ("combobox", "Country"),
    "Sign up link": ("link", "Sign up"),
    "Item 1": ("row", "Item 1"),
    "Item 10": ("row", "Item 10"),
    "Item 12 in the list": ("row", "Item 12"),
    "second item in the list": ("row", "Item 2"),
    "the third item": ("row", "Item 3"),
    "last item": ("row", "Item 12"),
    "first tab": ("tab", "General"),
    "Advanced tab": ("tab", "Advanced"),
    "File menu": ("menuitem", "File"),
    "Сохранить": ("button", "Сохранить"),
    "次へ button": ("button", "次へ"),
    "a purple elephant": None,
    "Item 40": None,
    "Delete report": None,
    "Cancel": None,
    "Cancel button": None,
    "Phone field": None,
}.items():
    got = name(live.match(want, WINDOW))
    check(f"search {want!r}", got == expected, got)

greyed = [el("button", "OK", 10, 10, enabled=False), el("button", "OK", 10, 200)]
check("prefers the one that can be pressed", live.match("OK", greyed)[0]["y"] == 200)
dialog = [el("button", "OK", 10, 10), el("button", "OK", 10, 200, layer=2)]
check("prefers the open dialog", live.match("OK", dialog)[0]["y"] == 200)
check("leaves out what is scrolled away", live.match("Item 90", [el("row", "Item 90", 10, 9000, away=70)]) is None)

# The log keeps no typed words.
check("typed text is hidden", live.shown('type "my secret plan"') == "type (14 characters)", live.shown('type "my secret plan"'))
check("typed text is hidden without quotes", "plan" not in live.shown("- type my plan"), live.shown("- type my plan"))
check("clicks are shown", live.shown('click @"Save"') == 'click @"Save"')

# Steps of a flow
check("steps", live.parse_steps(['select "A" "B"', "1. tick Agree", '- Untick "C"', 'click "Save"']) == [("select", ["A", "B"]), ("tick", ["Agree"]), ("untick", ["C"]), ("press", ["Save"])])
for bad in (["type hello"], [], ['press "A" "B"'], ["tick A"] * 13):
    try:
        live.parse_steps(bad)
        check(f"refuses {bad[:1]}", False, "accepted")
    except live.Stuck:
        check("refuses", True)


class App:
    """A pretend window: 60 rows of which 10 show, two boxes, and buttons."""

    def __init__(self, multi=True, glyph=False, stuck=False, reports=True, reveals=False, keeps=False):
        self.multi, self.glyph, self.stuck, self.reports, self.reveals, self.keeps = multi, glyph, stuck, reports, reveals, keeps
        self.top, self.picked, self.ticked, self.pressed, self.sent, self.ctrl, self.deny, self.dialog = 0, set(), set(), [], [], False, (), False
        self.clock = self
        self.t = 0.0

    def now(self):
        self.t += 0.01
        return self.t

    async def ax_query(self):
        rows = [el("row", f"Item {i}", 10, 200 + 20 * (i - 1 - self.top), 300, 20, list=1, away=0 if self.top < i <= self.top + 10 else i - self.top - (10 if i > self.top else 1), **({"state": "selected" if i in self.picked else "not selected", "selected": i in self.picked} if self.reports else {})) for i in range(1, 61)]
        boxes = [el("checkbox", n, 400, y, 120, 20, state="checked" if n in self.ticked else "not checked") for n, y in (("Agree", 10), ("News", 40))]
        buttons = [el("button", "Archive", 400, 80, enabled="Agree" in self.ticked), el("button", "Delete selected", 400, 110)]
        extra = [el("button", "OK", 600, 300, dialog="Archive 2 items?", layer=2)] if self.dialog else []
        return [*extra, *rows, *boxes, *buttons]

    async def request(self, key, kind, timeout, query_id="", reveal=""):
        if not self.reveals:
            return {}
        n = int(reveal.split()[1])
        if n <= 60:
            self.top = max(0, min(50, n - 5))
        return {"revealed": n <= 60}

    async def live_act(self, lines):
        out = []
        for line in lines:
            self.sent.append(line)
            word, *rest = line.split()
            if word in ("hold", "release"):
                self.ctrl = word == "hold"
            elif word == "scroll":
                self.top = max(0, min(50, self.top + int(rest[3]) // 20))
            else:
                x, y = map(int, rest)
                for c in await self.ax_query():
                    if live.visible(c) and c["x"] <= x < c["x"] + c["w"] and c["y"] <= y < c["y"] + c["h"]:
                        if c["title"] in self.deny:
                            return [*out, f"{line} (denied by the user)"]
                        self.click(c, x)
                        break
            out.append(f"{line} (ok)")
        self.ctrl = False
        return out

    def click(self, c, x):
        n = c["title"]
        if c["role"] == "row":
            i = int(n.split()[1])
            self.picked = self.picked ^ {i} if self.ctrl and self.multi else self.picked | {i} if self.keeps else {i}
        elif c["role"] == "checkbox":
            if not self.stuck and (not self.glyph or x < c["x"] + 16):
                self.ticked ^= {n}
        elif c["enabled"]:
            self.pressed.append(n)
            self.dialog = n == "Archive"


def failing(status):
    return not status.split("(")[-1].startswith("ok")


async def run(app, *steps):
    class Agent:
        s, last_act_t, denials = app, None, 0

    flow = live.Flow(Agent, failing, lambda s: "denied" in s)
    done = []
    try:
        for verb, names in live.parse_steps(steps):
            done += await (flow.press(names[0]) if verb == "press" else flow.tick(names, verb == "tick") if "tick" in verb else flow.select(names, verb))
    except live.Stuck as e:
        return done, str(e)
    return done, None


async def flows():
    a = App()
    done, err = await run(a, 'select "Item 2" "Item 5" "Item 7"', 'tick "Agree"', 'untick "News"', 'press "Archive"')
    check("list, box, button", err is None and a.picked == {2, 5, 7} and a.ticked == {"Agree"} and a.pressed == ["Archive"], (done, err, a.picked, a.ticked, a.pressed))
    check("a box that is right already is not clicked", "News: was already unticked" in done, done)
    check("it says that a dialog opened", "Archive 2 items?" in done[-1] and "OK" in done[-1], done)
    a = App()
    a.picked, a.ticked = {1, 2}, {"Agree"}
    done, err = await run(a, 'select "Item 2" "Item 3"', 'tick "Agree"')
    check("starts a new selection", err is None and a.picked == {2, 3} and a.ticked == {"Agree"}, (done, err, a.picked))
    done, err = await run(a, 'also select "Item 2" "Item 9"', 'unselect "Item 3"')
    check("adds and takes out", err is None and a.picked == {2, 9}, (done, err, a.picked))
    done, err = await run(a, 'select "Item 3" "Item 44" "Item 1"')
    check("scrolls to items further down and up", err is None and a.picked == {1, 3, 44}, (done, err, a.picked, a.sent[-12:]))
    a = App(reveals=True)
    done, err = await run(a, 'select "Item 3" "Item 44" "Item 1"')
    check("jumps to items far away when the app can", err is None and a.picked == {1, 3, 44} and not any("scroll" in s for s in a.sent), (done, err, a.picked, a.sent[-12:]))
    a = App(keeps=True)
    a.picked = {4, 6}
    done, err = await run(a, 'select "Item 2" "Item 3"', 'press "Delete selected"')
    check("nothing stays selected from before", err is None and a.picked == {2, 3} and a.pressed == ["Delete selected"], (done, err, a.picked))
    a = App(keeps=True)
    a.picked = {4, 40}
    done, err = await run(a, 'select "Item 2"', 'press "Delete selected"')
    check("and if that cannot be helped, the button is not pressed", err and "Item 40" in err and not a.pressed, (done, err, a.picked))
    a = App(multi=False)
    done, err = await run(a, 'select "Item 2" "Item 5"', 'press "Delete selected"')
    check("a list for one item only is said, and the button stays", err and "only one item" in err and not a.pressed, (done, err, a.pressed))
    a = App(glyph=True)
    done, err = await run(a, 'tick "Agree"')
    check("ticks at the box itself when the line does not do it", err is None and a.ticked == {"Agree"}, (done, err))
    a = App(stuck=True)
    done, err = await run(a, 'tick "Agree"', 'press "Archive"')
    check("a box that does not change stops it", err and "still not checked" in err and not a.pressed, (done, err))
    a = App()
    done, err = await run(a, 'press "Archive"')
    check("a grey button is not pressed", err and "greyed out" in err and not a.pressed, (done, err))
    a.deny = ("Delete selected",)
    done, err = await run(a, 'select "Item 1"', 'press "Delete selected"')
    check("a no from the user ends it", err and "denied" in err and not a.pressed, (done, err))
    done, err = await run(a, 'select "Item 99"', 'press "Archive"')
    check("an item that is not there is said", err and "could not find" in err and not a.pressed, (done, err))
    a = App(reports=False)
    done, err = await run(a, 'select "Item 4"')
    check("says when the app keeps its selection to itself", err is None and "does not say" in done[0], (done, err))


async def modes():
    class Module:
        QUEUED_AFTER_DENY = ""

    for mode, ok in (("dry-run", True), ("guide", False)):
        a = App()
        a.mode = mode
        agent = type("Agent", (), {"s": a, "denials": 0})()
        got = await live.flow_tool(Module)(agent, ['tick "Agree"', 'press "Archive"'])
        check(f"{mode} clicks nothing", got["ok"] is ok and not a.sent, got)


asyncio.run(modes())
asyncio.run(flows())
print(f"{passed} passed, {failed} failed")
sys.exit(bool(failed))
