"""
Exporta el modelo de un auto de NFS:MW para s&box (mallas construidas en tiempo de ejecución por MWCarModel.cs).

Salida en <assets>/mw/cars/<auto>/:
  <auto>.mwm   mallas por pieza y grupo de material (binario, ver write_mwm)
  <auto>.json  posiciones de ruedas (ecar.TireOffsets), caja del modelo, materiales de luces
  tex/*.png    texturas usadas
  mat/*.vmat   un material por textura (+ pintura)

Uso: python make_car_model.py <assets_sbox> <auto> [color_pintura_hex]
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bchunk  # noqa: E402
import geometry  # noqa: E402
import read_pc_consts  # noqa: E402
import tpk  # noqa: E402
import vlt_extract as v  # noqa: E402

GAME = os.path.join(HERE, "..", "nfsmw original compiled")
M2IN = 39.3701


def bsh(s):
    """bStringHash del juego (hash de nombres de texturas y piezas)."""
    h = 0xFFFFFFFF
    for c in s.encode("latin-1"):
        h = (h * 33 + c) & 0xFFFFFFFF
    return h


# piezas genéricas que el juego reemplaza por las del auto
def texture_aliases(car):
    k = car.upper() + "_KIT00_"
    return {
        bsh("HEADLIGHT_LEFT"): bsh(k + "HEADLIGHT_ON"),
        bsh("HEADLIGHT_RIGHT"): bsh(k + "HEADLIGHT_ON"),
        bsh("HEADLIGHT_GLASS_LEFT"): bsh(k + "HEADLIGHT_GLASS_ON"),
        bsh("HEADLIGHT_GLASS_RIGHT"): bsh(k + "HEADLIGHT_GLASS_ON"),
        bsh(k + "HEADLIGHT_GLASS_OFF"): bsh(k + "HEADLIGHT_GLASS_ON"),
        bsh("BRAKELIGHT_LEFT"): bsh(k + "BRAKELIGHT_OFF"),
        bsh("BRAKELIGHT_RIGHT"): bsh(k + "BRAKELIGHT_OFF"),
    }


# Umbral del alpha test del juego: FUN_006c68b0 (PC, preparar textura) con AlphaUsageType == 1 (PUNCHTHRU) llama a
# FUN_006c67c0(1, 0x5f) = D3DRS_ALPHATESTENABLE 1, D3DRS_ALPHAREF 0x5F.
ALPHA_REF = 0x5F / 255.0


def material_mode(t):
    """
    Modo de mezcla de una textura según su TextureInfo, como FUN_006c68b0 (PC):
      AlphaUsageType 1 (PUNCHTHRU) -> alpha test (ref 0x5F)
      AlphaBlendType 0 (SRCCOPY)   -> opaco (aunque la textura tenga canal alfa)
      AlphaBlendType 1 (BLEND)     -> SRCALPHA / INVSRCALPHA = translúcido
      2 (ADDATIVE) y otros         -> APROXIMACIÓN: translúcido (no hay texturas así en el auto)
    """
    if t.alpha_usage == 1:
        return "alpha_test"
    if t.alpha_blend == 0:
        return "opaque"
    return "translucent"


# ---------------------------------------------------------------- light materials (tarea 16)
# Alfa del color difuso por material de luz. Shader del auto de PC (vs_1_1 en speed.exe, desensamblado con
# D3DDisassemble): oD0 = DiffuseMin + max(N·V, 0.01) · DiffuseRange, con V = dirección al ojo; el pixel shader hace
# alfa = alfa de la textura · oD0.w. FUN_006c76e0 (PC) arma DiffuseMin.w = DiffuseMinA y
# DiffuseRange.w = (DiffuseMaxA − DiffuseMinA) · 0.25. eLightMaterialPlatInterface::UpdatePlatInfo (PC @ 006be1b0)
# además pisa DiffuseMinA/MaxA de algunos materiales con constantes del exe:
LIGHT_ALPHA_OVERRIDE = {  # hash del material -> (dirección de DiffuseMinA, dirección de DiffuseMaxA)
    0x89F23A14: (0x8F91E8, 0x8F91F8), 0x89946400: (0x8F91E8, 0x8F91F8),
    0x3ED70C43: (0x8F91E4, 0x8F91F4), 0x12C9453C: (0x8F91E4, 0x8F91F4), 0x471A1DCA: (0x8F91E4, 0x8F91F4),
    0x8050CA3F: (0x8F91EC, 0x8F91FC), 0x8A616C4C: (0x8F91EC, 0x8F91FC), 0xD68EA0C1: (0x8F91EC, 0x8F91FC),
    0xD6EC76D5: (0x8F91EC, 0x8F91FC),
    0x33A26CB6: (0x8F9204, 0x8F9208), 0xA6348EE3: (0x8F9204, 0x8F9208),
    0x23E6A3F4: (0x8F91F0, 0x8F9200), 0x2388DD82: (0x8F91F0, 0x8F9200), 0x23E6B396: (0x8F91F0, 0x8F9200),
    0x6CF41096: (0x8F91F0, 0x8F9200), 0x8062E2C0: (0x8F91F0, 0x8F9200), 0x8CBE3497: (0x8F91F0, 0x8F9200),
    0x8CB694ED: (0x8F91F0, 0x8F9200), 0x8CB61DCD: (0x8F91F0, 0x8F9200), 0x8CB95E6B: (0x8F91F0, 0x8F9200),
    0x8CBC02EC: (0x8F91F0, 0x8F9200), 0xC9D2B801: (0x8F91F0, 0x8F9200), 0xB3645F81: (0x8F91F0, 0x8F9200),
}
# APROXIMACIÓN: complex.vfx no tiene alfa según el ángulo de vista; se usa N·V = 0,5 (media de N·V en el hemisferio
# visible). La diferencia entre de frente (N·V = 1) y rasante es (MaxA − MinA)·0,25 (WINDSHIELD: 0,475 / 0,30).
LIGHT_NDOTV = 0.5


def read_light_materials():
    """eLightMaterial de GLOBALB.BUN (chunk 0x135200, eLight.hpp): hash -> (nombre, DiffuseMinA, DiffuseMaxA)."""
    buf = open(os.path.join(GAME, "GLOBAL", "GLOBALB.BUN"), "rb").read()
    out = {}
    for c in bchunk.find_all(bchunk.parse(buf), 0x00135200):
        o = c.data_offset
        h, ver = struct.unpack_from("<II", buf, o + 0x0C)
        if ver != 3:
            continue
        name = buf[o + 0x14:o + 0x30].split(b"\0")[0].decode("latin-1")
        min_a, max_a = struct.unpack_from("<2f", buf, o + 0x30 + 0x20)
        out[h] = [name, min_a, max_a]
    data, sections = read_pc_consts.load_pe(os.path.join(GAME, "speed.exe"))
    for h, (amin, amax) in LIGHT_ALPHA_OVERRIDE.items():
        if h in out:
            out[h][1] = struct.unpack_from("<f", data, read_pc_consts.va_to_off(sections, amin))[0]
            out[h][2] = struct.unpack_from("<f", data, read_pc_consts.va_to_off(sections, amax))[0]
    return out


def light_alpha(lm):
    """Alfa del color difuso del vértice (oD0.w, saturado por vs_1_1) para un material de luz."""
    _, min_a, max_a = lm
    return min(max(min_a + LIGHT_NDOTV * (max_a - min_a) * 0.25, 0.0), 1.0)


def write_mask(path, w, h, rgba, k=1.0):
    """Máscara de alfa en gris (R=G=B=A=alfa). complex.vfx arma su alfa con Box(TextureTranslucency), que de una
    imagen RGBA toma un solo canal (el rojo): con la textura de color se recortaba lo oscuro (bajos, costado de las
    ruedas, luces de freno). k = alfa del color difuso del material de luz (light_alpha)."""
    m = bytearray(len(rgba))
    for i in range(3, len(rgba), 4):
        a = min(255, int(round(rgba[i] * k)))
        m[i - 3:i + 1] = bytes((a, a, a, 255))
    tpk.write_png(path, w, h, m)


def vmat(path, texture, mode="opaque", mask=None, metal=0.0, rough=None, tint=None):
    lines = ["// generado por tools/make_car_model.py", "", "Layer0", "{", '\tshader "complex.vfx"', ""]
    if mode == "translucent":
        lines += ['\tF_TRANSLUCENT 1', '\tTextureTranslucency "%s"' % mask]
    elif mode == "alpha_test":
        lines += ['\tF_ALPHA_TEST 1', '\tTextureTranslucency "%s"' % mask, '\tg_flAlphaTestReference "%.3f"' % ALPHA_REF]
    lines += ['\tTextureColor "%s"' % texture]
    if tint:
        lines += ['\tg_vColorTint "[%.3f %.3f %.3f 0.000000]"' % tint]
    lines += ['\tg_flMetalness "%.3f"' % metal]
    if rough is not None:
        lines += ['\tTextureRoughness "[%.3f %.3f %.3f 0.000000]"' % (rough, rough, rough)]
    lines += ["}", ""]
    with open(path, "w", encoding="utf-8", newline="\r\n") as f:
        f.write("\n".join(lines))


def export_texture(t, texdir, matdir, rel, name, matname=None, k=1.0):
    """Escribe la PNG (y la máscara si hace falta) y el .vmat según los flags del juego. matname/k: material con
    el alfa de un material de luz (light_alpha). Devuelve la ruta del .vmat."""
    matname = matname or name
    rgba = tpk.decode(t)
    tpk.write_png(os.path.join(texdir, name + ".png"), t.width, t.height, rgba)
    mode = material_mode(t)
    mask = None
    if mode != "opaque":
        write_mask(os.path.join(texdir, matname + "_alpha.png"), t.width, t.height, rgba, k)
        mask = rel + "tex/" + matname + "_alpha.png"
    vmat(os.path.join(matdir, matname + ".vmat"), rel + "tex/" + name + ".png", mode, mask)
    return rel + "mat/" + matname + ".vmat"


def write_mwm(path, parts):
    """
    "MWM1", u32 nPartes; por parte: str nombre, u32 nGrupos; por grupo: str material, u32 nVert, u32 nIdx,
    vértices (pos 3f pulgadas, normal 3f, uv 2f, color u32 RGBA), índices u32.  str = u16 largo + bytes.
    """
    def wstr(f, s):
        b = s.encode("utf-8")
        f.write(struct.pack("<H", len(b)) + b)

    with open(path, "wb") as f:
        f.write(b"MWM1" + struct.pack("<I", len(parts)))
        for name, groups in parts:
            wstr(f, name)
            f.write(struct.pack("<I", len(groups)))
            for mat, verts, idx in groups:
                wstr(f, mat)
                f.write(struct.pack("<II", len(verts), len(idx)))
                for (p, n, uv, c) in verts:
                    f.write(struct.pack("<8fI", p[0], p[1], p[2], n[0], n[1], n[2], uv[0], uv[1], c))
                f.write(struct.pack("<%dI" % len(idx), *idx))


def solid_groups(s, matname, mirror=False):
    """Agrupa triángulos por material; re-indexa vértices; pasa a pulgadas; opcionalmente refleja en Y."""
    out = {}
    for g in s.groups:
        if g.texture_index >= len(s.textures):
            continue
        light = s.shaders[g.light_index] if g.light_index < len(s.shaders) else 0
        mat = matname(s.textures[g.texture_index], light)
        if mat is None:
            continue
        verts, idx, remap = out.setdefault(mat, ([], [], {}))
        tri = s.indices[g.index_start:g.index_start + g.num_tris * 3]
        for t in range(0, len(tri) - 2, 3):
            face = tri[t:t + 3]
            if mirror:
                face = (face[0], face[2], face[1])
            for vi in face:
                if vi not in remap:
                    (px, py, pz), (nx, ny, nz), col, (u, vv) = s.verts[vi]
                    if mirror:
                        py, ny = -py, -ny
                    b, gg, r, a = col & 255, (col >> 8) & 255, (col >> 16) & 255, (col >> 24) & 255
                    remap[vi] = len(verts)
                    verts.append(((px * M2IN, py * M2IN, pz * M2IN), (nx, ny, nz), (u, vv), r | (gg << 8) | (b << 16) | (a << 24)))
                idx.append(remap[vi])
    return [(m, vs, ix) for m, (vs, ix, _) in out.items()]


MARKER_NAMES = ["LEFT_HEADLIGHT", "RIGHT_HEADLIGHT", "CENTRE_HEADLIGHT", "LEFT_BRAKELIGHT", "RIGHT_BRAKELIGHT",
                "CENTRE_BRAKELIGHT", "LEFT_REVERSE", "RIGHT_REVERSE", "EXHAUST", "LEFT_EXHAUST", "RIGHT_EXHAUST",
                "ENGINE", "COPLIGHTRED", "COPLIGHTBLUE", "COPLIGHTWHITE", "COPLIGHTBRIGHTRED", "COPLIGHTBRIGHTBLUE",
                "COPLIGHTORANGE"]


def markers(solids, CAR):
    names = {bsh(n): n for n in MARKER_NAMES}
    out = []
    for n, s in solids.items():
        if not (n.startswith(CAR + "_") and n.endswith("_A")):
            continue
        for h, m in s.markers:
            out.append({"Name": names.get(h, "0x%08X" % h), "Hash": h, "Solid": n, "Matrix": list(m)})
    return out


def main():
    assets, car = sys.argv[1], sys.argv[2]
    paint = sys.argv[3] if len(sys.argv) > 3 else "B9BCC2"
    CAR = car.upper()
    outdir = os.path.join(assets, "mw", "cars", car)
    texdir = os.path.join(outdir, "tex")
    matdir = os.path.join(outdir, "mat")
    os.makedirs(texdir, exist_ok=True)
    os.makedirs(matdir, exist_ok=True)
    rel = "mw/cars/%s/" % car

    # texturas disponibles: del auto, compartidas de autos, globales
    textures = {}
    for f in ["CARS/%s/TEXTURES.BIN" % CAR, "CARS/TEXTURES.BIN", "GLOBAL/GLOBALB.BUN", "GLOBAL/InGameA.bun"]:
        for t in tpk.read(os.path.join(GAME, f)):
            textures.setdefault(t.hash, t)
    aliases = texture_aliases(car)
    skin = bsh(CAR + "_SKIN1")

    solids = {s.name: s for s in geometry.read(os.path.join(GAME, "CARS", CAR, "GEOMETRY.BIN"))}
    exported = {}
    modes = {}

    lights = read_light_materials()
    default_light = next((v for v in lights.values() if v[0] == "DEFAULT"), ["DEFAULT", 1.0, 1.0])

    def material(h, light=0):
        """Material de una textura dibujada con un material de luz (hash de la tabla 0x00134013 del sólido). Un
        hash que no está en GLOBALB.BUN da el material por defecto, como elGetLightMaterial."""
        h = aliases.get(h, h)
        if h == skin:
            name = "paint"
            if name not in exported:
                r, g, b = (int(paint[i:i + 2], 16) / 255 for i in (0, 2, 4))
                tpk.write_png(os.path.join(texdir, "white.png"), 4, 4, bytes([255, 255, 255, 255]) * 16)
                vmat(os.path.join(matdir, "paint.vmat"), rel + "tex/white.png", metal=0.6, rough=0.3, tint=(r, g, b))
                modes[name] = "opaque"
                exported[name] = rel + "mat/paint.vmat"
            return exported[name]
        t = textures.get(h)
        if t is None:
            return None
        name = t.name.lower() + ("_%08x" % t.hash if t.name.endswith("_BRAKE") or t.name.endswith("_HEADL") else "")
        # el alfa del material de luz solo importa si la textura usa alfa (alpha test o mezcla)
        lm = lights.get(light, default_light)
        k = light_alpha(lm) if material_mode(t) != "opaque" else 1.0
        matname = name if k == 1.0 else name + "__" + lm[0].lower()
        if matname not in exported:
            exported[matname] = export_texture(t, texdir, matdir, rel, name, matname, k)
            modes[matname] = "%s (alfa x%.3f, %s)" % (material_mode(t), k, lm[0]) if k != 1.0 else material_mode(t)
        return exported[matname]

    def lod_a(prefix_list):
        return [solids[n] for n in solids if n.endswith("_A") and any(n.startswith(CAR + "_" + p) for p in prefix_list)]

    body_parts = lod_a(["BASE", "KIT00_BODY", "KIT00_FRONT_WINDOW", "KIT00_REAR_WINDOW", "KIT00_FRONT_LEFT_WINDOW",
                        "KIT00_FRONT_RIGHT_WINDOW", "KIT00_REAR_LEFT_WINDOW", "KIT00_REAR_RIGHT_WINDOW", "KIT00_INTERIOR",
                        "KIT00_LEFT_HEADLIGHT", "KIT00_RIGHT_HEADLIGHT",
                        # tarea 10: en el 911 Turbo el capó y los espejos son piezas aparte (en el BMW van en KIT00_BODY);
                        # un prefijo que el auto no tiene se ignora. KIT00_SPOILER es opcional (pieza instalable): no va.
                        "KIT00_HOOD", "KIT00_LEFT_SIDE_MIRROR", "KIT00_RIGHT_SIDE_MIRROR"])
    # el conductor de MW (KIT00_DRIVER) no se exporta: en Sandbox va sentado el personaje del jugador (tarea 16)
    brake_parts = lod_a(["KIT00_LEFT_BRAKELIGHT", "KIT00_RIGHT_BRAKELIGHT"])

    def merged(solid_list, mirror=False):
        acc = {}
        for s in solid_list:
            for m, vs, ix in solid_groups(s, material, mirror):
                verts, idx = acc.setdefault(m, ([], []))
                base = len(verts)
                verts.extend(vs)
                idx.extend(i + base for i in ix)
        return [(m, vs, ix) for m, (vs, ix) in acc.items()]

    tire = solids[CAR + "_KIT00_FRONT_TIRE_A"]
    front_brake = solids[CAR + "_KIT00_FRONT_BRAKE_A"]
    # CarRenderInfo (CarRender.cpp ~1832): si el auto no tiene REAR_BRAKE, atrás va el modelo del freno delantero
    # (Gallardo y otros).
    rear_brake = solids.get(CAR + "_KIT00_REAR_BRAKE_A", front_brake)
    parts = [
        ("body", merged(body_parts)),
        ("brakelights", merged(brake_parts)),
        # la geometría de rueda/freno del juego es la del lado derecho (Y negativa hacia afuera); la izquierda se refleja
        ("tire_left", merged([tire], mirror=True)),
        ("tire_right", merged([tire])),
        ("brake_front_left", merged([front_brake], mirror=True)),
        ("brake_front_right", merged([front_brake])),
        ("brake_rear_left", merged([rear_brake], mirror=True)),
        ("brake_rear_right", merged([rear_brake])),
    ]
    write_mwm(os.path.join(outdir, car + ".mwm"), parts)

    # luz de freno encendida
    on = textures.get(bsh(CAR + "_KIT00_BRAKELIGHT_ON"))
    off_mat = material(bsh(CAR + "_KIT00_BRAKELIGHT_OFF"))
    on_mat = None
    if on:
        on_mat = export_texture(on, texdir, matdir, rel, "brakelight_on")
        modes["brakelight_on"] = material_mode(on)

    names = v.Names()
    vault = v.Vault(os.path.join(GAME, "GLOBAL", "attributes.bin"), names)
    ecar = vault.resolved(v.hash32("ecar"), v.hash32(car))
    body = solids[CAR + "_KIT00_BODY_A"]
    (mnx, mny, mnz), (mxx, mxy, mxz) = body.bbox
    info = {
        "Mesh": rel + car + ".mwm",
        "TireOffsets": ecar["TireOffsets"],          # modelo, metros: x adelante, y izquierda, z, w = radio
        "BoundsMin": [mnx, mny, mnz],
        "BoundsMax": [mxx, mxy, mxz],
        "BrakeLightOff": off_mat,
        "BrakeLightOn": on_mat,
        "WheelSpokeCount": ecar.get("WheelSpokeCount", 0),
        # tarea 11: marcadores de posición (ePositionMarker) de las piezas LOD A, como los recorre
        # CarRenderInfo::CreateCarLightFlares / GetEmitterPositions. Matrix = bMatrix4 (filas v0..v3, v3 = posición;
        # ejes del modelo). Luces: LEFT/RIGHT_HEADLIGHT, _BRAKELIGHT, _REVERSE; escapes: EXHAUST, LEFT/RIGHT_EXHAUST.
        "Markers": markers(solids, CAR),
    }
    with open(os.path.join(outdir, car + ".json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=2)

    tris = sum(len(ix) // 3 for _, gs in parts for _, _, ix in gs)
    print("modelo:", car, "| partes", [p for p, _ in parts], "| triángulos", tris, "| materiales", sorted(exported))
    print("modos:", ", ".join("%s=%s" % kv for kv in sorted(modes.items())))
    print("caja del modelo:", info["BoundsMin"], info["BoundsMax"])


if __name__ == "__main__":
    main()
