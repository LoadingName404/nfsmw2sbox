"""Convierte un modelo .mwm (tools/make_car_model.py) a los datos de malla del addon de Sandbox (tarea 15).

Los scripts .csx no pueden leer binarios (no hay BinaryReader, MemoryStream, BitConverter ni Stream.Read), pero sí los
píxeles de un PNG (Texture.Load + GetPixels: exactos, probado en la tarea 15). Por eso la malla va en dos archivos:
  - Assets/mw_addon/<auto>.mwm.json: índice chico (partes -> grupos con material, cantidades, posición en la imagen y
    rangos de cuantización). make_addon_data.py lo empaqueta como la ranura MwMesh (mw_addon/cars/<auto>/mwmesh.csx).
  - Assets/mw_addon/cars/<auto>/mwmesh.png: los datos binarios, RGBA 8 bits, WIDTH píxeles de ancho.
Antes (hasta la tarea 15) todo iba en el JSON (~81 B por vértice, ~14 MB por auto con las piezas) y, como los .csx viajan
como scripts, el host mandaba todo en la tabla de red "Scripts": con muchos autos el mensaje pasaba el límite del motor y el
que se unía quedaba trabado (BITACORA, "Tarea 15").

Formato 2 (lo lee MWCarModel.DecodeGroup):
  Índice: { "Format": 2, "Data": "<ruta del PNG>", "Width": W, "Parts": [ { "Name", "Groups": [ { "Material", "NV", "NI",
            "VOff", "IOff", "Pos": [minx, miny, minz, sx, sy, sz], "Uv": [minu, minv, su, sv], "VC": bool, "Rgba": uint } ] } ] }
  Vértice i del grupo: píxeles VOff + i*S (S = 5 con color por vértice, 4 si no), valores uint16 en little endian
  (r,g = el primero; b,a = el segundo):
    p0 = (x, y), p1 = (z, u), p2 = (v, nx), p3 = (ny, nz), p4 = color RGBA (solo con VC).
    x = min + q*s (cuantización por parte: dos grupos de la misma parte comparten la caja, sin grietas); u, v igual por
    grupo; n = (q - 32768) / 32767 (se normaliza al leer). Sin VC el color del grupo es "Rgba" (como el uint del .mwm).
  Índices: desde el píxel IOff, dos por píxel (r,g y b,a; uint16: ningún grupo de MW pasa de 65535 vértices).

Uso: python -I tools/make_mwm_json.py [auto] [--assets <Assets>]   (por defecto bmwm3gtre46 y el addon base)
     python -I tools/make_mwm_json.py <auto> --check   compara lo que se escribiría con el .mwm (error máximo)
Salida: <Assets>/mw_addon/<auto>.mwm.json y <Assets>/mw_addon/cars/<auto>/mwmesh.png
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
import tpk  # noqa: E402

WIDTH = 2048
FORMAT = 2


def read_mwm(path):
    """.mwm -> {"Parts": [{"Name", "Groups": [{"Material", "V": [pos3 nrm3 uv2]*nv, "C": [uint]*nv, "I": [int]}]}]}"""
    with open(path, "rb") as f:
        b = f.read()
    p = 0

    def take(fmt):
        nonlocal p
        v = struct.unpack_from(fmt, b, p)
        p += struct.calcsize(fmt)
        return v

    def string():
        (n,) = take("<H")
        nonlocal p
        s = b[p:p + n].decode("utf-8")
        p += n
        return s

    if b[:4] != b"MWM1":
        raise SystemExit("formato .mwm desconocido")
    p = 4
    (nparts,) = take("<i")
    parts = []
    for _ in range(nparts):
        name = string()
        (ngroups,) = take("<i")
        groups = []
        for _ in range(ngroups):
            mat = string()
            nv, ni = take("<ii")
            verts, cols = [], []
            for _ in range(nv):
                x = take("<8f")
                (c,) = take("<I")
                verts.extend(x)
                cols.append(c)
            idx = list(take(f"<{ni}I"))
            groups.append({"Material": mat, "V": verts, "C": cols, "I": idx})
        parts.append({"Name": name, "Groups": groups})
    return {"Parts": parts}


def _q16(x, lo, scale):
    if scale <= 0.0:
        return 0
    q = int(round((x - lo) / scale))
    return 0 if q < 0 else (65535 if q > 65535 else q)


def _qn(n):
    q = int(round(n * 32767.0)) + 32768
    return 1 if q < 1 else (65535 if q > 65535 else q)


def _range(values):
    lo, hi = min(values), max(values)
    return lo, (hi - lo) / 65535.0


def encode(data, data_path):
    """Partes del .mwm -> (índice, bytes RGBA de la imagen, alto)."""
    px = bytearray()  # 4 bytes por píxel

    def u16pair(a, b):
        px.extend((a & 255, a >> 8, b & 255, b >> 8))

    parts = []
    for part in data["Parts"]:
        allv = [g["V"] for g in part["Groups"] if g["C"]]
        if allv:
            pos = []
            for k in range(3):
                pos.extend(_range([v[i] for v in allv for i in range(k, len(v), 8)]))
            pmin, pscale = pos[0::2], pos[1::2]
        else:
            pmin, pscale = [0.0, 0.0, 0.0], [0.0, 0.0, 0.0]
        groups = []
        for g in part["Groups"]:
            v, cols, idx = g["V"], g["C"], g["I"]
            nv, ni = len(cols), len(idx)
            if nv > 65536:
                raise SystemExit(f"{part['Name']}: grupo de {nv} vértices (los índices son de 16 bits)")
            if nv:
                umin, us = _range(v[6::8])
                vmin, vs = _range(v[7::8])
            else:
                umin = us = vmin = vs = 0.0
            vc = len(set(cols)) > 1
            voff = len(px) // 4
            for i in range(nv):
                o = i * 8
                u16pair(_q16(v[o], pmin[0], pscale[0]), _q16(v[o + 1], pmin[1], pscale[1]))
                u16pair(_q16(v[o + 2], pmin[2], pscale[2]), _q16(v[o + 6], umin, us))
                u16pair(_q16(v[o + 7], vmin, vs), _qn(v[o + 3]))
                u16pair(_qn(v[o + 4]), _qn(v[o + 5]))
                if vc:
                    c = cols[i]
                    px.extend((c & 255, (c >> 8) & 255, (c >> 16) & 255, (c >> 24) & 255))
            ioff = len(px) // 4
            for j in range(0, ni, 2):
                u16pair(idx[j], idx[j + 1] if j + 1 < ni else 0)
            groups.append({"Material": g["Material"], "NV": nv, "NI": ni, "VOff": voff, "IOff": ioff,
                           "Pos": [round(x, 7) for x in pmin] + [float("%.9g" % s) for s in pscale],
                           "Uv": [round(umin, 7), round(vmin, 7), float("%.9g" % us), float("%.9g" % vs)],
                           "VC": vc, "Rgba": cols[0] if cols else 0xFFFFFFFF})
        parts.append({"Name": part["Name"], "Groups": groups})
    npx = len(px) // 4
    height = max(1, (npx + WIDTH - 1) // WIDTH)
    px.extend(b"\0" * ((WIDTH * height - npx) * 4))
    index = {"Format": FORMAT, "Data": data_path, "Width": WIDTH, "Parts": parts}
    return index, bytes(px), height


def decode_group(g, px):
    """Lo mismo que MWCarModel.DecodeGroup (para --check): -> (V, C, I)."""
    def u16(p, hi):
        o = p * 4 + (2 if hi else 0)
        return px[o] | (px[o + 1] << 8)
    pmin, ps, uv = g["Pos"][:3], g["Pos"][3:], g["Uv"]
    stride = 5 if g["VC"] else 4
    V, C, I = [], [], []
    for i in range(g["NV"]):
        o = g["VOff"] + i * stride
        n = [(u16(o + 2, True) - 32768) / 32767.0, (u16(o + 3, False) - 32768) / 32767.0, (u16(o + 3, True) - 32768) / 32767.0]
        ln = (n[0] ** 2 + n[1] ** 2 + n[2] ** 2) ** 0.5 or 1.0
        V += [pmin[0] + u16(o, False) * ps[0], pmin[1] + u16(o, True) * ps[1], pmin[2] + u16(o + 1, False) * ps[2],
              n[0] / ln, n[1] / ln, n[2] / ln, uv[0] + u16(o + 1, True) * uv[2], uv[1] + u16(o + 2, False) * uv[3]]
        if g["VC"]:
            q = (o + 4) * 4
            C.append(px[q] | px[q + 1] << 8 | px[q + 2] << 16 | px[q + 3] << 24)
        else:
            C.append(g["Rgba"])
    for j in range(g["NI"]):
        I.append(u16(g["IOff"] + j // 2, j % 2 == 1))
    return V, C, I


def check(data, index, px):
    worst = [0.0, 0.0, 0.0]  # posición (pulgadas, como el .mwm), normal, uv
    for part, ipart in zip(data["Parts"], index["Parts"]):
        for g, ig in zip(part["Groups"], ipart["Groups"]):
            V, C, I = decode_group(ig, px)
            if C != g["C"] or I != g["I"]:
                raise SystemExit(f"{part['Name']}: colores o índices distintos")
            for i in range(0, len(V), 8):
                worst[0] = max(worst[0], *(abs(V[i + k] - g["V"][i + k]) for k in range(3)))
                worst[1] = max(worst[1], *(abs(V[i + k] - g["V"][i + k]) for k in range(3, 6)))
                worst[2] = max(worst[2], *(abs(V[i + k] - g["V"][i + k]) for k in range(6, 8)))
    print(f"  comprobado: error máximo posición {worst[0]:.5f} pulgadas ({worst[0] * 25.4:.3f} mm), normal {worst[1]:.5f}, "
          f"uv {worst[2]:.6f}")


def convert(assets, car, verify=False):
    """<assets>/mw/cars/<auto>/<auto>.mwm -> índice <assets>/mw_addon/<auto>.mwm.json + <assets>/mw_addon/cars/<auto>/mwmesh.png.
    Devuelve la ruta del índice."""
    src = os.path.join(assets, "mw", "cars", car, car + ".mwm")
    data_rel = f"mw_addon/cars/{car}/mwmesh.png"
    data = read_mwm(src)
    index, px, height = encode(data, data_rel)
    if verify:
        check(data, index, px)
    dst = os.path.join(assets, "mw_addon", car + ".mwm.json")
    png = os.path.join(assets, *data_rel.split("/"))
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    os.makedirs(os.path.dirname(png), exist_ok=True)
    tpk.write_png(png, WIDTH, height, px, level=9)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(index, f, separators=(",", ":"))
    nv = sum(g["NV"] for p in index["Parts"] for g in p["Groups"])
    print("->", os.path.relpath(dst, ROOT), os.path.getsize(dst), "bytes,", len(index["Parts"]), "partes;",
          os.path.relpath(png, ROOT), f"{WIDTH}x{height}", os.path.getsize(png), "bytes,", nv, "vértices")
    return dst


def main():
    args = sys.argv[1:]
    assets = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
    if "--assets" in args:  # tuneo 06: otra carpeta Assets (pruebas de tamaño)
        i = args.index("--assets")
        assets = os.path.abspath(args[i + 1])
        del args[i:i + 2]
    verify = "--check" in args
    args = [a for a in args if a != "--check"]
    convert(assets, args[0] if args else "bmwm3gtre46", verify)


if __name__ == "__main__":
    main()
