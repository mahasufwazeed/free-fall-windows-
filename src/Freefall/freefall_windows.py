"""Starts the Freefall brain for the Windows app.

The brain is used as it is. Its instructions to the model list the `open "Name"`
command for the Mac app only, and tell a Windows model to press the Windows key,
which cannot reach an app in Background mode. The Windows app has `open` too, so
this adds the same lines the Mac app gets. If the brain ever changes its wording,
nothing is replaced and it runs as usual.

Small models that run on the PC itself (Ollama) often repeat a click that already
worked, which unticks a box or sends twice. They get one more line after each step.

What Live and the brain's questions need on Windows is in freefall_windows_live.py, long tasks are in
freefall_windows_agent.py. Answers in another language are put into English in freefall_windows_english.py.
"""

import importlib.util
import os
import sys

START_LINE = "- Press win to open Start, ctrl+l for the browser address bar, ctrl+t for a new tab and alt+tab to switch apps."
OPEN_LINES = """- To open an app, a folder or a website, or to switch to an app, write open "Name" (open "Notepad", open "Downloads", open "https://example.com"). Never use the Start menu (win) or alt+tab for that: system-wide shortcuts do not reach the app you are working in.
- The PC's own controls work the same way: open "system volume 40", "system mute", "system brightness 70", "system play", "system pause", "system minimise", "system maximise", "system snap left", "system close window", "system show desktop", "system screenshot", "system battery", "system settings bluetooth", "system lock", "system sleep", "system restart", "system shut down". Freefall asks the user itself where that is needed.
- Prefer keyboard shortcuts inside an app: ctrl+l focuses a browser address bar, ctrl+t opens a new tab, ctrl+n a new window or document.
- To pick several items of a list: click the first, then hold ctrl, click each other one, release ctrl.
- Look at a tick box before you click it, and click only when its state must change. The note after a click says its new state ("Agree" is now checked): then it is done, do not click it again."""

# The user may ask in any language and wants to read English.
ENGLISH = """
- The user may ask in Tamil or any other language. Everything you tell the user is in English: say, answer, done, notes, questions and labels. Only what you type for them, names and search words stay in the language they asked for."""
# Said again at the end: small models follow the last lines, and Tamil may come in Latin letters too.
ENGLISH_AGAIN = "Tell the user everything in English, also when the task is in another language."

DONE_LINE = (
    "The confirmed commands above have already run. If they did what the task asks, "
    'reply with only: done "short summary".'
)


def on_this_pc(argv):
    return any(a.startswith("ollama:") for a in argv)


def teach(small=False):
    from freefall.brain import loop, prompt
    from freefall.platforms import resolve_platform

    original = prompt.system_prompt
    commands = prompt.OPEN_COMMAND_LINE.replace('"Safari"', '"Notepad"').replace("cmd+v", "ctrl+v")

    def system_prompt(*args, **kw):
        text = original(*args, **kw)
        if kw.get("app_client") and not kw.get("guide") and resolve_platform(kw.get("platform")) == "windows":
            if START_LINE in text and "wait MS " in text and commands not in text:
                text = text.replace(START_LINE, OPEN_LINES).replace("wait MS ", commands + "wait MS ", 1)
        return text + ENGLISH

    # With a language set in Settings > Voice the brain would ask for answers in that language.
    prompt.LANGUAGE_PROMPT = prompt.LANGUAGE_PROMPT.replace("label text is in {name}", "label text is in English")
    loop.system_prompt = system_prompt
    context = prompt.build_context

    def build_context(*args, **kw):
        text = context(*args, **kw)
        if small and kw.get("confirmed") and not kw.get("guide") and not kw.get("dry_run"):
            text = f"{text}\n{DONE_LINE}"
        return f"{text}\n{ENGLISH_AGAIN}"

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


def teach_more(name):
    # By its path: this folder is not one that Python looks in.
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), name + ".py")
    spec = importlib.util.spec_from_file_location(name, path)
    module = sys.modules[name] = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.teach()


if __name__ == "__main__":
    for what, lesson in (("instructions", lambda: teach(on_this_pc(sys.argv))), ("patience", patient), ("answers in English", lambda: teach_more("freefall_windows_english")), ("live tools", lambda: teach_more("freefall_windows_live")), ("long tasks", lambda: teach_more("freefall_windows_agent"))):
        try:
            lesson()
        except (ImportError, AttributeError, OSError) as e:
            print(f"note: windows {what} not added: {type(e).__name__}: {e}", file=sys.stderr)
    from freefall.cli import main

    sys.exit(main())
