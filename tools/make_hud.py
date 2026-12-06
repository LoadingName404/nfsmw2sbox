"""HUD de manejo (tarea 08): texturas y layout del tacómetro, velocímetro, nitro y turbo de NFS:MW PC.

Fuentes (copia limpia del juego):
- Layout: paquete FEng HUD_SingleRace.fng (GLOBAL/InGameB.bun, chunk 0x30203) leído con tools/feng.py. Se exportan
  los subárboles que actualizan Tachometer, Speedometer, NitrousGauge y TurboMeter (Frontend/HUD/Fe*.cpp):
  GaugeCluster, SpeedometerGroup, el grupo del nitro (0x87C38E97), la barra del nitro (multiimagen 0xEDFB6D37) y
  TURBO_GROUP. Pose = clave base del script Init (como FEPackageReader al cargar).
- Texturas: el HUD de carrera de PC siempre carga GLOBAL/HUDS_Custom_XX.bin (HudResourceManager::
  GetCustomHudTexPackFilename @ 0058c8b0, XX = 00 sin piezas de HUD) y LoadedCustomHudTexturesCallback (@ 0058c930)
  cambia la textura de 5 objetos: TACH_FILL_00, <rpm>_LINES_00, TURBO_LINES_00, TACH_NEEDLE_00, TURBO_NEEDLE_00.
  El resto sale de HUDTEXRACE.BIN (Redline_Color/REDLINE_MASK, Meter_Backing2/HEATMETERMASKTOP) e InGameA.bun
  (Shift_Up_Icon, N20_Icon). Nombre de recurso FEng → textura = bStringHash(nombre en mayúsculas sin ".tga").

Ejes FEng: pantalla de 640×480 con el origen en el centro, Y hacia abajo. Imágenes: cuadrado unidad (−0,5..0,5)
escalado por Size, girado por el cuaternión (horario en pantalla) y trasladado a Pos. Se exporta cada objeto con
posición absoluta (suma de los grupos; ninguno de estos grupos gira ni escala), ángulo y escalas con signo
(Size negativo = espejo). Multiimagen (cFEngRender::RenderMultiImage): textura × máscara cuyas UV giran
PivotRot.z grados alrededor de (PivotRot.x, PivotRot.y) de la máscara (rotate_uvs).

Salida: <Assets>/mw/textures/hud/*.png y <Assets>/data/hud/hud_singlerace.json.
Uso: python -I tools/make_hud.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import feng  # noqa: E402
import tpk  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GAME = os.path.join(ROOT, "nfsmw original compiled", "GLOBAL")
HUD_CUST = 0  # HUDS_Custom_00 = HUD de serie

# objetos que el código del HUD busca por nombre (FEHashUpper) o por hash
NAMED = ["GaugeCluster", "3rdPersonNeedle", "RPM_REDLINE", "Shift_light", "TAC_Lines_7500", "3rdPersonGear",
         "3rdPersonSpeedUnits", "SpeedometerGroup", "SPEED_DIGIT_1", "SPEED_DIGIT_2", "SPEED_DIGIT_3",
         "TURBO_GROUP", "3rdperson_TurboDial", "TURBO_LINES"]
HASHED = {
    0x87C38E97: "NOS_GROUP",        # NitrousGauge: RegisterGroup(0x87C38E97)
    0x27DDF583: "NOS_ICON_GROUP",   # NitrousGauge::mpDataNosMeterIcon (scripts Init / 0x77031C70 / 0x03826A28)
    0xEDFB6D37: "NOS_BAR",          # NitrousGauge::mpNosMeterBar (multiimagen)
    0xCDFCE1B0: "RPM_REDLINE",      # HudResourceManager: FEngSetMultiImageRot(0xcdfce1b0, redlineRotation)
    0x05D19F25: "TACH_FILL",        # LoadedCustomHudTexturesCallback: TACH_FILL_XX
    0x309878BC: "TACH_LINES",       # <rpm>_LINES_XX (= TAC_Lines_7500)
    0xF0250DAC: "TACH_NEEDLE",      # TACH_NEEDLE_XX (= 3rdPersonNeedle)
    0xC62AD685: "TURBO_LINES",      # TURBO_LINES_XX
    0x6D5ECE44: "TURBO_NEEDLE",     # TURBO_NEEDLE_XX (= 3rdperson_TurboDial)
    0x074A2E77: "NOS_ICON",
}
ROOTS = ["GaugeCluster", "SpeedometerGroup", "NOS_GROUP", "NOS_BAR", "TURBO_GROUP"]

# textura de cada objeto: los 5 de LoadedCustomHudTexturesCallback y, para el resto, el recurso FEng
OBJ_TEX = {
    "TACH_FILL": "tach_fill_%02d" % HUD_CUST,
    "TACH_LINES": "@LINES",  # <ChooseMaxRpmTextureNumber>_lines_XX: lo elige el código según el auto
    "TACH_NEEDLE": "tach_needle_%02d" % HUD_CUST,
    "TURBO_LINES": "turbo_lines_%02d" % HUD_CUST,
    "TURBO_NEEDLE": "turbo_needle_%02d" % HUD_CUST,
}
# (archivo de textura del juego, nombre en el TPK) → png
EXPORT = [
    ("HUDS_Custom_%02d.bin" % HUD_CUST, ["TACH_FILL_%02d", "TACH_NEEDLE_%02d", "TURBO_LINES_%02d", "TURBO_NEEDLE_%02d",
                                          "7000_LINES_%02d", "8000_LINES_%02d", "9000_LINES_%02d", "10000_LINES_%02d"]),
    ("HUDTEXRACE.BIN", ["REDLINE_COLOR", "REDLINE_MASK", "METER_BACKING2", "HEATMETERMASKTOP"]),
    ("InGameA.bun", ["SHIFT_UP_ICON", "N20_ICON"]),
]
# scripts FEng que el código dispara (FEngSetScript) sobre estos objetos
SCRIPTS = {
    "Shift_light": [0x001744B3, 0x02DDC8F0],              # Init / encendida (Tachometer::Update)
    "NOS_ICON_GROUP": [0x001744B3, 0x77031C70, 0x03826A28],  # sin nitro / gastando / disponible (SetNos)
    "NOS_ICON": [0x001744B3, 0x03826A28],
    "HUD_ROOT": [0x5B0D9106, 0xBCBFCC87],                 # aparecer / desaparecer (600 ms)
}
HUD_ROOT_HASH = 0x5C7A5C8A  # grupo padre de GaugeCluster, nitro, velocímetro... con los scripts de fundido
FIELD = {0: "Color", 4: "Pivot", 7: "Pos", 10: "Rot", 14: "Size"}


def bstring_hash(s):
    h = 0xFFFFFFFF
    for c in s.encode("latin-1"):
        h = (h * 33 + c) & 0xFFFFFFFF
    return h


def export_textures(assets):
    out_dir = os.path.join(assets, "mw", "textures", "hud")
    os.makedirs(out_dir, exist_ok=True)
    by_hash = {}
    for fname, names in EXPORT:
        want = {(n % HUD_CUST if "%" in n else n) for n in names}
        for t in tpk.read(os.path.join(GAME, fname)):
            if t.name in want:
                tpk.write_png(os.path.join(out_dir, t.name.lower() + ".png"), t.width, t.height, tpk.decode(t))
                by_hash[t.hash] = t.name.lower()
                want.discard(t.name)
        if want:
            raise SystemExit("%s: faltan %s" % (fname, sorted(want)))
    print("texturas:", len(by_hash), "->", out_dir)
    return by_hash


def decompose(rot_q, size):
    """Matriz 2D del cuaternión (convención columna, Y abajo = horario) × escala → ángulo (°) y escalas con signo."""
    x, y, z, w = rot_q
    m00, m01 = 1 - 2 * (y * y + z * z), 2 * (x * y - z * w)
    m10, m11 = 2 * (x * y + z * w), 1 - 2 * (x * x + z * z)
    l00, l01, l10, l11 = m00 * size[0], m01 * size[1], m10 * size[0], m11 * size[1]
    sx = math.hypot(l00, l10)
    ang = math.atan2(l10, l00) if sx > 1e-6 else 0.0
    c, s = math.cos(ang), math.sin(ang)
    sy = -s * l01 + c * l11
    # comprobar que no hay cizalla (columnas ortogonales)
    assert abs(c * l01 + s * l11) < 1e-3 * max(1.0, abs(sy)), (rot_q, size)
    return math.degrees(ang), sx, sy


def script_json(ob, sid):
    s = next((v for v in ob["scripts"].values() if v.get("id") == sid), None)
    if s is None:
        raise SystemExit("objeto %08X sin script %08X" % (ob["hash"], sid))
    tracks = []
    for tr in s["tracks"]:
        field = FIELD.get(tr["offset"])
        if field not in ("Color", "Size"):
            continue  # Pos (solo cambia la profundidad) y el resto no se usan
        tracks.append({"Field": field, "Keys": [{"T": t, "V": v} for t, v in tr["keys"]]})
    return {"Id": "%08X" % sid, "Length": s["length"], "Loop": (s["flags"] & 3) == 1, "Tracks": tracks}


def main():
    assets = sys.argv[1]
    tex_by_hash = export_textures(assets)
    pkg = feng.parse(feng.packages(os.path.join(GAME, "InGameB.bun"))["HUD_SingleRace.fng"])
    names = dict(HASHED)
    for n in NAMED:
        names.setdefault(feng.fe_hash_upper(n), n)
    assert feng.fe_hash_upper("3rdPersonNeedle") == 0xF0250DAC and feng.fe_hash_upper("TAC_Lines_7500") == 0x309878BC
    objs = pkg["objects"]
    by_guid = {o["guid"]: o for o in objs if "guid" in o}
    for o in objs:
        o["nm"] = names.get(o.get("hash"), "%08X" % o.get("hash", 0))

    def ancestors(o):
        p = by_guid.get(o.get("parent"))
        while p is not None:
            yield p
            p = by_guid.get(p.get("parent"))

    def in_roots(o):
        return o["nm"] in ROOTS or any(a["nm"] in ROOTS for a in ancestors(o))

    elements = []
    for o in objs:
        if not in_roots(o) or o.get("type") not in ("Image", "MultiImage", "String"):
            continue
        d = o["data"]
        x, y, z = d["pos"]
        color = list(d["color"])
        parent = ""
        for a in ancestors(o):
            ad = a["data"]
            assert ad["rot"] == [0.0, 0.0, 0.0, 1.0] and ad["size"][:2] == [1.0, 1.0], a["nm"]
            x += ad["pos"][0]
            y += ad["pos"][1]
            z += ad["pos"][2]
            if a["nm"] in ("NOS_ICON_GROUP", "TURBO_GROUP") and not parent:
                parent = a["nm"]  # su color/visibilidad cambia en el juego: se aplica en el código
            elif a.get("hash") != HUD_ROOT_HASH:
                color = [round(c * ac / 255) for c, ac in zip(color, ad["color"])]
        ang, sx, sy = decompose(d["rot"], d["size"])
        el = {"Name": o["nm"], "Type": o["type"], "Parent": parent, "X": round(x, 3), "Y": round(y, 3),
              "Z": round(z, 3), "Rot": round(ang, 4), "Sx": round(sx, 4), "Sy": round(sy, 4), "Color": color}
        if o["type"] == "String":
            el.update(Text=o.get("text", ""), Justify=o.get("justify", 0), Font=o.get("texture", ""))
        else:
            tex = OBJ_TEX.get(o["nm"])
            if tex is None:
                res = o.get("texture", "")
                tex = tex_by_hash.get(bstring_hash(os.path.splitext(res)[0].upper()))
            if tex is None:
                print("  sin textura, se omite:", o["nm"], o.get("texture"), "alfa", color[3])
                continue
            el.update(Texture=tex, U0=d["uv"][0], V0=d["uv"][1], U1=d["uv"][2], V1=d["uv"][3])
            if o["type"] == "MultiImage":
                mask = tex_by_hash.get(o.get("multi_tex", {}).get("1"))
                um = d["uv_multi"]
                el.update(Mask=mask, MaskU0=um[0], MaskV0=um[1], MaskU1=um[6], MaskV1=um[7],
                          PivotRotX=d["pivot_rot"][0], PivotRotY=d["pivot_rot"][1], PivotRotZ=d["pivot_rot"][2])
        elements.append(el)

    scripts = {}
    for o in objs:
        key = "HUD_ROOT" if o.get("hash") == HUD_ROOT_HASH else o["nm"]
        if key in SCRIPTS:
            scripts[key] = [script_json(o, sid) for sid in SCRIPTS[key]]
    missing = set(SCRIPTS) - set(scripts)
    if missing:
        raise SystemExit("faltan scripts de %s" % sorted(missing))

    out = {
        "Source": "HUD_SingleRace.fng (InGameB.bun) + HUDS_Custom_%02d.bin, HUDTEXRACE.BIN, InGameA.bun" % HUD_CUST,
        "ScreenWidth": 640, "ScreenHeight": 480,
        "TextureFolder": "mw/textures/hud/",
        "LinesTexture": "%d_lines_" + "%02d" % HUD_CUST,
        "Elements": elements,
        "Scripts": [{"Object": k, "List": v} for k, v in scripts.items()],
    }
    path = os.path.join(assets, "data", "hud", "hud_singlerace.json")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("elementos:", len(elements), "->", path)
    for e in elements:
        print("  %-22s %-10s %-16s (%7.1f,%7.1f) z%6.1f rot%7.1f s(%6.1f,%6.1f) col%s %s" % (
            e["Name"], e["Type"], e.get("Texture", e.get("Text", "")), e["X"], e["Y"], e["Z"], e["Rot"], e["Sx"],
            e["Sy"], e["Color"], e.get("Mask", "")))


if __name__ == "__main__":
    main()
