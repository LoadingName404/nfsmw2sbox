"""Lector de la base de piezas de MW (GLOBALB.BUN: DBCarParts 0x80034602, CarTypeInfos 0x34600, PresetRides 0x30220,
eLightMaterial 0x135200). Formato: BITACORA.md, "Tuneo: investigación" (tuneo 01).

Uso como módulo: `import carparts as c` → c.PARTS, c.CARS, c.LM, c.PRESETS, c.attr(p, "RED"), c.stock_paint("BMWM3GTRE46").
Solo: `python -I tools/carparts.py` lista la pintura de serie de cada auto.
Datos (tuneo 02): `python -I tools/carparts.py <auto>` escribe Assets/data/paint/paint_<auto>.json (ranura Paint del auto)
y Assets/data/paint/paints.json (las 202 pinturas de MW, común: lo empaqueta make_addon_data.py como common/paints).
"""
import json, os, re, struct, sys
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, ".."))
sys.path.insert(0, HERE)
import bchunk

def bhash(s):
    h = 0xFFFFFFFF
    for c in s.encode("latin-1"):
        h = (h * 33 + c) & 0xFFFFFFFF
    return h

DATA = open(os.path.join(ROOT, "nfsmw original compiled/GLOBAL/GLOBALB.BUN"), "rb").read()
CH = bchunk.parse(DATA)

def chunk(cid):
    return next(bchunk.find_all(CH, cid))

# --- nombres conocidos de hash
NAMES = {}
def addname(s):
    NAMES.setdefault(bhash(s), s)
hp = os.path.join(ROOT, "nfsmw-main/src/Speed/Indep/Src/Generated/Hash.hpp")
for m in re.finditer(r"#define STRINGHASH_(\w+) 0x([0-9a-fA-F]+)", open(hp).read()):
    NAMES.setdefault(int(m.group(2), 16), m.group(1))

# --- DBCarParts
pk = chunk(0x80034602)
sub = {c.id: c for c in pk.children}
def body(c): return DATA[c.data_offset:c.data_offset + c.size]
hdr = body(sub[0x34603])
strings = body(sub[0x34606])
offsets = body(sub[0x3460C])
attribs = body(sub[0x34605])
structs = body(sub[0x3460A])
typenames = body(sub[0x3460B])
parts = body(sub[0x34604])
for s in re.findall(rb"[\x20-\x7e]{2,}", strings):
    addname(s.decode())

def sget(off4):
    o = off4 * 4
    e = strings.index(b"\0", o)
    return strings[o:e].decode("latin-1")

NATTR = len(attribs) // 8
ATTR = [struct.unpack_from("<Ii", attribs, i * 8) for i in range(NATTR)]
TYPEN = [struct.unpack_from("<I", typenames, i * 4)[0] for i in range(len(typenames) // 4)]

class Part:
    pass

PARTS = []
for i in range(len(parts) // 14):
    bot, top, pid, gu, sel, ti, no, ato, mo = struct.unpack_from("<HHbBbBHHH", parts, i * 14)
    p = Part()
    p.index = i
    p.hash = (top << 16) | bot
    p.partid = pid
    p.upgrade = (gu >> 5) & 7
    p.group = gu & 0x1F
    p.sel = sel
    p.cartype = TYPEN[ti] if ti < len(TYPEN) else None
    p.name = sget(no)
    p.attrs = []
    if ato != 0xFFFF:
        o = ato * 2
        n = struct.unpack_from("<h", offsets, o)[0]
        for k in range(n):
            ai = struct.unpack_from("<h", offsets, o + 2 + 2 * k)[0]
            p.attrs.append(ATTR[ai])
    p.model = mo
    PARTS.append(p)

def attr(p, name, default=None):
    h = bhash(name)
    for nh, v in p.attrs:
        if nh == h:
            return v
    return default

def attrs_named(p):
    out = {}
    for nh, v in p.attrs:
        out[NAMES.get(nh, "%08X" % nh)] = v
    return out

# --- CarTypeInfos
ct = chunk(0x34600)
cb = body(ct)
# datos alineados a 16 respecto del archivo
start = ct.data_offset
al = (start + 15) & ~15
cb = DATA[al:ct.data_offset + ct.size]
CARS = []
for i in range(len(cb) // 0xD0):
    r = cb[i * 0xD0:(i + 1) * 0xD0]
    name = r[0:16].split(b"\0")[0].decode()
    base = r[16:32].split(b"\0")[0].decode()
    typ = struct.unpack_from("<i", r, 0x90)[0]
    usage = struct.unpack_from("<i", r, 0x94)[0]
    paint = struct.unpack_from("<I", r, 0xCC)[0]
    skinnable = r[0xC7]
    CARS.append((i, name, base, typ, usage, paint, skinnable, r[0x5C], r[0x5D], r[0x5E]))
    addname(name)

# --- eLightMaterial (0x135200)
LM = {}
FIELDS = ["DiffuseMinScale","DiffuseMinR","DiffuseMinG","DiffuseMinB","DiffuseMaxScale","DiffuseMaxR","DiffuseMaxG","DiffuseMaxB",
          "DiffuseMinA","DiffuseMaxA","SpecularPower","SpecularMinScale","SpecularMinR","SpecularMinG","SpecularMinB",
          "SpecularMaxScale","SpecularMaxR","SpecularMaxG","SpecularMaxB","EnvmapPower","EnvmapMinScale","EnvmapMinR",
          "EnvmapMinG","EnvmapMinB","EnvmapMaxScale","EnvmapMaxR","EnvmapMaxG","EnvmapMaxB","MetallicScale","SpecularHotSpot"]
for c in bchunk.find_all(CH, 0x00135200):
    o = c.data_offset
    h, ver = struct.unpack_from("<II", DATA, o + 0x0C)
    name = DATA[o + 0x14:o + 0x30].split(b"\0")[0].decode("latin-1")
    vals = struct.unpack_from("<30f", DATA, o + 0x30)
    LM[h] = (name, dict(zip(FIELDS, vals)))
    addname(name)

# --- PresetRides (0x30220), 0x290 bytes por preset
PRESETS = []
_pc = chunk(0x30220)
for i in range(_pc.size // 0x290):
    o = _pc.data_offset + i * 0x290
    ctn = DATA[o + 8:o + 0x28].split(b"\0")[0].decode()
    pn = DATA[o + 0x28:o + 0x48].split(b"\0")[0].decode()
    fek, vk, fb, pl = struct.unpack_from("<QQIi", DATA, o + 0x48)
    hashes = list(struct.unpack_from("<%dI" % ((0x290 - 0x60) // 4), DATA, o + 0x60))
    PRESETS.append(dict(car=ctn, name=pn, fekey=fek, vkey=vk, filter=fb, physlevel=pl, parts=hashes))
PART_BY_HASH = {}
for p in PARTS:
    PART_BY_HASH.setdefault(p.hash, []).append(p)
for p in PARTS:
    addname(p.name)
for _n in ("GLOSS", "METAL", "PEARL", "COP", "TRAFFIC"):
    addname(_n)


def stock_paint(car):
    """Pintura de serie (CarTypeInfo.DefaultBasePaint, como RideInfo::SetStockParts): dict o None."""
    car = car.upper()
    for i, name, base, typ, usage, paint, skinnable, *_ in CARS:
        if name == car:
            p = PART_BY_HASH.get(paint, [None])[0]
            if p is None:
                return None
            # los atributos se leen como int32 con signo: los hashes van con & 0xFFFFFFFF
            lm = LM.get(attr(p, "LIGHT_MATERIAL_NAME", 0) & 0xFFFFFFFF, ("?", {}))
            brand = attr(p, "BRAND_NAME", 0) & 0xFFFFFFFF
            return dict(car=name, part=p.name, rgb=(attr(p, "RED"), attr(p, "GREEN"), attr(p, "BLUE")),
                        brand=NAMES.get(brand, "%08X" % brand), light_material=lm[0], light=lm[1])
    return None


PAINT_PARTID = 76  # ranura BASE_PAINT
# Autos que aparecen con la pintura de un preset de la historia en vez de la de serie (pedido del usuario, 2026-12-07): en MW el
# M3 GTR de carreras nunca se ve de serie (rojo), siempre ya tuneado (gris medio METAL_L1_COLOR41 + vinilo, preset M3GTRCAREERSTART).
# Aquí solo va la pintura; el vinilo es de la tuneo 07.
STORY_PRESET = {"BMWM3GTRE46": "M3GTRCAREERSTART"}
# TextureRoughness del paint.vmat que escribe make_car_model.py (tarea 17: tiene que ser el mismo número). Va en la ranura Paint
# (VmatRoughness) para que MWCarPaint sepa qué textura trae cada auto: los publicados antes no lo traen (0,3).
PAINT_VMAT_ROUGHNESS = 0.5


def story_paint_part(car):
    """Pieza de pintura que el preset de la historia del auto pone en la ranura BASE_PAINT, o None si el auto no tiene."""
    name = STORY_PRESET.get(car.upper())
    if name is None:
        return None
    for pr in PRESETS:
        if pr["car"] == car.upper() and pr["name"] == name:
            return PART_BY_HASH[pr["parts"][PAINT_PARTID]][0]
    raise SystemExit("%s: no encuentro el preset %s" % (car, name))
ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")


def _r(x, n=4):
    return round(float(x), n)


def paint_entry(p):
    """Pieza de pintura (RED/GREEN/BLUE, BRAND_NAME, LIGHT_MATERIAL_NAME) como dict para el addon.

    Tint = color que se ve en s&box (0..1) = RGB/255 x difuso del material de luz. El juego (PC FUN_006c76e0) da al
    shader un difuso "mínimo" y uno "máximo" (escala x RGB) que se mezclan según el ángulo de vista; s&box no tiene esa
    curva. APROXIMACIÓN: se usa el punto medio entre mínimo y máximo. Metalness = MetallicScale del material de luz
    (APROXIMACIÓN: s&box no tiene el envmap/especular de MW; la 03 afina con capturas)."""
    lm = LM.get(attr(p, "LIGHT_MATERIAL_NAME", 0) & 0xFFFFFFFF, ("?", {}))
    l = lm[1]
    rgb = [attr(p, "RED"), attr(p, "GREEN"), attr(p, "BLUE")]
    tint = []
    for k, c in enumerate("RGB"):
        mid = (l["DiffuseMinScale"] * l["DiffuseMin" + c] + l["DiffuseMaxScale"] * l["DiffuseMax" + c]) / 2 if l else 1.0
        tint.append(_r(min(1.0, rgb[k] / 255 * mid)))
    brand = attr(p, "BRAND_NAME", 0) & 0xFFFFFFFF
    return {"Part": p.name, "Rgb": rgb, "Brand": NAMES.get(brand, "%08X" % brand), "LightMaterial": lm[0],
            "Tint": tint, "Metalness": _r(min(1.0, max(0.0, l.get("MetallicScale", 0.0))))}


def all_paints():
    """Las pinturas de la ranura BASE_PAINT (202) y los materiales de luz que usan."""
    paints, mats = [], {}
    for p in PARTS:
        if p.partid != PAINT_PARTID or attr(p, "RED") is None:
            continue
        e = paint_entry(p)
        paints.append(e)
        lm = LM.get(attr(p, "LIGHT_MATERIAL_NAME", 0) & 0xFFFFFFFF)
        if lm:
            mats[lm[0]] = {k: _r(v) for k, v in lm[1].items()}
    return paints, mats


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(obj, f, indent=1)
        f.write("\n")


def write_data(car, assets=ASSETS):
    """Escribe la pintura de serie del auto y el catálogo común. Devuelve la pintura del auto."""
    sp = stock_paint(car)
    if sp is None:
        raise SystemExit("%s: no está en CarTypeInfos o no tiene pintura de serie" % car)
    part = story_paint_part(car)
    if part is None:
        part = PART_BY_HASH[[c[5] for c in CARS if c[1] == car.upper()][0]][0]
    else:
        print("%s: pintura del preset %s (no la de serie %s)" % (car, STORY_PRESET[car.upper()], sp["part"]))
    entry = paint_entry(part)
    lm = LM.get(attr(part, "LIGHT_MATERIAL_NAME", 0) & 0xFFFFFFFF, ("?", {}))
    entry["LightMaterialData"] = {k: _r(v) for k, v in lm[1].items()}
    entry["VmatRoughness"] = PAINT_VMAT_ROUGHNESS
    write_json(os.path.join(assets, "data", "paint", "paint_%s.json" % car.lower()), entry)
    paints, mats = all_paints()
    write_json(os.path.join(assets, "data", "paint", "paints.json"), {"Paints": paints, "LightMaterials": mats})
    print("%s: %s RGB%s tint %s metal %s (%s) -> data/paint/paint_%s.json; paints.json: %d pinturas"
          % (car, entry["Part"], tuple(entry["Rgb"]), entry["Tint"], entry["Metalness"], entry["LightMaterial"],
             car.lower(), len(paints)))
    return entry


if __name__ == "__main__" and len(sys.argv) > 1:
    write_data(sys.argv[1])
elif __name__ == "__main__":
    for c in CARS:
        sp = stock_paint(c[1])
        if sp:
            print("%-14s %-22s RGB%-16s %-8s %s" % (sp["car"], sp["part"], sp["rgb"], sp["brand"], sp["light_material"]))
