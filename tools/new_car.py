"""Crea un auto propio sobre la base de vehículos de MW (tarea 07).

Un auto nuevo = una copia COMPLETA de las estadísticas de un auto de MW (que luego se edita) + un prefab con
MWCarDefinition + el .sent + un BaseCheck. Todo lo demás (modelo, sonido, efectos, cámara) lo toma la base por ruta desde
BaseCar/SoundCar. Formato de cada campo: docs/car_stats.md.

Crear (el auto de partida tiene que estar convertido en la base: tools/make_all.py <auto>):
  python -I tools/new_car.py <auto_mw_base> <org> <auto_nuevo> [--addon <carpeta Assets>] [--sound <auto_mw>]
                             [--name "Nombre"] [--camera] [--model prefab] [--force]
    --addon   carpeta Assets del proyecto donde va el auto (otro addon). Sin esto va al addon de la base (solo para
              probar: un auto de tercero no debe vivir dentro de la base).
    --sound   auto de MW de la base cuyo sonido usa (SoundCar). Sin esto, el de BaseCar.
    --camera  también copia la cámara del auto de partida (data/camera.json) para ajustar alturas de capó/paragolpes.
    --model prefab   ModelType = Prefab (modelo de s&box; hay que poner Body, Wheel_FL... en el prefab, ver BITACORA
              "Prefab de un auto"). Por defecto Mw (usa el modelo del auto de partida).
    --force   sobrescribe una carpeta que ya existe (se pierden tus ediciones del JSON: no lo uses por costumbre).
  Crea <Assets>/mwcar_<org>_<auto>/ con data/handling.json (EL QUE EDITAS), data/handling.csx (empaquetado),
  <auto>.prefab, <auto>.sent y code/<org><auto>basecheck.csx. CarId = <org>_<auto>.

Después de editar un .json:
  python -I tools/new_car.py --pack <carpeta mwcar_...>     valida y vuelve a empaquetar data/*.json en data/*.csx

Geometría de un auto Prefab (ruedas medidas por MWCarModel, tarea 06):
  python -I tools/new_car.py --fit <data/handling.json> <geometria.json>
  geometria.json = el texto de MWCarModel.PrefabGeometryJson (leerlo en Play con run_csharp y guardarlo); copia
  FrontAxle, WheelBase y TrackWidth a las estadísticas (después, --pack).

Las reglas de validación son las de MWCarSpec.Validate (Assets/code/MWCarSpec.csx): si cambia una, cambia la otra.
"""
import glob
import json
import os
import re
import sys
import uuid

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
BASE_PREFAB = os.path.join(ASSETS, "entity", "nfsmw_bmw_m3_gtr.prefab")
SLOTS = ("Handling", "MwModel", "MwMesh", "CarFx", "TireFx", "CollisionFx", "BodyMotion", "Camera", "Sound", "SoundModules", "Paint")
ID_RE = re.compile(r"^[a-z0-9_]+$")


# ---------------------------------------------------------------- validación (espejo de MWCarSpec.Validate)

def check_spec(s):
    """(errores, avisos) de unas estadísticas ya leídas del JSON. Mismas reglas que MWCarSpec.Validate."""
    errors, warnings = [], []

    def ln(name, a, n):
        if a is None:
            errors.append(f"{name} falta (necesita {n} números)")
        elif len(a) < n:
            errors.append(f"{name} tiene {len(a)} números y necesita {n}")

    def sec(name):
        v = s.get(name)
        if v is None:
            errors.append(f"falta la sección {name}")
        return v

    def get(d, k):
        return d.get(k) if isinstance(d, dict) else None

    mass = s.get("Mass", 0)
    if mass <= 0:
        errors.append(f"Mass debe ser > 0 (es {mass})")
    elif mass < 300 or mass > 8000:
        warnings.append(f"Mass {mass} kg fuera de 300–8000")
    ts = s.get("TensorScale")
    if ts is None or len(ts) < 3:
        errors.append("TensorScale necesita 3 números [x, y, z]")
    elif min(ts[:3]) <= 0:
        errors.append("TensorScale debe ser > 0")
    if s.get("Gravity", -9.8128) >= 0:
        warnings.append(f"Gravity {s.get('Gravity')} debería ser negativa (−9.81)")

    c = sec("Chassis")
    if c is not None:
        for k in ("ShockDigression", "SpringProgression", "Travel", "RideHeight", "TrackWidth", "ShockExtStiffness",
                  "ShockStiffness", "SpringStiffness", "ShockValving", "SwaybarStiffness"):
            ln("Chassis." + k, c.get(k), 2)
        wb = c.get("WheelBase", 0)
        fa = c.get("FrontAxle", 0)
        if wb <= 0:
            errors.append(f"Chassis.WheelBase debe ser > 0 m (es {wb})")
        elif wb < 1.5 or wb > 5:
            warnings.append(f"Chassis.WheelBase {wb} m fuera de 1.5–5")
        if wb > 0 and (fa <= 0 or fa >= wb):
            warnings.append(f"Chassis.FrontAxle {fa} m debería estar entre 0 y WheelBase ({wb})")
        if not 0 <= c.get("FrontWeightBias", 0) <= 100:
            warnings.append(f"Chassis.FrontWeightBias {c.get('FrontWeightBias')} fuera de 0–100 (%)")
        if not 0 <= c.get("AeroCG", 0) <= 100:
            warnings.append(f"Chassis.AeroCG {c.get('AeroCG')} fuera de 0–100 (%)")
        if c.get("DragCoefficient", 0) < 0:
            warnings.append("Chassis.DragCoefficient negativo")
        if c.get("ShockBlowout", 0) <= 0:
            warnings.append(f"Chassis.ShockBlowout {c.get('ShockBlowout')} <= 0: los amortiguadores se anulan siempre")
        tr, rh, tw, sp = c.get("Travel"), c.get("RideHeight"), c.get("TrackWidth"), c.get("SpringStiffness")
        for i in range(2):
            ax = "delantero" if i == 0 else "trasero"
            if tr and len(tr) >= 2:
                if tr[i] <= 0:
                    errors.append(f"Chassis.Travel[{i}] ({ax}) debe ser > 0 in")
            if rh and len(rh) >= 2 and rh[i] <= 0:
                warnings.append(f"Chassis.RideHeight[{i}] ({ax}) {rh[i]} <= 0 in")
            if tw and len(tw) >= 2 and not 0.8 <= tw[i] <= 3:
                warnings.append(f"Chassis.TrackWidth[{i}] ({ax}) {tw[i]} m fuera de 0.8–3 (¿está en pulgadas?)")
            if sp and len(sp) >= 2 and sp[i] <= 0:
                errors.append(f"Chassis.SpringStiffness[{i}] ({ax}) debe ser > 0 lb/in")

    t = sec("Tires")
    if t is not None:
        for k in ("GripScale", "DynamicGrip", "StaticGrip", "AspectRatio", "RimSize", "SectionWidth"):
            ln("Tires." + k, t.get(k), 2)
        if not t.get("YawControl"):
            errors.append("Tires.YawControl necesita al menos 1 número (la curva por velocidad; el M3 tiene 4)")
        if t.get("Steering", 0) <= 0:
            warnings.append(f"Tires.Steering {t.get('Steering')} <= 0: el auto no gira")
        sw, ar, rs = t.get("SectionWidth"), t.get("AspectRatio"), t.get("RimSize")
        if sw and ar and rs and min(len(sw), len(ar), len(rs)) >= 2:
            for i in range(2):
                ax = "delantero" if i == 0 else "trasero"
                if not 100 <= sw[i] <= 450:
                    warnings.append(f"Tires.SectionWidth[{i}] ({ax}) {sw[i]} fuera de 100–450 (mm)")
                if not 10 <= ar[i] <= 100:
                    warnings.append(f"Tires.AspectRatio[{i}] ({ax}) {ar[i]} fuera de 10–100 (%)")
                if not 10 <= rs[i] <= 30:
                    warnings.append(f"Tires.RimSize[{i}] ({ax}) {rs[i]} fuera de 10–30 (pulgadas)")
        for k in ("StaticGrip", "DynamicGrip", "GripScale"):
            v = t.get(k)
            if v and len(v) >= 2 and (v[0] <= 0 or v[1] <= 0):
                errors.append(f"Tires.{k} debe ser > 0")

    b = sec("Brakes")
    if b is not None:
        ln("Brakes.BrakeLock", b.get("BrakeLock"), 2)
        ln("Brakes.Brakes", b.get("Brakes"), 2)
        v = b.get("Brakes")
        if v and len(v) >= 2 and (v[0] <= 0 or v[1] <= 0):
            warnings.append("Brakes.Brakes <= 0: sin freno en un eje")

    e = sec("Engine")
    if e is not None:
        tq = e.get("Torque")
        if tq is None or len(tq) < 2:
            errors.append("Engine.Torque necesita al menos 2 puntos (ft-lb, repartidos entre Idle y MaxRpm)")
        elif min(tq) < 0:
            warnings.append("Engine.Torque tiene valores negativos")
        if not e.get("EngineBraking"):
            errors.append("Engine.EngineBraking necesita al menos 1 número (0–1)")
        idle, mx, red = e.get("Idle", 0), e.get("MaxRpm", 0), e.get("RedLine", 0)
        if idle <= 0:
            errors.append(f"Engine.Idle debe ser > 0 rpm (es {idle})")
        if mx <= idle:
            errors.append(f"Engine.MaxRpm ({mx}) debe ser mayor que Idle ({idle})")
        if red <= idle:
            errors.append(f"Engine.RedLine ({red}) debe ser mayor que Idle ({idle})")
        elif red > mx:
            warnings.append(f"Engine.RedLine ({red}) mayor que MaxRpm ({mx}): la curva de torque se acaba antes del corte")
        if mx > 20000:
            warnings.append(f"Engine.MaxRpm {mx} mayor que 20000")
        if e.get("FlywheelMass", 0) <= 0:
            warnings.append("Engine.FlywheelMass <= 0")

    tr_ = sec("Transmission")
    if tr_ is not None:
        gr = tr_.get("GearRatio")
        if gr is None or len(gr) < 3:
            errors.append("Transmission.GearRatio necesita al menos 3 números: [reversa, neutro, 1ª, ...]")
        else:
            if gr[0] <= 0:
                warnings.append(f"Transmission.GearRatio[0] (reversa) {gr[0]} debería ser > 0 (en MW la reversa es positiva, p. ej. 3.2)")
            for i in range(2, len(gr)):
                if gr[i] <= 0:
                    errors.append(f"Transmission.GearRatio[{i}] (marcha {i - 1}) debe ser > 0")
            ge = tr_.get("GearEfficiency")
            if ge is None or len(ge) < len(gr):
                warnings.append("Transmission.GearEfficiency tiene menos números que GearRatio: las marchas que faltan tendrán eficiencia 0 y no avanzarán")
        d = tr_.get("Differential")
        if d is None or len(d) < 3:
            errors.append("Transmission.Differential necesita 3 números [delantero, trasero, central]")
        if tr_.get("FinalGear", 0) <= 0:
            errors.append(f"Transmission.FinalGear debe ser > 0 (es {tr_.get('FinalGear')})")
        if not 0 <= tr_.get("TorqueSplit", 0) <= 1:
            warnings.append(f"Transmission.TorqueSplit {tr_.get('TorqueSplit')} fuera de 0–1 (0 = tracción trasera, 1 = delantera)")

    if s.get("Induction") is None:
        errors.append("falta la sección Induction (aunque sea con ceros)")
    n = s.get("Nos")
    if n is None:
        errors.append("falta la sección Nos (aunque sea con ceros)")
    elif n.get("NosCapacity", 0) < 0 or n.get("TorqueBoost", 0) < 0:
        warnings.append("Nos.NosCapacity o Nos.TorqueBoost negativo")

    r = s.get("RigidBody")
    if r is None:
        errors.append("falta la sección RigidBody (copia la del auto de partida)")
    else:
        for k, need in (("WallFriction", 2), ("WallElasticity", 3), ("WorldMomentScale", 3), ("GroundFriction", 2),
                        ("GroundElasticity", 3), ("GroundMomentScale", 3), ("ObjFriction", 2), ("ObjElasticity", 3),
                        ("ObjMomentScale", 4)):
            # MWRigidBodySpec trae valores por defecto: un campo ausente no es error en el juego
            if k in r:
                ln("RigidBody." + k, r.get(k), need)
    return errors, warnings


def report(label, spec):
    errors, warnings = check_spec(spec)
    for w in warnings:
        print(f"  aviso: {w}")
    for e in errors:
        print(f"  ERROR: {e}")
    return errors


# ---------------------------------------------------------------- utilidades

def pack_json(json_path, csx_path, note):
    """JSON editable -> .csx de solo comentario (lo lee MWData.Strip). Igual que make_addon_data.pack."""
    with open(json_path, encoding="utf-8") as f:
        text = json.dumps(json.load(f), separators=(",", ":"))
    if "*/" in text:
        raise SystemExit(f"{json_path}: contiene */, no se puede guardar en un comentario")
    os.makedirs(os.path.dirname(csx_path), exist_ok=True)
    with open(csx_path, "w", encoding="utf-8", newline="") as f:
        f.write(f"// Datos del addon ({note}). No es código: lo lee MWData.Strip.\n/*{text}*/\n")


def new_guids(node):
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


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text)


def pascal(text):
    return "".join(p[:1].upper() + p[1:] for p in text.split("_") if p)


CHECK_SRC = """/// <summary>
/// Avisa si el addon base «MW Vehicle Base» no está cargado (este auto no funciona sin él). No nombra ninguna clase de la
/// base (si la nombrara, este script no compilaría justo cuando falta la base): la busca por nombre.
/// </summary>
public sealed class {cls} : Component
{
	TimeSince _since;
	bool _missing;

	protected override void OnStart()
	{
		_missing = TypeLibrary.GetType( "MWVehicle" ) == null;
		_since = 0;
		if ( _missing )
			Log.Warning( "[{car_id}] Falta el addon base 'MW Vehicle Base': suscríbete y actívalo. Este auto no funciona sin él." );
	}

	protected override void OnUpdate()
	{
		if ( _missing && _since < 15f )
			DebugOverlay.Text( WorldPosition + Vector3.Up * 60f, "Falta el addon base MW Vehicle Base" );
	}
}
"""


# ---------------------------------------------------------------- modos

def cmd_create(args):
    def opt(name, takes_value=True):
        if name in args:
            i = args.index(name)
            if not takes_value:
                del args[i]
                return True
            v = args[i + 1]
            del args[i:i + 2]
            return v
        return None if takes_value else False
    addon = opt("--addon")
    sound = opt("--sound")
    display = opt("--name")
    model = opt("--model")
    camera = opt("--camera", False)
    force = opt("--force", False)
    if len(args) != 3:
        raise SystemExit(__doc__)
    base, org, auto = args
    for what, v in (("<org>", org), ("<auto_nuevo>", auto), ("<auto_mw_base>", base)):
        if not ID_RE.match(v):
            raise SystemExit(f"{what} '{v}': solo minúsculas, dígitos y _")
    if not org[0].isalpha():
        raise SystemExit("<org> tiene que empezar con una letra (da el nombre de una clase de C#)")
    if model not in (None, "mw", "prefab"):
        raise SystemExit("--model: mw | prefab")
    out_assets = os.path.abspath(addon) if addon else ASSETS
    if not os.path.isdir(out_assets):
        raise SystemExit(f"--addon: no existe la carpeta {out_assets}")

    src = os.path.join(ASSETS, "data", "cars", f"{base}.json")
    if not os.path.exists(src):
        raise SystemExit(f"El auto de partida '{base}' no está convertido en la base (falta {os.path.relpath(src, ROOT)}).\n"
                         f"Conviértelo: python -I tools/make_all.py {base}   (lista de autos: --list)")
    if sound and not os.path.exists(os.path.join(ASSETS, "mw_addon", "cars", sound, "sound.csx")):
        raise SystemExit(f"--sound '{sound}': la base no trae el sonido de ese auto (falta mw_addon/cars/{sound}/sound.csx)")
    if camera and not os.path.exists(os.path.join(ASSETS, "data", "camera", f"camera_{base}.json")):
        raise SystemExit(f"--camera: falta data/camera/camera_{base}.json (¿make_all.py {base}?)")

    car_id = f"{org}_{auto}"
    folder = f"mwcar_{org}_{auto}"
    car_dir = os.path.join(out_assets, folder)
    if os.path.exists(car_dir) and not force:
        raise SystemExit(f"{car_dir} ya existe (tus ediciones están ahí). Si quieres empezar de cero, agrega --force.")
    display = display or " ".join(p.capitalize() for p in auto.split("_"))

    with open(src, encoding="utf-8") as f:
        spec = json.load(f)
    spec["Name"] = car_id  # identidad: manda CarId (Model, el nombre del modelo de MW, queda igual)
    print(f"estadísticas de partida: {base} (masa {spec['Mass']} kg)")
    if report(base, spec):
        raise SystemExit("el auto de partida no pasa la validación: no se crea nada")

    files = {}  # ranura -> ruta relativa a Assets (lo que va al prefab y al manifiesto)

    def put_slot(slot, spec_obj):
        jpath = os.path.join(car_dir, "data", slot.lower() + ".json")
        os.makedirs(os.path.dirname(jpath), exist_ok=True)
        with open(jpath, "w", encoding="utf-8", newline="") as f:
            f.write(json.dumps(spec_obj, indent=2) + "\n")
        rel = f"{folder}/data/{slot.lower()}.csx"
        pack_json(jpath, os.path.join(out_assets, rel), f"tools/new_car.py, desde {folder}/data/{slot.lower()}.json")
        files[slot] = rel

    put_slot("Handling", spec)
    if camera:
        with open(os.path.join(ASSETS, "data", "camera", f"camera_{base}.json"), encoding="utf-8") as f:
            put_slot("Camera", json.load(f))

    # BaseCheck
    cls = f"{pascal(org)}{pascal(auto)}BaseCheck"
    check_rel = f"{folder}/code/{cls.lower()}.csx"
    write(os.path.join(out_assets, check_rel), CHECK_SRC.replace("{cls}", cls).replace("{car_id}", car_id))

    # Prefab: el del BMW con GUID nuevos, solo con lo del auto
    with open(BASE_PREFAB, encoding="utf-8") as f:
        prefab = new_guids(json.load(f))
    root = prefab["RootObject"]
    root["Name"] = display
    for c in root["Components"]:
        if c["__type"] == "MWCarDefinition":
            for k in SLOTS:
                c.pop(k, None)
            c.update({"FormatVersion": 1, "CarId": car_id, "DisplayName": display, "BaseCar": base,
                      "ModelType": "Prefab" if model == "prefab" else "Mw"})
            if sound:
                c["SoundCar"] = sound
            else:
                c.pop("SoundCar", None)
            c.update(files)
        elif c["__type"] == "MWAddonFiles":
            c.update({"Scripts": sorted(list(files.values()) + [check_rel]), "Materials": [], "Textures": [], "Sounds": []})
    root["Components"].append({"__type": cls, "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    prefab_rel = f"{folder}/{auto}.prefab"
    write(os.path.join(out_assets, prefab_rel), json.dumps(prefab, indent=2) + "\n")

    sent = {"Prefab": prefab_rel, "Title": display,
            "Description": f"{display}: auto con el manejo de Need for Speed: Most Wanted (MW Vehicle Base). Necesita el addon base activado.",
            "Category": "Vehicle", "IncludeCode": True, "Developer": False, "__references": [], "__version": 0}
    write(os.path.join(out_assets, f"{folder}/{auto}.sent"), json.dumps(sent, indent=2) + "\n")

    print(f"\ncreado {folder}/ en {out_assets}")
    for p in sorted(glob.glob(os.path.join(car_dir, "**", "*"), recursive=True)):
        if os.path.isfile(p):
            print("  ", os.path.relpath(p, out_assets).replace("\\", "/"))
    print(f"\nSiguiente:\n  1. Edita {folder}/data/handling.json (docs/car_stats.md explica cada campo).\n"
          f"  2. python -I tools/new_car.py --pack \"{car_dir}\"   (valida y vuelve a empaquetar)\n"
          f"  3. Abre el proyecto en s&box y aparece el auto desde Entities → Vehicle.")
    if model == "prefab":
        print("  Modelo Prefab: agrega al prefab los hijos Body, Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR y los marcadores de luces\n"
              "  (BITACORA, \"Prefab de un auto\"); mide la geometría en Play y úsala con --fit.")
    else:
        print(f"  Modelo Mw: se ve y suena como {base}; cambia solo las estadísticas (para otro modelo: --model prefab).")


def cmd_pack(args):
    if len(args) != 1:
        raise SystemExit(__doc__)
    car_dir = os.path.abspath(args[0])
    jsons = sorted(glob.glob(os.path.join(car_dir, "data", "*.json")))
    if not jsons:
        raise SystemExit(f"{car_dir}/data no tiene .json")
    bad = False
    for j in jsons:
        slot = os.path.splitext(os.path.basename(j))[0]
        with open(j, encoding="utf-8") as f:
            try:
                data = json.load(f)
            except ValueError as e:
                print(f"{slot}.json: JSON inválido: {e}")
                bad = True
                continue
        print(f"{slot}.json")
        if slot == "handling" and report(slot, data):
            bad = True
            continue
    if bad:
        raise SystemExit("hay errores: no se empaquetó nada (los avisos no bloquean, los ERROR sí)")
    folder = os.path.basename(car_dir)
    for j in jsons:
        csx = j[:-5] + ".csx"
        pack_json(j, csx, f"tools/new_car.py, desde {folder}/data/{os.path.basename(j)}")
        print("empaquetado", os.path.relpath(csx, os.path.dirname(car_dir)).replace("\\", "/"))


def cmd_fit(args):
    if len(args) != 2:
        raise SystemExit(__doc__)
    hpath, gpath = args
    with open(hpath, encoding="utf-8") as f:
        spec = json.load(f)
    with open(gpath, encoding="utf-8") as f:
        geo = json.load(f)
    for k in ("FrontAxle", "WheelBase", "TrackWidth"):
        if k not in geo:
            raise SystemExit(f"{gpath}: falta {k} (tiene que ser el texto de MWCarModel.PrefabGeometryJson)")
    ch = spec.setdefault("Chassis", {})
    for k in ("FrontAxle", "WheelBase", "TrackWidth"):
        old = ch.get(k)
        ch[k] = [round(x, 4) for x in geo[k]] if isinstance(geo[k], list) else round(geo[k], 4)
        print(f"Chassis.{k}: {old} -> {ch[k]}")
    with open(hpath, "w", encoding="utf-8", newline="") as f:
        f.write(json.dumps(spec, indent=2) + "\n")
    print(f"escrito {hpath}; corre --pack para empaquetarlo")
    if "RenderTireRadius" in geo:
        print(f"(radio de render de las ruedas del prefab: {geo['RenderTireRadius']} m; el radio de la física sale de "
              f"Tires.SectionWidth/AspectRatio/RimSize: ajústalos si difiere)")


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help"):
        print(__doc__)
        return
    if args[0] == "--pack":
        cmd_pack(args[1:])
    elif args[0] == "--fit":
        cmd_fit(args[1:])
    else:
        cmd_create(args)


if __name__ == "__main__":
    main()
