"""
Exporta los efectos de neumáticos de NFS:MW para s&box:
  - simsurface: qué grupo de emisores usa cada superficie para slip (patinar), slide (derrapar) y drive,
    con su rango de activación (TireEffectRecord: min/max).
  - emittergroup / emitterdata: parámetros completos de cada emisor (vida, tamaño, colores, velocidades...).
  - ecar (del auto): TireSkidWidth, SlipFX, SkidFX.
  - sprites: recorta de la página de partículas (GLOBALB.BUN) cada textura que usan los emisores.
  - (tarea 11) data/fx/carfx_<auto>.json: efectos del auto (ecar.NOSEffect / MissShiftEffect, con sus emisores) y
    flares de luces (light_flares_cg + tablas de speed.exe que arma UpdateLightFlareParameters @ 00502640 y usa
    eRenderLightFlare @ 00505380) + texturas HEADLIGHTFLAREINNER/OUTER y HEADLIGHTGLOW (GLOBALB.BUN).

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
import read_pc_consts as pc  # noqa: E402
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


def export_groups(out, groups, vault, names, enum, ranges, assets):
    """emittergroup -> emitterdata -> sprite (recortado de EMITTER_SYSTEM_TEXTURE_ de GLOBALB.BUN)."""
    G = v.hash32("emittergroup")
    E = v.hash32("emitterdata")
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

        # tarea 05: texturas animadas = cuadrícula AnimType × AnimType (GetAnimatedUVs: cuadro k -> columna k % n,
        # fila k / n). Se guarda cada cuadro aparte (<sprite>_f<k>.png) porque el sprite de s&box no anima.
        if anim_type and th in ranges:
            u0, u1, v0, v1, fl = ranges[th]
            x0, y0 = round(u0 * W), round(v0 * W)
            side = (round(u1 * W) + 1 - x0) // anim_type
            frames = []
            for k in range(anim_type * anim_type):
                fx0, fy0 = x0 + (k % anim_type) * side, y0 + (k // anim_type) * side
                sub = bytearray()
                for y in range(fy0, fy0 + side):
                    sub += rgba[(y * W + fx0) * 4:(y * W + fx0 + side) * 4]
                name = "%s_f%d" % (sprite, k)
                tpk.write_png(os.path.join(fxdir, name + ".png"), side, side, sub)
                frames.append("mw/textures/fx/%s.png" % name)
            em["Frames"] = frames
            em["AnimFPS"] = anim[4] if len(anim) > 4 else 0
            em["RandomStartFrame"] = anim[5] if len(anim) > 5 else 0




# ---- tarea 11: efectos del auto y flares de luces -------------------------------------------------------------

# Colecciones light_flares_cg en el orden en que UpdateLightFlareParameters (@ 00502640) llena
# SingleLightFlareParameters[22] (inmediatos del código, no hay tabla en .data).
LIGHT_FLARE_KEYS = [0x356F692A, 0xA95AB5AD, 0xB60DAC69, 0xD364E8AC, 0x30EA58B4, 0x35CE359C, 0xF51BF17F, 0xDDE4B816,
                    0x44C51B58, 0x93007A08, 0x0299E454, 0x47CB2AD7, 0xE9FAF022, 0x4FF2B81C, 0x96147A22, 0x37B7C081,
                    0x8412720E, 0x1E7FDC6E, 0x20FC956E, 0xD06FC6BB, 0xBF79F943, 0x55EAA808]


def exe_symbols():
    data, secs = pc.load_pe(os.path.join(GAME, "speed.exe"))
    syms = json.load(open(pc.SYMBOLS, encoding="utf-8"))
    addr = {}
    for k, lst in (syms.items() if isinstance(syms, dict) else []):
        if isinstance(lst, list):
            for e in lst:
                if e.get("addr") and e.get("name") and not e.get("is_func"):
                    addr.setdefault(e["name"], int(e["addr"], 16))

    def rd(name, fmt):
        return struct.unpack_from(fmt, data, pc.va_to_off(secs, addr[name]))

    return rd, addr


def export_car_fx(assets, car, vault, names, enum, ranges):
    C = v.hash32("ecar")
    r = vault.resolved(C, v.hash32(car))
    out = {"Groups": {}, "Emitters": {}, "Sprites": {}, "Car": {"Name": car}}
    groups = set()
    # CarRenderConn::UpdateEffects (@ 007561c0): NOSEffect (nitro y blowoff al cambiar), MissShiftEffect (Fire)
    for k in ("NOSEffect", "MissShiftEffect"):
        col = r.get(k, {}).get("collection") if isinstance(r.get(k), dict) else None
        out["Car"][k] = col
        if col and not col.startswith("0x"):
            groups.add(col)
    for k in ("ShiftAngle", "ShiftSpeed"):
        out["Car"][k] = r.get(k, 0.0)
    # CarRenderConn::CarRenderConn (@ 0075d320): CF_BLOWOFF si Upgrades::GetLevel(PUT_ENGINE) != 0 o GetMaxLevel == 0
    # (put_maps de PC: máx. = pvehicle.engine_upgrades, nivel = engine_current). Solo autos de uso 0/2 (jugador).
    pv = vault.resolved(v.hash32("pvehicle"), v.hash32(car))
    level = pv.get("engine_current", 0) or 0
    max_level = pv.get("engine_upgrades", 0) or 0
    out["Car"]["EngineLevel"] = level
    out["Car"]["EngineMaxLevel"] = max_level
    out["Car"]["Blowoff"] = level != 0 or max_level == 0
    export_groups(out, groups, vault, names, enum, ranges, assets)

    rd, addr = exe_symbols()
    LF = 0xC7C5806D  # light_flares_cg
    params = []
    for k in LIGHT_FLARE_KEYS:
        p = vault.resolved(LF, k) if (LF, k) in vault.collections else {}
        params.append({"Name": names(k), "Colour": p.get("colour", [0, 0, 0, 0]), "MinSize": p.get("MinSize", 0.0),
                       "MaxSize": p.get("MaxSize", 0.0), "MinScale": p.get("MinScale", 0.0),
                       "Maxscale": p.get("Maxscale", 0.0), "Power": p.get("Power", 0.0), "ZBias": p.get("ZBias", 0.0),
                       "FlareTexture": p.get("flare_texture", 0)})
    # LightFlareParameterIndicies: 2 punteros (capas) por tipo de flare a SingleLightFlareParameters (0x2C bytes c/u)
    base = addr["SingleLightFlareParameters"]
    ptrs = rd("LightFlareParameterIndicies", "<44I")
    types = [[(x - base) // 0x2C for x in ptrs[i * 2:i * 2 + 2] if x] for i in range(22)]
    # eLightFlareTextureNameHashes[3] -> eLightFlareTextureInfos (índice = flare_texture)
    tex_hashes = rd("?eLightFlareTextureNameHashes@@3PAIA", "<3I")
    fxdir = os.path.join(assets, "mw", "textures", "fx")
    textures = []
    found = {t.hash: t for t in tpk.read(os.path.join(GAME, "GLOBAL", "GLOBALB.BUN")) if t.hash in tex_hashes}
    for h in tex_hashes:
        t = found[h]
        rgba = tpk.decode(t)
        w, hgt = t.width, t.height
        # eRenderLightFlare dibuja un cuadrado (lado·derecha ± lado·arriba) con UV 0..1: la textura se estira al
        # cuadrado. Se guarda ya cuadrada (filas repetidas) porque el sprite de s&box respeta la proporción.
        if hgt < w:
            sq = bytearray()
            for y in range(w):
                yy = y * hgt // w
                sq += rgba[yy * w * 4:(yy + 1) * w * 4]
            rgba, hgt = sq, w
        name = "flare_" + t.name.lower()
        tpk.write_png(os.path.join(fxdir, name + ".png"), w, hgt, rgba)
        textures.append("mw/textures/fx/%s.png" % name)

    out["LightFlares"] = {
        "Params": params,
        "Types": types,                      # tipo de eLightFlare (0 faro, 1 freno, 3 reversa, ...) -> capas
        "Textures": textures,                # TEXBLEND_ADDATIVE, TEXUSAGE_MODULATED (TextureInfo +0x55/+0x56)
        "FlareSweep": rd("FlareSweep", "<f")[0],
        "FlareDiv": rd("?FlareDiv@@3HA", "<i")[0],
        "BrakeLightScaleFactor": rd("_BrakeLightScaleFactor", "<f")[0],
        "DrawLightFlares": rd("?DrawLightFlares@@3HA", "<i")[0],
        # inmediatos de eRenderLightFlare (@ 00505380, FLARE_NORM): desvanecido por distancia² a la cámara
        "FadeStartDistSq": 32000.0,
        "FadeEndDistSq": 40000.0,
        # RenderFlaresOnCar (@ 00742950): intensidades base de un auto que no es de tráfico
        "BaseHeadlightIntensity": 1.0,
        "BaseBrakelightIntensity": 0.5,
        # VehicleRenderConn::RenderFlares (@ 00744e20): rastro con nitro si |v| > 0,2 m/s
        "StreakMinSpeed": 0.2,
    }
    # CarRenderConn::UpdateEffects: Tweak_MaxDistanceForVehicleEffects (renderModifier = 1)
    out["MaxDistanceForVehicleEffects"] = 80.0

    dst = os.path.join(assets, "data", "fx", "carfx_%s.json" % car)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("escrito", dst, "| grupos", list(out["Groups"]), "| tipos de flare", types[:4], "| texturas", textures)


# ---- tarea 05: efectos de choque ---------------------------------------------------------------------------------

# Effects::OnCollision / EffectsCar (Physics/Behaviors/Effects.cpp): claves de pvehicle con EffectLinkageRecord[]
COLLISION_ACTIONS = ["OnHitWorld", "OnScrapeWorld", "OnHitObject", "OnScrapeObject", "OnHitGround", "OnScrapeGround",
                     "OnBottomOut", "OnBottomScrape"]
# superficies que usa el port (APROXIMACIÓN hasta mapear superficies de s&box, tarea 04): suelo = asphalt,
# paredes = concrete, otro auto = carbody
COLLISION_SURFACES = ["asphalt", "concrete", "carbody", "default"]


def export_collision_fx(assets, car, vault, names, enum, ranges):
    """pvehicle.On* (EffectLinkageRecord: simsurface, effects, MinSpeed, MaxSpeed) -> effects -> emittergroup.
    Salida data/fx/collisionfx_<auto>.json para MWCollisionFx.csx."""
    PV = v.hash32("pvehicle")
    EF = v.hash32("effects")
    S = v.hash32("simsurface")
    pv = vault.resolved(PV, v.hash32(car))
    out = {"Actions": {}, "Effects": {}, "Surfaces": {}, "Groups": {}, "Emitters": {}, "Sprites": {}}
    effect_keys = set()
    for a in COLLISION_ACTIONS:
        recs = []
        for x in pv.get(a, []) or []:
            b = bytes.fromhex(x["hex"])
            _, skey, _, _, ekey, _ = struct.unpack_from("<6I", b, 0)
            mn, mx = struct.unpack_from("<ff", b, 24)
            recs.append({"Surface": names(skey), "Effect": names(ekey) if ekey else None, "Min": mn, "Max": mx})
            if ekey:
                effect_keys.add(ekey)
        out["Actions"][a] = recs

    groups = set()
    for k in sorted(effect_keys):
        if (EF, k) not in vault.collections:
            continue
        r = vault.resolved(EF, k)
        g = (r.get("emittergroup") or {}).get("collection")
        e = {"EmitterQuadratic": r.get("EmitterQuadratic", [0.0, 1.0, 0.0, 0.0]),
             "AudioQuadratic": r.get("AudioQuadratic", [0.0, 1.0, 0.0, 0.0]),
             "VisualCullDist": r.get("VisualCullDist", 0.0), "AudioCullDist": r.get("AudioCullDist", 0.0),
             "InheritVelocity": r.get("InheritVelocity", 0.0), "Group": g, "Audio": {}}
        for side in ("DEFAULT", "FRONT", "REAR", "SIDE", "TOP", "BOTTOM"):
            ref = r.get("AudioFX_" + side)
            if isinstance(ref, dict) and ref.get("collection"):
                e["Audio"][side] = {"Class": ref.get("class"), "Collection": ref.get("collection")}
        out["Effects"][names(k)] = e
        if g and not g.startswith("0x"):
            groups.add(g)

    # SimSurface::GetParentSurface = herencia de la colección (EffectLookup::Init recorre la cadena)
    for s in COLLISION_SURFACES:
        if (S, v.hash32(s)) in vault.collections:
            r = vault.resolved(S, v.hash32(s))
            out["Surfaces"][s] = {"Chain": r.get("_inherits", [s]), "WorldFriction": r.get("WORLD_FRICTION", 1.0),
                                  "GroundFriction": r.get("GROUND_FRICTION", 1.0)}

    export_groups(out, groups, vault, names, enum, ranges, assets)
    dst = os.path.join(assets, "data", "fx", "collisionfx_%s.json" % car)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("escrito", dst, "| efectos", list(out["Effects"]), "| grupos", list(out["Groups"]))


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

    export_groups(out, groups, vault, names, enum, ranges, assets)

    if (C, v.hash32(car)) in vault.collections:
        r = vault.resolved(C, v.hash32(car))
        out["Car"] = {"Name": car, "TireSkidWidth": r["TireSkidWidth"], "SlipFX": r["SlipFX"], "SkidFX": r["SkidFX"]}

    dst = os.path.join(assets, "data", "fx", "tirefx_%s.json" % car)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("escrito", dst, "| grupos", list(out["Groups"]), "| emisores", len(out["Emitters"]), "| sprites", list(out["Sprites"]))

    export_car_fx(assets, car, vault, names, enum, ranges)
    export_collision_fx(assets, car, vault, names, enum, ranges)


if __name__ == "__main__":
    main()
