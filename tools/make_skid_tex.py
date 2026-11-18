"""
Exporta la textura de marcas de neumático (SKID_ROAD de GLOBAL/InGameA.bun) para s&box.

World/Skids.cpp: InitSkids carga SKID_ROAD para los 29 tipos de terreno, así que SKID_DIRT/SKID_GRASS no se
usan para las marcas en MW. La intensidad del derrape va como alfa por vértice (SkidSet::Render).

- Alfa x2: convención PS2 (0x80 = 1.0); la textura solo tiene alfa 0/127.
- Girada 90°: SceneLineObject de s&box pone la coordenada de textura a lo largo de la línea en el eje
  contrario al que el juego usa en sus ePoly, así que se transpone (ancho de la textura = largo de la marca).

Uso: python -I make_skid_tex.py <carpeta_assets_sbox>
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import tpk  # noqa: E402

GAME = os.path.join(HERE, "..", "nfsmw original compiled")


def main():
    assets = sys.argv[1]
    out_dir = os.path.join(assets, "mw", "textures", "fx")
    os.makedirs(out_dir, exist_ok=True)
    texs = {t.name.upper(): t for t in tpk.read(os.path.join(GAME, "GLOBAL", "InGameA.bun"))}
    t = texs["SKID_ROAD"]
    w, h = t.width, t.height
    rgba = bytearray(tpk.decode(t))
    for i in range(3, len(rgba), 4):
        rgba[i] = min(rgba[i] * 2, 255)

    # transponer: (x, y) -> (y, x)
    rot = bytearray(len(rgba))
    for y in range(h):
        for x in range(w):
            s = (y * w + x) * 4
            d = (x * h + y) * 4
            rot[d:d + 4] = rgba[s:s + 4]
    path = os.path.join(out_dir, "skid_road_rot.png")
    tpk.write_png(path, h, w, rot)
    print(path, f"{h}x{w}")


if __name__ == "__main__":
    main()
