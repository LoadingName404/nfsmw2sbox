"""Convierte un modelo .mwm (tools/make_car_model.py) a JSON para el addon de Sandbox (tarea 15).

Los scripts .csx no pueden leer binarios (no hay BinaryReader, MemoryStream, BitConverter ni Stream.Read), pero sí
FileSystem.Mounted.ReadJson. Mismo contenido que el .mwm: partes -> grupos (material, vértices, índices).
Por vértice: pos(3) normal(3) uv(2) en "V" (floats planos) y el color RGBA en "C" (uint32, como en el .mwm).

Uso: python -I tools/make_mwm_json.py [auto] [--assets <Assets>]   (por defecto bmwm3gtre46 y el addon base)
Salida: nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets/mw_addon/<auto>.mwm.json
"""
import json
import os
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def read_mwm(path):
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
                verts.extend(round(v, 5) for v in x)
                cols.append(c)
            idx = list(take(f"<{ni}I"))
            groups.append({"Material": mat, "V": verts, "C": cols, "I": idx})
        parts.append({"Name": name, "Groups": groups})
    return {"Parts": parts}


def convert(assets, car):
    """<assets>/mw/cars/<auto>/<auto>.mwm -> <assets>/mw_addon/<auto>.mwm.json. Devuelve la ruta de salida."""
    src = os.path.join(assets, "mw", "cars", car, car + ".mwm")
    dst_dir = os.path.join(assets, "mw_addon")
    os.makedirs(dst_dir, exist_ok=True)
    dst = os.path.join(dst_dir, car + ".mwm.json")
    data = read_mwm(src)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
    print("->", os.path.relpath(dst, ROOT), os.path.getsize(dst), "bytes,", len(data["Parts"]), "partes")
    return dst


def main():
    args = sys.argv[1:]
    assets = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
    if "--assets" in args:  # tuneo 06: otra carpeta Assets (pruebas de tamaño)
        i = args.index("--assets")
        assets = os.path.abspath(args[i + 1])
        del args[i:i + 2]
    convert(assets, args[0] if args else "bmwm3gtre46")


if __name__ == "__main__":
    main()
