"""
Lector de paquetes FEng (.fng) de NFS:MW PC: chunk 0x30203 (sin comprimir) o 0x30210 (hash u32 + JDLZ/HUFF)
dentro de los .BUN de GLOBAL. Portado de FEng/FEPackageReader.cpp (decomp):

- Chunks FEChunk {u32 id, u32 tamaño}; bit 31 del id = anidado. Paquete 'FEng' → 'PkHd' (versión, ?, nº de recursos,
  nº de objetos, largo del nombre, ?, nombre corto, archivo), 'ResL' → 'RsNm' (nombres) + 'RsRq' (u32 n; n × {ID,
  offset del nombre, tipo, flags, handle, userparam}), 'ObjL' → 'FObj' → 'ObjD' (tags) + 'Scrp' (tags de scripts).
- Tags FETag {u16 id, u16 tamaño de datos}: 'Ot' tipo, 'On' nombre, 'OP' {GUID, hash del nombre, flags, índice de
  recurso}, 'PA' GUID del padre, 'SA' datos estáticos (FEObjData = color BGRA i32×4, pivote, posición, rotación
  cuaternión, tamaño; FEImageData agrega UV sup. izq. e inf. der.; FEMultiImageData UV de 3 texturas + PivotRot),
  'St' texto UTF-16, 'Sj' justificación, 'M1..M3' texturas de la multiimagen.
- Scripts: 'Sn' nombre, 'Sh' {id, largo, flags, nº de pistas}, 'FI' por pista {tipo, tamaño del parámetro, interp,
  acción; largo} con offset acumulado en u32, 'To'/'Ti' cambian la pista, 'Kd' claves {i32 tiempo, valores}.
  Al cargar, el juego evalúa el script "Init" en t = 0 (FEKeyInterp), así que la pose inicial = clave base de Init.

Uso como módulo: packages(ruta_bun) → {nombre: bytes}; parse(bytes) → dict.
"""
import re
import struct
import sys
import os

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bchunk  # noqa: E402
import ealz  # noqa: E402

FE_TYPES = {0: "None", 1: "Image", 2: "String", 3: "Model", 4: "List", 5: "Group", 6: "CodeList", 7: "Movie",
            8: "Effect", 9: "ColoredImage", 10: "AnimImage", 11: "SimpleImage", 12: "MultiImage"}


def _id(s):
    return struct.unpack("<I", s.encode())[0]


def _tag(s):
    return ord(s[0]) | (ord(s[1]) << 8)


C_FENG = _id("FEng") | 0x80000000
C_HEAD = _id("PkHd")
C_RESL = _id("ResL") | 0x80000000
C_RSNM = _id("RsNm")
C_RSRQ = _id("RsRq")
C_OBJL = _id("ObjL") | 0x80000000
C_FOBJ = _id("FObj") | 0x80000000
C_OBJD = _id("ObjD")
C_SCRP = _id("Scrp")


def fe_hash_upper(s):
    """FEHashUpper (= bStringHashUpper): h = 0xFFFFFFFF; h = h*33 + toupper(c)."""
    h = 0xFFFFFFFF
    for ch in s.upper().encode("latin-1"):
        h = (h * 33 + ch) & 0xFFFFFFFF
    return h


def packages(path):
    """Paquetes FEng de un .BUN: {nombre corto: bytes del chunk 'FEng'}."""
    buf = open(path, "rb").read()
    out = {}

    def walk(cs):
        for c in cs:
            yield c
            yield from walk(getattr(c, "children", []) or [])

    for c in walk(bchunk.parse(buf)):
        if c.id == 0x30203:
            d = buf[c.data_offset:c.data_offset + c.size]
        elif c.id == 0x30210:
            d = buf[c.data_offset:c.data_offset + c.size]
            if d[4:8] in (b"JDLZ", b"HUFF", b"RAWW", b"COMP"):
                d = ealz.decompress(buf, c.data_offset + 4)
        else:
            continue
        i = d.find(b"FEn\xe7")
        if i < 0:
            continue
        d = d[i:]
        m = re.search(rb"([A-Za-z0-9_]+\.fng)", d[:200], re.I)
        out[m.group(1).decode() if m else "pkg_%d" % c.data_offset] = d
    return out


def _chunks(d, start, end):
    o = start
    while o + 8 <= end:
        cid, size = struct.unpack_from("<II", d, o)
        yield cid, o + 8, size
        o += 8 + size


def _tags(d, start, size):
    o = start
    end = start + size
    while o + 4 <= end:
        tid, tsz = struct.unpack_from("<HH", d, o)
        yield tid, o + 4, tsz
        o += 4 + tsz


def parse(d):
    cid, size = struct.unpack_from("<II", d, 0)
    assert cid == C_FENG, hex(cid)
    pkg = {"objects": [], "resources": []}
    res_names = b""
    for cid, o, sz in _chunks(d, 8, 8 + size):
        if cid == C_HEAD:
            namelen, = struct.unpack_from("<I", d, o + 16)
            pkg["name"] = d[o + 24:o + 24 + namelen].split(b"\0")[0].decode("latin-1")
        elif cid == C_RESL:
            reqs = []
            for c2, o2, s2 in _chunks(d, o, o + sz):
                if c2 == C_RSNM:
                    res_names = d[o2:o2 + s2]
                elif c2 == C_RSRQ:
                    n, = struct.unpack_from("<I", d, o2)
                    for i in range(n):
                        rid, noff, typ, flags, handle, up = struct.unpack_from("<6I", d, o2 + 4 + i * 24)
                        reqs.append({"id": rid, "name": res_names[noff:].split(b"\0")[0].decode("latin-1"),
                                     "type": typ})
            pkg["resources"] = reqs
        elif cid == C_OBJL:
            for c2, o2, s2 in _chunks(d, o, o + sz):
                if c2 == C_FOBJ:
                    pkg["objects"].append(_object(d, o2, s2))
    by_guid = {ob["guid"]: ob for ob in pkg["objects"] if "guid" in ob}
    for ob in pkg["objects"]:
        ri = ob.get("res")
        if ri is not None and ri != 0xFFFF and ri < len(pkg["resources"]):
            ob["texture"] = pkg["resources"][ri]["name"]
        if "parent" in ob and ob["parent"] in by_guid:
            ob["parent_name"] = by_guid[ob["parent"]].get("name")
    return pkg


def _floats(raw):
    return list(struct.unpack("<%df" % (len(raw) // 4), raw))


def _object(d, o, size):
    ob = {"scripts": {}}
    data = None
    for cid, o2, s2 in _chunks(d, o, o + size):
        if cid == C_OBJD:
            for tid, t, ts in _tags(d, o2, s2):
                if tid == _tag("Ot"):
                    ob["type"] = FE_TYPES.get(struct.unpack_from("<I", d, t)[0], "?")
                elif tid == _tag("On"):
                    ob["name"] = d[t:t + ts].split(b"\0")[0].decode("latin-1")
                elif tid == _tag("Oh"):
                    ob["hash"] = struct.unpack_from("<I", d, t)[0]
                elif tid == _tag("OP"):
                    ob["guid"], ob["hash"], ob["flags"], ob["res"] = struct.unpack_from("<4I", d, t)
                elif tid == _tag("PA"):
                    ob["parent"] = struct.unpack_from("<I", d, t)[0]
                elif tid == _tag("SA"):
                    data = bytearray(d[t:t + ts])
                elif tid == _tag("St"):
                    raw = d[t:t + ts]
                    ob["text"] = raw.decode("utf-16-le", "replace").split("\0")[0]
                elif tid == _tag("Sj"):
                    ob["justify"] = struct.unpack_from("<I", d, t)[0]
                elif tid == _tag("SL"):
                    ob["label"] = d[t:t + ts].split(b"\0")[0].decode("latin-1")
                elif tid in (_tag("M1"), _tag("M2"), _tag("M3")):
                    ob.setdefault("multi_tex", {})[chr(d[t - 3])] = struct.unpack_from("<I", d, t)[0]
                elif tid == _tag("If"):
                    ob["image_flags"] = struct.unpack_from("<I", d, t)[0]
        elif cid == C_SCRP:
            _scripts(d, o2, s2, ob)
    # pose inicial: datos estáticos, pisados por la primera clave del script Init (FEKeyInterp en t = 0)
    init = ob["scripts"].get(fe_hash_upper("Init"))
    if init is not None:
        need = max((tr["offset"] + tr["size"] // 4 for tr in init["tracks"] if tr.get("keys")), default=0) * 4
        if data is None:
            data = bytearray(need)
        elif len(data) < need:
            data.extend(b"\0" * (need - len(data)))
        for tr in init["tracks"]:
            if tr.get("keys"):
                v = tr["keys"][0][1]
                data[tr["offset"] * 4:tr["offset"] * 4 + len(v)] = v
    if data is not None:
        ob["data"] = _decode_data(bytes(data), ob.get("type"))
    for s in ob["scripts"].values():
        for tr in s["tracks"]:
            keys = []
            for t, v in tr.get("keys", []):
                if tr["type"] == 6:  # FEColor = b, g, r, a (i32) -> RGBA
                    b_, g_, r_, a_ = struct.unpack("<4i", v)
                    keys.append([t, [r_, g_, b_, a_]])
                elif tr["type"] == 3:
                    keys.append([t, list(struct.unpack("<%di" % (len(v) // 4), v))])
                else:
                    keys.append([t, _floats(v)])
            tr["keys"] = keys
    ob["scripts"] = {s.get("name") or ("%08X" % h): s for h, s in ob["scripts"].items()}
    return ob


def _decode_data(b, typ):
    out = {}
    if len(b) >= 0x10:
        bb, g, r, a = struct.unpack_from("<4i", b, 0)
        out["color"] = [r, g, bb, a]  # RGBA 0..255
    if len(b) >= 0x44:
        f = struct.unpack_from("<13f", b, 0x10)
        out["pivot"] = list(f[0:3])
        out["pos"] = list(f[3:6])
        out["rot"] = list(f[6:10])
        out["size"] = list(f[10:13])
    if len(b) >= 0x54:
        out["uv"] = list(struct.unpack_from("<4f", b, 0x44))
    if typ == "MultiImage" and len(b) >= 0x90:
        out["uv_multi"] = list(struct.unpack_from("<12f", b, 0x54))
        out["pivot_rot"] = list(struct.unpack_from("<3f", b, 0x84))
    return out


def _scripts(d, o, size, ob):
    script = None
    track = None
    running = 0
    pending_name = None
    for tid, t, ts in _tags(d, o, size):
        if tid == _tag("Sn"):
            pending_name = d[t:t + ts].split(b"\0")[0].decode("latin-1")
        elif tid == _tag("Sh"):
            sid, length, flags, ntracks = struct.unpack_from("<IiIi", d, t)
            script = {"id": sid, "length": length, "flags": flags, "tracks": []}
            if pending_name:
                script["name"] = pending_name
            pending_name = None
            ob["scripts"][sid] = script
            running = 0
        elif tid == _tag("FI"):
            ptype, psize, itype, iact = d[t:t + 4]
            length, = struct.unpack_from("<I", d, t + 4)
            track = {"type": ptype, "size": psize, "interp": itype, "action": iact, "length": length,
                     "offset": running}
            running += psize >> 2
            script["tracks"].append(track)
        elif tid == _tag("To"):
            # PC little-endian: u32 = offset en u32 dentro de los datos del objeto (el ">> 8" del decomp es de GC)
            track["offset"] = struct.unpack_from("<I", d, t)[0]
        elif tid == _tag("Kd"):
            # primera clave = BaseKey (tiempo −1); las demás son DeltaKeys (se suman a la base)
            ks = track["size"] + 4
            track["keys"] = [(struct.unpack_from("<i", d, t + i * ks)[0], d[t + i * ks + 4:t + (i + 1) * ks])
                             for i in range(ts // ks)]
        elif tid == _tag("SI"):
            sid, = struct.unpack_from("<I", d, t)
            script = ob["scripts"].get(sid)
        elif tid == _tag("Sc"):
            if script is not None:
                script["chain"] = struct.unpack_from("<I", d, t)[0]


if __name__ == "__main__":
    import json
    pk = packages(sys.argv[1])
    if len(sys.argv) < 3:
        for n, b in pk.items():
            print(n, len(b))
        sys.exit()
    p = parse(pk[sys.argv[2]])
    pat = re.compile(sys.argv[3], re.I) if len(sys.argv) > 3 else None
    for ob in p["objects"]:
        if pat and not pat.search(ob.get("name", "") + " " + ob.get("texture", "") + " " + str(ob.get("parent_name"))):
            continue
        dd = ob.get("data", {})
        print("%-28s %-11s par=%-22s tex=%-18s pos=%s size=%s rot=%s col=%s uv=%s %s" % (
            ob.get("name"), ob.get("type"), ob.get("parent_name"), ob.get("texture"),
            [round(x, 2) for x in dd.get("pos", [])], [round(x, 2) for x in dd.get("size", [])],
            [round(x, 3) for x in dd.get("rot", [])], dd.get("color"), [round(x, 3) for x in dd.get("uv", [])],
            repr(ob.get("text", ""))))
