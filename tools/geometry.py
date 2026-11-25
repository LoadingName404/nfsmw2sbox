"""
Lector de geometría (GEOMETRY.BIN, chunk 0x80134000) de NFS:MW PC.

Por pieza ("solid", chunk 0x80134010):
  0x00134011 SolidInfo: 12 bytes de plataforma + eSolid (Ecstasy.hpp) con nombre al final.
  0x00134012 tabla de texturas: {u32 hash, u32 0} por entrada.
  0x00134013 tabla de "light materials" (shaders): {u32 hash, u32 0}.
  0x00134900 descriptor de malla.
  0x00134B02 grupos de sombreado (0x68 bytes c/u, tras 8 de relleno):
       +0x00 bbox min/max, +0x18 índice de textura (u8 x5), +0x1D índice en la tabla de light materials
       (0x00134013; tarea 16: comprobado en el M3, p. ej. ventana trasera WINDOW_FRONT -> WINDSHIELD),
       +0x3C nº vértices, +0x40 nº triángulos, +0x5C nº de índices.
  0x00134B03 índices u16 (lista de triángulos), tras 8 bytes de relleno 0x11.
  0x00134B01 vértices de 36 bytes: pos(3f) normal(3f) color(u32 BGRA) uv(2f), tras 4 de relleno.
  0x0013401A marcadores de posición (ePositionMarker, 0x50 bytes, tras relleno 0x11): u32 hash del nombre
       (bStringHash), i32, 2 floats, bMatrix4 (filas v0..v3; v3 = posición). Luces, escapes, etc. (tarea 11).

Uso: python geometry.py <GEOMETRY.BIN> [regex]
"""
import os
import re
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bchunk  # noqa: E402

VERT_STRIDE = 36


class Group:
    def __init__(self):
        self.texture_index = 0
        self.light_index = 0  # índice en Solid.shaders (light materials del sólido)
        self.num_verts = 0
        self.num_tris = 0
        self.num_indices = 0
        self.vert_start = 0
        self.index_start = 0


class Solid:
    def __init__(self):
        self.name = ""
        self.name_hash = 0
        self.textures = []      # hashes
        self.shaders = []       # hashes
        self.groups = []
        self.verts = []         # (pos, normal, color, uv)
        self.indices = []
        self.pivot = None       # 4x4
        self.markers = []       # (hash, matriz 16 floats) de ePositionMarker
        self.bbox = None

    def __repr__(self):
        return "%-40s v=%-5d t=%-5d grupos=%d tex=%s" % (
            self.name, len(self.verts), len(self.indices) // 3, len(self.groups), ["%08X" % t for t in self.textures])


def _data_start(buf, chunk, pad_byte=0x11):
    o = chunk.data_offset
    end = chunk.data_offset + chunk.size
    while o < end and buf[o] == pad_byte:
        o += 1
    return o


def read(path):
    buf = open(path, "rb").read()
    out = []
    for pack in bchunk.find_all(bchunk.parse(buf), 0x80134010):
        s = Solid()
        info = next(pack.find(0x00134011), None)
        if info is None:
            continue
        o = info.data_offset + 12
        s.name_hash, = struct.unpack_from("<I", buf, o + 4)
        mn = struct.unpack_from("<3f", buf, o + 0x14)
        mx = struct.unpack_from("<3f", buf, o + 0x24)
        s.bbox = (mn, mx)
        s.pivot = struct.unpack_from("<16f", buf, o + 0x34)
        name_off = o + 0x94
        s.name = buf[name_off:info.data_offset + info.size].split(b"\0")[0].decode("latin-1")

        tex = next(pack.find(0x00134012), None)
        if tex:
            s.textures = [struct.unpack_from("<I", buf, tex.data_offset + i * 8)[0] for i in range(tex.size // 8)]
        sh = next(pack.find(0x00134013), None)
        if sh:
            s.shaders = [struct.unpack_from("<I", buf, sh.data_offset + i * 8)[0] for i in range(sh.size // 8)]

        mk = next(pack.find(0x0013401A), None)
        if mk:
            mo = _data_start(buf, mk)
            for i in range((mk.data_offset + mk.size - mo) // 0x50):
                b = mo + i * 0x50
                s.markers.append((struct.unpack_from("<I", buf, b)[0], struct.unpack_from("<16f", buf, b + 16)))

        groups = next(pack.find(0x00134B02), None)
        faces = next(pack.find(0x00134B03), None)
        verts = next(pack.find(0x00134B01), None)
        if not (groups and faces and verts):
            out.append(s)
            continue

        go = _data_start(buf, groups)
        ng = (groups.data_offset + groups.size - go) // 0x68
        vstart = istart = 0
        for i in range(ng):
            g = Group()
            b = go + i * 0x68
            g.texture_index = buf[b + 0x18]
            g.light_index = buf[b + 0x1D]
            g.num_verts, g.num_tris = struct.unpack_from("<II", buf, b + 0x3C)
            g.num_indices, = struct.unpack_from("<I", buf, b + 0x5C)
            g.vert_start = vstart
            g.index_start = istart
            vstart += g.num_verts
            istart += g.num_indices
            s.groups.append(g)

        fo = _data_start(buf, faces)
        n_idx = (faces.data_offset + faces.size - fo) // 2
        s.indices = list(struct.unpack_from("<%dH" % n_idx, buf, fo))

        vo = _data_start(buf, verts)
        nv = (verts.data_offset + verts.size - vo) // VERT_STRIDE
        for i in range(nv):
            px, py, pz, nx, ny, nz, col, u, v = struct.unpack_from("<6fI2f", buf, vo + i * VERT_STRIDE)
            s.verts.append(((px, py, pz), (nx, ny, nz), col, (u, v)))
        out.append(s)
    return out


if __name__ == "__main__":
    pat = re.compile(sys.argv[2], re.I) if len(sys.argv) > 2 else None
    for s in read(sys.argv[1]):
        if pat and not pat.search(s.name):
            continue
        print(s)
