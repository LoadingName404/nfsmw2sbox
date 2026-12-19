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
import make_decals  # noqa: E402
import tpk  # noqa: E402
import vlt_extract as v  # noqa: E402

GAME = os.path.join(HERE, "..", "nfsmw original compiled")
M2IN = 39.3701


from collision_geom import collision_geometry  # noqa: E402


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
        # tuneo 06: el alerón de serie de varios autos lleva la luz de freno central (CarRender.cpp ~2176: usa la misma
        # ReplaceBrakelightHash que izquierda y derecha). APROXIMACIÓN: siempre apagada (la textura de freno encendido
        # solo se cambia en la parte "brakelights" de izquierda y derecha, ver MWCarLights.BrakeOn).
        bsh("BRAKELIGHT_CENTRE"): bsh(k + "BRAKELIGHT_OFF"),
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


# eLightMaterialData (eLight.hpp), 30 floats desde +0x30 del chunk
LIGHT_FIELDS = ["DiffuseMinScale", "DiffuseMinR", "DiffuseMinG", "DiffuseMinB", "DiffuseMaxScale", "DiffuseMaxR", "DiffuseMaxG",
                "DiffuseMaxB", "DiffuseMinA", "DiffuseMaxA", "SpecularPower", "SpecularMinScale", "SpecularMinR", "SpecularMinG",
                "SpecularMinB", "SpecularMaxScale", "SpecularMaxR", "SpecularMaxG", "SpecularMaxB", "EnvmapPower", "EnvmapMinScale",
                "EnvmapMinR", "EnvmapMinG", "EnvmapMinB", "EnvmapMaxScale", "EnvmapMaxR", "EnvmapMaxG", "EnvmapMaxB", "MetallicScale",
                "SpecularHotSpot"]


def read_light_materials():
    """eLightMaterial de GLOBALB.BUN (chunk 0x135200, eLight.hpp): hash -> [nombre, DiffuseMinA, DiffuseMaxA, {campo: valor}]."""
    buf = open(os.path.join(GAME, "GLOBAL", "GLOBALB.BUN"), "rb").read()
    out = {}
    for c in bchunk.find_all(bchunk.parse(buf), 0x00135200):
        o = c.data_offset
        h, ver = struct.unpack_from("<II", buf, o + 0x0C)
        if ver != 3:
            continue
        name = buf[o + 0x14:o + 0x30].split(b"\0")[0].decode("latin-1")
        fields = dict(zip(LIGHT_FIELDS, struct.unpack_from("<30f", buf, o + 0x30)))
        out[h] = [name, fields["DiffuseMinA"], fields["DiffuseMaxA"], fields]
    data, sections = read_pc_consts.load_pe(os.path.join(GAME, "speed.exe"))
    for h, (amin, amax) in LIGHT_ALPHA_OVERRIDE.items():
        if h in out:
            out[h][1] = struct.unpack_from("<f", data, read_pc_consts.va_to_off(sections, amin))[0]
            out[h][2] = struct.unpack_from("<f", data, read_pc_consts.va_to_off(sections, amax))[0]
    return out


def light_alpha(lm):
    """Alfa del color difuso del vértice (oD0.w, saturado por vs_1_1) para un material de luz."""
    min_a, max_a = lm[1], lm[2]
    return min(max(min_a + LIGHT_NDOTV * (max_a - min_a) * 0.25, 0.0), 1.0)


# ---------------------------------------------------------------- brillo y reflejo (calidad de vida 01)
# Shader del auto de PC con envmap: efecto fx_2_0 de speed.exe en 0x5412F8 (parámetros SpecularMin/Range/Power,
# EnvmapMin/Range/Power, envmap_sampler cúbico), técnica sin sombras vs_1_1 @ 0x54B120 + ps_2_0 @ 0x54AD1C, desensamblados con
# D3DDisassemble. Con x = max(N·V, 0,01) y ao = saturate(2 · rojo del color de vértice):
#   vs: oD1.rgb = (SpecularMin + x^SpecularPower · SpecularRange) · ao     color del especular
#       oD1.a   = (EnvmapMin.x + x^EnvmapPower · EnvmapRange.x) · ao        fuerza del envmap (solo el canal x)
#       oD0.a   = alfa del difuso (light_alpha)
#   ps: color = difuso · textura + oD0.a · oD1.rgb · 2 · (R·V)^16           Phong con exponente FIJO 16 (R = reflejo de la luz)
#       final = color · sombra + cubo(reflejo del ojo, sin desenfoque) · oD1.a · oD0.a · 0,5
# FUN_006c76e0 (PC) arma las constantes: Min = escala · RGB, Range = Max − Min; el especular × TimeOfDay[+0x60] y el envmap × 1
# (× 0,5 sin shaders); SpecularPower × [0x9018E0] y EnvmapPower × [0x9018DC], los dos 1,0 en el exe. MetallicScale y
# SpecularHotSpot no se usan en PC.
# Traducción a PBR (complex.vfx = core/shaders/standard.shader desde el motor 26.12.18: GGX, Schlick, reflejos de las sondas):
#   s = fuerza del brillo especular = 2 · especular(x) · alfa del difuso
#   r = fuerza del reflejo          = 0,5 · envmap(x)   · alfa del difuso
#   con x = LIGHT_NDOTV y especular(x) = media RGB de Min + x^Power · Range.
#   metalicidad: un dieléctrico PBR ya refleja F_DIELECTRIC (Schlick con F0 = 0,04 en N·V = 0,5); el reflejo de MW por encima de
#     eso sale de F0 = lerp(0,04, albedo, metal) ≈ metal (albedo ≈ 1): metal = (r − F_DIELECTRIC) / (1 − F_DIELECTRIC).
#   rugosidad del brillo: misma relación pico especular / difuso. Cook-Torrance de frente con GGX: pico = D·F/4 = 0,01/(π·α²) y
#     difuso = albedo/π → s = 0,01/α² → α = 0,1/√s, rugosidad (perceptual, α = rugosidad²) = √0,1 · s^(−1/4) (1 sin brillo).
#   rugosidad del reflejo: el envmap de MW se lee sin desenfoque (espejo), así que cuanto más reflejo, más liso: × (1 − r/F_DIELECTRIC).
# APROXIMACIÓN: complex no varía especular ni reflejo con el ángulo de vista (se toma N·V = 0,5, como el alfa); el reflejo de MW
# es aditivo y sin tinte y el metal PBR lo tiñe con el albedo y apaga el difuso; el lóbulo del brillo no es el Phong 16 de MW
# (se iguala el pico, no el ancho); TimeOfDay[+0x60] (escala del especular según la hora) se toma 1; el ao del color de vértice
# no entra (lo aplica la malla).
F_DIELECTRIC = 0.04 + 0.96 * (1.0 - LIGHT_NDOTV) ** 5


def light_pbr(lm):
    """(rugosidad, metalicidad) de complex.vfx para un material de luz (ver arriba)."""
    f = lm[3] if len(lm) > 3 else None
    if f is None:
        return 0.5, 0.0   # sin datos: lo que usa complex sin TextureRoughness (default_rough.tga gris 128, factor 1)
    x = LIGHT_NDOTV
    a = light_alpha(lm)

    def curve(lo, hi, power):
        return lo + (x ** power) * (hi - lo)

    def rgb(kind, end):
        return f[kind + end + "Scale"] * (f[kind + end + "R"] + f[kind + end + "G"] + f[kind + end + "B"]) / 3.0

    s = 2.0 * curve(rgb("Specular", "Min"), rgb("Specular", "Max"), f["SpecularPower"]) * a
    r = 0.5 * curve(f["EnvmapMinScale"] * f["EnvmapMinR"], f["EnvmapMaxScale"] * f["EnvmapMaxR"], f["EnvmapPower"]) * a
    metal = min(max((r - F_DIELECTRIC) / (1.0 - F_DIELECTRIC), 0.0), 1.0)
    rough = min(0.1 ** 0.5 * s ** -0.25, 1.0) if s > 1e-6 else 1.0
    rough *= min(max(1.0 - r / F_DIELECTRIC, 0.0), 1.0)
    return round(rough, 3), round(metal, 3)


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


def export_texture(t, texdir, matdir, rel, name, matname=None, k=1.0, pbr=None):
    """Escribe la PNG (y la máscara si hace falta) y el .vmat según los flags del juego. matname/k: material con
    el alfa de un material de luz (light_alpha); pbr = (rugosidad, metalicidad) del material de luz (light_pbr; None = lo
    que usa complex por defecto). Devuelve la ruta del .vmat."""
    matname = matname or name
    rgba = tpk.decode(t)
    png = os.path.join(texdir, name + ".png")
    if png not in _written_pngs:   # una textura con varios materiales de luz se escribe una vez
        tpk.write_png(png, t.width, t.height, rgba)
        _written_pngs.add(png)
    mode = material_mode(t)
    mask = None
    if mode != "opaque":
        write_mask(os.path.join(texdir, matname + "_alpha.png"), t.width, t.height, rgba, k)
        mask = rel + "tex/" + matname + "_alpha.png"
    rough, metal = pbr if pbr is not None else (None, 0.0)
    vmat(os.path.join(matdir, matname + ".vmat"), rel + "tex/" + name + ".png", mode, mask, metal=metal, rough=rough)
    return rel + "mat/" + matname + ".vmat"


_written_pngs = set()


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


def solid_groups(s, matname, mirror=False, dy=0.0):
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
            if any(vi >= len(s.verts) or not (abs(s.verts[vi][0][0]) + abs(s.verts[vi][0][1]) + abs(s.verts[vi][0][2]) < 1e4) for vi in face):
                continue   # tuneo 06: algunos sólidos del juego traen un índice = nº de vértices o un vértice basura (911TURBO_KIT02_DECAL_LEFT_QUARTER_*): se salta el triángulo
            if mirror:
                face = (face[0], face[2], face[1])
            for vi in face:
                if vi not in remap:
                    (px, py, pz), (nx, ny, nz), col, (u, vv) = s.verts[vi]
                    py += dy   # tarea 19: corrimiento en Y (m) antes de reflejar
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
                "COPLIGHTORANGE",
                # tuneo 05: donde van alerón y toma de techo universales (sólido BASE, CarRender.cpp ~1880)
                "SPOILER", "SPOILER2", "ROOF_SCOOP"]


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
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    assets, car = args[0], args[1]
    # tuneo 02: el color de serie sale de tools/carparts.py (ranura Paint) y MWCarModel lo aplica al aparecer sobre una copia local
    # del material; el .vmat de la carrocería queda en blanco (antes: gris fijo B9BCC2)
    paint = args[2] if len(args) > 2 else "FFFFFF"
    # tuneo 06: con las piezas propias del auto (kits, capós, alerón de serie; tools/make_car_parts.py); --sin-piezas = como antes
    # --sin-compartidas = sin alerones universales, tomas de techo ni llantas de marca (carpetas CARS/SPOILER*, ROOF, WHEELS)
    export(assets, car, paint, parts="--sin-piezas" not in sys.argv, shared="--sin-compartidas" not in sys.argv)


def export(assets, car, paint="FFFFFF", split=None, extra=None, parts=False, shared=True):
    """Exporta el modelo de un auto. Tuneo 06: parts=True saca las piezas propias del auto (tools/make_car_parts.py: kits de
    carrocería, capós, alerón) como partes aparte del .mwm y escribe data/parts/parts_<auto>.json (sin piezas que elegir, lo
    borra). Tuneo 05 (tools/make_test_parts.py, piezas de prueba a mano; con split/extra no se usa parts):
    split = [(parte, [sólidos completos, p. ej. "911TURBO_KIT00_BODY_A"])]: esos sólidos salen de "body" y van como partes
    propias del .mwm (piezas de una ranura de MWCarModel). extra = [(parte, "CARS/SPOILER_PORSCHES", sólido)]: un sólido de
    otra carpeta de CARS (piezas compartidas), con las texturas de esa carpeta."""
    split = split or []
    extra = extra or []
    CAR = car.upper()
    outdir = os.path.join(assets, "mw", "cars", car)
    texdir = os.path.join(outdir, "tex")
    matdir = os.path.join(outdir, "mat")
    os.makedirs(texdir, exist_ok=True)
    os.makedirs(matdir, exist_ok=True)
    rel = "mw/cars/%s/" % car

    solids = {s.name: s for s in geometry.read(os.path.join(GAME, "CARS", CAR, "GEOMETRY.BIN"))}
    names = v.Names()
    vault = v.Vault(os.path.join(GAME, "GLOBAL", "attributes.bin"), names)
    ecar = vault.resolved(v.hash32("ecar"), v.hash32(car))
    body_extra = []
    parts_data = None
    if parts and not split and not extra:
        import make_car_parts
        pl = make_car_parts.plan(car, ecar, {n: x for n, x in solids.items() if n.endswith("_A")}, shared)
        split, extra, body_extra, parts_data = pl["split"], pl["extra"], pl["body_extra"], pl["data"]
    # tuneo 07: modelos de calcomanía del auto (ventanas, puertas y paneles por kit) como partes aparte del .mwm
    decal_split, decal_data = make_decals.plan(car, set(solids))
    split = list(split) + decal_split
    # (después del plan de piezas: las llantas, alerones y techos compartidos traen texturas de sus carpetas)
    # texturas disponibles: del auto, compartidas de autos, globales
    textures = {}
    extra_dirs = sorted(set(d for _, d, _ in extra))
    for f in ["CARS/%s/TEXTURES.BIN" % CAR] + ["%s/TEXTURES.BIN" % d for d in extra_dirs] +              ["CARS/TEXTURES.BIN", "GLOBAL/GLOBALB.BUN", "GLOBAL/InGameA.bun"]:
        for t in tpk.read(os.path.join(GAME, f)):
            textures.setdefault(t.hash, t)
    aliases = texture_aliases(car)
    skin = bsh(CAR + "_SKIN1")
    # tuneo 05: alerones y tomas de techo compartidos usan SPOILER_SKIN1 / ROOF_SKIN, que el juego cambia por la piel del auto
    # (MasterReplacementTextureTable REPLACETEX_SPOILER/ROOF_SCOOP, CarRender.cpp ~1202 y ~2011). APROXIMACIÓN: la versión de
    # carbono (_CF) usa otra textura en el juego; aquí, la pintura.
    aliases.setdefault(bsh("SPOILER_SKIN1"), skin)
    aliases.setdefault(bsh("ROOF_SKIN"), skin)
    # tuneo 06: el grupo grande de las tomas de techo que no son de carbono (253 de 269 triángulos en ROOF_STYLE01_A) usa la textura 0xDDA11455,
    # que no está en ningún archivo ni se encontró su nombre; en las _CF esa misma ranura es CARBONFIBRE. APROXIMACIÓN: = pintura del auto.
    aliases.setdefault(0xDDA11455, skin)

    exported = {}
    modes = {}
    missing = {}  # solido -> hashes de textura que no están en ningún TEXTURES.BIN (el grupo no se exporta)
    cur_solid = [""]

    lights = read_light_materials()
    default_light = next((v for v in lights.values() if v[0] == "DEFAULT"), ["DEFAULT", 1.0, 1.0])
    light_of = {}   # hash de textura -> primer material de luz con que se dibuja (para la luz de freno encendida)
    by_look = {}    # (textura, alfa, (rugosidad, metalicidad)) -> nombre del .vmat
    _written_pngs.clear()

    def material(h, light=0):
        """Material de una textura dibujada con un material de luz (hash de la tabla 0x00134013 del sólido). Un
        hash que no está en GLOBALB.BUN da el material por defecto, como elGetLightMaterial."""
        h = aliases.get(h, h)
        if h == skin:
            name = "paint"
            if name not in exported:
                r, g, b = (int(paint[i:i + 2], 16) / 255 for i in (0, 2, 4))
                tpk.write_png(os.path.join(texdir, "white.png"), 4, 4, bytes([255, 255, 255, 255]) * 16)
                # tarea 17: textura de rugosidad constante 0,5 (la inversión de la compilación la deja igual). El shader complex
                # (Borealis) calcula rugosidad = 1 - textura × g_flRoughnessScaleFactor: con 0,5, MWCarPaint pone el factor
                # 2·(1 - rugosidad) y cubre el rango 0..2 del factor sin saturar. Si se cambia, cambiar carparts.PAINT_VMAT_ROUGHNESS (va en la
                # ranura Paint para MWCarPaint).
                vmat(os.path.join(matdir, "paint.vmat"), rel + "tex/white.png", metal=0.6, rough=0.5, tint=(r, g, b))
                modes[name] = "opaque"
                exported[name] = rel + "mat/paint.vmat"
            return exported[name]
        if h in make_decals.DUMMIES:
            # tuneo 07: hueco de un modelo de calcomanía; vacío = DEFAULTALPHA (no se ve). MWCarDecals le cambia la textura.
            name = make_decals.DUMMIES[h]
            if name not in exported:
                tpk.write_png(os.path.join(texdir, "decal_empty.png"), 4, 4, bytes([0, 0, 0, 0]) * 16)
                tpk.write_png(os.path.join(texdir, "decal_empty_alpha.png"), 4, 4, bytes([0, 0, 0, 255]) * 16)
                vmat(os.path.join(matdir, name + ".vmat"), rel + "tex/decal_empty.png", "translucent", rel + "tex/decal_empty_alpha.png")
                modes[name] = "calcomanía"
                exported[name] = rel + "mat/" + name + ".vmat"
            return exported[name]
        t = textures.get(h)
        if t is None:
            missing.setdefault(cur_solid[0], set()).add(h)
            return None
        name = t.name.lower() + ("_%08x" % t.hash if t.name.endswith("_BRAKE") or t.name.endswith("_HEADL") else "")
        # el alfa del material de luz solo importa si la textura usa alfa (alpha test o mezcla); rugosidad y metalicidad
        # (calidad de vida 01) siempre: un .vmat por textura y material de luz
        lm = lights.get(light, default_light)
        light_of.setdefault(h, lm)
        k = light_alpha(lm) if material_mode(t) != "opaque" else 1.0
        pbr = light_pbr(lm)
        key = (name, round(k, 4), pbr)
        if key in by_look:   # otro material de luz que da lo mismo con esta textura: el mismo .vmat
            return exported[by_look[key]]
        matname = name + "__" + lm[0].lower()
        by_look[key] = matname
        if matname not in exported:
            exported[matname] = export_texture(t, texdir, matdir, rel, name, matname, k, pbr)
            modes[matname] = "%s%s rug %.2f met %.2f" % (material_mode(t), " alfa x%.3f" % k if k != 1.0 else "", pbr[0], pbr[1])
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
    split_solids = set(n for _, names in split for n in names)
    body_parts = [b for b in body_parts if b.name not in split_solids] + [solids[n] for n in body_extra if n in solids]
    brake_parts = lod_a(["KIT00_LEFT_BRAKELIGHT", "KIT00_RIGHT_BRAKELIGHT"])

    def merged(solid_list, mirror=False, dy=0.0):
        acc = {}
        for s in solid_list:
            cur_solid[0] = s.name
            for m, vs, ix in solid_groups(s, material, mirror, dy):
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
    # tarea 19: el freno no va en el origen de la llanta: CarRenderInfo (~1475-1483, ~3374) lo corre hacia adentro el Y del
    # marcador FRONT_BRAKE / REAR_BRAKE del modelo de la llanta (WheelBrakeMarkerY; sin trasero, el delantero). Se hornea en
    # la malla (la derecha, +Y = adentro; la izquierda se refleja después). Con llantas de tuneo, MWCarModel corre la diferencia.
    tm = {h: mt[13] for h, mt in tire.markers}
    brake_y = [tm.get(bsh("FRONT_BRAKE"), 0.0)]
    brake_y.append(tm.get(bsh("REAR_BRAKE"), brake_y[0]))
    parts = [
        ("body", merged(body_parts)),
        ("brakelights", merged(brake_parts)),
        # la geometría de rueda/freno del juego es la del lado derecho (Y negativa hacia afuera); la izquierda se refleja
        ("tire_left", merged([tire], mirror=True)),
        ("tire_right", merged([tire])),
        ("brake_front_left", merged([front_brake], mirror=True, dy=brake_y[0])),
        ("brake_front_right", merged([front_brake], dy=brake_y[0])),
        ("brake_rear_left", merged([rear_brake], mirror=True, dy=brake_y[1])),
        ("brake_rear_right", merged([rear_brake], dy=brake_y[1])),
    ]
    for name, solid_names in split:
        parts.append((name, merged([solids[n] for n in solid_names if n in solids])))
    other_dirs = {}   # carpeta compartida -> sólidos (se lee una vez: las llantas son 164 sólidos de la misma carpeta)
    for name, d, solid_name in extra:
        if d not in other_dirs:
            other_dirs[d] = {x.name: x for x in geometry.read(os.path.join(GAME, *d.split("/"), "GEOMETRY.BIN"))}
        parts.append((name, merged([other_dirs[d][solid_name]])))
    # tuneo 06: lista de piezas del auto (ranuras de MWCarParts); un auto sin nada que elegir no lleva el archivo
    parts_path = os.path.join(assets, "data", "parts", "parts_%s.json" % car)
    if parts_data is not None:
        os.makedirs(os.path.dirname(parts_path), exist_ok=True)
        with open(parts_path, "w", encoding="utf-8") as f:
            json.dump(parts_data, f, indent=2)
    elif parts and os.path.exists(parts_path):
        os.remove(parts_path)
    decals_path = os.path.join(assets, "data", "decals", "decals_%s.json" % car)
    if decal_data is not None:
        os.makedirs(os.path.dirname(decals_path), exist_ok=True)
        with open(decals_path, "w", encoding="utf-8") as f:
            json.dump(decal_data, f, indent=1)
    elif os.path.exists(decals_path):
        os.remove(decals_path)
    write_mwm(os.path.join(outdir, car + ".mwm"), parts)

    # luz de freno encendida
    on = textures.get(bsh(CAR + "_KIT00_BRAKELIGHT_ON"))
    off_mat = material(bsh(CAR + "_KIT00_BRAKELIGHT_OFF"))
    on_mat = None
    if on:
        # MWCarModel cambia el material de toda la parte "brakelights" por este: va con el material de luz de la apagada
        off_lm = light_of.get(aliases.get(bsh(CAR + "_KIT00_BRAKELIGHT_OFF"), bsh(CAR + "_KIT00_BRAKELIGHT_OFF")), default_light)
        on_name = "brakelight_on__" + off_lm[0].lower()
        k = light_alpha(off_lm) if material_mode(on) != "opaque" else 1.0
        on_mat = export_texture(on, texdir, matdir, rel, "brakelight_on", on_name, k, light_pbr(off_lm))
        exported[on_name] = on_mat
        modes[on_name] = material_mode(on)

    # calidad de vida 01: los .vmat cambiaron de nombre (textura__material de luz); los viejos se publicarían igual
    # (make_addon_data y make_car_project listan mat/*.vmat): se borran los que este modelo ya no usa
    keep = set(os.path.basename(p) for p in exported.values())
    for fn in os.listdir(matdir):
        base = fn[:-len(".meta")] if fn.endswith(".meta") else fn[:-len("_c")] if fn.endswith(".vmat_c") else fn
        if base.endswith(".vmat") and base not in keep:
            os.remove(os.path.join(matdir, fn))

    model_name = vault.resolved(v.hash32("pvehicle"), v.hash32(car)).get("MODEL") or CAR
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
        "BrakeMarkerY": brake_y,                     # tarea 19: lo que ya lleva horneado el freno de serie (m, [delante, detrás])
        # tarea 11: marcadores de posición (ePositionMarker) de las piezas LOD A, como los recorre
        # CarRenderInfo::CreateCarLightFlares / GetEmitterPositions. Matrix = bMatrix4 (filas v0..v3, v3 = posición;
        # ejes del modelo). Luces: LEFT/RIGHT_HEADLIGHT, _BRAKELIGHT, _REVERSE; escapes: EXHAUST, LEFT/RIGHT_EXHAUST.
        "Markers": markers(solids, CAR),
        # tarea 14: geometría de choque del juego (CollisionGeometry::Lookup(pvehicle.MODEL), tools/collision_geom.py)
        "Collision": collision_geometry(model_name),
    }
    with open(os.path.join(outdir, car + ".json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=2)

    tris = sum(len(ix) // 3 for _, gs in parts for _, _, ix in gs)
    print("modelo:", car, "| partes", [p for p, _ in parts], "| triángulos", tris, "| materiales", sorted(exported))
    print("modos:", ", ".join("%s=%s" % kv for kv in sorted(modes.items())))
    if parts_data:
        print("piezas:", ", ".join("%s %d" % (sl["Name"], len(sl["Parts"])) for sl in parts_data["Slots"]))
    # solo las piezas de tuneo: las ventanas y los vidrios de luces de siempre usan texturas que el juego reemplaza al dibujar
    part_solids = set(n for _, names in split for n in names) | set(body_extra) | set(x[2] for x in extra)
    for sname, hs in sorted(missing.items()):
        if sname not in part_solids:
            continue
        print("AVISO: %s: sin textura %s (grupo no exportado)" % (sname, ", ".join("%08X" % h for h in sorted(hs))))
    print("caja del modelo:", info["BoundsMin"], info["BoundsMax"])


if __name__ == "__main__":
    main()
