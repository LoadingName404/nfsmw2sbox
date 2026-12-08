"""(Tuneo 05, prueba) Piezas visuales de prueba para el mecanismo de la base (MWCarParts / MWCarModel.ApplyParts).
La exportación de verdad de las piezas de cada auto es la tuneo 06: esto es solo para probar en el editor.

  python -I tools/make_test_parts.py mw [auto]      (por defecto 911turbo)
      Copia TEMPORALMENTE el auto de su proyecto (nfsmw_<auto>/Assets) a la base (el editor solo abre la base), vuelve a
      exportar su modelo con las piezas de prueba como partes aparte (make_car_model.export con split/extra), escribe
      data/parts/parts_<auto>.json (kits KIT00..04 con sus escapes y el corrimiento de ruedas de ecar, capó de serie + 3
      STYLE, alerón propio / ninguno / uno universal en el marcador SPOILER, una toma de techo universal en ROOF_SCOOP) y
      corre make_mwm_json.py y make_addon_data.py. Anota en tools/logs/ qué archivos había antes.
  python -I tools/make_test_parts.py copy [auto]    (tuneo 06) solo copia el auto de su proyecto a la base, con sus piezas reales
      (las de make_car_parts.py), para probarlo en Play. Se limpia con "clean".
  python -I tools/make_test_parts.py clean [auto]   borra de la base lo que agregó "mw" (y lo que el editor compiló al
      lado) y vuelve a correr make_addon_data.py --base. El proyecto del auto no se toca nunca.
  python -I tools/make_test_parts.py buggy          Assets/test/mwtest_prefab_buggy_parts.prefab: el buggy de prueba
      (test/mwtest_prefab_buggy.prefab, tarea 06) con MWCarParts, MWCarTuning y dos ranuras de piezas Prefab:
      Body = Kit_A (de serie, dentro de Body, con un LEFT_EXHAUST) o Kit_B (hijo de la raíz, fuera de Body, con otro
      LEFT_EXHAUST); Spoiler = ninguno (de serie) o Wing (dentro de Body). Datos en test/mwtest_buggy_parts.csx.
"""
import json
import os
import shutil
import subprocess
import sys
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
BASE_ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
LOGS = os.path.join(HERE, "logs")
GAME = os.path.join(ROOT, "nfsmw original compiled")


def files_under(d):
    out = set()
    for dp, _, fs in os.walk(d):
        for f in fs:
            out.add(os.path.relpath(os.path.join(dp, f), d).replace("\\", "/"))
    return out


def run(script, *args):
    r = subprocess.run([sys.executable, "-I", os.path.join(HERE, script), *args], cwd=ROOT)
    if r.returncode != 0:
        raise SystemExit(f"falló {script} {' '.join(args)}")


def state_path(car):
    return os.path.join(LOGS, f"test_parts_{car}.json")


def test_parts(car):
    """(split, extra, datos de Parts) de prueba, con nombres y valores del juego (DBCarParts, ecar)."""
    import vlt_extract as v
    CAR = car.upper()
    vault = v.Vault(os.path.join(GAME, "GLOBAL", "attributes.bin"), v.Names())
    ecar = vault.resolved(v.hash32("ecar"), v.hash32(car))
    kf, kr = ecar.get("KitWheelOffsetFront", [0] * 6), ecar.get("KitWheelOffsetRear", [0] * 6)
    import geometry
    solids = {s.name for s in geometry.read(os.path.join(GAME, "CARS", CAR, "GEOMETRY.BIN"))}

    split, extra = [], []
    body = []
    for k in range(10):
        s = f"{CAR}_KIT{k:02d}_BODY_A"
        if s not in solids:
            continue
        split.append((f"kit{k:02d}_body", [s]))
        # KITNUMBER = k (BODY_0k en DBCarParts); KitWheelOffset en mm (CarRenderInfo::UpdateWheelYRenderOffset × 0,001)
        body.append({"Name": f"BODY_{k:02d}", "Meshes": [f"kit{k:02d}_body"], "Solids": [s],
                     "WheelOffset": [kf[k] * 0.001 if k < len(kf) else 0, kr[k] * 0.001 if k < len(kr) else 0]})
    hood = []
    if f"{CAR}_KIT00_HOOD_A" in solids:
        split.append(("kit00_hood", [f"{CAR}_KIT00_HOOD_A"]))
        hood.append({"Name": "STOCK", "Meshes": ["kit00_hood"], "Solids": [f"{CAR}_KIT00_HOOD_A"]})
        for st in ("STYLE02", "STYLE05", "STYLE13"):
            s = f"{CAR}_{st}_HOOD_A"
            if s in solids:
                split.append((st.lower() + "_hood", [s]))
                hood.append({"Name": st + "_HOOD", "Meshes": [st.lower() + "_hood"], "Solids": [s]})
    spoiler = [{"Name": "NONE"}]
    if f"{CAR}_KIT00_SPOILER_A" in solids:
        # pieza SPOILER, nivel 0: el juego la dibuja en el origen del modelo (CarRender.cpp ~3280)
        split.append(("kit00_spoiler", [f"{CAR}_KIT00_SPOILER_A"]))
        spoiler.append({"Name": "SPOILER", "Meshes": ["kit00_spoiler"], "Solids": [f"{CAR}_KIT00_SPOILER_A"]})
    base = []
    if f"{CAR}_KIT00_UNIVERSAL_SPOILER_BASE_A" in solids:
        split.append(("kit00_universal_spoiler_base", [f"{CAR}_KIT00_UNIVERSAL_SPOILER_BASE_A"]))
        base = ["kit00_universal_spoiler_base"]
    extra.append(("spoiler_style01_porsches", "CARS/SPOILER_PORSCHES", "SPOILER_STYLE01_PORSCHES_A"))
    # universal (nivel > 0): en el marcador SPOILER del sólido BASE, con la base universal visible (CarRender.cpp ~1896)
    spoiler.append({"Name": "SPOILER_STYLE01_PORSCHES", "Meshes": base, "MarkerMeshes": ["spoiler_style01_porsches"],
                    "Marker": ["SPOILER"]})
    extra.append(("roof_style01", "CARS/ROOF", "ROOF_STYLE01_A"))
    roof = [{"Name": "NONE"}, {"Name": "ROOF_STYLE01", "MarkerMeshes": ["roof_style01"], "Marker": ["ROOF_SCOOP"]}]

    slots = [{"Name": "Body", "MwSlot": 23, "Aero": True, "Stock": 0, "Parts": body},
             {"Name": "Spoiler", "MwSlot": 44, "Aero": True, "Stock": 0, "Parts": spoiler},
             {"Name": "Hood", "MwSlot": 63, "Aero": False, "Stock": 0, "Parts": hood},
             {"Name": "Roof", "MwSlot": 62, "Aero": False, "Stock": 0, "Parts": roof}]
    return split, extra, {"Slots": [s for s in slots if s["Parts"]]}


def do_mw(car, copy_only=False):
    proj = os.path.join(ROOT, "nfsmw_handling_addon", f"nfsmw_{car}", "Assets")
    if not os.path.isdir(proj):
        raise SystemExit(f"no existe {proj}")
    os.makedirs(LOGS, exist_ok=True)
    sp = state_path(car)
    if os.path.exists(sp):
        state = json.load(open(sp, encoding="utf-8"))
    else:
        state = {"before": sorted(files_under(BASE_ASSETS)), "copied": []}
    before = set(state["before"])

    copied = set(state["copied"])
    for r in sorted(files_under(proj)):
        if r.endswith("_c") or os.path.exists(os.path.join(BASE_ASSETS, r)):
            continue
        dst = os.path.join(BASE_ASSETS, r)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(os.path.join(proj, r), dst)
        copied.add(r)
    state["copied"] = sorted(copied)
    json.dump(state, open(sp, "w", encoding="utf-8"), indent=1)
    print(f"copiados a la base {len(copied)} archivos de {os.path.relpath(proj, ROOT)} (estado en {os.path.relpath(sp, ROOT)})")

    if copy_only:  # tuneo 06: el auto ya trae sus piezas reales (make_car_parts.py): solo copiarlo para probarlo en el editor
        new = sorted(files_under(BASE_ASSETS) - before)
        print(f"archivos nuevos en la base: {len(new)}. Limpiar: python -I tools/make_test_parts.py clean {car}")
        return
    import make_car_model
    split, extra, parts = test_parts(car)
    make_car_model.export(BASE_ASSETS, car, "FFFFFF", split, extra)
    run("make_mwm_json.py", car)
    out = os.path.join(BASE_ASSETS, "data", "parts", f"parts_{car}.json")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        json.dump(parts, f, indent=2)
    print("piezas:", ", ".join(f"{s['Name']} {len(s['Parts'])}" for s in parts["Slots"]))
    run("make_addon_data.py", car)
    new = sorted(files_under(BASE_ASSETS) - before)
    print(f"archivos nuevos en la base: {len(new)}. Limpiar: python -I tools/make_test_parts.py clean {car}")


def do_clean(car):
    sp = state_path(car)
    if not os.path.exists(sp):
        raise SystemExit(f"no hay {sp}: nada que limpiar")
    state = json.load(open(sp, encoding="utf-8"))
    before = set(state["before"])
    dirs = set(os.path.dirname(r) for r in state["copied"])
    removed = 0
    for r in sorted(files_under(BASE_ASSETS) - before):
        # solo lo de la prueba: lo copiado, lo que tiene el auto en la ruta y lo que el editor compiló en esas carpetas
        if r in state["copied"] or car in r.lower() or os.path.dirname(r) in dirs:
            os.remove(os.path.join(BASE_ASSETS, r))
            removed += 1
    for dp, ds, fs in sorted(os.walk(BASE_ASSETS), key=lambda x: -len(x[0])):
        if not ds and not fs and os.path.relpath(dp, BASE_ASSETS) != ".":
            os.rmdir(dp)
    os.remove(sp)
    print(f"borrados {removed} archivos de la prueba")
    run("make_addon_data.py", "--base")


def do_buggy():
    src = os.path.join(BASE_ASSETS, "test", "mwtest_prefab_buggy.prefab")
    dst = os.path.join(BASE_ASSETS, "test", "mwtest_prefab_buggy_parts.prefab")
    data_rel = "test/mwtest_buggy_parts.csx"
    p = json.load(open(src, encoding="utf-8"))
    text = json.dumps(p)
    import re
    for g in set(re.findall(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", text)):
        text = text.replace(g, str(uuid.uuid4()))
    p = json.loads(text)
    r = p["RootObject"]
    r["Name"] = "MW Test Buggy (parts)"

    def go(name, pos, rot="0,0,0,1", comps=(), children=(), scale="1,1,1"):
        return {"__guid": str(uuid.uuid4()), "__version": 2, "Flags": 0, "Name": name, "Position": pos, "Rotation": rot,
                "Scale": scale, "Tags": "", "Enabled": True, "NetworkMode": 2, "NetworkFlags": 0, "NetworkOrphaned": 0,
                "NetworkTransmit": True, "OwnerTransfer": 1, "Components": list(comps), "Children": list(children)}

    def box(tint):
        return {"__type": "Sandbox.ModelRenderer", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0,
                "Model": "models/dev/box.vmdl", "RenderType": "On", "Tint": tint}

    body = next(c for c in r["Children"] if c["Name"] == "Body")
    bp = [float(x) for x in body["Position"].split(",")]

    def at(x, y, z):  # posición en ejes de la raíz → dentro de Body (Body sin giro)
        return f"{x - bp[0]:g},{y - bp[1]:g},{z - bp[2]:g}"
    back = "0,0,1,0"
    # Kit_A (de serie, dentro de Body): estribos verdes + LEFT_EXHAUST a la izquierda; Kit_B (fuera de Body): azules + otro
    # Kit_A está en el origen de la raíz (dentro de Body) y Kit_B es hijo de la raíz en su origen: sus hijos van en ejes de la raíz
    def rp(x, y, z):
        return f"{x:g},{y:g},{z:g}"
    kit_a = go("Kit_A", at(0, 0, 0), children=[
        go("SkirtL", rp(0, 34, -22), comps=[box("0.2,0.8,0.2,1")], scale="1.6,0.1,0.15"),
        go("SkirtR", rp(0, -34, -22), comps=[box("0.2,0.8,0.2,1")], scale="1.6,0.1,0.15"),
        go("LEFT_EXHAUST", rp(-89, 19, -15), back)])
    kit_b = go("Kit_B", rp(0, 0, 0), children=[
        go("SkirtL", rp(0, 36, -24), comps=[box("0.2,0.3,0.9,1")], scale="2.0,0.15,0.25"),
        go("SkirtR", rp(0, -36, -24), comps=[box("0.2,0.3,0.9,1")], scale="2.0,0.15,0.25"),
        go("LEFT_EXHAUST", rp(-60, 40, -20), "0,0,0.7071,0.7071")])
    wing = go("Wing", at(-80, 0, 18), comps=[box("0.9,0.1,0.1,1")], scale="0.3,1.4,0.05")
    body["Children"] = body.get("Children", []) + [kit_a, wing]
    r["Children"].append(kit_b)

    parts = {"Slots": [
        {"Name": "Body", "Aero": True, "Stock": 0, "Parts": [{"Name": "KIT_A", "Objects": ["Kit_A"]},
                                                              {"Name": "KIT_B", "Objects": ["Kit_B"]}]},
        {"Name": "Spoiler", "Aero": True, "Stock": 0, "Parts": [{"Name": "NONE"}, {"Name": "WING", "Objects": ["Wing"]}]}]}
    with open(os.path.join(BASE_ASSETS, *data_rel.split("/")), "w", encoding="utf-8", newline="") as f:
        f.write("// Datos de prueba (tools/make_test_parts.py buggy). No es código: lo lee MWData.Strip.\n/*" +
                json.dumps(parts, separators=(",", ":")) + "*/\n")
    comps = r["Components"]
    for c in comps:
        if c["__type"] == "MWCarDefinition":
            c["Parts"] = data_rel
            c["CarId"] = "mwtest_buggy_parts"
    for t in ("MWCarTuning", "MWCarParts"):
        if not any(c["__type"] == t for c in comps):
            comps.append({"__type": t, "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    with open(dst, "w", encoding="utf-8") as f:
        f.write(json.dumps(p, indent=2))
    print("ok", os.path.relpath(dst, ROOT), "+", data_rel)


def main():
    args = sys.argv[1:]
    if not args:
        raise SystemExit(__doc__)
    car = args[1] if len(args) > 1 else "911turbo"
    if args[0] == "mw":
        do_mw(car)
    elif args[0] == "copy":
        do_mw(car, copy_only=True)
    elif args[0] == "clean":
        do_clean(car)
    elif args[0] == "buggy":
        do_buggy()
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main()
