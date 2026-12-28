"""Draws Raptra's small signs into a font of their own (src/Raptra.Mac/Assets/signs.ttf), for the Mac: Windows brings such a font along.
Usage: python tools/brand/signs.py. Each sign lies on a field of 24 by 24. "S" is a line of a certain width, "F" a filled shape.
"""
import math, os, re, struct

LINE = 1.9
SIGNS = {
    0xE70F: "S M5 19 L6 15 L16 5 L19 8 L9 18 Z S M14 7 L17 10",                                                  # edit
    0xE711: "S M6 6 L18 18 S M18 6 L6 18",                                                                        # cancel
    0xE713: "S M12 3 L19 7 V17 L12 21 L5 17 V7 Z S M12 8.5 L15.5 12 L12 15.5 L8.5 12 Z",                          # settings
    0xE71A: "F M6 6 H18 V18 H6 Z",                                                                                # stop
    0xE720: "S M9 4 H15 V12 L12 14.5 L9 12 Z S M5.5 11 V13 L9 17.5 H15 L18.5 13 V11 S M12 17.5 V21",              # microphone
    0xE72C: "S M18.5 9 L15.5 5.5 H9 L5 9.5 V14.5 L9 18.5 H15 L19 14.5 S M19 4 V9.3 H13.7",                        # again
    0xE72E: "S M5.5 11 H18.5 V20 H5.5 Z S M8.5 11 V7 L11 4.2 H13 L15.5 7 V11 S M12 14 V17",                       # lock
    0xE73E: "S M4.5 12.5 L10 18 L19.5 6.5",                                                                       # done
    0xE765: "S M3 7 H21 V17.5 H3 Z S M6.5 10.5 H7 S M10 10.5 H10.5 S M13.5 10.5 H14 S M17 10.5 H17.5 S M8 14.2 H16",  # keyboard
    0xE777: "S M12 3.5 L20 8 V16 L12 20.5 L4 16 V8 Z S M12 8 V12.5 S M12 15.7 V16",                               # asks again
    0xE77B: "S M12 4 L15.5 7.5 L12 11 L8.5 7.5 Z S M5 20 V17 L8.5 14 H15.5 L19 17 V20",                           # contact
    0xE7B3: "S M2.5 12 L8 7 H16 L21.5 12 L16 17 H8 Z S M12 9.8 L14.2 12 L12 14.2 L9.8 12 Z",                      # eye
    0xE7BE: "S M12 5 L21.5 9.5 L12 14 L2.5 9.5 Z S M6.5 11.8 V16 L12 19 L17.5 16 V11.8",                          # guide
    0xE8A5: "S M6 3.5 H14 L18 7.5 V20.5 H6 Z S M9 11 H15 S M9 14.8 H15",                                          # document
    0xE8A7: "S M11 5 H5 V19 H19 V13 S M14 4.5 H19.5 V10 S M19 5 L11.5 12.5",                                      # one window
    0xE8BB: "S M5 5 L19 19 S M19 5 L5 19",                                                                        # close
    0xE8EA: "S M7 3 H17 V21 H7 Z S M10.8 17.8 H13.2",                                                             # phone
    0xE8F1: "S M4.5 5 V19 S M9 5 V19 S M13 5.5 L18.5 18.7",                                                       # memory
    0xE8FD: "S M9 6.5 H20 S M9 12 H20 S M9 17.5 H20 S M4 6.5 H5 S M4 12 H5 S M4 17.5 H5",                         # list
    0xE921: "S M5 12 H19",                                                                                        # minimise
    0xE922: "S M5 5 H19 V19 H5 Z",                                                                                # maximise
    0xE923: "S M4.5 8.5 H15.5 V19.5 H4.5 Z S M8.5 8 V4.5 H19.5 V15.5 H16",                                        # restore
    0xE945: "F M14 2.5 L5 13.5 H11 L9.5 21.5 L19 10 H12.8 Z",                                                     # strike
    0xE946: "S M12 3 L21 12 L12 21 L3 12 Z S M12 11.5 V15.8 S M12 8 V8.3",                                        # info
    0xE962: "S M8 3.5 H16 L18 6 V16 L15 20.5 H9 L6 16 V6 Z S M12 7 V10.5",                                        # mouse
    0xE99A: "S M5 8 H19 V18 L16 20.5 H8 L5 18 Z S M12 8 V4 S M9 12.5 V13.5 S M15 12.5 V13.5 S M9.5 17 H14.5",     # model
    0xEA18: "S M12 3 L19.5 6 V12.5 L12 21 L4.5 12.5 V6 Z",                                                        # shield
    0xED1A: "S M2.5 12 L8 7 H16 L21.5 12 L16 17 H8 Z S M5 19.5 L19 4.5",                                          # hidden
}
EM, K = 1200, 50  # units, and units for each step of the field


def strokes(d):
    """The corner points of each line in a path of M, L, H, V and Z."""
    out, cur, x, y = [], [], 0.0, 0.0
    for c, nums in re.findall(r"([MLHVZ])([^MLHVZ]*)", d):
        n = [float(v) for v in re.findall(r"-?\d+\.?\d*", nums)]
        if c == "Z":
            out.append((cur, True)); cur = []; continue
        if c == "M":
            if cur: out.append((cur, False))
            (x, y), cur = n, []
        elif c == "L": x, y = n
        elif c == "H": x = n[0]
        else: y = n[0]
        cur.append((x, y))
    if cur: out.append((cur, False))
    return out


def clockwise(p):
    return p if sum((b[0] - a[0]) * (b[1] + a[1]) for a, b in zip(p, p[1:] + p[:1])) > 0 else p[::-1]


def outline(points, closed, w):
    """A line as rectangles with a small eight-sided joint where they meet; they may lie over each other."""
    parts, pairs = [], list(zip(points, points[1:])) + ([(points[-1], points[0])] if closed else [])
    for (ax, ay), (bx, by) in pairs:
        n = math.hypot(bx - ax, by - ay) or 1
        dx, dy = (bx - ax) / n * w / 2, (by - ay) / n * w / 2
        parts.append([(ax - dy, ay + dx), (bx - dy, by + dx), (bx + dy, by - dx), (ax + dy, ay - dx)])
    r = w / 2 / math.cos(math.pi / 8)
    parts += [[(x + r * math.cos(math.pi / 8 + i * math.pi / 4), y + r * math.sin(math.pi / 8 + i * math.pi / 4)) for i in range(8)] for x, y in points]
    return parts


def glyph(sign):
    contours = []
    for kind, d in re.findall(r"([SF]) ([^SF]+)", sign):
        for points, closed in strokes(d):
            for c in [points] if kind == "F" else outline(points, closed, LINE):
                contours.append(clockwise([(round(x * K), round((24 - y) * K) - 200) for x, y in c]))
    pts = [p for c in contours for p in c]
    xs, ys = [p[0] for p in pts], [p[1] for p in pts]
    o = struct.pack(">hhhhh", len(contours), min(xs), min(ys), max(xs), max(ys))
    end = -1
    for c in contours: end += len(c); o += struct.pack(">H", end)
    o += struct.pack(">H", 0) + bytes([1 | (0x40 if i == 0 else 0) for i in range(len(pts))])
    for axis in (xs, ys): o += b"".join(struct.pack(">h", b - a) for a, b in zip([0] + axis, axis))
    return o + b"\0" * (-len(o) % 4), len(pts), len(contours), (min(xs), min(ys), max(xs), max(ys))


def names(family):
    entries = {1: family, 2: "Regular", 3: family + " 1", 4: family, 5: "Version 1.0", 6: family.replace(" ", "")}
    rec, text = b"", b""
    for i, s in sorted(entries.items()):
        b = s.encode("utf-16-be"); rec += struct.pack(">HHHHHH", 3, 1, 0x409, i, len(b), len(text)); text += b
    return struct.pack(">HHH", 0, len(entries), 6 + len(rec)) + rec + text


def font():
    codes = sorted(SIGNS)
    made = [glyph(SIGNS[c]) for c in codes]
    glyf = b"".join(g[0] for g in made)
    loca, at = [0, 0], 0  # the first glyph is the empty one for "unknown"
    for g in made: at += len(g[0]); loca.append(at)
    n = len(codes) + 1
    box = [f(g[3][i] for g in made) for i, f in enumerate((min, min, max, max))]
    # cmap format 4, one piece for each code
    ends, m = codes + [0xFFFF], len(codes) + 1
    s = 1
    while s * 2 <= m: s *= 2
    sub = struct.pack(">HHHH", m * 2, s * 2, s.bit_length() - 1, (m - s) * 2) + b"".join(struct.pack(">H", c) for c in ends) + b"\0\0" + b"".join(struct.pack(">H", c) for c in ends)
    sub += b"".join(struct.pack(">H", (i + 1 - c) & 0xFFFF) for i, c in enumerate(codes)) + struct.pack(">H", 1) + b"\0\0" * m
    cmap = struct.pack(">HHHHI", 0, 1, 3, 1, 12) + struct.pack(">HHH", 4, len(sub) + 6, 0) + sub
    up, down = 1000, 200
    t = {
        b"OS/2": struct.pack(">HhHHHhhhhhhhhhhh", 4, EM, 400, 5, 0, 600, 600, 0, 75, 600, 600, 0, 350, 60, 300, 0) + b"\0" * 10 + struct.pack(">IIII", 0, 1 << 28, 0, 0) + b"RAPT"
            + struct.pack(">HHHhhhHHIIhhHHH", 0x40, codes[0], codes[-1], up, -down, 0, up, down, 1, 0, 500, 700, 0, 32, 1),
        b"cmap": cmap, b"glyf": glyf,
        b"head": struct.pack(">IIIIHHqqhhhhHHhhh", 0x10000, 0x10000, 0, 0x5F0F3CF5, 0xB, EM, 0, 0, *box, 0, 8, 2, 1, 0),
        b"hhea": struct.pack(">IhhhHhhhhhhhhhhhH", 0x10000, up, -down, 0, EM, 0, 0, box[2], 1, 0, 0, 0, 0, 0, 0, 0, n),
        b"hmtx": struct.pack(">Hh", EM, 0) + b"".join(struct.pack(">Hh", EM, g[3][0]) for g in made),
        b"loca": b"".join(struct.pack(">I", v) for v in loca),
        b"maxp": struct.pack(">IHHHHHHHHHHHHHH", 0x10000, n, max(g[1] for g in made), max(g[2] for g in made), 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0),
        b"name": names("Raptra Signs"), b"post": struct.pack(">IIhhIIIII", 0x30000, 0, -100, 50, 0, 0, 0, 0, 0),
    }
    total = lambda b: sum(struct.unpack(f">{len(b) // 4}I", b)) & 0xFFFFFFFF
    k = 1
    while k * 2 <= len(t): k *= 2
    head = struct.pack(">IHHHH", 0x10000, len(t), k * 16, k.bit_length() - 1, len(t) * 16 - k * 16)
    at, body = 12 + 16 * len(t), b""
    for tag, d in sorted(t.items()):
        padded = d + b"\0" * (-len(d) % 4)
        head += tag + struct.pack(">III", total(padded), at + len(body), len(d)); body += padded
    whole = bytearray(head + body)
    where = at + body.index(t[b"head"]) + 8
    whole[where:where + 4] = struct.pack(">I", (0xB1B0AFBA - total(bytes(whole))) & 0xFFFFFFFF)
    return bytes(whole)


to = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Raptra.Mac", "Assets", "signs.ttf")
open(to, "wb").write(font())
print(len(SIGNS), "signs,", os.path.getsize(to), "bytes")
