"""
Lee constantes (floats/ints) de speed.exe (PC 1.3 sin SecuROM) usando las direcciones de
nfsmw-main/config/SPEED_EXE_1_3/symbols.json.

Uso: python read_pc_consts.py <speed.exe> [regex de nombres]
"""
import json
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SYMBOLS = os.path.join(HERE, "..", "nfsmw-main", "config", "SPEED_EXE_1_3", "symbols.json")


def load_pe(path):
    data = open(path, "rb").read()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    nsec = struct.unpack_from("<H", data, pe + 6)[0]
    optsize = struct.unpack_from("<H", data, pe + 20)[0]
    imagebase = struct.unpack_from("<I", data, pe + 24 + 28)[0]
    sections = []
    so = pe + 24 + optsize
    for i in range(nsec):
        name, vsize, va, rawsize, rawptr = struct.unpack_from("<8sIIII", data, so + i * 40)
        sections.append((name.rstrip(b"\0").decode(), va + imagebase, vsize, rawptr, rawsize))
    return data, sections


def va_to_off(sections, va):
    for name, start, vsize, rawptr, rawsize in sections:
        if start <= va < start + max(vsize, rawsize):
            off = va - start
            if off >= rawsize:
                return None  # .bss
            return rawptr + off
    return None


def main():
    exe = sys.argv[1]
    pattern = re.compile(sys.argv[2] if len(sys.argv) > 2 else r"Tweak|Factor|Scale")
    data, sections = load_pe(exe)
    syms = json.load(open(SYMBOLS, encoding="utf-8"))
    entries = []
    for k, v in syms.items() if isinstance(syms, dict) else []:
        if isinstance(v, list):
            entries += v
    for e in entries:
        name = e.get("name", "")
        addr = e.get("addr")
        if not addr or e.get("is_func") or not pattern.search(name):
            continue
        va = int(addr, 16)
        off = va_to_off(sections, va)
        size = int(e.get("size", "0x4"), 16) if e.get("size") else 4
        if off is None:
            print("%-50s %s  (sin datos en disco: .bss / se calcula en runtime)" % (name, addr))
            continue
        raw = data[off:off + min(size, 64)]
        floats = [struct.unpack_from("<f", raw, i)[0] for i in range(0, len(raw) - 3, 4)]
        ints = [struct.unpack_from("<i", raw, i)[0] for i in range(0, len(raw) - 3, 4)]
        print("%-50s %s size=%-4d f=%s i=%s" % (name, addr, size, [round(f, 6) for f in floats[:8]], ints[:4]))


if __name__ == "__main__":
    main()
