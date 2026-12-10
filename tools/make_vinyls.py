"""Vinilos de MW de un auto (tuneo 07): CARS/<AUTO>/VINYLS.BIN + piezas VINYL de GLOBALB.BUN -> Assets/data/vinyls/vinyls_<auto>.json
y una imagen por vinilo en Assets/mw_addon/cars/<auto>/vinyls/<nnn>_<nombre>.png (tarea 15).

Lo empaqueta make_addon_data.py como la ranura Vinyls del auto (mw_addon/cars/<auto>/vinyls.csx) y lo usa MWCarVinyl.

Cómo compone MW (PC CompositeSkin32 0073b010, decomp World/CarSkin.cpp ~186 y ~714): la textura DUMMY_SKIN (que reemplaza a
<AUTO>_SKIN1 en la carrocería) se llena con el color de la pintura y encima va UNA capa de vinilo (ranura VINYL_LAYER0 = 77):
  - textura <BASEMODEL>_<TEXTURE_NAME> (512x512 P8) y su máscara <...>_MASK (P8; cuenta el canal G de su paleta);
  - con REMAP (atributo de la pieza) el color del vinilo es una mezcla de los colores de las ranuras VINYL_COLOUR0_0..2 (79-81)
    con pesos R, G, B del píxel (GetBlendColour con alfa máximo); sin REMAP, el color propio del píxel;
  - máscara >= 0x80: el píxel del vinilo reemplaza; 0 < máscara < 0x80: mezcla con peso máscara/128; 0: queda la pintura.
El resultado de cada píxel depende solo de (RGB del vinilo, máscara) y de los colores: por eso cada vinilo se guarda como una
imagen RGB sin pérdida (PNG; R = índice en la lista de colores del vinilo, G = máscara) y MWCarVinyl arma una tabla
colores x 129 máscaras con la cuenta del juego y la aplica a cada píxel. Toda máscara >= 0x80 se guarda como 128 (el juego la
trata igual).

Formato (JSON): { "Size": 512, "Default": { "Name", "Colors": [[r,g,b] | null x3] } | null,
  "Vinyls": [ { "Name", "Group" (0 llamas .. 7 concurso, 8 especiales), "Number" (1.. dentro del grupo), "Remap" (bool),
                "NumColors" (NUMREMAPCOLOURS), "Palette": [r,g,b, ...] (colores del vinilo), "File": ruta del PNG (RGB: R =
                índice de color, G = máscara 0..128 con 128 = reemplaza, B = 0) } ] }
Tarea 15: hasta entonces la imagen iba en base64 dentro del JSON ("Png"); como los .csx de datos viajan como scripts en la
tabla de red del host, ahora va como PNG suelto (viaja con el paquete del addon) y MWCarVinyl la lee con Texture.Load.
MWCarVinyl sigue leyendo "Png" de los autos publicados antes.
"Default": vinilo y colores del preset de la historia (carparts.STORY_PRESET: solo el BMW de la base, M3GTRCAREERSTART).

Uso: python -I tools/make_vinyls.py <auto> [--assets <Assets>]    (--medir: solo cuenta, no escribe)
"""
import glob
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

VINYL_PARTID = 79          # CARPARTID_VINYL (piezas de la ranura CARSLOTID_VINYL_LAYER0 = 77)
SLOT_VINYL = 77            # CARSLOTID_VINYL_LAYER0
SLOT_COLOUR0 = 79          # CARSLOTID_VINYL_COLOUR0_0 .. 0_3 (el juego usa 3: GetBlendColour con 3 pesos)
GROUPS = ["Flame", "Tribal", "Stripe", "RaceFlag", "NationalFlag", "Body", "Unique", "Contest", "Special"]


def png_rgb8(w, h, rgb):
    """PNG RGB de 8 bits (tipo 2, sin gAMA/sRGB: se lee tal cual), filtro 0 por fila, deflate nivel 9."""
    row = w * 3
    raw = b"".join(b"\0" + bytes(rgb[y * row:(y + 1) * row]) for y in range(h))

    def chunk(t, data):
        return struct.pack(">I", len(data)) + t + data + struct.pack(">I", zlib.crc32(t + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def texture_name(p):
    return c.NAMES.get(c.attr(p, "TEXTURE_NAME", 0) & 0xFFFFFFFF)


def base_model(car):
    for row in c.CARS:
        if row[1] == car:
            return row[2] or car
    raise SystemExit(f"{car}: no está en CarTypeInfos")


def encode(tex, mask):
    """Colores del vinilo (R, G, B distintos) e imagen RGB: R = índice de color, G = máscara (0..128), B = 0."""
    vp = tex.palette
    mg = [mask.palette[k * 4 + 1] if k * 4 + 1 < len(mask.palette) else 0 for k in range(256)]   # BGRA: G = +1
    vrgb = [(vp[k * 4 + 2], vp[k * 4 + 1], vp[k * 4]) if k * 4 + 2 < len(vp) else (0, 0, 0) for k in range(256)]
    lut = {}
    pal = []
    out = bytearray(tex.width * tex.height * 3)
    vd, md = tex.data, mask.data
    for i in range(tex.width * tex.height):
        m = mg[md[i]]
        if m == 0:
            continue
        if m > 128:
            m = 128   # CompositeSkin32: toda máscara >= 0x80 reemplaza igual
        key = vrgb[vd[i]]
        k = lut.get(key)
        if k is None:
            k = len(pal)
            if k > 255:
                raise SystemExit(f"{tex.name}: más de 256 colores")
            lut[key] = k
            pal.append(key)
        out[i * 3] = k
        out[i * 3 + 1] = m
    return pal, out


def colour_rgb(h):
    ps = c.PART_BY_HASH.get(h)
    if not h or not ps:
        return None
    p = ps[0]
    return [c.attr(p, "RED", 0), c.attr(p, "GREEN", 0), c.attr(p, "BLUE", 0)]


def story_default(car):
    name = c.STORY_PRESET.get(car)
    if name is None:
        return None
    for pr in c.PRESETS:
        if pr["car"] == car and pr["name"] == name:
            ps = c.PART_BY_HASH.get(pr["parts"][SLOT_VINYL])
            if not ps:
                return None
            return {"Name": ps[0].name, "Preset": name,
                    "Colors": [colour_rgb(pr["parts"][SLOT_COLOUR0 + j]) for j in range(3)]}
    raise SystemExit(f"{car}: no encuentro el preset {name}")


def build(car, measure=False):
    car = car.upper()
    model = base_model(car)
    path = os.path.join(ROOT, "nfsmw original compiled", "CARS", model, "VINYLS.BIN")
    if not os.path.isfile(path):
        print(f"{car}: no tiene {os.path.relpath(path, ROOT)}: sin vinilos")
        return None
    byh = {t.hash: t for t in tpk.read(path)}
    vinyls, missing, seen = [], [], set()
    pngs = {}
    numbers = {}
    total = 0
    for p in sorted((p for p in c.PARTS if p.partid == VINYL_PARTID), key=lambda p: p.index):
        tn = texture_name(p)
        if tn is None or tn in seen:
            continue
        seen.add(tn)
        # GetVinylLayerHash / GetVinylLayerMaskHash: <BASEMODEL>_<TEXTURE> y <BASEMODEL>_<TEXTURE>_MASK
        t = byh.get(c.bhash(f"{model}_{tn}"))
        m = byh.get(c.bhash(f"{model}_{tn}_MASK"))
        if t is None or m is None or t.fourcc != "P8" or m.fourcc != "P8" or (t.width, t.height) != (m.width, m.height):
            missing.append(p.name)
            continue
        group = p.group if p.group < len(GROUPS) else len(GROUPS) - 1
        numbers[group] = numbers.get(group, 0) + 1
        pal, idx = encode(t, m)
        png = png_rgb8(t.width, t.height, idx)
        total += len(png)
        rel = f"mw_addon/cars/{car.lower()}/vinyls/{len(vinyls):03d}_{p.name.lower()}.png"
        pngs[rel] = png
        vinyls.append({"Name": p.name, "Group": group, "Number": numbers[group], "Remap": bool(c.attr(p, "REMAP", 0)),
                       "NumColors": c.attr(p, "NUMREMAPCOLOURS", 0) or 0, "Size": t.width,
                       "Palette": [v for e in pal for v in e], "File": rel})
    default = story_default(car)
    if default and not any(v["Name"] == default["Name"] for v in vinyls):
        raise SystemExit(f"{car}: el vinilo del preset ({default['Name']}) no está en VINYLS.BIN")
    print(f"{car}: {len(vinyls)} vinilos, PNG {total / 1e6:.2f} MB; sin textura: "
          f"{len(missing)}" + (f"; por defecto {default['Name']}" if default else ""))
    if measure:
        return None
    return {"Size": 512, "Default": default, "Vinyls": vinyls}, pngs


def write_bytes(path, data):
    """Escribe si cambió; reintenta un momento si el editor de s&box tiene el PNG abierto (ver tpk.write_png)."""
    if os.path.isfile(path):
        with open(path, "rb") as f:
            if f.read() == data:
                return
    import time
    for intento in range(40):
        try:
            with open(path, "wb") as f:
                f.write(data)
            return
        except PermissionError:
            if intento == 39:
                raise
            time.sleep(0.25)


def write(car, assets):
    built = build(car)
    out = os.path.join(assets, "data", "vinyls", f"vinyls_{car.lower()}.json")
    folder = os.path.join(assets, "mw_addon", "cars", car.lower(), "vinyls")
    data, pngs = built if built else (None, {})
    # imágenes de vinilos que ya no están (y sus .meta)
    keep = {os.path.normcase(os.path.join(assets, *r.split("/"))) for r in pngs}
    for old in glob.glob(os.path.join(folder, "*.png")):
        if os.path.normcase(old) not in keep:
            os.remove(old)
            if os.path.exists(old + ".meta"):
                os.remove(old + ".meta")
    if data is None:
        if os.path.exists(out):
            os.remove(out)
        return
    for r, png in pngs.items():
        path = os.path.join(assets, *r.split("/"))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        write_bytes(path, png)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
        f.write("\n")
    print(f"-> {os.path.relpath(out, ROOT)} ({os.path.getsize(out) / 1e6:.2f} MB) y {len(pngs)} PNG en "
          f"{os.path.relpath(folder, ROOT)}")


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help"):
        print(__doc__)
        return
    assets = c.ASSETS
    if "--assets" in args:
        i = args.index("--assets")
        assets = args[i + 1]
        del args[i:i + 2]
    measure = "--medir" in args
    cars = [a for a in args if not a.startswith("--")]
    for car in cars:
        if measure:
            build(car, True)
        else:
            write(car, assets)


if __name__ == "__main__":
    main()
