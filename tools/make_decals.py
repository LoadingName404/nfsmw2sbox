"""Calcomanías de MW (tuneo 07): catálogo común (texturas de CARS/TEXTURES.BIN) y modelos de calcomanía de cada auto.

Cómo las pone MW (CarRenderInfo::UpdateDecalTextures, decomp World/CarRender.cpp ~2029):
  - 6 ubicaciones = ranuras 70..75 (DECAL_FRONT_WINDOW, _REAR_WINDOW, _LEFT_DOOR, _RIGHT_DOOR, _LEFT_QUARTER, _RIGHT_QUARTER).
    La pieza de cada ranura es un modelo de calcomanía del auto (sólido <AUTO>_[KITxx_]DECAL_<UBICACIÓN>_<SHAPE>_<SIZE>_A; las
    puertas y los paneles traseros cambian con el kit) con atributos SHAPE (SQUARE/RECT/WIDE) y SIZE.
  - Cada modelo tiene hasta 8 huecos: grupos con las texturas DUMMY_DECAL1..6, DUMMY_NUMBER_LEFT y DUMMY_NUMBER_RIGHT. El hueco
    j de la ubicación i toma la pieza de la ranura 83 + 8i + j (CARSLOTID_DECAL_*_TEX0..7) y su textura <NAME>_<SHAPE>; un hueco
    vacío usa DEFAULTALPHA (no se ve). Sin pieza de capó (ranura HOOD) el juego no pone ninguna calcomanía.
  - Piezas de textura (CARPARTID_DECAL_TEXTURE 80): 224 = 102 marcas x 2 (color y _WHITE) + los dígitos NUMBER_LEFT_0..9 y
    NUMBER_RIGHT_0..9 (huecos 7 y 8 de las puertas: el número de carrera).

Datos:
  --common: Assets/data/decals/decals.json (lo empaqueta make_addon_data.py como common/decals) con
    { "Decals": [ { "Name", "Tex", "Rect": PNG base64, "Wide": PNG base64 } ], "NumberLeft": [10 PNG], "NumberRight": [10 PNG] }
    (PNG RGBA con el alfa de la DXT3).
  Por auto (lo llama tools/make_car_model.py al exportar): las mallas "decal_<ubicación>[_kitxx]" del .mwm y
    Assets/data/decals/decals_<auto>.json = { "Locations": [ { "Name", "Slot", "Shape", "Models": [ { "Kit", "Mesh" } ] } ] }
    (Kit "" = la misma para todos los kits). Los grupos de cada hueco salen con el material <auto>/mat/dummy_decal1..6 /
    dummy_number_left/right (translúcido y vacío, como DEFAULTALPHA): MWCarDecals cambia su textura (DUMMIES).

Uso: python -I tools/make_decals.py --common      |  python -I tools/make_decals.py --medir <auto> ...
"""
import base64
import json
import os
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, ".."))
sys.path.insert(0, HERE)
import carparts as c  # noqa: E402
import tpk  # noqa: E402

GAME = os.path.join(ROOT, "nfsmw original compiled")
DECAL_TEXTURE_PARTID = 80
HOOD_PARTID = 63
# ranura -> (nombre de la propiedad en MWCarDecals, ubicación en el nombre del sólido, depende del kit)
LOCATIONS = [
    (70, "FrontWindow", "FRONT_WINDOW", False),
    (71, "RearWindow", "REAR_WINDOW", False),
    (72, "LeftDoor", "LEFT_DOOR", True),
    (73, "RightDoor", "RIGHT_DOOR", True),
    (74, "LeftQuarter", "LEFT_QUARTER", True),
    (75, "RightQuarter", "RIGHT_QUARTER", True),
]
# texturas de los huecos de un modelo de calcomanía (CarRender.cpp ~2029: DUMMY_DECAL1..6, DUMMY_NUMBER_LEFT/RIGHT), en orden
DUMMY_NAMES = ["DUMMY_DECAL1", "DUMMY_DECAL2", "DUMMY_DECAL3", "DUMMY_DECAL4", "DUMMY_DECAL5", "DUMMY_DECAL6",
               "DUMMY_NUMBER_LEFT", "DUMMY_NUMBER_RIGHT"]
DUMMIES = {c.bhash(n): n.lower() for n in DUMMY_NAMES}
SHAPES = {c.bhash("SQUARE"): "SQUARE", c.bhash("RECT"): "RECT", c.bhash("WIDE"): "WIDE"}
SIZES = {c.bhash("SMALL"): "SMALL", c.bhash("MEDIUM"): "MEDIUM", c.bhash("LARGE"): "LARGE"}


def bhash_from(base, s):
    """bStringHash(s, base): sigue el hash desde base (así arma el juego <NAME>_<SHAPE>)."""
    h = base & 0xFFFFFFFF
    for ch in s.encode("latin-1"):
        h = (h * 33 + ch) & 0xFFFFFFFF
    return h


def png_rgba(w, h, rgba):
    raw = b"".join(b"\0" + bytes(rgba[y * w * 4:(y + 1) * w * 4]) for y in range(h))

    def chunk(t, data):
        return struct.pack(">I", len(data)) + t + data + struct.pack(">I", zlib.crc32(t + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def b64png(t):
    return base64.b64encode(png_rgba(t.width, t.height, tpk.decode(t))).decode("ascii")


def common(assets):
    tx = {t.hash: t for t in tpk.read(os.path.join(GAME, "CARS", "TEXTURES.BIN"))}
    decals, nleft, nright, missing = [], [None] * 10, [None] * 10, []
    for p in sorted((p for p in c.PARTS if p.partid == DECAL_TEXTURE_PARTID), key=lambda p: p.index):
        base = c.attr(p, "NAME", 0) & 0xFFFFFFFF
        rect = tx.get(bhash_from(base, "_RECT"))
        wide = tx.get(bhash_from(base, "_WIDE"))
        tex = c.NAMES.get(base) or (rect.name[:-5] if rect is not None else "%08X" % base)
        if tex.startswith("NUMBER_LEFT_") or tex.startswith("NUMBER_RIGHT_"):
            d = int(tex[-1])
            if rect is None:
                missing.append(tex)
                continue
            (nleft if "LEFT" in tex else nright)[d] = b64png(rect)
            continue
        if rect is None or wide is None:
            missing.append(tex)
            continue
        decals.append({"Name": p.name + (" (white)" if tex.endswith("_WHITE") else ""), "Tex": tex,
                       "Rect": b64png(rect), "Wide": b64png(wide)})
    if None in nleft or None in nright:
        raise SystemExit("faltan texturas de números")
    out = os.path.join(assets, "data", "decals", "decals.json")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        json.dump({"Decals": decals, "NumberLeft": nleft, "NumberRight": nright}, f, separators=(",", ":"))
        f.write("\n")
    print(f"calcomanías: {len(decals)} (+20 dígitos), sin textura: {missing} -> {os.path.relpath(out, ROOT)} "
          f"({os.path.getsize(out) / 1e6:.2f} MB)")


def has_hood(car):
    return any(p.partid == HOOD_PARTID and c.NAMES.get(p.cartype) == car for p in c.PARTS)


def plan(car, solids):
    """(split para make_car_model: [(malla, [sólido])], datos del auto o None). solids = nombres de sólidos del auto."""
    car = car.upper()
    if not has_hood(car):
        return [], None   # UpdateDecalTextures: sin capó, ninguna calcomanía
    split, locs, missing = [], [], []
    for slot, name, where, by_kit in LOCATIONS:
        models, shape = [], None
        for p in sorted((p for p in c.PARTS if p.partid == slot and c.NAMES.get(p.cartype) == car), key=lambda p: p.index):
            sh = SHAPES.get(c.attr(p, "SHAPE", 0) & 0xFFFFFFFF)
            sz = SIZES.get(c.attr(p, "SIZE", 0) & 0xFFFFFFFF)
            if sh is None or sz is None:
                continue
            kit = p.name.split(" ")[0] if by_kit and p.name.startswith("KIT") else ""
            solid = f"{car}_{kit + '_' if kit else ''}DECAL_{where}_{sh}_{sz}_A"
            if solid not in solids:
                if kit in ("", "KIT00"):   # DBCarParts trae KIT00..06 para todos: solo avisa si falta el de serie
                    missing.append(solid)
                continue
            if shape is None:
                shape = sh
            mesh = f"decal_{where.lower()}" + (f"_{kit.lower()}" if kit else "")
            if any(m["Mesh"] == mesh for m in models):
                continue
            split.append((mesh, [solid]))
            models.append({"Kit": kit, "Mesh": mesh})
        if models:
            locs.append({"Name": name, "Slot": slot, "Shape": shape, "Models": models})
    if missing:
        print("AVISO calcomanías: sólidos que no están en GEOMETRY.BIN: " + ", ".join(missing))
    return split, ({"Locations": locs} if locs else None)


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help"):
        print(__doc__)
        return
    if args[0] == "--common":
        common(c.ASSETS)
        return
    if args[0] == "--medir":
        import geometry
        for car in args[1:]:
            solids = {s.name for s in geometry.read(os.path.join(GAME, "CARS", car.upper(), "GEOMETRY.BIN"))}
            sp, data = plan(car, solids)
            print(car, [(l["Name"], l["Shape"], [m["Kit"] or "-" for m in l["Models"]]) for l in (data or {}).get("Locations", [])])
        return
    print(__doc__)


if __name__ == "__main__":
    main()
