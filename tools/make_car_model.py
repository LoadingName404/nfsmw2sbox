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
import geometry  # noqa: E402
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


TRANSLUCENT = {"WINDOW_FRONT", "WINDOW_MASK"}


def vmat(path, texture, translucent=False, alpha_test=False, metal=0.0, rough=None, tint=None):
    lines = ["// generado por tools/make_car_model.py", "", "Layer0", "{", '\tshader "complex.vfx"', ""]
    if translucent:
        lines += ['\tF_TRANSLUCENT 1', '\tTextureTranslucency "%s"' % texture]
    if alpha_test:
        lines += ['\tF_ALPHA_TEST 1', '\tTextureTranslucency "%s"' % texture, '\tg_flAlphaTestReference "0.500"']
    lines += ['\tTextureColor "%s"' % texture]
    if tint:
        lines += ['\tg_vColorTint "[%.3f %.3f %.3f 0.000000]"' % tint]
    lines += ['\tg_flMetalness "%.3f"' % metal]
    if rough is not None:
        lines += ['\tTextureRoughness "[%.3f %.3f %.3f 0.000000]"' % (rough, rough, rough)]
    lines += ["}", ""]
    with open(path, "w", encoding="utf-8", newline="\r\n") as f:
        f.write("\n".join(lines))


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
        mat = matname(s.textures[g.texture_index])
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

    def material(h):
        h = aliases.get(h, h)
        if h == skin:
            name = "paint"
            if name not in exported:
                r, g, b = (int(paint[i:i + 2], 16) / 255 for i in (0, 2, 4))
                tpk.write_png(os.path.join(texdir, "white.png"), 4, 4, bytes([255, 255, 255, 255]) * 16)
                vmat(os.path.join(matdir, "paint.vmat"), rel + "tex/white.png", metal=0.6, rough=0.3, tint=(r, g, b))
                exported[name] = rel + "mat/paint.vmat"
            return exported[name]
        t = textures.get(h)
        if t is None:
            return None
        name = t.name.lower() + ("_%08x" % t.hash if t.name.endswith("_BRAKE") or t.name.endswith("_HEADL") else "")
        if name not in exported:
            png = os.path.join(texdir, name + ".png")
            tpk.write_png(png, t.width, t.height, tpk.decode(t))
            has_alpha = t.fourcc in ("DXT3", "DXT5", "ARGB", "P8")
            vmat(os.path.join(matdir, name + ".vmat"), rel + "tex/" + name + ".png",
                 translucent=t.name in TRANSLUCENT, alpha_test=has_alpha and t.name not in TRANSLUCENT)
            exported[name] = rel + "mat/" + name + ".vmat"
        return exported[name]

    def lod_a(prefix_list):
        return [solids[n] for n in solids if n.endswith("_A") and any(n.startswith(CAR + "_" + p) for p in prefix_list)]

    body_parts = lod_a(["BASE", "KIT00_BODY", "KIT00_FRONT_WINDOW", "KIT00_REAR_WINDOW", "KIT00_FRONT_LEFT_WINDOW",
                        "KIT00_FRONT_RIGHT_WINDOW", "KIT00_REAR_LEFT_WINDOW", "KIT00_REAR_RIGHT_WINDOW", "KIT00_INTERIOR",
                        "KIT00_DRIVER", "KIT00_LEFT_HEADLIGHT", "KIT00_RIGHT_HEADLIGHT"])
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
    parts = [
        ("body", merged(body_parts)),
        ("brakelights", merged(brake_parts)),
        # la geometría de rueda/freno del juego es la del lado derecho (Y negativa hacia afuera); la izquierda se refleja
        ("tire_left", merged([tire], mirror=True)),
        ("tire_right", merged([tire])),
        ("brake_front_left", merged([solids[CAR + "_KIT00_FRONT_BRAKE_A"]], mirror=True)),
        ("brake_front_right", merged([solids[CAR + "_KIT00_FRONT_BRAKE_A"]])),
        ("brake_rear_left", merged([solids[CAR + "_KIT00_REAR_BRAKE_A"]], mirror=True)),
        ("brake_rear_right", merged([solids[CAR + "_KIT00_REAR_BRAKE_A"]])),
    ]
    write_mwm(os.path.join(outdir, car + ".mwm"), parts)

    # luz de freno encendida
    on = textures.get(bsh(CAR + "_KIT00_BRAKELIGHT_ON"))
    off_mat = material(bsh(CAR + "_KIT00_BRAKELIGHT_OFF"))
    on_mat = None
    if on:
        name = "brakelight_on"
        tpk.write_png(os.path.join(texdir, name + ".png"), on.width, on.height, tpk.decode(on))
        vmat(os.path.join(matdir, name + ".vmat"), rel + "tex/" + name + ".png", alpha_test=True)
        on_mat = rel + "mat/" + name + ".vmat"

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
    print("caja del modelo:", info["BoundsMin"], info["BoundsMax"])


if __name__ == "__main__":
    main()
