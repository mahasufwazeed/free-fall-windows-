"""Starts the Freefall brain for the Windows app.

The brain is used as it is. Its instructions to the model list the `open "Name"`
command for the Mac app only, and tell a Windows model to press the Windows key,
which cannot reach an app in Background mode. The Windows app has `open` too, so
this adds the same lines the Mac app gets. If the brain ever changes its wording,
nothing is replaced and it runs as usual.

Small models that run on the PC itself (Ollama) often repeat a click that already
worked, which unticks a box or sends twice. They get one more line after each step.
"""

import sys

START_LINE = "- Press win to open Start, ctrl+l for the browser address bar, ctrl+t for a new tab and alt+tab to switch apps."
OPEN_LINES = """- To open an app, a folder or a website, or to switch to an app, write open "Name" (open "Notepad", open "Downloads", open "https://example.com"). Never use the Start menu (win) or alt+tab for that: system-wide shortcuts do not reach the app you are working in.
- Prefer keyboard shortcuts inside an app: ctrl+l focuses a browser address bar, ctrl+t opens a new tab, ctrl+n a new window or document."""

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
        return text

    loop.system_prompt = system_prompt
    if not small:
        return
    context = prompt.build_context

    def build_context(*args, **kw):
        text = context(*args, **kw)
        return f"{text}\n{DONE_LINE}" if kw.get("confirmed") and not kw.get("guide") and not kw.get("dry_run") else text

    loop.build_context = build_context


if __name__ == "__main__":
    try:
        teach(on_this_pc(sys.argv))
    except (ImportError, AttributeError) as e:
        print(f"note: windows instructions not added: {e}", file=sys.stderr)
    from freefall.cli import main

    sys.exit(main())
