"""Prepara el addon de Sandbox para publicar (tareas 15, 04 y 05).

Al publicar un .sent, s&box solo sube el prefab y sus dependencias. Ni los .json (no son assets) ni los scripts,
materiales, texturas y sonidos que el código carga por ruta lo son. Este script:

1. Empaqueta cada JSON de datos en un .csx de solo comentario (el JSON va entre /* y */): los de cada auto de MW en
   Assets/mw_addon/cars/<auto>/<ranura>.csx (la base los lee por ruta con MWCarDefinition.Slot) y los comunes en
   Assets/mw_addon/common/<nombre>.csx (MWData.Common).
   OJO (tarea 15): todo .csx montado viaja como script en la tabla de red "Scripts" del host, en un solo mensaje para el que
   se une (límite del motor ~128 MiB comprimidos sumando todos los addons). Lo que pesa (malla, vinilos) va en PNG sueltos
   (mw_addon/cars/<auto>/mwmesh.png, .../vinyls/*.png) y aquí solo se empaqueta el índice JSON chico.
2. Rellena el prefab del auto: MWCarDefinition (primero de la lista, con sus ranuras como recursos propios),
   quita las propiedades viejas de los componentes y escribe su MWAddonFiles con SOLO lo del auto (sus datos y
   materiales). Si el prefab no existe lo crea copiando el del BMW (GUIDs nuevos).
3. Rellena el manifiesto de la base, Assets/entity/mw_base_files.prefab (prefab sin .sent, solo MWAddonFiles): todos los
   scripts, lo común empaquetado, texturas de fx/HUD, materiales sueltos de mw_addon/ y la biblioteca de sonido.
   El publicador (tools/sbox/publish_sent_with_scripts.cs) suma los dos manifiestos.

Auto de un tercero (otro addon): `--addon <carpeta Assets> --folder mwcar_<org>_<auto>` deja TODO bajo esa carpeta
del otro proyecto: data/<ranura>.csx y <auto>.prefab (con la definición y su manifiesto). Nada de la base. El modelo y
el sonido propios no se copian aquí (las rutas de los JSON apuntan a mw/cars/<auto>/ y mw_addon/): el auto de un
tercero usa el modelo y el sonido de la base vía BaseCar/SoundCar, o los suyos hechos a mano.

Correr después de tools/make_mwm_json.py y tools/make_engine_loops.py (o todo con tools/make_all.py <auto>).
Uso: python -I tools/make_addon_data.py [auto] [--prefab ruta] [--base] [--reseat] [--addon <Assets> --folder <carpeta>]
  sin argumentos = el BMW (bmwm3gtre46) y el manifiesto de la base. --base = solo lo común y el manifiesto de la base.
"""
import glob
import json
import os
import sys
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
DEFAULT_CAR = "bmwm3gtre46"
BMW_PREFAB = os.path.join(ASSETS, "entity", "nfsmw_bmw_m3_gtr.prefab")
BASE_PREFAB = os.path.join(ASSETS, "entity", "mw_base_files.prefab")
DISPLAY_NAMES = {"bmwm3gtre46": "BMW M3 GTR", "911turbo": "Porsche 911 Turbo"}
M2IN = 39.3701


def driver_center(car):
    """Centro del conductor de MW (KIT00_DRIVER_A, metros, ejes del modelo) menos el centro de la caja del modelo
    (BoundsMin/Max de mw/cars/<auto>/<auto>.json). Sirve para correr Seat/Eye del BMW al auto nuevo (tarea 10)."""
    import geometry
    CAR = car.upper()
    solids = {s.name: s for s in geometry.read(os.path.join(ROOT, "nfsmw original compiled", "CARS", CAR, "GEOMETRY.BIN"))}
    d = solids.get(CAR + "_KIT00_DRIVER_A")
    with open(os.path.join(ASSETS, "mw", "cars", car, car + ".json"), encoding="utf-8") as f:
        info = json.load(f)
    if d is None or not d.verts:
        return None
    c = []
    for k in range(3):
        vals = [v[0][k] for v in d.verts]
        box = (info["BoundsMin"][k] + info["BoundsMax"][k]) / 2
        c.append((min(vals) + max(vals)) / 2 - box)
    return c


def fit_seat(prefab, car):
    """Seat/Eye del prefab = los del BMW (medidos con el personaje de Sandbox, tarea 16) corridos lo que el conductor
    de MW de este auto está corrido respecto al del BMW (centro del conductor menos centro de la caja, en X, Y y Z).
    APROXIMACIÓN: no hay dato del juego para el asiento del personaje de Sandbox; el cuerpo del auto (altura del
    techo, ancho) no se escala."""
    ref, mine = driver_center(DEFAULT_CAR), driver_center(car)
    if ref is None or mine is None:
        print("  (sin KIT00_DRIVER_A: Seat/Eye quedan como los del BMW)")
        return
    # ejes del modelo (x adelante, y izquierda, z arriba, metros) -> s&box (x adelante, y izquierda, z arriba, pulgadas)
    delta = [(mine[k] - ref[k]) * M2IN for k in range(3)]
    for child in prefab["RootObject"].get("Children", []):
        if child.get("Name") in ("Seat", "Eye"):
            p = [float(t) for t in child["Position"].split(",")]
            child["Position"] = ",".join(("%g" % round(p[k] + delta[k], 2)) for k in range(3))
    print("Seat/Eye corridos respecto al BMW: x %+.1f, y %+.1f, z %+.1f in" % tuple(delta))


def slots_for(car):
    """(ranura de MWCarDefinition, JSON de origen relativo a Assets): van a .../<ranura en minúsculas>.csx"""
    return [
        ("Handling", f"data/cars/{car}.json"),
        ("MwModel", f"mw/cars/{car}/{car}.json"),
        ("MwMesh", f"mw_addon/{car}.mwm.json"),
        ("CarFx", f"data/fx/carfx_{car}.json"),
        ("TireFx", f"data/fx/tirefx_{car}.json"),
        ("CollisionFx", f"data/fx/collisionfx_{car}.json"),
        ("BodyMotion", f"data/render/bodymotion_{car}.json"),
        ("Camera", f"data/camera/camera_{car}.json"),
        ("Sound", f"mw_addon/sound/sound_{car}.json"),
        ("SoundModules", f"mw_addon/sound/aems_modules_{car}.json"),
        ("Paint", f"data/paint/paint_{car}.json"),  # tuneo 02: pintura de serie (tools/carparts.py)
        ("Parts", f"data/parts/parts_{car}.json"),  # tuneo 05: ranuras y piezas visuales (las exporta la 06)
        ("Vinyls", f"data/vinyls/vinyls_{car}.json"),  # tuneo 07: vinilos (tools/make_vinyls.py)
        ("Decals", f"data/decals/decals_{car}.json"),  # tuneo 07: modelos de calcomanía (make_car_model.py)
    ]


# (nombre en mw_addon/common/, JSON de origen): lo común a todos los autos, lo lee la base por ruta
COMMON = [
    ("mixmap", "mw_addon/sound/mixmap.json"),
    ("hud", "data/hud/hud_singlerace.json"),
    ("collision_sound", "mw_addon/sound/collision_sound.json"),
    ("aems_fx_scrape", "mw_addon/sound/aems_fx_scrape.json"),
    ("paints", "data/paint/paints.json"),  # tuneo 02: las 202 pinturas de MW (la 03 las usa para elegir)
    ("decals", "data/decals/decals.json"),  # tuneo 07: texturas de calcomanías (tools/make_decals.py --common)
]

# propiedades que ya no existen en los componentes (tarea 04): se quitan del prefab para que no queden valores huérfanos
OBSOLETE = {
    "MWVehicle": ["CarFile", "CarData", "HalfExtentsMeters", "AutomaticShift", "StabilityControl", "ShowDebug",
                  "ShowForces", "ReadLocalInput", "ExitHoldSeconds", "IsPlayer", "GroundNormalMinUp"],
    "MWCarModel": ["ModelFile", "ModelData", "MeshData", "FitPhysicsBox"],
    "MWCarLights": ["FxFile", "FxData", "ModelFile", "ModelData"],
    "MWExhaustFx": ["FxFile", "FxData", "ModelFile", "ModelData"],
    "MWTireEffects": ["FxFile", "FxData", "Surface", "Raining", "MaxSkidSets", "SkidOpacity", "Smoke", "SkidMarks"],
    "MWCollisionFx": ["FxFile", "FxData"],
    "MWBodyMotion": ["DataFile", "DataRes", "SurfaceOverride"],
    "MWChaseCamera": ["CameraFile", "CameraData", "PovType", "Surface", "HorPlusFov", "WorldClearance", "CameraNoise",
                      "RunCamera", "CameraShake"],
    "MWCarSound": ["SoundFile", "SoundData", "MixMapFile", "MixMapData", "AemsModulesFile", "AemsModulesData", "Volume",
                   "UseMixer", "EngineUpgradeLevel", "RemoteMaxDistance", "MaxTicksPerUpdate", "RemoteAsAICar"],
    "MWAiCarSound": ["ConnectDistance", "MaxTicksPerUpdate"],
    "MWCollisionSound": ["SoundFile", "SoundData", "ScrapeModuleFile", "ScrapeModuleData", "Volume"],
    "MWHud": ["HudFile", "HudData", "Metric", "Scale", "DigitFontSize", "DigitAdvance", "AlwaysShow"],
}


def rel(path, assets=ASSETS):
    return os.path.relpath(path, assets).replace("\\", "/").lower()


def pack(src_rel, out_rel, out_assets=ASSETS):
    """Empaqueta un JSON (de Assets) en un .csx de solo comentario en out_rel (relativo a out_assets). Devuelve la ruta."""
    with open(os.path.join(ASSETS, src_rel), encoding="utf-8") as f:
        text = json.dumps(json.load(f), separators=(",", ":"))
    if "*/" in text:
        raise SystemExit(f"{src_rel}: contiene */, no se puede guardar en un comentario")
    out = os.path.join(out_assets, out_rel)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="") as f:
        f.write(f"// Datos del addon (tools/make_addon_data.py desde {src_rel}). No es código: lo lee MWData.Strip.\n/*{text}*/\n")
    return rel(out, out_assets)


def all_components(obj):
    for c in obj.get("Components", []):
        yield obj, c
    for ch in obj.get("Children", []):
        yield from all_components(ch)


def remove_old_data():
    """Borra los datos empaquetados del formato anterior (mw_addon/data/*.csx)."""
    old = os.path.join(ASSETS, "mw_addon", "data")
    if os.path.isdir(old):
        for p in glob.glob(os.path.join(old, "*")):
            os.remove(p)
        os.rmdir(old)
        print("borrado mw_addon/data/ (formato anterior)")


def new_guids(node):
    """Copia con todos los __guid nuevos (y las referencias a ellos dentro del mismo prefab)."""
    mapping = {}

    def collect(o):
        if isinstance(o, dict):
            if "__guid" in o:
                mapping.setdefault(o["__guid"], str(uuid.uuid4()))
            for v in o.values():
                collect(v)
        elif isinstance(o, list):
            for v in o:
                collect(v)

    def sub(o):
        if isinstance(o, dict):
            return {k: sub(v) for k, v in o.items()}
        if isinstance(o, list):
            return [sub(v) for v in o]
        if isinstance(o, str) and o in mapping:
            return mapping[o]
        return o
    collect(node)
    return sub(node)


def load_or_clone_prefab(path, display, car, reseat=False):
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            prefab = json.load(f)
        if reseat and car != DEFAULT_CAR:
            with open(BMW_PREFAB, encoding="utf-8") as f:
                ref = json.load(f)
            for child in prefab["RootObject"].get("Children", []):
                for r in ref["RootObject"].get("Children", []):
                    if child.get("Name") == r.get("Name") and child["Name"] in ("Seat", "Eye"):
                        child["Position"] = r["Position"]
            fit_seat(prefab, car)
        return prefab
    with open(BMW_PREFAB, encoding="utf-8") as f:
        prefab = new_guids(json.load(f))
    prefab["RootObject"]["Name"] = display
    if car != DEFAULT_CAR:
        fit_seat(prefab, car)
    for c in prefab["RootObject"]["Components"]:
        if c["__type"] == "MWAddonFiles":
            for k in ("Scripts", "Materials", "Textures", "Sounds"):
                c[k] = []
        if c["__type"] == "MWCarDefinition":
            c["DisplayName"] = display
    print(f"prefab nuevo {os.path.relpath(path, ROOT)} (copia del BMW con GUIDs nuevos)")
    return prefab


def get_manifest(comps):
    m = next((c for c in comps if c["__type"] == "MWAddonFiles"), None)
    if m is None:
        m = {"__type": "MWAddonFiles", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0}
        comps.append(m)
    return m


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write(json.dumps(obj, indent=2) + "\n")


def car_data_pngs(assets, car):
    """Tarea 15: PNG de datos del auto (malla y vinilos) que el código carga por ruta: van en Textures de MWAddonFiles para que
    el publicador los suba (y make_car_project.py los lleva al proyecto del auto con mw_addon/cars/<auto>/)."""
    return glob_rel(assets, f"mw_addon/cars/{car}/*.png", f"mw_addon/cars/{car}/vinyls/*.png")


def glob_rel(assets, *patterns):
    out = []
    for p in patterns:
        out += glob.glob(os.path.join(assets, *p.split("/")), recursive=True)
    return sorted(set(rel(p, assets) for p in out))


def do_car(car, prefab_path, out_assets, folder, reseat=False):
    """folder: None = auto de la base (mw_addon/cars/<auto>/); si no, carpeta de un tercero (<folder>/data/)."""
    prefab = load_or_clone_prefab(prefab_path, DISPLAY_NAMES.get(car, car), car, reseat)
    root = prefab["RootObject"]
    comps = root["Components"]

    slots = {}
    for slot, src in slots_for(car):
        if not os.path.exists(os.path.join(ASSETS, src)):
            print(f"  (sin {src}: la ranura {slot} cae a BaseCar/SoundCar)")
            continue
        out = f"mw_addon/cars/{car}/{slot.lower()}.csx" if folder is None else f"{folder}/data/{slot.lower()}.csx"
        slots[slot] = pack(src, out, out_assets)
        print(f"{src} -> {slots[slot]}")

    for _, c in all_components(root):
        for prop in OBSOLETE.get(c["__type"], []):
            c.pop(prop, None)

    # tuneo 03: pintura editable con C (componente de la raíz, el menú de C solo lista los de la raíz). Un auto sin él se ve
    # igual con su color de serie; los autos hechos antes de la 03 lo reciben al regenerarse.
    if not any(c["__type"] == "MWCarPaint" for c in comps):
        comps.append({"__type": "MWCarPaint", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    # tuneo 04: mejoras de rendimiento y ajustes finos con C (también en la raíz). Sin él el auto anda de serie.
    if not any(c["__type"] == "MWCarTuning" for c in comps):
        comps.append({"__type": "MWCarTuning", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    # tuneo 05: piezas visuales con C, solo si el auto trae la ranura Parts (sin piezas no debe mostrar nada en el menú de C;
    # sin el componente el auto se ve con las piezas de serie igual)
    if "Parts" in slots:
        if not any(c["__type"] == "MWCarParts" for c in comps):
            comps.append({"__type": "MWCarParts", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    else:
        comps[:] = [c for c in comps if c["__type"] != "MWCarParts"]
    # tuneo 07: vinilos con C, solo si el auto trae la ranura Vinyls (igual que las piezas)
    if "Vinyls" in slots:
        if not any(c["__type"] == "MWCarVinyl" for c in comps):
            comps.append({"__type": "MWCarVinyl", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    else:
        comps[:] = [c for c in comps if c["__type"] != "MWCarVinyl"]
    if "Decals" in slots:
        if not any(c["__type"] == "MWCarDecals" for c in comps):
            comps.append({"__type": "MWCarDecals", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    else:
        comps[:] = [c for c in comps if c["__type"] != "MWCarDecals"]

    definition = next((c for c in comps if c["__type"] == "MWCarDefinition"), None)
    if definition is None:
        definition = {"__type": "MWCarDefinition", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0}
    else:
        comps.remove(definition)
    definition.update({"FormatVersion": 1, "CarId": car, "BaseCar": car})
    definition.setdefault("DisplayName", DISPLAY_NAMES.get(car, car))
    for slot, _ in slots_for(car):
        definition.pop(slot, None)
    definition.update(slots)
    comps.insert(0, definition)

    # tarea 15: los datos grandes del auto van en PNG sueltos (malla: make_mwm_json.py; vinilos: make_vinyls.py), no en .csx
    files = {"Scripts": sorted(slots.values()),
             "Materials": glob_rel(ASSETS, f"mw/cars/{car}/mat/*.vmat") if folder is None else [],
             "Textures": car_data_pngs(ASSETS, car) if folder is None else [], "Sounds": []}
    get_manifest(comps).update(files)
    write_json(prefab_path, prefab)
    print(f"prefab {os.path.relpath(prefab_path, ROOT)}: Scripts {len(files['Scripts'])}, Materials {len(files['Materials'])}, "
          f"Textures {len(files['Textures'])}")


def do_base():
    """Datos comunes + manifiesto de la base (entity/mw_base_files.prefab)."""
    common = []
    for name, src in COMMON:
        common.append(pack(src, f"mw_addon/common/{name}.csx"))
        print(f"{src} -> {common[-1]}")
    if os.path.exists(BASE_PREFAB):
        with open(BASE_PREFAB, encoding="utf-8") as f:
            prefab = json.load(f)
    else:
        prefab = {"RootObject": {"__guid": str(uuid.uuid4()), "__version": 2, "Flags": 0, "Name": "MW Vehicle Base files",
                                 "Position": "0,0,0", "Rotation": "0,0,0,1", "Scale": "1,1,1", "Tags": "",
                                 "Enabled": True, "NetworkMode": 0, "Components": [], "Children": []},
                  "ResourceVersion": 2, "ShowInMenu": False, "MenuPath": None, "MenuIcon": None,
                  "DontBreakAsTemplate": False, "__references": [], "__version": 2}
    files = {
        "Scripts": sorted(set(glob_rel(ASSETS, "code/*.csx")) | set(common)),
        "Materials": glob_rel(ASSETS, "mw_addon/*.vmat"),
        "Textures": glob_rel(ASSETS, "mw/textures/fx/*.png", "mw/textures/hud/*.png"),
        "Sounds": glob_rel(ASSETS, "mw_addon/engine/**/*.wav", "mw_addon/sound/*/*.wav"),
    }
    get_manifest(prefab["RootObject"]["Components"]).update(files)
    write_json(BASE_PREFAB, prefab)
    print("manifiesto de la base:", ", ".join(f"{k} {len(v)}" for k, v in files.items()))


def main():
    args = sys.argv[1:]

    def opt(name):
        if name in args:
            i = args.index(name)
            v = args[i + 1]
            del args[i:i + 2]
            return v
        return None
    prefab_arg, addon, folder = opt("--prefab"), opt("--addon"), opt("--folder")
    only_base = "--base" in args
    if only_base:
        args.remove("--base")
    reseat = "--reseat" in args  # vuelve a calcular Seat/Eye de un prefab que ya existe (parte de los del BMW)
    if reseat:
        args.remove("--reseat")
    car = args[0] if args else DEFAULT_CAR
    if (addon is None) != (folder is None):
        raise SystemExit("--addon y --folder van juntos")

    remove_old_data()
    if only_base:
        do_base()
        return
    if addon:
        out_assets = os.path.abspath(addon)
        prefab_path = os.path.abspath(prefab_arg) if prefab_arg else os.path.join(out_assets, folder, f"{car}.prefab")
        do_car(car, prefab_path, out_assets, folder, reseat)  # auto de tercero: no toca la base
        return
    if prefab_arg:
        prefab_path = os.path.abspath(prefab_arg)
    elif car == DEFAULT_CAR:
        prefab_path = BMW_PREFAB
    else:
        prefab_path = os.path.join(ASSETS, "entity", f"nfsmw_{car}.prefab")
    do_car(car, prefab_path, ASSETS, None, reseat)
    do_base()


if __name__ == "__main__":
    main()
