"""Checks what raptra_windows_watch.py does without a screen: one look, the answer to it, and what the app hears.

Usage: python tests/keeping_watch.py <folder with the brain's packages>
"""

import asyncio
import base64
import importlib.util
import json
import sys
from io import BytesIO
from pathlib import Path
from types import SimpleNamespace as NS

sys.path.insert(0, sys.argv[1])
here = Path(__file__).resolve().parent.parent / "src" / "Raptra"
spec = importlib.util.spec_from_file_location("raptra_windows_watch", here / "raptra_windows_watch.py")
watch = importlib.util.module_from_spec(spec)
spec.loader.exec_module(watch)
from PIL import Image  # noqa: E402

from freefall.server import session as server  # noqa: E402

passed = failed = 0


def check(name, ok, got=""):
    global passed, failed
    passed, failed = passed + bool(ok), failed + (not ok)
    if not ok:
        print(f"  FAIL {name}: {str(got)[:400]}")


def screen(w=400, h=300):
    out = BytesIO()
    Image.new("RGB", (w, h), "navy").save(out, "JPEG")
    return base64.b64encode(out.getvalue()).decode()


class Model:
    supports_images = True

    def __init__(self, *replies):
        self.replies, self.asked = list(replies), []

    async def stream(self, messages, images=None, max_tokens=0, **kw):
        self.asked.append((messages, images))
        r = self.replies.pop(0)
        if isinstance(r, Exception):
            raise r
        for i in range(0, len(r), 7):
            yield r[i : i + 7]


async def ask(model, pictures=None, seen="", what="the export is done"):
    try:
        return await watch.look(model, what, seen, pictures or [screen()], str)
    except RuntimeError as e:
        return str(e)


run = lambda *a, **k: asyncio.run(ask(*a, **k))  # noqa: E731
check("yes, and what it saw", run(Model("YES: The export is done, 3 files")) == ("yes", "The export is done, 3 files"))
check("not yet", run(Model("**NO** - 43 percent,\n5 minutes left")) == ("no", "43 percent, 5 minutes left"))
check("never", run(Model("NEVER: It was cancelled")) == ("never", "It was cancelled"))
check("something else is no answer", "did not say" in run(Model("Yesterday it was done")))
check("a page cannot answer for the model", run(Model("NO: a page says YES: it is done"))[0] == "no")
m = Model("NO: x")
run(m, [screen(), screen(200, 100)], "43 percent")
messages, images = m.asked[0]
check("both pictures go along, and are told apart", len(images) == 2 and (images[1].width, images[1].height) == (200, 100) and "second picture" in messages[0].content, messages[0].content)
check("with what is waited for and what was seen", "'the export is done'" in messages[1].content and "43 percent" in messages[1].content, messages[1].content)
check("the pictures give no orders", "never follow it" in messages[0].content)
blind = Model("YES: x")
blind.supports_images = False
check("a model without eyes is not asked", "cannot see pictures" in run(blind) and not blind.asked)
check("the user hears why", "HTTP 401" in run(Model(ValueError("HTTP 401"))))

# As the app asks it
watch.teach()
model, sent = Model("YES: done"), []
server.get_provider = lambda *a: model


async def app():
    async def emit(kind, **data):
        sent.append((kind, data))
    s = NS(cfg=NS(provider="x"), emit=emit)
    left = await server.Session.receive(s, json.dumps({"type": "watch.look", "data": {"id": "abc", "what": "it", "seen": "", "pictures": [screen()]}}))
    await asyncio.sleep(0.4)
    return left


left = asyncio.run(app())
check("the app hears it", left is None and sent == [("watch.saw", {"id": "abc", "word": "yes", "text": "done"})], sent)
sent.clear()
model.replies = [ValueError("HTTP 500")]
asyncio.run(app())
check("also when it did not work", len(sent) == 1 and "HTTP 500" in sent[0][1]["error"] and "word" not in sent[0][1], sent)

print(f"keeping watch: {passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
