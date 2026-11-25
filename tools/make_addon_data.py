"""Prepara el addon de Sandbox para publicar (tarea 15).

Al publicar un .sent, s&box solo sube el prefab y sus dependencias. Ni los .json (no son assets) ni los scripts,
materiales, texturas y sonidos que el código carga por ruta lo son. Este script:

1. Empaqueta cada JSON de datos en un .csx de solo comentario (Assets/mw_addon/data/<nombre>.csx) que los
   componentes leen con una propiedad ScriptResource (MWData.Text).
2. Rellena el prefab: esas propiedades (MWVehicle.CarData, MWCarModel.ModelData/MeshData, ...) y el componente
   MWAddonFiles con todos los scripts, materiales, texturas y sonidos del addon.

Correr después de tools/sync_addon.py, tools/make_mwm_json.py y tools/make_engine_loops.py.
Uso: python -I tools/make_addon_data.py
"""
import glob
import json
import os
import uuid

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
PREFAB = os.path.join(ASSETS, "entity", "nfsmw_bmw_m3_gtr.prefab")
CAR = "bmwm3gtre46"

# (componente, propiedad, JSON de origen relativo a Assets)
DATA = [
    ("MWVehicle", "CarData", f"data/cars/{CAR}.json"),
    ("MWTireEffects", "FxData", f"data/fx/tirefx_{CAR}.json"),
    ("MWBodyMotion", "DataRes", f"data/render/bodymotion_{CAR}.json"),
    ("MWCarModel", "ModelData", f"mw/cars/{CAR}/{CAR}.json"),
    ("MWCarModel", "MeshData", f"mw_addon/{CAR}.mwm.json"),
    ("MWCarSound", "SoundData", f"mw_addon/sound/sound_{CAR}.json"),
    ("MWCarSound", "MixMapData", "mw_addon/sound/mixmap.json"),
    ("MWCarSound", "TrannyModuleData", "mw_addon/sound/aems_car_tranny.json"),
    ("MWCarSound", "AemsEngineModuleData", f"mw_addon/sound/aems_engine_{CAR}.json"),
    ("MWChaseCamera", "CameraData", f"data/camera/camera_{CAR}.json"),
    ("MWHud", "HudData", "data/hud/hud_singlerace.json"),
    # tarea 11: flares de luces y llamas del escape (marcadores del modelo + carfx de make_fx.py)
    ("MWCarLights", "FxData", f"data/fx/carfx_{CAR}.json"),
    ("MWCarLights", "ModelData", f"mw/cars/{CAR}/{CAR}.json"),
    ("MWExhaustFx", "FxData", f"data/fx/carfx_{CAR}.json"),
    ("MWExhaustFx", "ModelData", f"mw/cars/{CAR}/{CAR}.json"),
    # tarea 05: efectos de choque (make_fx.py)
    ("MWCollisionFx", "FxData", f"data/fx/collisionfx_{CAR}.json"),
    ("MWCollisionSound", "SoundData", "mw_addon/sound/collision_sound.json"),
    ("MWCollisionSound", "ScrapeModuleData", "mw_addon/sound/aems_fx_scrape.json"),
]


def rel(path):
    return os.path.relpath(path, ASSETS).replace("\\", "/").lower()


def pack(src_rel):
    with open(os.path.join(ASSETS, src_rel), encoding="utf-8") as f:
        text = json.dumps(json.load(f), separators=(",", ":"))
    if "*/" in text:
        raise SystemExit(f"{src_rel}: contiene */, no se puede guardar en un comentario")
    name = src_rel.replace(".json", "").replace("/", "_").replace(".", "_") + ".csx"
    out = os.path.join(ASSETS, "mw_addon", "data", name)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="") as f:
        f.write(f"// Datos del addon (tools/make_addon_data.py desde {src_rel}). No es código: lo lee MWData.Text.\n/*{text}*/\n")
    return rel(out)


def all_components(obj):
    for c in obj.get("Components", []):
        yield obj, c
    for ch in obj.get("Children", []):
        yield from all_components(ch)


def main():
    with open(PREFAB, encoding="utf-8") as f:
        prefab = json.load(f)
    root = prefab["RootObject"]

    packed = {}
    for comp, prop, src in DATA:
        packed[(comp, prop)] = pack(src)
        print(f"{src} -> {packed[(comp, prop)]}")

    for _, c in all_components(root):
        for (comp, prop), path in packed.items():
            if c["__type"] == comp:
                c[prop] = path

    files = {
        "Scripts": sorted(rel(p) for p in glob.glob(os.path.join(ASSETS, "code", "*.csx"))),
        "Materials": sorted(rel(p) for p in glob.glob(os.path.join(ASSETS, "mw", "cars", CAR, "mat", "*.vmat"))
                            + glob.glob(os.path.join(ASSETS, "mw_addon", "*.vmat"))),
        "Textures": sorted(rel(p) for p in glob.glob(os.path.join(ASSETS, "mw", "textures", "fx", "*.png"))
                           + glob.glob(os.path.join(ASSETS, "mw", "textures", "hud", "*.png"))),
        "Sounds": sorted(rel(p) for p in glob.glob(os.path.join(ASSETS, "mw_addon", "engine", "*.wav"))
                         + glob.glob(os.path.join(ASSETS, "mw_addon", "sound", "*", "*.wav"))),
    }
    files["Scripts"] += sorted(set(packed.values()))
    manifest = next((c for c in root["Components"] if c["__type"] == "MWAddonFiles"), None)
    if manifest is None:
        manifest = {"__type": "MWAddonFiles", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0}
        root["Components"].append(manifest)
    manifest.update(files)

    with open(PREFAB, "w", encoding="utf-8") as f:
        f.write(json.dumps(prefab, indent=2) + "\n")
    print("prefab:", ", ".join(f"{k} {len(v)}" for k, v in files.items()))


if __name__ == "__main__":
    main()
