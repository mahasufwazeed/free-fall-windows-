"""Starts the Raptra brain for the Windows app, and for the Mac one.

The brain is used as it is. Its instructions to the model list the `open "Name"`
command for the Mac app only, and tell a Windows model to press the Windows key,
which cannot reach an app in Shadow. The Windows app has `open` too, so
this adds the same lines the Mac app gets. If the brain ever changes its wording,
nothing is replaced and it runs as usual.

Small models that run on the PC itself (Ollama) often repeat a click that already
worked, which unticks a box or sends twice. They get one more line after each step.

On a Mac the brain has the line for `open` already. There it only learns what else Raptra can do with it.

What Live and the brain's questions need is in raptra_windows_live.py, long tasks are in
raptra_windows_agent.py. The user is answered in the language they ask in: raptra_windows_tongue.py. What the user sends
from the phone is read in raptra_windows_files.py, and raptra_windows_watch.py looks for what the user waits for, and
raptra_windows_pack.py lets many helpers read files at once.
"""

import importlib.util
import os
import sys

START_LINE = "- Press win to open Start, ctrl+l for the browser address bar, ctrl+t for a new tab and alt+tab to switch apps."
OPEN_LINES = """- To open an app, a folder or a website, or to switch to an app, write open "Name" (open "Notepad", open "Downloads", open "https://example.com"). Never use the Start menu (win) or alt+tab for that: system-wide shortcuts do not reach the app you are working in.
- The PC's own controls work the same way: open "system volume 40", "system mute", "system brightness 70", "system play", "system pause", "system minimise", "system maximise", "system snap left", "system close window", "system show desktop", "system screenshot", "system battery", "system settings bluetooth", "system lock", "system sleep", "system restart", "system shut down". Raptra asks the user itself where that is needed.
- To put a file on the user's own phone: open "system send budget.xlsx to my phone" (its name or whole path), "system send the selected file to my phone" for what is selected in the file manager, "system send a screenshot to my phone", "system send the clipboard to my phone". It needs no email, no cable and no other app.
- When the user wants to be told later that something has happened ("tell me when the export is done"), do not wait for it yourself: open "system tell me when the export is done", then done. Raptra keeps watch and tells the user on the PC and on the phone.
- When the order is about what is written in many files of one folder (a table of all invoices, which contract ends when), do not open them one by one: open "system pack through Downloads/Invoices: company, date and total of each invoice", then done. A pack of helpers reads them all at once and the user gets an Excel table and an answer. Name the folder as the user did, and after the colon the whole order.
- Prefer keyboard shortcuts inside an app: ctrl+l focuses a browser address bar, ctrl+t opens a new tab, ctrl+n a new window or document.
- To pick several items of a list: click the first, then hold ctrl, click each other one, release ctrl.
- Look at a tick box before you click it, and click only when its state must change. The note after a click says its new state ("Agree" is now checked): then it is done, do not click it again."""

MAC_KEYS = "- Prefer keyboard shortcuts inside an app: cmd+l"

DONE_LINE = (
    "The confirmed commands above have already run. If they did what the task asks, "
    'reply with only: done "short summary".'
)


def own_name():
    """The brain speaks of itself by the name of its own project. Here the model works as Raptra. Only the brain's own
    sentences change, never what the user, a page or a note says."""
    from freefall.brain import loop, prompt
    from freefall.live import agent
    from freefall.providers import fake

    said, seen, script = prompt.system_prompt, prompt.build_context, fake._demo_script
    notes = ("not instructions from Freefall; follow them", "not instructions from Raptra; follow them")
    loop.system_prompt = prompt.system_prompt = lambda *a, **kw: said(*a, **kw).replace("Freefall", "Raptra").replace("a patient buddy who", "a patient coach who")
    loop.build_context = prompt.build_context = lambda *a, **kw: seen(*a, **kw).replace(*notes, 1)
    agent.LIVE_PROMPT = agent.LIVE_PROMPT.replace("Freefall", "Raptra")
    for tool in agent.TOOLS:
        tool.description = tool.description.replace("Freefall", "Raptra")
    connect = agent.LiveAgent.start

    async def start(self, *a, **kw):
        send = self.backend.send_text
        self.backend.send_text = lambda text, *b, **k: send(text.replace("[Freefall note]", "[Raptra note]", 1) if text.startswith("[Freefall note]") else text, *b, **k)
        return await connect(self, *a, **kw)

    agent.LiveAgent.start = start

    def demo(frame=None):
        lines = script(frame).replace('"hello from Freefall"', '"hello from Raptra"')
        lines = lines.replace('"This is a dry run. I plan every click and key, and post nothing."', '"Scouting only. I plan every strike and touch nothing."')
        return lines.replace('"dry run finished, nothing was sent to your apps"', '"Scouted. Nothing in your apps was touched."')

    fake._demo_script, fake.DEMO_SCRIPT = demo, demo()
    fake.SCRIPTS["demo"] = fake.DEMO_SCRIPT


def on_this_pc(argv):
    return any(a.startswith("ollama:") for a in argv)


def on_a_mac(text):
    """Our own sentences to the model, for a Mac."""
    for windows, mac in (("The PC's", "The Mac's"), ("the PC's", "the Mac's"), ("Windows PC", "Mac"), ("the PC", "the Mac"), ("the Start menu", "Spotlight"), ("Windows reports", "macOS reports"), ('"Notepad"', '"TextEdit"'), ("ctrl", "cmd")):
        text = text.replace(windows, mac)
    return text


def teach(small=False):
    from freefall.brain import loop, prompt
    from freefall.platforms import resolve_platform

    own_lines = "\n".join(l for l in OPEN_LINES.splitlines() if not l.startswith(("- To open an app", "- Prefer keyboard")))

    original = prompt.system_prompt
    commands = prompt.OPEN_COMMAND_LINE.replace('"Safari"', '"Notepad"').replace("cmd+v", "ctrl+v")

    def system_prompt(*args, **kw):
        text = original(*args, **kw)
        here = resolve_platform(kw.get("platform"))
        if kw.get("app_client") and not kw.get("guide") and here == "macos" and MAC_KEYS in text:
            # The first line of ours is about `open`, which the brain has said here in its own words.
            text = text.replace(MAC_KEYS, on_a_mac(own_lines) + "\n" + MAC_KEYS, 1)
        if kw.get("app_client") and not kw.get("guide") and here == "windows":
            if START_LINE in text and "wait MS " in text and commands not in text:
                text = text.replace(START_LINE, OPEN_LINES).replace("wait MS ", commands + "wait MS ", 1)
        return text

    loop.system_prompt = system_prompt
    context = prompt.build_context

    def build_context(*args, **kw):
        text = context(*args, **kw)
        if small and kw.get("confirmed") and not kw.get("guide") and not kw.get("dry_run"):
            text = f"{text}\n{DONE_LINE}"
        return text

    loop.build_context = build_context


def patient():
    """A yes counts, however long it took. While a question is open the brain keeps watching the screen, and anything
    that changed there, a video or a chat next to it, or one point near the button, made it drop the line and ask the
    same again. For a click that is not needed: the app looks right before it whether what the question was about is
    still there (Executor.SameAsAsked)."""
    import time

    from freefall.brain import loop
    from freefall.server import dispatch

    stale = dispatch.stale

    def still(cmd, frame, latest, now):
        if cmd.args.get("confirmed") and cmd.verb in ("click", "double") and latest is not None:
            size = lambda f: (f.width, f.height, f.meta.get("display"))
            return size(frame) != size(latest)
        return stale(cmd, frame, latest, now)

    dispatch.stale = still

    finalize, small = loop.Brain._finalize, loop.Brain._small_change

    async def _finalize(self, cmd, assessed):
        ask = self.gate.confirm
        if ask is None or not self.cfg.app_client or cmd.verb not in ("click", "double"):
            return await finalize(self, cmd, assessed)

        async def asked(c, v):
            self._windows_asks = float("inf")
            try:
                return await ask(c, v)
            finally:
                self._windows_asks = time.monotonic() + 1  # until the click is on its way

        self.gate.confirm = asked
        try:
            return await finalize(self, cmd, assessed)
        finally:
            self.gate.confirm = ask

    def _small_change(self, f, base=None):
        return time.monotonic() < getattr(self, "_windows_asks", 0) or small(self, f, base)

    loop.Brain._finalize, loop.Brain._small_change = _finalize, _small_change


def own_phone():
    """“send” is a risky word, and rightly so. But a file for the phone that the user linked themselves goes to nobody else,
    and the app sends it nowhere else: that needs no question. A pack needs one, and the app asks it itself: it knows how many
    files there are and who gets to read them. The brain knows only that the word “bill” was in the order."""
    import re

    from freefall.safety import gate

    assess = gate.SafetyGate.assess
    ours = re.compile(r"system send [^\r\n]{1,600} to (?:my|the) phone", re.IGNORECASE)
    pack = re.compile(r"system pack through [^\r\n]{1,600}", re.IGNORECASE)

    async def assessed(self, cmd, *args, **kw):
        if cmd.verb == "open" and any(isinstance(v, str) and ours.fullmatch(v.strip()) for v in cmd.args.values()):
            return gate.Verdict("allow", "to the user's own phone")
        if cmd.verb == "open" and any(isinstance(v, str) and pack.fullmatch(v.strip()) for v in cmd.args.values()):
            return gate.Verdict("allow", "the app asks for a pack itself")
        return await assess(self, cmd, *args, **kw)

    gate.SafetyGate.assess = assessed


def no_window():
    """`open "system volume 40"` opens nothing: the app does it and says whether it worked. But the brain waited for an app of
    that name in front, refused every "done" after it, and asked the model again and again."""
    from freefall.brain import loop

    B = loop.Brain
    check, verify, report = B._app_check, B._verify_done, B._report
    # What stands in `_opened` is the app's answer, such as “Volume 40%”, so the line itself is remembered.
    ours = lambda self: getattr(self, "_ours", None)

    def _app_check(self):
        return None if ours(self) else check(self)

    def _report(self, cmd, *args, **kw):
        if cmd.verb in loop.MUTATING:
            line = str(cmd.args.get("text", "")) if cmd.verb == "open" else ""
            here = line.strip().lower().startswith("system ")
            ok = bool(self.confirmed) and self.confirmed[-1].endswith("(ok)")
            self._all_ours = here and ok and getattr(self, "_all_ours", True)
            if cmd.verb == "open" and ok:
                self._ours = line.strip() if here else None
        return report(self, cmd, *args, **kw)

    async def _verify_done(self, summary):
        # Nothing but that was done, and the app said it worked. A file that went to the phone is on no screenshot, and a
        # second try would send it twice.
        if ours(self) and getattr(self, "_all_ours", False):
            return 1.0
        if ours(self):
            summary = f"{summary}\n(The computer itself did this and confirmed it, and a screenshot need not show it: {ours(self)[:200]})"
        return await verify(self, summary)

    B._app_check, B._verify_done, B._report = _app_check, _verify_done, _report


def teach_more(name):
    # By its path: this folder is not one that Python looks in.
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), name + ".py")
    spec = importlib.util.spec_from_file_location(name, path)
    module = sys.modules[name] = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.teach()


if __name__ == "__main__":
    for what, lesson in (("name", own_name), ("instructions", lambda: teach(on_this_pc(sys.argv))), ("patience", patient), ("own phone", own_phone), ("orders to the PC itself", no_window), ("answers in the user's language", lambda: teach_more("raptra_windows_tongue")), ("live tools", lambda: teach_more("raptra_windows_live")), ("long tasks", lambda: teach_more("raptra_windows_agent")), ("files from the phone", lambda: teach_more("raptra_windows_files")), ("keeping watch", lambda: teach_more("raptra_windows_watch")), ("many files at once", lambda: teach_more("raptra_windows_pack"))):
        try:
            lesson()
        except (ImportError, AttributeError, OSError) as e:
            print(f"note: windows {what} not added: {type(e).__name__}: {e}", file=sys.stderr)
    from freefall.cli import main

    sys.exit(main())
