"""Addon de prueba de la tarea 02: un auto en un paquete aparte que usa las clases de la base sin copiarlas.

Arma nfsmw_handling_addon/mwtest_rx8/ (proyecto addon de s&box) con:
- el manejo del RX-8 de MW (data/rx8.json de vlt_extract.py -> make_carspec.py) empaquetado en un .csx de comentario;
- un prefab copiado del BMW con GUIDs nuevos y (formato de la tarea 04) un MWCarDefinition que solo trae la ranura
  Handling propia: todo lo demás (modelo, sonido, efectos, cámara) lo toma la base por ruta desde BaseCar =
  bmwm3gtre46 (mw_addon/cars/bmwm3gtre46/<ranura>.csx), sin copiar ni referenciar nada de la base;
- el componente MwTestRx8BaseCheck (código propio, nombre único) que avisa si la base no está cargada.
Todo lo del auto queda bajo Assets/mwtest_rx8/ para no chocar con rutas de la base ni de otros addons.

Uso (después de make_carspec.py, ver BITACORA "Base de vehículos: distribución"):
  python -I tools/vlt_extract.py "nfsmw original compiled/GLOBAL/attributes.bin" --car rx8 --out data/rx8.json
  python -I tools/make_carspec.py data/rx8.json nfsmw_handling_addon/mwtest_rx8/Assets/mwtest_rx8/data/rx8.json
  python -I tools/make_test_rx8_addon.py
"""
import json
import os
import re
import shutil
import uuid

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BASE = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr")
BASE_PREFAB = os.path.join(BASE, "Assets", "entity", "nfsmw_bmw_m3_gtr.prefab")
PROJ = os.path.join(ROOT, "nfsmw_handling_addon", "mwtest_rx8")
ASSETS = os.path.join(PROJ, "Assets")
DIR = "mwtest_rx8"  # carpeta propia del auto dentro de Assets

CAR_JSON = f"{DIR}/data/rx8.json"
CAR_CSX = f"{DIR}/data/handling.csx"
CHECK_CSX = f"{DIR}/code/mwtestrx8basecheck.csx"
PREFAB = f"{DIR}/entity/mwtest_rx8.prefab"
SENT = f"{DIR}/entity/mwtest_rx8.sent"

CHECK_SRC = """/// <summary>
/// Prueba de la tarea 02 (addon mwtest_rx8): avisa si el addon base de NFSMW no está cargado. No nombra ninguna clase
/// de la base (si la nombrara, este script no compilaría justo cuando falta la base): la busca por nombre.
/// </summary>
public sealed class MwTestRx8BaseCheck : Component
{
	TimeSince _since;
	bool _missing;

	protected override void OnStart()
	{
		_missing = TypeLibrary.GetType( "MWVehicle" ) == null;
		_since = 0;
		if ( _missing )
			Log.Warning( "[mwtest_rx8] Falta el addon base 'NFSMW - BMW M3 GTR': suscríbete y actívalo. Este auto no funciona sin él." );
		else
			Log.Info( "[mwtest_rx8] Base de NFSMW encontrada: el RX-8 usa sus componentes." );
	}

	protected override void OnUpdate()
	{
		if ( _missing && _since < 15f )
			DebugOverlay.Text( WorldPosition + Vector3.Up * 60f, "Falta el addon base de NFSMW (BMW M3 GTR)" );
	}
}
"""


def w(path, text):
    full = os.path.join(ASSETS, path)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    with open(full, "w", encoding="utf-8", newline="") as f:
        f.write(text)


def main():
    car_full = os.path.join(ASSETS, CAR_JSON)
    if not os.path.exists(car_full):
        raise SystemExit(f"falta {car_full}: correr vlt_extract.py y make_carspec.py (ver el docstring)")
    with open(car_full, encoding="utf-8") as f:
        text = json.dumps(json.load(f), separators=(",", ":"))
    if "*/" in text:
        raise SystemExit("el JSON contiene */")
    w(CAR_CSX, f"// Datos del addon (tools/make_test_rx8_addon.py desde {CAR_JSON}). No es código: lo lee MWData.Strip.\n/*{text}*/\n")
    w(CHECK_CSX, CHECK_SRC)

    # Prefab: el del BMW con GUIDs nuevos (mismo mapeo en todo el texto, así las referencias internas siguen valiendo).
    with open(BASE_PREFAB, encoding="utf-8") as f:
        src = f.read()
    guids = set(re.findall(r'"__guid":\s*"([0-9a-f-]{36})"', src))
    for g in guids:
        src = src.replace(g, str(uuid.uuid4()))
    prefab = json.loads(src)
    root = prefab["RootObject"]
    root["Name"] = "RX-8 (prueba de base)"
    comps = root["Components"]
    for c in comps:
        if c["__type"] == "MWCarDefinition":
            # Solo Handling propio; el resto de las ranuras las pone la base desde BaseCar.
            for slot in ("MwModel", "MwMesh", "CarFx", "TireFx", "CollisionFx", "BodyMotion", "Camera", "Sound", "SoundModules"):
                c.pop(slot, None)
            c.update({"CarId": "mwtest_rx8", "DisplayName": "RX-8 (prueba de base)", "BaseCar": "bmwm3gtre46",
                      "Handling": CAR_CSX})
        elif c["__type"] == "MWAddonFiles":
            # Solo lo propio: nada de la base viaja en este paquete.
            c.update({"Scripts": [CAR_CSX, CHECK_CSX], "Materials": [], "Textures": [], "Sounds": []})
    comps.append({"__type": "MwTestRx8BaseCheck", "__guid": str(uuid.uuid4()), "__enabled": True, "Flags": 0})
    w(PREFAB, json.dumps(prefab, indent=2) + "\n")

    w(SENT, json.dumps({
        "Prefab": PREFAB,
        "Title": "RX-8 (prueba de base NFSMW)",
        "Description": "Prueba: auto en un addon aparte que usa el código del addon base de NFSMW (BMW M3 GTR). "
                       "Necesita la base suscrita y activada.",
        "Category": "Vehicle",
        "IncludeCode": True,
        "Developer": False,
        "__references": [],
        "__version": 0,
    }, indent=2) + "\n")

    sbproj = os.path.join(PROJ, "mwtest_rx8.sbproj")
    with open(sbproj, "w", encoding="utf-8", newline="") as f:
        f.write(json.dumps({
            "Title": "NFSMW base test - RX-8",
            "Type": "addon",
            "Org": "local",
            "OrgTitle": None,
            "Ident": "mwtest_rx8",
            "Schema": 1,
            "IncludeSourceFiles": False,
            "Resources": None,
            "PublishUsedAssetsOnly": False,
            "PackageReferences": [],
            "EditorReferences": None,
            "Mounts": None,
            "IsStandaloneOnly": False,
            "AI": {"EnableMcpCommunication": True},  # para sbox-cli (publicar con run_csharp)
            "Metadata": {"ParentPackage": "facepunch.sandbox"},
        }, indent=2))
    thumb = os.path.join(PROJ, "thumb.png")
    if not os.path.exists(thumb):
        shutil.copyfile(os.path.join(BASE, "thumb.png"), thumb)

    base_refs = sorted({v for c in comps for k, v in c.items() if isinstance(v, str) and "/" in v and not v.startswith(DIR)})
    print("proyecto:", PROJ)
    print("propios:", CAR_CSX, CHECK_CSX, PREFAB, SENT)
    print("de la base (por ruta, no se copian):", len(base_refs))
    for r in base_refs:
        print("  ", r)


if __name__ == "__main__":
    main()
