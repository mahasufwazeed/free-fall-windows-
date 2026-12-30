# Only for one look on GitHub's machine: which step makes the recogniser hear "do it now" worse?
import base64, os, subprocess, sys, threading, time
exe, folder, steady = sys.argv[1], sys.argv[2], sys.argv[3]
def talk(lines, wait):
    p = subprocess.Popen([exe], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="ascii")
    out = []
    t = threading.Thread(target=lambda: [out.append(l.strip()[:170]) for l in p.stdout], daemon=True); t.start()
    base = time.time()
    for n, l in enumerate(lines):
        p.stdin.write(l + "\n"); p.stdin.flush()
        if l.startswith("apcm"):
            d = base + n * 0.04 - time.time()
            if d > 0: time.sleep(d)
    end = time.time() + wait
    while time.time() < end and not any('"heard"' in o or '"called"' in o for o in out): time.sleep(.05)
    time.sleep(.3); p.stdin.close(); p.wait(10)
    return [o for o in out if "answers on" not in o]
def pcm(name): return open(os.path.join(folder, name + ".pcm"), "rb").read()
def yes(what):
    data = bytes(28800) + pcm("do_it_now") + bytes(48000); c = 1920
    print(f"{what:34}", " ; ".join(talk(["answer on"] + ["apcm " + base64.b64encode(data[i:i+c].ljust(c, b'\0')).decode() for i in range(0, len(data), c)], 1.5)), flush=True)
def sentence(name): print("   wrote down:", " ; ".join(talk(["listen en-US " + base64.b64encode(pcm(name)).decode()], 20)), flush=True)
print("protection in the second place:", steady)
yes("fresh 1"); yes("fresh 2")
sentence("long"); yes("after one sentence")
sentence("click_save"); sentence("elephant"); yes("after three sentences"); yes("again")
for _ in range(3): sentence("long")
yes("after six sentences")
