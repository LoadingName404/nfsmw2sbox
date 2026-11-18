"""
Extrae las muestras de los bancos AEMS (.abk) de NFS:MW PC a WAV.

.abk = ModuleBank (aemsdef.h): código x86 de los "módulos" AEMS + un banco de muestras "BNKl" en
sfxbankoffset (+0x20). Cada muestra tiene una cabecera "PT" de etiquetas (EA SCHl):
  0x80 versión, 0x82 canales, 0x83 códec, 0x84 frecuencia, 0x85 nº de muestras, 0x86 inicio de loop,
  0x87 fin de loop, 0x88 offset de datos, 0xFF fin.
Códec por defecto en PC: EA-XA v2 (bloques de 15 bytes = 28 muestras; 0xEE = bloque sin comprimir).

Uso: python abk.py <archivo.abk> <carpeta_salida>
"""
import os
import struct
import sys
import wave

XA_COEF = [(0, 0), (240, 0), (460, -208), (392, -220)]


def read_tags(buf, o):
    tags = {}
    end = len(buf)
    while o < end:
        t = buf[o]
        o += 1
        if t == 0xFF:
            break
        if t in (0xFC, 0xFD, 0xFE):
            continue
        n = buf[o]
        o += 1
        val = int.from_bytes(buf[o:o + n], "big") if n else 0
        o += n
        tags.setdefault(t, val)
    return tags


def decode_xa_v2(buf, o, nsamples, channels=1):
    out = []
    h1 = h2 = 0
    while len(out) < nsamples and o < len(buf):
        info = buf[o]
        if info == 0xEE:
            h1, h2 = struct.unpack_from(">hh", buf, o + 1)
            for i in range(28):
                out.append(struct.unpack_from(">h", buf, o + 5 + i * 2)[0])
            o += 61
            h1 = out[-1]
            h2 = out[-2]
            continue
        c1, c2 = XA_COEF[(info >> 4) & 3]
        shift = (info & 0x0F) + 8
        for i in range(28):
            b = buf[o + 1 + i // 2]
            nib = (b >> 4) if i % 2 == 0 else (b & 0xF)
            if nib >= 8:
                nib -= 16
            s = (((nib << 28) >> shift) + c1 * h1 + c2 * h2 + 128) >> 8
            s = max(-32768, min(32767, s))
            out.append(s)
            h2, h1 = h1, s
        o += 15
    return out[:nsamples]


def patches(path):
    data = open(path, "rb").read()
    if data[:4] != b"ABKC":
        raise SystemExit("no es un .abk")
    sfx_off, = struct.unpack_from("<I", data, 0x20)
    if data[sfx_off:sfx_off + 4] != b"BNKl":
        return []
    b = sfx_off
    out = []
    o = b + 0x18
    while True:
        rel, = struct.unpack_from("<I", data, o)
        pt = o + rel
        if rel == 0 or data[pt:pt + 4] != b"PT\0\0":
            break
        tags = read_tags(data, pt + 4)
        out.append((pt, tags))
        o += 4
    res = []
    for i, (pt, tags) in enumerate(out):
        rate = tags.get(0x84, 22050)
        n = tags.get(0x85, 0)
        start = tags.get(0x88, 0)
        loop_start = tags.get(0x86)
        loop_end = tags.get(0x87)
        codec = tags.get(0x83, 7)
        res.append(dict(index=i, rate=rate, samples=n, data=b + start, codec=codec, loop=(loop_start, loop_end), tags=tags, buf=data))
    return res


def write_wav(path, rate, samples):
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(struct.pack("<%dh" % len(samples), *samples))


if __name__ == "__main__":
    src, dst = sys.argv[1], sys.argv[2]
    os.makedirs(dst, exist_ok=True)
    base = os.path.splitext(os.path.basename(src))[0].lower()
    for p in patches(src):
        pcm = decode_xa_v2(p["buf"], p["data"], p["samples"])
        rms = (sum(s * s for s in pcm) / max(1, len(pcm))) ** 0.5
        name = "%s_%02d.wav" % (base, p["index"])
        write_wav(os.path.join(dst, name), p["rate"], pcm)
        print(name, "rate", p["rate"], "muestras", p["samples"], "seg %.2f" % (p["samples"] / p["rate"]), "loop", p["loop"],
              "codec", p["codec"], "rms %.0f" % rms, {hex(k): v for k, v in p["tags"].items()})
