"""
Extractor de la base de atributos (VLT) de NFS: Most Wanted (PC 1.3).

Formato deducido del cargador del decomp:
  nfsmw-main/src/Speed/Indep/Tools/AttribSys/Runtime/Common/AttribLoadAndGo.cpp  (Vault, chunks, fixups)
  nfsmw-main/src/Speed/Indep/Tools/AttribSys/Runtime/Common/AttribPrivate.h      (ClassLoadData, CollectionLoadData)
  nfsmw-main/src/Speed/Indep/Tools/AttribSys/Runtime/AttribSys.h                 (Definition, Array, Node flags)

Uso:
  python vlt_extract.py <attributes.bin> --list-class pvehicle
  python vlt_extract.py <attributes.bin> --car bmwm3gtr --out bmwm3gtr.json
"""
import argparse
import json
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DECOMP = os.path.join(HERE, "..", "nfsmw-main")


# ---------------------------------------------------------------- hashing (AttribHash32.cpp)
def _mix(a, b, c):
    M = 0xFFFFFFFF
    a = (a - b - c) & M; a ^= c >> 13
    b = (b - c - a) & M; b ^= (a << 8) & M
    c = (c - a - b) & M; c ^= b >> 13
    a = (a - b - c) & M; a ^= c >> 12
    b = (b - c - a) & M; b ^= (a << 16) & M
    c = (c - a - b) & M; c ^= b >> 5
    a = (a - b - c) & M; a ^= c >> 3
    b = (b - c - a) & M; b ^= (a << 10) & M
    c = (c - a - b) & M; c ^= b >> 15
    return a, b, c


def hash32(s):
    if not s:
        return 0
    k = s.encode("latin-1")
    length = len(k)
    a = b = 0x9E3779B9
    c = 0xABCDEF00
    i = 0
    n = length
    while n > 11:
        a = (a + struct.unpack_from("<I", k, i)[0]) & 0xFFFFFFFF
        b = (b + struct.unpack_from("<I", k, i + 4)[0]) & 0xFFFFFFFF
        c = (c + struct.unpack_from("<I", k, i + 8)[0]) & 0xFFFFFFFF
        a, b, c = _mix(a, b, c)
        i += 12
        n -= 12
    c = (c + length) & 0xFFFFFFFF
    t = k[i:] + b"\0" * 12
    if n >= 11: c += t[10] << 24
    if n >= 10: c += t[9] << 16
    if n >= 9:  c += t[8] << 8
    if n >= 8:  b += t[7] << 24
    if n >= 7:  b += t[6] << 16
    if n >= 6:  b += t[5] << 8
    if n >= 5:  b += t[4]
    if n >= 4:  a += t[3] << 24
    if n >= 3:  a += t[2] << 16
    if n >= 2:  a += t[1] << 8
    if n >= 1:  a += t[0]
    a &= 0xFFFFFFFF; b &= 0xFFFFFFFF; c &= 0xFFFFFFFF
    return _mix(a, b, c)[2]


class Names:
    """Hash -> nombre, a partir de los símbolos del decomp y de las cadenas del propio vault."""

    def __init__(self):
        self.map = {}
        vlt = os.path.join(DECOMP, "symbols", "vlt.txt")
        if os.path.exists(vlt):
            for line in open(vlt, encoding="latin-1"):
                m = re.match(r"\s*0x([0-9a-fA-F]+)\s*-\s*(\S+)", line)
                if m:
                    self.map[int(m.group(1), 16)] = m.group(2)
        hashes = os.path.join(DECOMP, "symbols", "hashes.txt")
        if os.path.exists(hashes):
            for line in open(hashes, encoding="latin-1"):
                m = re.match(r'\s*"(.*)"\s*=\s*0x([0-9a-fA-F]+)', line)
                if m:
                    self.map.setdefault(int(m.group(2), 16), m.group(1))
        # Nombres de atributos sacados de los headers generados (cubre lo que falte en vlt.txt)
        gen = os.path.join(DECOMP, "src", "Speed", "Indep", "Src", "Generated", "AttribSys", "Classes")
        if os.path.isdir(gen):
            for fn in os.listdir(gen):
                if fn.endswith(".h") and not fn.endswith("_hash.h"):
                    self.add(fn[:-2])
                    for m in re.finditer(r"\b([A-Za-z_][A-Za-z0-9_]*)\(", open(os.path.join(gen, fn), encoding="latin-1").read()):
                        self.add(m.group(1))

    def add(self, s):
        self.map.setdefault(hash32(s), s)

    def __call__(self, h):
        return self.map.get(h, "0x%08x" % h)


# ---------------------------------------------------------------- VPAK / vault
class Vault:
    def __init__(self, path, names):
        self.names = names
        raw = open(path, "rb").read()
        magic, count, strofs, strsize = struct.unpack_from("<4sIII", raw, 0)
        if magic != b"VPAK":
            raise SystemExit("No es un VPAK: %r" % magic)
        # BinPackEntry: name, binSize, vltSize, binOffset, vltOffset
        _, bin_size, vlt_size, bin_ofs, vlt_ofs = struct.unpack_from("<5I", raw, 0x10)
        self.vlt = raw[vlt_ofs:vlt_ofs + vlt_size]
        self.bin = raw[bin_ofs:bin_ofs + bin_size]
        self.blocks = {0: self.vlt, 1: self.bin}
        self._parse_chunks()
        self._parse_pointers()
        self._register_bin_strings()
        self._parse_exports()

    def _parse_chunks(self):
        self.chunks = {}
        o = 0
        while o + 8 <= len(self.vlt):
            t, size = struct.unpack_from("<II", self.vlt, o)
            if size == 0:
                break
            self.chunks[struct.pack(">I", t).decode("latin-1")] = (o, size)
            o += size

    def _parse_pointers(self):
        # PtrN: PtrRef { u32 fixupOffset; u16 type; u16 index; u32 offset/exportId }
        o, size = self.chunks["PtrN"]
        p = o + 8
        base = None
        self.fixups = {}  # (bloque_base, offset) -> (bloque_destino, offset)
        while p + 12 <= o + size:
            fix, ptype, idx, val = struct.unpack_from("<IHHI", self.vlt, p)
            p += 12
            if ptype == 0:
                break
            if ptype == 2:
                base = idx
            elif ptype == 3:
                self.fixups[(base, fix)] = (idx, val)
            elif ptype == 1:
                self.fixups[(base, fix)] = None

    def _register_bin_strings(self):
        # El bloque .bin empieza con un chunk de cadenas ("StrE"); registrar sus hashes ayuda a nombrar claves.
        for s in re.findall(rb"[\x20-\x7e]{2,}", self.bin[:0x10000]):
            self.names.add(s.decode("latin-1"))
        o, size = self.chunks.get("StrN", (0, 0))
        for s in self.vlt[o + 8:o + size].split(b"\0"):
            if s:
                self.names.add(s.decode("latin-1"))

    def ptr(self, block, offset):
        return self.fixups.get((block, offset))

    def _parse_exports(self):
        o, size = self.chunks["ExpN"]
        count = struct.unpack_from("<I", self.vlt, o + 8)[0]
        T_CLASS = hash32("Attrib::ClassLoadData")
        T_COLL = hash32("Attrib::CollectionLoadData")
        self.classes = {}
        self.collections = {}
        # ExportEntry: id, type, nameOffset, dataBytes, dataOffset (alineado a 16 tras la cabecera de 12 bytes)
        start = o + 16 if struct.unpack_from("<I", self.vlt, o + 12)[0] == 0 else o + 12
        for i in range(count):
            eid, etype, _, nbytes, dofs = struct.unpack_from("<5I", self.vlt, start + i * 20)
            if etype == T_CLASS:
                self._parse_class(dofs)
            elif etype == T_COLL:
                self._parse_collection(dofs)

    def _parse_class(self, o):
        key, reserve, ndefs, _defs, layout_size, _, _ = struct.unpack_from("<7I", self.vlt, o)
        target = self.ptr(0, o + 12)
        defs = {}
        if target:
            blk, base = target
            data = self.blocks[blk]
            for i in range(ndefs):
                k, t, off, sz, maxc, flags, align = struct.unpack_from("<IIHHHBB", data, base + i * 16)
                defs[k] = dict(key=k, name=self.names(k), type=self.names(t), offset=off, size=sz,
                               max=maxc, array=bool(flags & 1), layout=bool(flags & 2))
        self.classes[key] = dict(key=key, name=self.names(key), layout_size=layout_size, defs=defs)

    def _parse_collection(self, o):
        key, cls, parent, _, _, nent, ntypes, _layout = struct.unpack_from("<8I", self.vlt, o)
        types = struct.unpack_from("<%dI" % ntypes, self.vlt, o + 32)
        entries = []
        eo = o + 32 + 4 * ntypes
        for i in range(nent):
            k, _data, tidx, nflags, eflags = struct.unpack_from("<IIHBB", self.vlt, eo + i * 12)
            entries.append(dict(key=k, slot=(0, eo + i * 12 + 4), type=types[tidx], flags=nflags))
        self.collections[(cls, key)] = dict(key=key, cls=cls, parent=parent, layout=self.ptr(0, o + 28), entries=entries)

    # ------------------------------------------------------------ lectura de valores
    def read_value(self, typ, blk, off, size):
        data = self.blocks[blk]
        tn = self.names(typ)
        raw = data[off:off + size]
        if tn in ("EA::Reflection::Float",) or (size == 4 and tn.endswith("Float")):
            return struct.unpack_from("<f", data, off)[0]
        if tn == "AxlePair":
            f, r = struct.unpack_from("<ff", data, off)
            return {"front": f, "rear": r}
        if tn in ("UMath::Vector4", "Attrib::Types::Vector4"):
            return list(struct.unpack_from("<4f", data, off))
        if tn in ("UMath::Vector3", "Attrib::Types::Vector3"):
            return list(struct.unpack_from("<3f", data, off))
        if tn in ("UMath::Vector2", "Attrib::Types::Vector2"):
            return list(struct.unpack_from("<2f", data, off))
        if tn in ("EA::Reflection::Int32",):
            return struct.unpack_from("<i", data, off)[0]
        if tn in ("EA::Reflection::UInt32",):
            return struct.unpack_from("<I", data, off)[0]
        if tn in ("EA::Reflection::Bool", "EA::Reflection::UInt8", "EA::Reflection::Int8"):
            return data[off]
        if tn == "Attrib::RefSpec":
            ck, colk = struct.unpack_from("<II", data, off)
            return {"class": self.names(ck), "collection": self.names(colk)}
        if tn == "Attrib::StringKey":
            p = self.ptr(blk, off + 12)
            if p:
                b2, o2 = p
                s = self.blocks[b2][o2:self.blocks[b2].index(b"\0", o2)]
                return s.decode("latin-1")
            return self.names(struct.unpack_from("<I", data, off + 8)[0])
        if tn == "EA::Reflection::Text":
            p = self.ptr(blk, off)
            if p:
                b2, o2 = p
                return self.blocks[b2][o2:self.blocks[b2].index(b"\0", o2)].decode("latin-1")
            return None
        return {"type": tn, "hex": raw.hex()}

    def read_array(self, typ, blk, off, elem_size):
        data = self.blocks[blk]
        alloc, count, size, enc = struct.unpack_from("<4H", data, off)
        pad = 8 if enc & 0x8000 else 0
        base = off + 8 + pad
        esz = size if size else 4
        out = []
        for i in range(count):
            if size == 0:  # array de referencias
                p = self.ptr(blk, base + i * 4)
                out.append(self.read_value(typ, p[0], p[1], elem_size) if p else None)
            else:
                out.append(self.read_value(typ, blk, base + i * esz, esz))
        return out

    def collection_values(self, cls_key, coll_key):
        """Valores propios de una colección (sin herencia)."""
        coll = self.collections[(cls_key, coll_key)]
        cls = self.classes[cls_key]
        vals = {}
        if coll["layout"]:
            lb, lo = coll["layout"]
            for d in cls["defs"].values():
                if not d["layout"]:
                    continue
                t = hash32(d["type"]) if d["type"].startswith("0x") is False else int(d["type"], 16)
                if d["array"]:
                    vals[d["name"]] = self.read_array(t, lb, lo + d["offset"], d["size"])
                else:
                    vals[d["name"]] = self.read_value(t, lb, lo + d["offset"], d["size"])
        for e in coll["entries"]:
            d = cls["defs"].get(e["key"])
            name = self.names(e["key"])
            size = d["size"] if d else 4
            if e["flags"] & 0x20:  # by value: el dato está en el propio slot
                vals[name] = self.read_value(e["type"], 0, e["slot"][1], size)
                continue
            p = self.ptr(*e["slot"])
            if not p:
                continue
            if e["flags"] & 0x02:
                vals[name] = self.read_array(e["type"], p[0], p[1], size)
            else:
                vals[name] = self.read_value(e["type"], p[0], p[1], size)
        return vals

    def resolved(self, cls_key, coll_key):
        """Valores con herencia aplicada (padre primero, hijo sobrescribe)."""
        chain = []
        k = coll_key
        while k:
            c = self.collections.get((cls_key, k))
            if not c:
                break
            chain.append(k)
            k = c["parent"]
        out = {}
        for k in reversed(chain):
            out.update(self.collection_values(cls_key, k))
        out["_inherits"] = [self.names(k) for k in chain]
        return out


PHYSICS_CLASSES = ["chassis", "tires", "brakes", "engine", "transmission", "induction", "nos", "rigidbodyspecs"]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("attributes")
    ap.add_argument("--list-class")
    ap.add_argument("--car")
    ap.add_argument("--out")
    args = ap.parse_args()

    names = Names()
    v = Vault(args.attributes, names)

    if args.list_class:
        ck = hash32(args.list_class)
        for (c, k) in sorted(v.collections, key=lambda x: names(x[1])):
            if c == ck:
                print(names(k))
        return

    if args.car:
        pv = hash32("pvehicle")
        car = v.resolved(pv, hash32(args.car))
        result = {"car": args.car, "pvehicle": car}
        for cname in PHYSICS_CLASSES:
            ck = hash32(cname)
            refs = car.get(cname)
            if refs is None:
                continue
            if isinstance(refs, dict):
                refs = [refs]
            levels = []
            for r in refs:
                if not r or r["collection"].startswith("0x") and int(r["collection"], 16) == 0:
                    levels.append(None)
                    continue
                levels.append(dict(name=r["collection"], values=v.resolved(ck, hash32(r["collection"]))))
            result[cname] = levels
        text = json.dumps(result, indent=2, ensure_ascii=False)
        if args.out:
            with open(args.out, "w", encoding="utf-8") as f:
                f.write(text)
            print("escrito", args.out)
        else:
            print(text)


if __name__ == "__main__":
    main()
