"""Writes a raptra.dll that has every function of the Mac library and does nothing, so that the windows of the Mac app can
be drawn on a PC with Windows (Raptra.Mac.Tests looks <folder>).  Usage: python pretend.py <Lib.cs> <raptra.dll>"""
import re, struct, sys

names = sorted(set(re.findall(r'EntryPoint = "(raptra_\w+)"', open(sys.argv[1], encoding="utf-8").read())))
says = {
    "raptra_displays": '[{"id":1,"bounds":[0,0,1440,900],"work":[0,25,1440,805],"name":"Built-in Display","primary":true}]',
    "raptra_windows": "[]", "raptra_apps": "[]", "raptra_mics": '[{"id":"a","name":"MacBook Pro Microphone"}]',
    "raptra_voices": '[{"id":"a","name":"Samantha","tongue":"en-US"},{"id":"b","name":"Vani","tongue":"ta-IN"}]',
}
RVA, FILE = 0x1000, 0x400
body, at, words = bytearray(), {}, {}
for n, s in says.items():
    words[n] = len(body); body += s.encode() + b"\0"
while len(body) % 16: body += b"\0"
for n in names:
    at[n] = len(body)
    if n in words: body += b"\x48\x8d\x05" + struct.pack("<i", words[n] - (len(body) + 7)) + b"\xc3"  # lea rax, [text]; ret
    else: body += b"\x31\xc0\xc3"  # xor eax, eax; ret
while len(body) % 16: body += b"\0"
main = len(body); body += b"\xb8\x01\x00\x00\x00\xc3"  # DllMain: yes
while len(body) % 16: body += b"\0"
table = len(body); k = len(names)
funcs, texts, order = table + 40, table + 40 + 4 * k, table + 40 + 8 * k
strings = order + 2 * k
blob, where = bytearray(b"raptra.dll\0"), []
for n in names: where.append(strings + len(blob)); blob += n.encode() + b"\0"
body += struct.pack("<IIHHIIIIIII", 0, 0, 0, 0, RVA + strings, 1, k, k, RVA + funcs, RVA + texts, RVA + order)
body += b"".join(struct.pack("<I", RVA + at[n]) for n in names) + b"".join(struct.pack("<I", RVA + w) for w in where) + b"".join(struct.pack("<H", i) for i in range(k)) + blob
size = len(body); raw = (size + 511) // 512 * 512; body += b"\0" * (raw - size); room = (size + 4095) // 4096 * 4096
dirs = struct.pack("<II", RVA + table, size - table) + b"\0" * 120
opt = struct.pack("<HBBIIIII", 0x20B, 14, 0, raw, 0, 0, RVA + main, RVA) + struct.pack("<QIIHHHHHHIIIIHHQQQQII", 0x180000000, 0x1000, 0x200, 6, 0, 0, 0, 6, 0, 0, RVA + room, FILE, 0, 3, 0x100, 0x100000, 0x1000, 0x100000, 0x1000, 0, 16) + dirs
head = b"MZ" + b"\0" * 58 + struct.pack("<I", 64) + b"PE\0\0" + struct.pack("<HHIIIHH", 0x8664, 1, 0, 0, 0, len(opt), 0x2022) + opt + b".text\0\0\0" + struct.pack("<IIIIIIHHI", size, RVA, raw, FILE, 0, 0, 0, 0, 0x60000020)
open(sys.argv[2], "wb").write(head + b"\0" * (FILE - len(head)) + body)
print(len(names), "functions")
