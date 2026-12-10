"""
Lector de paquetes de texturas (TPK, chunk 0xB3300000) de NFS:MW PC y conversor a PNG.

Dos variantes:
  - comprimida (texturas de cada auto): 0x33310003 = entradas {hash, offset absoluto, tamaño comprimido,
    tamaño, flags, 0}; cada blob (JDLZ/HUFF) contiene los píxeles + TextureInfo (124 bytes) + registro de
    formato (32 bytes) al final.
  - normal (GLOBAL*.BUN): 0x33310004 = TextureInfo[124] y 0x33310005 = formato[32]; píxeles en 0x33320002.

TextureInfo (PC, 124 bytes): +0x0C nombre[24], +0x24 hash, +0x30 offset de imagen, +0x38 tamaño de imagen,
+0x40 tamaño del primer mip, +0x44 ancho u16, +0x46 alto u16, +0x4E número de mips.
Formato (32 bytes): +0x14 FourCC ("DXT1"/"DXT3"/"DXT5") o 0x15 (A8R8G8B8) / 0x32 ...

Uso: python tpk.py <archivo.bin|bun> <carpeta_salida> [regex_nombre]
"""
import os
import re
import struct
import sys
import zlib

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bchunk  # noqa: E402
import ealz  # noqa: E402


class Texture:
    def __init__(self, name, hash_, width, height, fourcc, data):
        self.name = name
        self.hash = hash_
        self.width = width
        self.height = height
        self.fourcc = fourcc
        self.data = data  # solo el mip 0
        self.palette = b""
        # TextureInfo +0x54..0x57: ApplyAlphaSorting, AlphaUsageType (0 nada, 1 punchthru, 2 modulado),
        # AlphaBlendType (0 SRCCOPY, 1 BLEND, 2 ADDATIVE, 3 SUBTRACTIVE, 4 OVERBRIGHT, ...), Flags
        self.alpha_sorting = 0
        self.alpha_usage = 0
        self.alpha_blend = 0
        self.flags = 0

    def __repr__(self):
        return "%s %08X %dx%d %s" % (self.name, self.hash, self.width, self.height, self.fourcc)


def _info(buf, o):
    name = buf[o + 0x0C:o + 0x24].split(b"\0")[0].decode("latin-1")
    h, = struct.unpack_from("<I", buf, o + 0x24)
    img_off, = struct.unpack_from("<I", buf, o + 0x30)
    img_size, = struct.unpack_from("<I", buf, o + 0x38)
    base_size, = struct.unpack_from("<I", buf, o + 0x40)
    w, hh = struct.unpack_from("<HH", buf, o + 0x44)
    return name, h, img_off, img_size, base_size, w, hh


def _alpha(t, buf, o):
    t.alpha_sorting, t.alpha_usage, t.alpha_blend, t.flags = struct.unpack_from("<bbbb", buf, o + 0x54)
    return t


def _palette(buf, o):
    pal_off, = struct.unpack_from("<I", buf, o + 0x34)
    pal_size, = struct.unpack_from("<I", buf, o + 0x3C)
    return pal_off, pal_size


def _fourcc(buf, o):
    raw = buf[o + 0x14:o + 0x18]
    if raw[:3] == b"DXT":
        return raw.decode()
    code, = struct.unpack_from("<I", buf, o + 0x14)
    return {0x15: "ARGB", 0x16: "XRGB", 0x29: "P8"}.get(code, "0x%X" % code)


def _level0_size(w, h, fourcc):
    if fourcc == "DXT1":
        return max(1, (w + 3) // 4) * max(1, (h + 3) // 4) * 8
    if fourcc in ("DXT3", "DXT5"):
        return max(1, (w + 3) // 4) * max(1, (h + 3) // 4) * 16
    if fourcc == "P8":
        return w * h
    return w * h * 4


def read(path):
    buf = open(path, "rb").read()
    chunks = bchunk.parse(buf)
    out = []
    for pack in bchunk.find_all(chunks, 0xB3300000):
        entries = next(pack.find(0x33310003), None)
        if entries:
            for i in range(entries.size // 24):
                h, off, csize, usize, _, _ = struct.unpack_from("<6I", buf, entries.data_offset + i * 24)
                blob = ealz.decompress(buf, off)
                ti = len(blob) - 156
                name, hh, _, _, base, w, ht = _info(blob, ti)
                fcc = _fourcc(blob, ti + 124)
                size = base or _level0_size(w, ht, fcc)
                t = _alpha(Texture(name, hh, w, ht, fcc, blob[:size]), blob, ti)
                if fcc == "P8":
                    # +0x34 es el offset de la paleta en el bloque de datos del TPK (absoluto); en el blob
                    # comprimido la paleta va detrás de los píxeles: offset relativo = paleta − imagen.
                    po, ps = _palette(blob, ti)
                    img_off, = struct.unpack_from("<I", blob, ti + 0x30)
                    if po + ps > len(blob) - 156:
                        po -= img_off
                    t.palette = blob[po:po + ps]
                out.append(t)
            continue

        infos = next(pack.find(0x33310004), None)
        comps = next(pack.find(0x33310005), None)
        data = next(pack.find(0x33320002), None)
        if not (infos and data):
            continue
        # el array de TextureInfo puede empezar alineado
        start = infos.data_offset
        while buf[start:start + 4] == b"\0\0\0\0" and (infos.data_offset + infos.size - start) % 124 != 0:
            start += 4
        n = (infos.data_offset + infos.size - start) // 124
        cstart = comps.data_offset if comps else 0
        if comps:
            while (comps.data_offset + comps.size - cstart) % 32 != 0:
                cstart += 4
        data_base = data.data_offset
        while buf[data_base:data_base + 4] == b"\x11\x11\x11\x11":
            data_base += 4
        for i in range(n):
            name, hh, img_off, img_size, base, w, ht = _info(buf, start + i * 124)
            fcc = _fourcc(buf, cstart + i * 32) if comps else "DXT1"
            size = base or _level0_size(w, ht, fcc)
            t = _alpha(Texture(name, hh, w, ht, fcc, buf[data_base + img_off:data_base + img_off + size]),
                       buf, start + i * 124)
            if fcc == "P8":
                po, ps = _palette(buf, start + i * 124)
                t.palette = buf[data_base + po:data_base + po + ps]
            out.append(t)
    return out


# ------------------------------------------------------------------ decodificación DXT -> RGBA
def _c565(c):
    r = (c >> 11) & 31
    g = (c >> 5) & 63
    b = c & 31
    return (r * 255 + 15) // 31, (g * 255 + 31) // 63, (b * 255 + 15) // 31


def _color_block(blk, o, dxt1):
    c0, c1, idx = struct.unpack_from("<HHI", blk, o)
    p0 = _c565(c0)
    p1 = _c565(c1)
    if c0 > c1 or not dxt1:
        p2 = tuple((2 * a + b) // 3 for a, b in zip(p0, p1)) + (255,)
        p3 = tuple((a + 2 * b) // 3 for a, b in zip(p0, p1)) + (255,)
    else:
        p2 = tuple((a + b) // 2 for a, b in zip(p0, p1)) + (255,)
        p3 = (0, 0, 0, 0)
    pal = (p0 + (255,), p1 + (255,), p2, p3)
    return [pal[(idx >> (2 * i)) & 3] for i in range(16)]


def decode(tex):
    w, h, fcc, d = tex.width, tex.height, tex.fourcc, tex.data
    rgba = bytearray(w * h * 4)
    if fcc == "P8":
        pal = tex.palette
        for i in range(min(w * h, len(d))):
            k = d[i] * 4
            b, g, r, a = pal[k:k + 4] if k + 4 <= len(pal) else (0, 0, 0, 255)
            rgba[i * 4:i * 4 + 4] = bytes((r, g, b, a))
        return rgba
    if fcc in ("ARGB", "XRGB"):
        for i in range(w * h):
            b, g, r, a = d[i * 4:i * 4 + 4]
            rgba[i * 4:i * 4 + 4] = bytes((r, g, b, a if fcc == "ARGB" else 255))
        return rgba
    bw, bh = max(1, (w + 3) // 4), max(1, (h + 3) // 4)
    bsize = 8 if fcc == "DXT1" else 16
    o = 0
    for by in range(bh):
        for bx in range(bw):
            if o + bsize > len(d):
                break
            if fcc == "DXT1":
                px = _color_block(d, o, True)
            else:
                px = _color_block(d, o + 8, False)
                if fcc == "DXT3":
                    alpha = int.from_bytes(d[o:o + 8], "little")
                    px = [p[:3] + ((((alpha >> (4 * i)) & 15) * 17),) for i, p in enumerate(px)]
                else:
                    a0, a1 = d[o], d[o + 1]
                    bits = int.from_bytes(d[o + 2:o + 8], "little")
                    if a0 > a1:
                        apal = [a0, a1] + [((7 - k) * a0 + k * a1) // 7 for k in range(1, 7)]
                    else:
                        apal = [a0, a1] + [((5 - k) * a0 + k * a1) // 5 for k in range(1, 5)] + [0, 255]
                    px = [p[:3] + (apal[(bits >> (3 * i)) & 7],) for i, p in enumerate(px)]
            o += bsize
            for i, p in enumerate(px):
                x = bx * 4 + (i & 3)
                y = by * 4 + (i >> 2)
                if x < w and y < h:
                    j = (y * w + x) * 4
                    rgba[j:j + 4] = bytes(p)
    return rgba


def write_png(path, w, h, rgba, level=6):
    raw = b"".join(b"\0" + bytes(rgba[y * w * 4:(y + 1) * w * 4]) for y in range(h))

    def chunk(t, data):
        c = struct.pack(">I", len(data)) + t + data
        return c + struct.pack(">I", zlib.crc32(t + data) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, level)) + chunk(b"IEND", b"")
    if os.path.isfile(path):
        with open(path, "rb") as f:
            if f.read() == png:
                return  # igual: no reescribir (el editor de s&box puede tenerlo abierto compilándolo)
    # Con el editor abierto, s&box abre cada PNG nuevo para compilarlo y Windows niega escribirlo un momento.
    import time
    for intento in range(40):
        try:
            with open(path, "wb") as f:
                f.write(png)
            return
        except PermissionError:
            if intento == 39:
                raise
            time.sleep(0.25)


def export(tex, folder):
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, tex.name.lower() + ".png")
    write_png(path, tex.width, tex.height, decode(tex))
    return path


if __name__ == "__main__":
    texs = read(sys.argv[1])
    pat = re.compile(sys.argv[3], re.I) if len(sys.argv) > 3 else None
    for t in texs:
        if pat and not pat.search(t.name):
            continue
        print(t)
        if len(sys.argv) > 2 and sys.argv[2] != "-":
            export(t, sys.argv[2])
