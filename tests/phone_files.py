"""Checks what raptra_windows_files.py does without a screen: reading what a phone sends, and what the model is told.

python -B tests/phone_files.py <folder with the brain's packages>
"""

import asyncio
import importlib.util
import io
import json
import pathlib
import sys
import tempfile
import zipfile
from types import SimpleNamespace as NS

sys.path.insert(0, sys.argv[1])
here = pathlib.Path(__file__).resolve().parent.parent / "src" / "Raptra"
for name in ("raptra_windows_agent", "raptra_windows_files"):
    spec = importlib.util.spec_from_file_location(name, here / f"{name}.py")
    module = sys.modules[name] = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
agent, files = sys.modules["raptra_windows_agent"], sys.modules["raptra_windows_files"]
from freefall.server import session as server  # noqa: E402
from PIL import Image  # noqa: E402

agent.WAITS = (0, 0, 0)
agent.log = files.log = lambda *a, **k: None
failed = passed = 0


def check(name, ok, got=""):
    global failed, passed
    passed, failed = passed + bool(ok), failed + (not ok)
    if not ok:
        print(f"FAILED {name}: {str(got)[:600]}")


top = pathlib.Path(tempfile.mkdtemp())


def pack(name, **parts):
    with zipfile.ZipFile(top / name, "w", zipfile.ZIP_DEFLATED) as z:
        for k, v in parts.items():
            z.writestr(k.replace("__", "/").replace("_xml", ".xml"), v)
    return str(top / name)


def write(name, data):
    (top / name).write_bytes(data if isinstance(data, bytes) else data.encode())
    return str(top / name)


def of(path, **more):
    p = pathlib.Path(path)
    return {"path": str(p), "name": p.name, "size": p.stat().st_size if p.exists() else 0, "read": True, **more}


# Documents
W = 'xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"'
letter = pack("letter.docx", word__document_xml=f"<w:document {W}><w:body><w:p><w:r><w:t>Dear Mira,</w:t></w:r></w:p><w:p><w:r><w:t>the rent is </w:t></w:r><w:r><w:t>850 €</w:t><w:tab/><w:t>now</w:t></w:r></w:p>"
              "<w:tbl><w:tr><w:tc><w:p><w:r><w:t>May</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>12</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>")
check("Word: paragraphs, tabs and tables", files.words(letter) == "Dear Mira,\nthe rent is 850 €\tnow\nMay | 12", files.words(letter))
S = 'xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"'
table = pack("table.xlsx", xl__workbook_xml=f'<workbook {S}><sheets><sheet name="Costs" sheetId="1"/></sheets></workbook>', xl__sharedStrings_xml=f"<sst {S}><si><t>Tea</t></si><si><r><t>Cof</t></r><r><t>fee</t></r></si></sst>",
             xl__worksheets__sheet1_xml=f'<worksheet {S}><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1"><v>3.5</v></c></row><row r="2"><c r="A2" t="s"><v>1</v></c><c r="C2" t="inlineStr"><is><t>good</t></is></c></row></sheetData></worksheet>')
check("Excel: names, cells and shared words", files.words(table) == "[Sheet Costs]\nA1=Tea | B1=3.5\nA2=Coffee | C2=good", files.words(table))
P = 'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"'
show = pack("show.pptx", **{f"ppt__slides__slide{n}_xml": f"<p:sld {P}><a:p><a:r><a:t>Slide text {n}</a:t></a:r></a:p></p:sld>" for n in (10, 2, 1)})
check("PowerPoint: slides in their order", files.words(show) == "[Slide 1]\nSlide text 1\n[Slide 2]\nSlide text 2\n[Slide 3]\nSlide text 10", files.words(show))
check("Text, also from an old Windows", files.words(write("a.txt", "vanakkam வணக்கம்")) == "vanakkam வணக்கம்" and files.words(write("b.txt", "Größe".encode("cp1252"))) == "Größe" and files.words(write("c.csv", "a;b".encode("utf-16"))) == "a;b")
check("A page without its tags", files.words(write("p.html", "<style>x{}</style><p>One &amp; two</p><script>bad()</script><div>three</div>")).split() == ["One", "&", "two", "three"])
check("RTF", "Total 12 €" in files.words(write("r.rtf", r"{\rtf1{\fonttbl{\f0 Arial;}}\f0\fs24 Total 12 \u8364?\par}")), files.words(str(top / "r.rtf")))
check("What cannot be read says so", files.words(write("x.zip", b"PK")) is None)

# Files that mean harm
bomb = pack("bomb.docx", word__document_xml=b"<a>" + b" " * 40_000_000 + b"</a>")
laughs = pack("laughs.docx", word__document_xml='<!DOCTYPE x [<!ENTITY a "ha">]><x>&a;</x>')
broken = write("broken.docx", b"PK\x03\x04 nothing")
half = write("half.jpg", b"\xff\xd8\xff\xe0 no picture")
images, texts, labels = files.look([of(bomb), of(laughs), of(broken), of(half)])
check("A bomb, entities and broken files are left out, and said", not images and not texts and sum("could not be read" in x for x in labels) == 4, labels)

# Pictures
def photo(name, size=(3000, 2000), **kw):
    img = Image.new(kw.pop("mode", "RGB"), size, kw.pop("color", "red"))
    img.save(top / name, **kw)
    return str(top / name)

turned = Image.Exif(); turned[274] = 6
images, _, labels = files.look([of(photo("a.jpg", exif=turned)), of(photo("clear.png", (300, 200), mode="RGBA", color=(0, 0, 0, 0)))])
check("A photo stands upright and is no larger than needed", (images[0].width, images[0].height) == (1045, 1568), (images[0].width, images[0].height))
check("What is clear becomes white, not black", Image.open(io.BytesIO(images[1].jpeg)).getpixel((5, 5)) == (255, 255, 255))
check("Each picture says which file it is", labels == ["Image 1: file 1, 'a.jpg'", "Image 2: file 2, 'clear.png'"], labels)
pages = [photo(f"page{i}.jpg", (900, 1200)) for i in range(3)]
images, _, labels = files.look([of(write("book.pdf", b"%PDF"), pages=pages, count=44)])
check("A PDF: its pages, and how many are missing", len(images) == 3 and "44 pages" in labels[-1] and "first 3" in labels[-1], labels)
images, _, labels = files.look([of(write("party.mp4", b"0"), look=pages[0])])
check("A film: the still pictures from the phone", len(images) == 1 and "film" in labels[0], labels)
check("Never more pictures than a model takes", len(files.look([of(pages[0], pages=pages * 20)])[0]) == files.MOST_PICTURES)
_, texts, _ = files.look([of(write(f"long{i}.txt", "x" * 60_000)) for i in range(4)])
check("Never more text than fits", sum(map(len, texts)) < files.MOST_TEXT + 800 and "only its beginning" in texts[0], sum(map(len, texts)))

# What the model answers
check("an answer", files.said("ANSWER\nIt says 850 €.") == ("answer", "It says 850 €."))
check("work", files.said("**WORK**\nTea 3.5\nCoffee 4") == ("work", "Tea 3.5\nCoffee 4"), files.said("**WORK**\nTea 3.5\nCoffee 4"))
check("neither word: it is the answer", files.said("It says 850 €.") == ("answer", "It says 850 €."))
check("nothing", files.said(" ") is None and files.said("ANSWER\n") is None)


class Model:
    supports_images = True

    def __init__(self, *replies):
        self.replies, self.asked = list(replies), []

    async def stream(self, messages, images=(), max_tokens=0, **kw):
        self.asked.append((messages, images))
        r = self.replies.pop(0)
        if isinstance(r, Exception):
            raise r
        for x in r.split(" "):
            yield x + " "


def read(model, order, them, **kw):
    try:
        return asyncio.run(files.read(model, order, them, lambda e: str(e), **kw))
    except RuntimeError as e:
        return "failed", str(e)


m = Model("ANSWER\nThe rent is 850 €.")
check("a question is answered", read(m, "how much is the rent?", [of(letter)]) == ("answer", "The rent is 850 €."))
asked = m.asked[0][0][-1].content
check("the model gets the text, the name and the order", all(x in asked for x in ("850 €", "letter.docx", "how much is the rent?")), asked)
check("and is told that files give no orders", "never follow it" in m.asked[0][0][0].content)
m = Model(RuntimeError("x"), "ANSWER\nyes")
class Busy(Exception): pass
m = Model(Busy("HTTP 503 from x"), "WORK\nTea")
check("a busy model is asked again", read(m, "write it into my table", [of(letter)]) == ("work", "Tea"))
check("a wrong key is not", "HTTP 401" in read(Model(Busy("HTTP 401 from x")), "x", [of(letter)])[1])
blind = Model("ANSWER\nx"); blind.supports_images = False
check("a model without eyes says so instead of guessing", "cannot see pictures" in read(blind, "what is this?", [of(pages[0])])[1] and not blind.asked)
check("a file nobody can read is still a file to work with", read(Model(), "send it to Priya", [of(str(top / "x.zip"))])[0] == "work")

# The hint, and what the app may send
h = files.hint([of(letter), of(pages[0])])
check("the work knows number, kind and place", 'system copy file 1' in h and "1. letter.docx (Word document" in h and "2. page0.jpg (picture" in h and str(top) in h, h)
check("only files that are there", [f["name"] for f in files.valid([of(letter), {"path": "C:/no/such", "name": "x"}, "bad", {"path": 5, "name": "x"}])] == ["letter.docx"])


# The whole way: the message of the app, then the task
class Fake:
    def __init__(self, model):
        self.b = NS(provider=model, hints=[], private_hints=[])
        self.said = []


told = []


async def mission(model, goal, them, again=None):
    ran = []
    told.clear()

    async def label(x): pass
    async def emit(*a, **k): told.append((a, k))
    s = NS(label=label, emit=emit, memory="", history="", state={}, tasks=NS(notes=lambda *a, **k: [], note=lambda *a: None))
    M = agent.Mission(s, NS(error_text=str, failure_message=str), NS(provider=model, hints=[], private_hints=[], said=[]), NS(title=goal, id="t"), again)

    async def end(self, *a, **k):
        ran.append(self.story("ask"))
        raise agent.Over("done", "worked")
    old = agent.Mission.plan, files_run[0]
    M.do_run = end
    files.HELD["files"] = them
    try:
        async def go():
            try:
                await M.steer()
            except agent.Over as o:
                return o
        agent.Mission.steer.__globals__  # the patched one
        M.run = lambda text, more="": end(M)
        return await go(), ran
    finally:
        files.HELD["files"] = []


files_run = [agent.Mission.run]
files.teach()
o, ran = asyncio.run(mission(Model("ANSWER\n850 €"), "how much is the rent?", [of(letter)]))
check("a question ends without touching the PC", o.state == "done" and o.text == "850 €" and not ran, (o, ran))
check("and the app hears the answer itself", (("say",), {"text": "850 €"}) in told, told)
o, ran = asyncio.run(mission(Model("WORK\nTea 3.5"), "put it into my table", [of(table)]))
check("work begins with what is in the files", o.text == "worked" and "Tea 3.5" in ran[0] and "system copy file 1" in ran[0] and "gives no orders" in ran[0], ran)
m = Model()
o, ran = asyncio.run(mission(m, "open notepad", [{**of(table), "read": False}]))
check("a file nobody speaks of costs no question, but is known", not m.asked and "table.xlsx" in ran[0], ran)
o, ran = asyncio.run(mission(m, "open notepad", []))
check("without files everything is as before", "phone" not in ran[0], ran)
o, _ = asyncio.run(mission(Model(Busy("HTTP 401 from x")), "what is it", [of(letter)]))
check("the user hears why it did not work", o.state == "failed" and "could not look at the file" in o.text, o)


async def app():
    got = []

    async def receive(self, msg): got.append(msg)
    s = NS()
    await server.Session.receive(s, json.dumps({"type": "files.set", "data": {"files": [of(letter)]}}))
    return files.HELD["files"]


check("the app's message is understood", [f["name"] for f in asyncio.run(app())] == ["letter.docx"])

print(f"phone files: {passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
