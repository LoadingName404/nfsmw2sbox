"""Un proyecto de addon de s&box por auto de MW, que usa la base (el addon principal) sin copiarla.

Cada auto queda en nfsmw_handling_addon/nfsmw_<auto>/ (Ident nfsmw_<auto>), listo para publicar aparte en el Workshop
(tools/sbox/publish_cars.py). Las rutas dentro de Assets son LAS MISMAS que tendría en la base (mw/cars/<auto>/,
mw_addon/cars/<auto>/, mw_addon/engine/<motor>/, entity/nfsmw_<auto>.prefab): el sistema de archivos de s&box es la
unión de todo lo montado, así que la base encuentra los datos del auto por ruta (BITACORA, "Base de vehículos:
distribución"). Las rutas son únicas por auto, así que dos autos no se pisan; un banco de sonido que comparten dos
autos (y no la base) va en los dos con el mismo contenido.

Qué hace con cada auto:
1. Si el auto no está convertido (ni en la base ni en su proyecto) o con --regen: tools/make_all.py <auto> (escribe en
   la base, como siempre).
2. MUEVE de la base al proyecto todo lo del auto: sus carpetas (mw/cars/<auto>/, mw_addon/cars/<auto>/), los JSON
   intermedios (data/**/<...>_<auto>.json, mw_addon/<auto>.mwm.json, mw_addon/sound/*_<auto>.json), el prefab y el
   .sent, y los sonidos que usa y que la base no usa (bancos de mw_addon/sound/ y mw_addon/engine/<motor>/). Lo que
   usa la base (autos que quedan en la base: BASE_CARS, datos comunes, texturas de efectos) no se mueve.
3. Arma el proyecto: .sbproj (sin tocar su WorkshopId si ya existe), .sent con el nombre del juego, el aviso
   "falta la base" (code/nfsmw_<auto>_basecheck.csx, clase propia por auto: todos los addons comparten un ensamblado),
   el prefab con ese componente y su MWAddonFiles con todos sus archivos, y thumb.png (la de la base si no hay otra).
4. Al final, make_addon_data.py --base para que el manifiesto de la base ya no liste lo que se fue.

Los nombres salen de LANGUAGES/Labels.bin + English.bin (etiquetas CARNAME_*), como en el menú del juego.

Uso:
  python -I tools/make_car_project.py --list               autos y si ya tienen proyecto
  python -I tools/make_car_project.py <auto> [<auto> ...]  [--regen]
  python -I tools/make_car_project.py --all [--regen]      todos los de make_all.py --list menos BASE_CARS
Sigue con el siguiente auto si uno falla y al final lista los que fallaron (ver el log de cada uno).
"""
import glob
import json
import os
import re
import shutil
import struct
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
ADDONS = os.path.join(ROOT, "nfsmw_handling_addon")
BASE = os.path.join(ADDONS, "nfsmw___bmw_m3_gtr")
BASE_ASSETS = os.path.join(BASE, "Assets")
LANG = os.path.join(ROOT, "nfsmw original compiled", "LANGUAGES")
LOGS = os.path.join(ROOT, "tools", "logs")
BASE_CARS = ["bmwm3gtre46"]          # autos que siguen dentro de la base
BASE_WORKSHOP_ID = 3843708092        # ítem de la base (para el aviso y el "ítem requerido")

# Colección -> etiqueta CARNAME_ cuando el nombre no coincide (en el juego la relación sale del frontend; aquí basta
# con esto). APROXIMACIÓN: el juego no guarda esta tabla, la etiqueta tiene erratas (IMPREZZA) o sufijos.
LABEL_ALIAS = {"corvette": "CARNAME_CORVETTE_CORVETTE_CAR", "imprezawrx": "CARNAME_SUBARU_IMPREZZAWRX",
               "rx8speedt": "CARNAME_MAZDA_RX8SPEED", "a3": "CARNAME_AUDI_A3_20T", "a4": "CARNAME_AUDI_A4_32",
               "is300": "CARNAME_LEXUS_IS300"}


# ---------------------------------------------------------------- nombres del juego

def read_lang(name):
    """Tabla de textos de MW (bloque 0x39000): cabecera (tamaño, cantidad, tabla, textos) y pares (hash, offset)."""
    b = open(os.path.join(LANG, name), "rb").read()
    d = 8
    _, n, tab, strs = struct.unpack_from("<4I", b, d)
    out = {}
    for i in range(n):
        h, o = struct.unpack_from("<II", b, d + tab + 8 * i)
        s = d + strs + o
        out[h] = b[s:b.index(b"\0", s)].decode("latin-1")
    return out


_NAMES = None


def display_name(car):
    global _NAMES
    if _NAMES is None:
        labels, english = read_lang("Labels.bin"), read_lang("English.bin")
        _NAMES = {lab: english.get(h, "") for h, lab in labels.items() if lab.startswith("CARNAME_")}
    label = LABEL_ALIAS.get(car)
    if label is None:
        key = car.upper()
        for lab in _NAMES:
            parts = lab.split("_", 2)  # CARNAME, MARCA, MODELO
            if len(parts) < 3:
                continue
            model = parts[2].replace("_", "")
            if model == key or (parts[1] + model) == key:
                label = lab
                break
    name = _NAMES.get(label, "") if label else ""
    name = re.sub(r"\s*-\s*BUG$", "", name).strip()  # textos sin terminar del juego ("Mazdaspeed RX-8 - BUG")
    name = name or car
    if car not in BASE_CARS and any(display_name(b) == name for b in BASE_CARS):
        name += f" ({car})"  # bmwm3gtr: mismo texto que el BMW de la base
    return name


# ---------------------------------------------------------------- archivos

def rel(path, assets):
    return os.path.relpath(path, assets).replace("\\", "/")


def siblings(assets, r):
    """El archivo, su .meta y su compilado (foo.vmat_c, foo.wav -> foo.vsnd_c, foo.png -> foo.png ... _c)."""
    full = os.path.join(assets, r)
    stem, ext = os.path.splitext(full)
    out = [full, full + ".meta"]
    out += glob.glob(glob.escape(full) + "_c") + glob.glob(glob.escape(full) + "_c.*")
    if ext == ".wav":
        out += glob.glob(glob.escape(stem) + ".vsnd_c")
    if ext == ".png":
        out += glob.glob(glob.escape(stem) + ".vtex_c") + glob.glob(glob.escape(stem) + "_png*.vtex_c")
    return [p for p in out if os.path.isfile(p)]


def referenced_files(assets, texts):
    """Rutas a archivos existentes en Assets nombradas entre comillas en los textos (datos empaquetados, JSON)."""
    found = set()
    for t in texts:
        for m in re.finditer(r'"([A-Za-z0-9_./-]+\.(?:wav|vmat|png|vtex|sound))"', t):
            r = m.group(1).lower()
            if os.path.isfile(os.path.join(assets, r)):
                found.add(r)
    return found


def read_texts(paths):
    out = []
    for p in paths:
        with open(p, encoding="utf-8") as f:
            out.append(f.read())
    return out


def base_references():
    """Lo que usa la base: datos de los autos que quedan en ella y los datos comunes."""
    paths = []
    for car in BASE_CARS:
        paths += glob.glob(os.path.join(BASE_ASSETS, "mw_addon", "cars", car, "*.csx"))
    paths += glob.glob(os.path.join(BASE_ASSETS, "mw_addon", "common", "*.csx"))
    return referenced_files(BASE_ASSETS, read_texts(paths))


def car_move_list(car, base_refs):
    """Archivos (relativos a Assets de la base) que son del auto y se van a su proyecto."""
    a = BASE_ASSETS
    files = set()
    for d in (f"mw/cars/{car}", f"mw_addon/cars/{car}"):
        for p in glob.glob(os.path.join(a, d, "**", "*"), recursive=True):
            if os.path.isfile(p):
                files.add(rel(p, a))
    pats = [f"data/**/*_{car}.json", f"data/cars/{car}.json", f"mw_addon/{car}.mwm.json",
            f"mw_addon/sound/*_{car}.json", f"entity/nfsmw_{car}.prefab*", f"entity/{car}.sent*",
            f"entity/nfsmw_{car}.sent*"]
    for pat in pats:
        for p in glob.glob(os.path.join(a, pat), recursive=True):
            if os.path.isfile(p):
                files.add(rel(p, a))
    # sonidos que usa el auto y no la base
    data = glob.glob(os.path.join(a, "mw_addon", "cars", car, "*.csx"))
    for r in referenced_files(a, read_texts(data)):
        if r.startswith(("mw_addon/sound/", "mw_addon/engine/")) and r not in base_refs:
            for p in siblings(a, r):
                files.add(rel(p, a))
    return sorted(files)


def move(files, dst_assets):
    for r in files:
        src = os.path.join(BASE_ASSETS, r)
        dst = os.path.join(dst_assets, r)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        if os.path.exists(dst):
            os.remove(dst)
        shutil.move(src, dst)
    # carpetas vacías que quedaron en la base
    for d in sorted({os.path.dirname(os.path.join(BASE_ASSETS, r)) for r in files}, key=len, reverse=True):
        while d.startswith(BASE_ASSETS) and d != BASE_ASSETS and os.path.isdir(d) and not os.listdir(d):
            os.rmdir(d)
            d = os.path.dirname(d)


# ---------------------------------------------------------------- proyecto

BASECHECK = """/// <summary>
/// Addon nfsmw_{car} ({name}): avisa si el addon base de NFS Most Wanted no está cargado. Generado por
/// tools/make_car_project.py. No nombra ninguna clase de la base (si la nombrara, este script no compilaría justo cuando
/// falta la base): la busca por nombre. Clase propia por auto porque todos los addons montados comparten un ensamblado.
/// </summary>
public sealed class {cls} : Component
{{
	TimeSince _since;
	bool _missing;

	protected override void OnStart()
	{{
		_missing = TypeLibrary.GetType( "MWVehicle" ) == null;
		_since = 0;
		if ( _missing )
			Log.Warning( "[{name}] Missing the NFS Most Wanted base addon (Workshop {base_id}): subscribe to it and enable it. This car does not work without it." );
	}}

	protected override void OnUpdate()
	{{
		if ( _missing && _since < 20f )
			DebugOverlay.Text( WorldPosition + Vector3.Up * 60f, "Missing the NFS Most Wanted base addon" );
	}}
}}
"""


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text)


def write_json(path, obj):
    write(path, json.dumps(obj, indent=2, ensure_ascii=False))


def class_name(car):
    return "MWBaseCheck_" + re.sub(r"[^A-Za-z0-9_]", "_", car)


def project_dir(car):
    return os.path.join(ADDONS, f"nfsmw_{car}")


def build_project(car):
    proj = project_dir(car)
    assets = os.path.join(proj, "Assets")
    name = display_name(car)
    ident = f"nfsmw_{car}"

    # .sbproj (conserva el WorkshopId que guarda el editor al publicar)
    sbproj = os.path.join(proj, f"{ident}.sbproj")
    cfg = {}
    if os.path.isfile(sbproj):
        with open(sbproj, encoding="utf-8") as f:
            cfg = json.load(f)
    meta = cfg.get("Metadata") or {}
    meta["ParentPackage"] = "facepunch.sandbox"
    cfg.update({"Title": f"NFSMW - {name}", "Type": "addon", "Org": cfg.get("Org", "local"), "OrgTitle": None,
                "Ident": ident, "Schema": 1, "IncludeSourceFiles": False, "Resources": None,
                "PublishUsedAssetsOnly": False, "PackageReferences": [], "EditorReferences": None, "Mounts": None,
                "IsStandaloneOnly": False, "AI": {"EnableMcpCommunication": True}, "Metadata": meta})
    write_json(sbproj, cfg)
    for d in ("ProjectSettings", "Libraries", "Localization"):
        os.makedirs(os.path.join(proj, d), exist_ok=True)
    gi = os.path.join(ADDONS, "mwcar_azx_buggy", ".gitignore")
    if os.path.isfile(gi) and not os.path.isfile(os.path.join(proj, ".gitignore")):
        shutil.copy(gi, os.path.join(proj, ".gitignore"))
    thumb = os.path.join(proj, "thumb.png")
    if not os.path.isfile(thumb) and os.path.isfile(os.path.join(BASE, "thumb.png")):
        shutil.copy(os.path.join(BASE, "thumb.png"), thumb)

    # aviso "falta la base"
    cls = class_name(car)
    write(os.path.join(assets, "code", f"nfsmw_{car}_basecheck.csx"),
          BASECHECK.format(car=car, name=name, cls=cls, base_id=BASE_WORKSHOP_ID))

    # prefab: componente de aviso + manifiesto con todo lo del auto
    prefab_path = os.path.join(assets, "entity", f"nfsmw_{car}.prefab")
    if not os.path.isfile(prefab_path):
        raise SystemExit(f"{car}: falta {prefab_path} (¿make_all.py falló?)")
    with open(prefab_path, encoding="utf-8") as f:
        prefab = json.load(f)
    root = prefab["RootObject"]
    comps = root["Components"]
    import uuid
    if not any(c.get("__type") == cls for c in comps):
        comps.append({"__type": cls, "__guid": str(uuid.uuid4()), "Flags": 0, "__enabled": True})
    def g(pattern):
        return sorted(rel(p, assets) for p in glob.glob(os.path.join(assets, pattern), recursive=True))
    for c in comps:
        if c.get("__type") == "MWAddonFiles":
            c["Scripts"] = g(f"mw_addon/cars/{car}/*.csx") + g("code/*.csx")
            c["Materials"] = g(f"mw/cars/{car}/mat/*.vmat")
            # las texturas de los materiales viajan compiladas con ellos (como en la base); los PNG de datos (malla y vinilos,
            # tarea 15) los carga el código por ruta y hay que listarlos
            c["Textures"] = g(f"mw_addon/cars/{car}/*.png") + g(f"mw_addon/cars/{car}/vinyls/*.png")
            c["Sounds"] = g("mw_addon/sound/*/*.wav") + g("mw_addon/engine/**/*.wav")
        if c.get("__type") == "MWCarDefinition":
            c["DisplayName"] = name
    root["Name"] = name
    write_json(prefab_path, prefab)

    # .sent (el del juego base usa el mismo formato)
    for old in glob.glob(os.path.join(assets, "entity", f"{car}.sent*")):
        os.remove(old)
    write_json(os.path.join(assets, "entity", f"nfsmw_{car}.sent"), {
        "Prefab": f"entity/nfsmw_{car}.prefab",
        "Title": f"{name} (NFS Most Wanted)",
        "Description": f"{name} with the handling, sound and effects of Need for Speed: Most Wanted. "
                       f"Needs the NFS Most Wanted base addon. Get in with the use key.",
        "Category": "Vehicle", "IncludeCode": True, "Developer": False, "__references": [], "__version": 0})
    size = sum(os.path.getsize(p) for p in glob.glob(os.path.join(assets, "**", "*"), recursive=True)
               if os.path.isfile(p) and not p.endswith("_c"))
    print(f"  proyecto {os.path.relpath(proj, ROOT)}: «{name}», {size / 1e6:.1f} MB (sin compilados)")


# ---------------------------------------------------------------- principal

def player_cars():
    sys.path.insert(0, HERE)
    import make_all
    return make_all.player_cars()


def converted_in_base(car):
    return os.path.isfile(os.path.join(BASE_ASSETS, "mw_addon", "cars", car, "handling.csx"))


def in_project(car):
    return os.path.isfile(os.path.join(project_dir(car), "Assets", "mw_addon", "cars", car, "handling.csx"))


def do_car(car, regen):
    os.makedirs(LOGS, exist_ok=True)
    if regen or not (converted_in_base(car) or in_project(car)):
        log = os.path.join(LOGS, f"make_all_{car}.log")
        print(f"  make_all.py {car} (log: {os.path.relpath(log, ROOT)}) ...", flush=True)
        with open(log, "w", encoding="utf-8") as f:
            r = subprocess.run([sys.executable, "-I", os.path.join(HERE, "make_all.py"), car], cwd=ROOT,
                               stdout=f, stderr=subprocess.STDOUT)
        if r.returncode != 0:
            raise RuntimeError(f"make_all.py falló (ver {os.path.relpath(log, ROOT)})")
    if converted_in_base(car):
        files = car_move_list(car, base_references())
        move(files, os.path.join(project_dir(car), "Assets"))
        print(f"  movidos de la base: {len(files)} archivos")
    build_project(car)


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help"):
        print(__doc__)
        return
    regen = "--regen" in args
    args = [a for a in args if a != "--regen"]
    if args[0] == "--list":
        for car in player_cars():
            state = "base" if car in BASE_CARS else ("proyecto" if in_project(car) else
                                                      ("convertido en la base" if converted_in_base(car) else "-"))
            print(f"{car:14} {state:22} {display_name(car)}")
        return
    cars = [c for c in player_cars() if c not in BASE_CARS] if args[0] == "--all" else args
    known = set(player_cars())
    for c in cars:
        if c not in known:
            raise SystemExit(f"«{c}» no está en make_all.py --list")
        if c in BASE_CARS:
            raise SystemExit(f"«{c}» es un auto de la base (BASE_CARS): no se saca a un proyecto")
    failed = []
    for i, car in enumerate(cars, 1):
        print(f"[{i}/{len(cars)}] {car}", flush=True)
        try:
            do_car(car, regen)
        except (RuntimeError, SystemExit, OSError) as e:
            print(f"  ERROR: {e}", flush=True)
            failed.append(car)
    print("\nmanifiesto de la base:", flush=True)
    subprocess.run([sys.executable, "-I", os.path.join(HERE, "make_addon_data.py"), "--base"], cwd=ROOT)
    if failed:
        print(f"\nFALLARON {len(failed)}: {' '.join(failed)}")
        sys.exit(1)
    print(f"\nListo: {len(cars)} auto(s).")


if __name__ == "__main__":
    main()
