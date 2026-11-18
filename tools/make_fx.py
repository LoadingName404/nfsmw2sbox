"""
Exporta los efectos de neumáticos de NFS:MW para s&box:
  - simsurface: qué grupo de emisores usa cada superficie para slip (patinar), slide (derrapar) y drive,
    con su rango de activación (TireEffectRecord: min/max).
  - emittergroup / emitterdata: parámetros completos de cada emisor (vida, tamaño, colores, velocidades...).
  - ecar (del auto): TireSkidWidth, SlipFX, SkidFX.
  - sprites: recorta de la página de partículas (GLOBALB.BUN) cada textura que usan los emisores.

Uso: python make_fx.py <carpeta_assets_sbox> <auto> [superficies...]
"""
import json
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bchunk  # noqa: E402
import tpk  # noqa: E402
import vlt_extract as v  # noqa: E402

GAME = os.path.join(HERE, "..", "nfsmw original compiled")
DECOMP = os.path.join(HERE, "..", "nfsmw-main")


def particle_enum():
    p = os.path.join(DECOMP, "src", "Speed", "Indep", "Src", "Generated", "TexturePacks", "texenumgen_particletextures.h")
    out = {}
    for m in re.finditer(r"(FX_\w+)\s*=\s*(-?\d+)", open(p, encoding="latin-1").read()):
        out[int(m.group(2)) & 0xFFFFFFFF] = m.group(1)
    return out


def page_ranges():
    d = open(os.path.join(GAME, "GLOBAL", "GLOBALB.BUN"), "rb").read()
    c = next(bchunk.find_all(bchunk.parse(d), 0x3BD00))
    o = c.data_offset
    while o % 16:
        o += 1
    out = {}
    for i in range((c.data_offset + c.size - o) // 32):
        u0, u1, v0, v1, fl, h, _, _ = struct.unpack_from("<4f4I", d, o + i * 32)
        out[h] = (u0, u1, v0, v1, fl)
    return out


def main():
    assets, car = sys.argv[1], sys.argv[2]
    surfaces = sys.argv[3:] or ["asphalt", "asphalt_no_leaves", "default"]

    names = v.Names()
    vault = v.Vault(os.path.join(GAME, "GLOBAL", "attributes.bin"), names)
    enum = particle_enum()
    ranges = page_ranges()

    def record(x):
        b = bytes.fromhex(x["hex"])
        _, col = struct.unpack_from("<II", b, 0)
        mn, mx = struct.unpack_from("<ff", b, 12)
        return {"Group": names(col) if col else None, "Min": mn, "Max": mx}

    S = v.hash32("simsurface")
    G = v.hash32("emittergroup")
    E = v.hash32("emitterdata")
    C = v.hash32("ecar")

    out = {"Surfaces": {}, "Groups": {}, "Emitters": {}, "Sprites": {}}
    groups = set()
    for s in surfaces:
        r = vault.resolved(S, v.hash32(s))
        entry = {}
        for k in ("TireSlipEffects", "TireSlideEffects", "TireDriveEffects"):
            recs = [record(x) for x in r.get(k, [])]
            entry[k.replace("Tire", "").replace("Effects", "")] = recs
            groups.update(x["Group"] for x in recs if x["Group"] and not x["Group"].startswith("0x"))
        out["Surfaces"][s] = entry

    emitters = set()
    for g in sorted(groups):
        if (G, v.hash32(g)) not in vault.collections:
            continue
        r = vault.resolved(G, v.hash32(g))
        ems = [e["collection"] for e in r.get("Emitters", []) if e and not e["collection"].startswith("0x")]
        out["Groups"][g] = {"Emitters": ems, "IntensityRanges": r.get("IntensityRanges", []), "FarClip": r.get("FarClip", 0)}
        emitters.update(ems)

    page = next(t for t in tpk.read(os.path.join(GAME, "GLOBAL", "GLOBALB.BUN")) if t.name.startswith("EMITTER_SYSTEM"))
    rgba = tpk.decode(page)
    W = page.width
    fxdir = os.path.join(assets, "mw", "textures", "fx")
    os.makedirs(fxdir, exist_ok=True)

    for e in sorted(emitters):
        r = vault.resolved(E, v.hash32(e))
        tex = bytes.fromhex(r["Texture"]["hex"])
        th, tindex = struct.unpack_from("<II", tex, 0)
        anim = bytes.fromhex(r["TextureAnimation"]["hex"])
        anim_type, = struct.unpack_from("<I", anim, 0)
        sprite = enum.get(th, "0x%08X" % th).lower()
        em = {k: r[k] for k in r if not k.startswith("_") and k not in ("Texture", "TextureAnimation", "AxisConstraint", "CollectionName")}
        em["Sprite"] = "mw/textures/fx/%s.png" % sprite
        em["AnimType"] = anim_type
        for c in ("Color1", "Color2", "Color3", "Color4"):
            x = r[c]
            em[c] = [(x >> 24) & 255, (x >> 16) & 255, (x >> 8) & 255, x & 255]
        out["Emitters"][e] = em

        if th in ranges and sprite not in out["Sprites"]:
            u0, u1, v0, v1, fl = ranges[th]
            x0, x1, y0, y1 = round(u0 * W), round(u1 * W) + 1, round(v0 * W), round(v1 * W) + 1
            sub = bytearray()
            for y in range(y0, y1):
                sub += rgba[(y * W + x0) * 4:(y * W + x1) * 4]
            tpk.write_png(os.path.join(fxdir, sprite + ".png"), x1 - x0, y1 - y0, sub)
            out["Sprites"][sprite] = {"Additive": "ADDITIVE" in sprite.upper(), "Animated": bool(anim_type)}

    if (C, v.hash32(car)) in vault.collections:
        r = vault.resolved(C, v.hash32(car))
        out["Car"] = {"Name": car, "TireSkidWidth": r["TireSkidWidth"], "SlipFX": r["SlipFX"], "SkidFX": r["SkidFX"]}

    dst = os.path.join(assets, "data", "fx", "tirefx_%s.json" % car)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("escrito", dst, "| grupos", list(out["Groups"]), "| emisores", len(out["Emitters"]), "| sprites", list(out["Sprites"]))


if __name__ == "__main__":
    main()
