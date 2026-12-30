# Only for one look on GitHub's machine: does the first session of a fresh Windows change what the next ones hear?
import base64, os, subprocess, sys, threading, time
exe, folder, how = sys.argv[1], sys.argv[2], sys.argv[3]
b = lambda s: base64.b64encode(s.encode()).decode()
WORDS = "\n".join(["phrase\t" + p for p in ("volume up", "volume down", "mute", "press enter", "maximise this window", "restore this window", "shut down the computer", "lock the computer", "scroll down", "scroll up", "go back", "select all", "copy", "paste", "undo")] + ["ends\tdo it now", "opener\topen", "opener\tstart", "level\tset the volume to", "page\tsound", "page\tdisplay"] + ["name\t" + n for n in ("notepad", "calculator", "paint", "edge", "settings", "word", "excel", "chrome", "youtube", "gmail")])
SCREEN = "\n".join(["save", "delete account", "agree", "name", "city", "line up", "page down", "line down"] + [f"item {i}" for i in range(1, 24)])
import array, random
random.seed(7)
def pcm(name): return open(os.path.join(folder, name.replace(" ", "_") + ".pcm"), "rb").read()
def room(data): # a real microphone is never perfectly silent
    if how != "with a room": return data
    a = array.array("h", data[:len(data) // 2 * 2]); return array.array("h", [max(-32768, min(32767, x + int(random.gauss(0, 45)))) for x in a]).tobytes()
class Helper:
    def __init__(self):
        self.p = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="ascii"); self.out = []
        threading.Thread(target=lambda: [self.out.append(l.strip()) for l in self.p.stdout], daemon=True).start()
        self.say("words " + b(WORDS)); self.till('"ready"', 30)
    def say(self, l): self.p.stdin.write(l + "\n"); self.p.stdin.flush()
    def till(self, what, wait):
        end = time.time() + wait
        while time.time() < end and not any(what in o for o in self.out): time.sleep(.03)
    def feed(self, how, data, c=1920):
        base = time.time()
        for n, i in enumerate(range(0, len(data), c)):
            self.say(how + " " + base64.b64encode(data[i:i + c].ljust(c, b"\0")).decode()); d = base + (n + 1) * .04 - time.time()
            if d > 0: time.sleep(d)
    def held(self, name):
        del self.out[:]; self.say("begin"); self.say("screen " + b(SCREEN)); self.feed("pcm", room(bytes(9600) + pcm(name) + bytes(9600))); self.say("end"); self.till("TRACE ear", 5); time.sleep(.3)
        return " | ".join(o.split("TRACE ear: ")[1].split('"')[0] for o in self.out if "TRACE ear: " in o)
    def answer(self, name):
        del self.out[:]; self.say("answer on"); self.feed("apcm", room(bytes(28800) + pcm(name) + bytes(48000))); time.sleep(.8); self.say("answer off")
        return " | ".join(o.split("TRACE caught ")[1].split('"')[0] for o in self.out if "TRACE caught " in o)
    def close(self): self.p.stdin.close(); self.p.wait(20)
def look(what):
    h = Helper(); print(f"{what:22} click save: {h.held('click save')} // press send: {h.held('press send')} // yes: {h.answer('do it now')}", flush=True); h.close()
def profile():
    r = subprocess.run(["reg", "query", r"HKCU\Software\Microsoft\Speech\RecoProfiles", "/s"], capture_output=True, text=True).stdout
    print("   profile:", " ".join(l.split()[-1] for l in r.splitlines() if "Adaptation" in l) or "nothing", flush=True)
print("how:", how); profile()
GOOD = ["click save", "press send", "click delete account", "do it now", "maximise this window", "volume up", "shut down the computer"]
def session(names):
    h = Helper()
    for n in names: print("   ", n + ":", h.held(n), flush=True)
    h.close(); profile()
if how == "clear phrases only": session(GOOD * 2)
else: session(["click save", "press send", "click delete account", "do it now", "click delete account", "no", "maximise this window", "volume up", "shut down the computer", "long", "click save", "press send"])
look("second session")
if how == "learning on":
    for i in range(3): session(GOOD); 
    look("after more of it")
if how == "forgotten":
    r = subprocess.run(["reg", "query", r"HKCU\Software\Microsoft\Speech\RecoProfiles", "/s"], capture_output=True, text=True).stdout
    print("\n".join(l[:200] for l in r.splitlines() if l.strip())[:3500])
    print(subprocess.run(["reg", "delete", r"HKCU\Software\Microsoft\Speech\RecoProfiles", "/f"], capture_output=True, text=True).stdout)
    look("profile deleted"); look("and once more")
