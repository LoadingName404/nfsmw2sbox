"""
Descompresores de EA usados por NFS:MW (Misc/LZCompress.cpp del decomp): JDLZ, HUFF, RAWW y COMP.

Cabecera común (LZHeader, 16 bytes):
  u32 ID, u8 Version, u8 HeaderSize, u16 Flags, u32 UncompressedSize, u32 CompressedSize
"""
import struct

M32 = 0xFFFFFFFF


def header(buf, off=0):
    ident, ver, hsize, flags, usize, csize = struct.unpack_from("<4sBBHII", buf, off)
    return ident, ver, hsize, flags, usize, csize


def decompress(buf, off=0):
    ident = bytes(buf[off:off + 4])
    if ident == b"JDLZ":
        return jdlz(buf, off)
    if ident == b"HUFF":
        return huff_block(buf, off)
    if ident == b"RAWW":
        _, _, _, _, usize, _ = header(buf, off)
        return bytes(buf[off + 16:off + 16 + usize])
    if ident == b"COMP":
        return old_lz(buf, off)
    raise ValueError("formato de compresión desconocido: %r" % ident)


# ------------------------------------------------------------------ JDLZ (JLZDecompress)
def jdlz(buf, off=0):
    ident, ver, _, _, usize, csize = header(buf, off)
    assert ident == b"JDLZ" and ver == 2
    out = bytearray()
    size = csize - 18
    control = buf[off + 16] | 0x100
    runtype = buf[off + 17] | 0x100
    p = off + 18
    while size != 0:
        if control & 1:
            b0, b1 = buf[p], buf[p + 1]
            if runtype & 1:
                run = ((b0 >> 4) << 8 | b1) + 3
                offset = (b0 & 15) + 1
            else:
                offset = ((b0 >> 5) << 8 | b1) + 17
                run = (b0 & 31) + 3
            start = len(out) - offset
            for i in range(run):  # copia solapada byte a byte (ShortMove)
                out.append(out[start + i])
            p += 2
            size -= 2
            runtype >>= 1
        else:
            if len(out) < usize:
                out.append(buf[p])
            p += 1
            size -= 1
        control >>= 1
        if control == 1:
            size -= 1
            control = buf[p] | 0x100
            p += 1
        if runtype == 1:
            size -= 1
            runtype = buf[p] | 0x100
            p += 1
    return bytes(out[:usize])


# ------------------------------------------------------------------ COMP (OldLZDecompress)
def old_lz(buf, off=0):
    ident, _, _, flags, usize, csize = header(buf, off)
    src = off + 16
    end = off + csize
    if flags == 1:
        return bytes(buf[src:end])
    out = bytearray()
    control = 1
    while src < end:
        if control == 1:
            control = 0x10000 | buf[src] | (buf[src + 1] << 8)
            src += 2
        if control & 1:
            lenmt = buf[src]
            back = ((lenmt & 0xF0) << 4) | buf[src + 1]
            src += 2
            start = len(out) - back
            for i in range(3 + (lenmt & 0xF)):
                out.append(out[start + i])
        else:
            out.append(buf[src])
            src += 1
        control >>= 1
    return bytes(out)


# ------------------------------------------------------------------ HUFF (HUFF_decompress)
class _Bits:
    """Registro de bits idéntico a las macros SQgetbits / GET16BITS del original."""

    def __init__(self, data, pos):
        self.d = data
        self.qs = pos
        self.bits = 0
        self.bitsleft = -16
        self.unshifted = 0

    def get16(self):
        d = self.d
        q = self.qs
        b0 = d[q] if q < len(d) else 0
        b1 = d[q + 1] if q + 1 < len(d) else 0
        self.unshifted = ((self.unshifted << 8) | b0) & M32
        self.unshifted = ((self.unshifted << 8) | b1) & M32
        self.qs += 2

    def getbits(self, n):
        v = 0
        if n:
            v = self.bits >> (32 - n)
            self.bits = (self.bits << n) & M32
            self.bitsleft -= n
        if self.bitsleft < 0:
            self.get16()
            self.bits = (self.unshifted << (-self.bitsleft)) & M32
            self.bitsleft += 16
        return v

    def getnum(self):
        if self.bits & 0x80000000:
            return self.getbits(3) - 4
        if self.bits >> 16:
            n = 2
            while True:
                self.bits = (self.bits << 1) & M32
                n += 1
                if self.bits & 0x80000000:
                    break
            self.bits = (self.bits << 1) & M32
            self.bitsleft -= (n - 1)
            self.getbits(0)
        else:
            n = 2
            while True:
                n += 1
                if self.getbits(1):
                    break
        if n > 16:
            v = self.getbits(n - 16)
            v1 = self.getbits(16)
            return ((v1 | (v << 16)) + (1 << n) - 4) & M32
        v = self.getbits(n)
        return (v + (1 << n) - 4) & M32


def huff_block(buf, off=0):
    ident, ver, _, _, usize, _ = header(buf, off)
    assert ident == b"HUFF"
    return huff(buf, off + 16)[:usize]


def huff(data, pos):
    br = _Bits(data, pos)
    br.getbits(0)
    typ = br.getbits(16)
    if typ & 0x8000:
        if typ & 0x100:
            br.getbits(16)
            br.getbits(16)
        typ &= ~0x100
        v = br.getbits(16)
        ulen = br.getbits(16) | (v << 16)
    else:
        if typ & 0x100:
            br.getbits(8)
            br.getbits(16)
        typ &= ~0x100
        v = br.getbits(8)
        ulen = br.getbits(16) | (v << 16)

    clue = br.getbits(8)
    bitnumtbl = [0] * 20
    deltatbl = [0] * 20
    cmptbl = [0] * 20
    numchars = 0
    numbits = 1
    basecmp = 0
    while True:
        basecmp = (basecmp << 1) & M32
        deltatbl[numbits] = (basecmp - numchars) & M32
        bitnum = br.getnum()
        bitnumtbl[numbits] = bitnum
        numchars += bitnum
        basecmp = (basecmp + bitnum) & M32
        cmp = ((basecmp << (16 - numbits)) & 0xFFFF) if bitnum else 0
        cmptbl[numbits] = cmp
        numbits += 1
        if not (bitnum == 0 or cmp):
            break
    cmptbl[numbits - 1] = 0xFFFFFFFF
    mostbits = numbits - 1

    leap = [0] * 256
    codetbl = [0] * 256
    nextchar = 0xFF
    for i in range(numchars):
        leapdelta = br.getnum() + 1
        while True:
            nextchar = (nextchar + 1) & 0xFF
            if not leap[nextchar]:
                leapdelta -= 1
            if not leapdelta:
                break
        leap[nextchar] = 1
        codetbl[i] = nextchar

    quickcode = [0] * 256
    quicklen = [64] * 256
    cluelen = 0
    ci = 0
    qi = 0
    for nb in range(1, mostbits + 1):
        if nb >= 9:
            break
        cnt = bitnumtbl[nb]
        entries = 1 << (8 - nb)
        for _ in range(cnt):
            code = codetbl[ci]
            ci += 1
            ln = nb
            if code == clue:
                cluelen = nb
                ln = 96
            for _ in range(entries):
                quickcode[qi] = code
                quicklen[qi] = ln
                qi += 1

    out = bytearray()
    first = True
    while True:
        # ---- bucle rápido (etiquetas nextloop / do-while del original)
        if not first:
            pass
        first = False
        while True:
            numbits = quicklen[br.bits >> 24]
            br.bitsleft -= numbits
            while br.bitsleft >= 0:
                out.append(quickcode[br.bits >> 24])
                br.bits = (br.bits << numbits) & M32
                numbits = quicklen[br.bits >> 24]
                br.bitsleft -= numbits
            br.bitsleft += 16
            if br.bitsleft >= 0:
                out.append(quickcode[br.bits >> 24])
                br.get16()
                br.bits = (br.unshifted << (16 - br.bitsleft)) & M32
                continue
            break

        # ---- camino lento
        br.bitsleft = br.bitsleft - 16 + numbits
        if numbits != 96:
            cmp = br.bits >> 16
            numbits = 8
            while True:
                numbits += 1
                if not (cmp >= cmptbl[numbits]):
                    break
        else:
            numbits = cluelen

        cmp = br.bits >> (32 - numbits)
        br.bits = (br.bits << numbits) & M32
        br.bitsleft -= numbits
        code = codetbl[(cmp - deltatbl[numbits]) & 0xFF]

        if code != clue and br.bitsleft >= 0:
            out.append(code)
            continue

        if br.bitsleft < 0:
            br.get16()
            br.bits = (br.unshifted << (-br.bitsleft)) & M32
            br.bitsleft += 16

        if code != clue:
            out.append(code)
            continue

        runlen = br.getnum()
        if runlen:
            last = out[-1]
            out.extend(bytes([last]) * runlen)
            continue

        if br.getbits(1):
            break
        out.append(br.getbits(8))

    if typ in (0x32FB, 0xB2FB):
        acc = 0
        for i in range(min(ulen, len(out))):
            acc = (acc + out[i]) & 0xFF
            out[i] = acc
    elif typ in (0x34FB, 0xB4FB):
        acc = 0
        nxt = 0
        for i in range(min(ulen, len(out))):
            acc = (acc + out[i]) & 0xFF
            nxt = (nxt + acc) & 0xFF
            out[i] = nxt
    return bytes(out[:ulen])
