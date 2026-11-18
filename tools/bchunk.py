"""
Lector de bChunks (formato contenedor de los .BIN/.BUN de NFS:MW).

Cada chunk: u32 id, u32 tamaño, datos. Si el bit 31 del id está activo es un contenedor
y sus datos son más chunks. Los ids conocidos están en nfsmw-main/symbols/bchunks.txt.

Uso: python bchunk.py <archivo> [profundidad]
"""
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
NAMES = {}
_p = os.path.join(HERE, "..", "nfsmw-main", "symbols", "bchunks.txt")
if os.path.exists(_p):
    for line in open(_p, encoding="latin-1"):
        m = re.match(r"\s*(.+?)\s*=\s*0x([0-9A-Fa-f]+)", line)
        if m:
            NAMES[int(m.group(2), 16)] = m.group(1)


class Chunk:
    __slots__ = ("id", "offset", "size", "data_offset", "children")

    def __init__(self, cid, offset, size):
        self.id = cid
        self.offset = offset
        self.size = size
        self.data_offset = offset + 8
        self.children = []

    @property
    def is_container(self):
        return bool(self.id & 0x80000000)

    @property
    def name(self):
        return NAMES.get(self.id, "?")

    def find(self, cid):
        for c in self.children:
            if c.id == cid:
                yield c
            yield from c.find(cid)


def parse(data, start=0, end=None):
    end = len(data) if end is None else end
    out = []
    o = start
    while o + 8 <= end:
        cid, size = struct.unpack_from("<II", data, o)
        c = Chunk(cid, o, size)
        if c.is_container and size >= 8:
            c.children = parse(data, o + 8, o + 8 + size)
        out.append(c)
        o += 8 + size
    return out


def find_all(chunks, cid):
    for c in chunks:
        if c.id == cid:
            yield c
        yield from find_all(c.children, cid)


def dump(chunks, depth=0, maxdepth=99):
    for c in chunks:
        print("%s%08X %-40s off=%08X size=%d" % ("  " * depth, c.id, c.name, c.offset, c.size))
        if depth < maxdepth:
            dump(c.children, depth + 1, maxdepth)


if __name__ == "__main__":
    d = open(sys.argv[1], "rb").read()
    dump(parse(d), 0, int(sys.argv[2]) if len(sys.argv) > 2 else 99)
