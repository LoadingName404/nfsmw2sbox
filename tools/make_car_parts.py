"""(Tuneo 06) Piezas visuales propias de cada auto de MW: qué sólidos de su GEOMETRY.BIN van como piezas de cada ranura y
el JSON de ranuras (`data/parts/parts_<auto>.json`, formato de la tuneo 05: BITACORA "Tuneo 05: piezas visuales").

Lo usa `make_car_model.export` (el paso "modelo y texturas" de make_all.py): saca los sólidos de las piezas como partes
aparte del .mwm y escribe el JSON. Los sólidos salen de las piezas del juego, no de una lista a mano:
  - Body (BODY 23): `<AUTO>_KITxx_BODY_A`, un kit entero de carrocería (paragolpes, faldones; cada uno trae sus escapes). KIT00
    es la pieza de serie (se separa de la carrocería para poder cambiarla). Corrimiento de ruedas = ecar `KitWheelOffsetFront/
    Rear[KITNUMBER]` × 0,001 (CarRenderInfo::UpdateWheelYRenderOffset).
  - Hood (HOOD 63): `KIT00_HOOD_A` (de serie) y los `STYLExx_HOOD_A`.
  - Spoiler (SPOILER 44): `KIT00_SPOILER_A`, el alerón propio, **es la pieza de serie** (RideInfo::SetStockParts →
    SetUpgradePart(slot, 0) → FindPartWithLevel: en DBCarParts hay un `SPOILER` de nivel 0 por tipo de auto y los universales
    son de nivel ≥ 1). Un auto sin ese sólido tiene "ninguno" de serie. Los universales (CARS/SPOILER*) los agrega `shared`.
Las piezas compartidas (alerones universales, tomas de techo, llantas de marca) NO se exportan sin decidirlo con el usuario:
`shared` (ver `plan`) está vacío por defecto.

Uso:
  python -I tools/make_car_parts.py --medir [auto ...]    tabla de piezas por auto y tamaño estimado (no escribe nada)
  python -I tools/make_car_parts.py --medir --all         todos los autos de make_all.py --list
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
GAME = os.path.join(ROOT, "nfsmw original compiled")

# Bytes por vértice de la malla publicada (con índices). Tuneo 06: 81 B en el JSON de entonces; tarea 15: 12,4 B en
# mw_addon/cars/<auto>/mwmesh.png (911 Turbo: 1 995 186 B / 160 390 vértices; el índice .csx suma ~0,9 B más).
PNG_BYTES_PER_VERTEX = 12.4


def read_solids(car):
    """Sólidos LOD A del auto: nombre -> Solid (tools/geometry.py)."""
    import geometry
    return {s.name: s for s in geometry.read(os.path.join(GAME, "CARS", car.upper(), "GEOMETRY.BIN")) if s.name.endswith("_A")}


# --- piezas compartidas (decididas con el usuario, 2026-12-08: CADA auto lleva su propia copia, aunque se repita entre addons)

BASE_CARS = ("bmwm3gtre46",)   # autos que viven en la base (BASE_CARS de make_car_project.py): la base no crece, sin compartidas
# Tamaños de llanta (INNER_RADIUS, pulgadas) que se exportan por diseño. Las 164 llantas de MW son 41 diseños × 4 tamaños (17–20) y
# todas valen en todos los autos (CarTypeInfo 17–20 en los 84 tipos). Cada tamaño agrega ≈ 5,7 MB de mallas por auto (+ las texturas
# de los diseños, que se comparten entre tamaños): con los cuatro serían ≈ 23 MB por auto. APROXIMACIÓN: un solo tamaño (18).
WHEEL_SIZES = (18,)
# Familia de alerones universales por auto (SlotTypes, BITACORA "Tuneo: investigación"); el resto usa la general. Los hashes son el
# tipo de auto de las piezas de la ranura 44 en DBCarParts.
SPOILER_FAMILY = {"911turbo": "PORSCHES", "tt": "PORSCHES", "997s": "PORSCHES", "caymans": "PORSCHES",
                  "carreragt": "CARRERA", "fordgt": "CARRERA",
                  "a3": "HATCH", "gti": "HATCH", "clio": "HATCH", "punto": "HATCH"}
SPOILER_DIR = {"": "CARS/SPOILER", "PORSCHES": "CARS/SPOILER_PORSCHES", "CARRERA": "CARS/SPOILER_CARRERA", "HATCH": "CARS/SPOILER_HATCH"}

_GEOM = {}     # carpeta de CARS -> {sólido: Solid} (solo LOD A), leída una vez
_MODELS = {}   # (índice de modelo, hash base) -> hash del sólido


def shared_solids(d):
    """Sólidos LOD A de una carpeta compartida de CARS (`CARS/WHEELS`...)."""
    if d not in _GEOM:
        import geometry
        _GEOM[d] = {s.name: s for s in geometry.read(os.path.join(GAME, *d.split("/"), "GEOMETRY.BIN")) if s.name.endswith("_A")}
    return _GEOM[d]


def _bhash(s, h=0xFFFFFFFF):
    for ch in s.encode("latin-1"):
        h = (h * 33 + ch) & 0xFFFFFFFF
    return h


def part_solid(cp, p, by_hash):
    """Sólido LOD A de una pieza de DBCarParts (CarPart::GetModelNameHash + CarPartModelTable::GetModelNameHash, CarInfo.cpp ~545-600:
    hash de la cadena del medio + el nombre + `_A`, con base 0xFFFFFFFF, el tipo de auto o la marca) o None si no hay."""
    import struct
    if p.model >= len(cp.structs) // 24:
        return None
    e = struct.unpack_from("<6I", cp.structs, p.model * 24)
    mid, templated = e[0] >> 16, e[0] & 0xFFFF
    if not templated:
        return by_hash.get(e[1])
    middle = cp.sget(mid) if mid != 0xFFFF else ""
    name = cp.sget(e[1] & 0xFFFF)
    brand = cp.attr(p, "BRAND_NAME")
    for base in (0xFFFFFFFF, p.cartype, (brand or 0) & 0xFFFFFFFF):
        h = _bhash("_A", _bhash(name, _bhash(middle, base)))
        if h in by_hash:
            return by_hash[h]
    return None


def has_marker(solids, CAR, marker):
    """¿El sólido BASE del auto tiene ese marcador (SPOILER, SPOILER2, ROOF_SCOOP)?"""
    h = _bhash(marker, 0xFFFFFFFF)
    return any(h == mh for n, s in solids.items() if n.startswith(CAR + "_BASE_") for mh, _ in s.markers)


def shared_plan(car, solids):
    """Piezas compartidas del auto: {"extra": [(parte, "CARS/<carpeta>", sólido)], "split": [...], "spoiler": [...piezas universales],
    "roof": [...], "wheels": [...], "base": [mallas de la base de alerón universal]}. Salen de DBCarParts (ranuras 44, 62 y 67, nivel
    ≥ 1) y de los sólidos de las carpetas compartidas; el nombre de cada pieza es el de la base de datos. Alerón y techo van en los
    marcadores `SPOILER`/`SPOILER2`/`ROOF_SCOOP` del sólido BASE del auto (CarRenderInfo::Render): un auto sin ellos no los lleva."""
    import carparts as cp
    CAR = car.upper()
    out = {"extra": [], "split": [], "spoiler": [], "roof": [], "wheels": [], "base": []}
    seen = set()

    def add(d, sname):
        m = sname[:-2].lower()
        if m not in seen:
            seen.add(m)
            out["extra"].append((m, d, sname))
        return m

    def by_hash(d):
        return {_bhash(n): n for n in shared_solids(d)}

    # alerones universales
    fam = SPOILER_FAMILY.get(car, "")
    if has_marker(solids, CAR, "SPOILER"):
        d = SPOILER_DIR[fam]
        tname = "SPOILER" + ("_" + fam if fam else "")
        ctype = _bhash(tname)
        bh = by_hash(d)
        base_solid = f"{CAR}_KIT00_UNIVERSAL_SPOILER_BASE_A"
        if base_solid in solids:
            out["split"].append(("kit00_universal_spoiler_base", [base_solid]))
            out["base"] = ["kit00_universal_spoiler_base"]
        use2 = has_marker(solids, CAR, "SPOILER2")
        for p in cp.PARTS:
            if p.partid != 44 or p.upgrade < 1 or p.cartype != ctype:
                continue
            sn = part_solid(cp, p, bh)
            if sn is None:
                print(f"AVISO: alerón {p.name}: sin sólido en {d}")
                continue
            m = add(d, sn)
            marks = ["SPOILER2", "SPOILER"] if use2 and cp.attr(p, "USEMARKER2", 0) else ["SPOILER"]
            out["spoiler"].append({"Name": p.name, "Meshes": list(out["base"]), "MarkerMeshes": [m], "Marker": marks})

    # tomas de techo (todas valen en todos los autos con el marcador ROOF_SCOOP)
    if has_marker(solids, CAR, "ROOF_SCOOP"):
        bh = by_hash("CARS/ROOF")
        for p in cp.PARTS:
            if p.partid != 62 or p.upgrade < 1:
                continue
            sn = part_solid(cp, p, bh)
            if sn is None:
                print(f"AVISO: toma de techo {p.name}: sin sólido en CARS/ROOF")
                continue
            out["roof"].append({"Name": p.name, "MarkerMeshes": [add("CARS/ROOF", sn)], "Marker": ["ROOF_SCOOP"]})

    # llantas de marca (ranura 67): izquierda = la derecha reflejada en el cargador (sufijo ~L de MWCarModel.MeshModel)
    bh = by_hash("CARS/WHEELS")
    for p in cp.PARTS:
        if p.partid != 67 or p.upgrade < 1 or cp.attr(p, "INNER_RADIUS") not in WHEEL_SIZES:
            continue
        sn = part_solid(cp, p, bh)
        if sn is None:
            print(f"AVISO: llanta {p.name}: sin sólido en CARS/WHEELS")
            continue
        m = add("CARS/WHEELS", sn)
        # tarea 19: marcadores FRONT_BRAKE/REAR_BRAKE del modelo de la llanta = cuánto se mete el freno (m, CarRenderInfo ~1475,
        # WheelBrakeMarkerY); sin trasero, el delantero. MWCarModel.ApplyMwWheels mueve los frenos con esto.
        mk = {h: mt[13] for h, mt in shared_solids("CARS/WHEELS")[sn].markers}
        fy = mk.get(_bhash("FRONT_BRAKE"), 0.0)
        ry = mk.get(_bhash("REAR_BRAKE"), fy)
        out["wheels"].append({"Name": p.name, "Meshes": [m + "~L", m], "BrakeMarkerY": [fy, ry]})
    return out


def plan(car, ecar, solids=None, shared=True):
    """Piezas del auto: {"split": [(parte, [sólidos])], "extra": [(parte, "CARS/<carpeta>", sólido)],
    "body_extra": [sólidos que van en la carrocería y hoy no se exportaban: el alerón de serie cuando no hay nada que
    elegir], "data": {"Slots": [...]} o None si el auto no tiene nada que cambiar, "solids": [los que salen de la
    carrocería]}. split/extra son los argumentos de make_car_model.export.
    `shared`: agrega las piezas compartidas (alerones universales, techo, llantas; carpetas `CARS/SPOILER*`, `ROOF`, `WHEELS`).
    El BMW de la base (BASE_CARS) nunca las lleva: la base no crece."""
    CAR = car.upper()
    shared = shared and car not in BASE_CARS
    solids = solids if solids is not None else read_solids(car)
    kf = list(ecar.get("KitWheelOffsetFront", [])) if ecar else []
    kr = list(ecar.get("KitWheelOffsetRear", [])) if ecar else []

    # --- Body: KITxx_BODY_A (xx = KITNUMBER)
    body_split, body = [], []
    for k in range(10):
        s = f"{CAR}_KIT{k:02d}_BODY_A"
        if s not in solids:
            continue
        body_split.append((f"kit{k:02d}_body", [s]))
        body.append({"Name": f"BODY_{k:02d}", "Meshes": [f"kit{k:02d}_body"], "Solids": [s],
                     "WheelOffset": [kf[k] * 0.001 if k < len(kf) else 0, kr[k] * 0.001 if k < len(kr) else 0]})

    # --- Hood: KIT00_HOOD_A de serie + STYLExx_HOOD_A
    hood_split, hood = [], []
    stock_hood = f"{CAR}_KIT00_HOOD_A"
    styles = sorted(n for n in solids if re.match(re.escape(CAR) + r"_STYLE\d+_HOOD_A$", n))
    if stock_hood in solids and styles:
        hood_split.append(("kit00_hood", [stock_hood]))
        hood.append({"Name": "STOCK", "Meshes": ["kit00_hood"], "Solids": [stock_hood]})
        for n in styles:
            st = re.search(r"_(STYLE\d+)_HOOD_A$", n).group(1)
            hood_split.append((st.lower() + "_hood", [n]))
            hood.append({"Name": st + "_HOOD", "Meshes": [st.lower() + "_hood"], "Solids": [n]})

    # --- piezas compartidas (llantas, alerones universales, techo): carpetas CARS/WHEELS, SPOILER*, ROOF
    sh = shared_plan(car, solids) if shared else {"extra": [], "split": [], "spoiler": [], "roof": [], "wheels": [], "base": []}

    # --- Spoiler: el propio es el de serie ("ninguno" si el auto no tiene); los universales (nivel ≥ 1) siguen
    spoiler_split, spoiler = [], []
    own = f"{CAR}_KIT00_SPOILER_A"
    if own in solids:
        spoiler_split.append(("kit00_spoiler", [own]))
        spoiler.append({"Name": "SPOILER", "Meshes": ["kit00_spoiler"], "Solids": [own]})
    else:
        spoiler.append({"Name": "NONE"})
    spoiler += sh["spoiler"]
    spoiler_split += sh["split"]

    roof = [{"Name": "NO ROOF SCOOP"}] + sh["roof"] if sh["roof"] else []
    wheels = [{"Name": "WHEEL"}] + sh["wheels"] if sh["wheels"] else []   # de serie = las ruedas del modelo (sin mallas)

    slots, split, body_extra = [], [], []
    for name, mw, aero, parts, sp in (("Body", 23, True, body, body_split), ("Hood", 63, False, hood, hood_split),
                                      ("Spoiler", 44, True, spoiler, spoiler_split), ("Roof", 62, False, roof, []),
                                      ("Wheels", 67, False, wheels, [])):
        if len(parts) > 1:   # una sola pieza = nada que elegir: queda en la carrocería
            slots.append({"Name": name, "MwSlot": mw, "Aero": aero, "Stock": 0, "Parts": parts})
            split += sp
    if own in solids and not any(s["Name"] == "Spoiler" for s in slots):
        body_extra.append(own)   # el alerón de serie va con la carrocería mientras no haya universales que elegir
    return {"split": split, "extra": sh["extra"], "body_extra": body_extra, "data": {"Slots": slots} if slots else None,
            "solids": [n for _, names in split for n in names]}


# ------------------------------------------------------------------ medición

def medir(car, ecar=None, shared=True):
    """(piezas, vértices que se suman) para estimar el tamaño; sin escribir nada."""
    solids = read_solids(car)
    p = plan(car, ecar or {}, solids, shared)
    if p["data"] is None:
        return [], 0
    kit00 = {f"{car.upper()}_KIT00_BODY_A"}
    verts = 0
    for _, names in p["split"]:
        for n in names:
            if n not in kit00:
                verts += len(solids[n].verts)
    for _, d, sname in p["extra"]:
        verts += len(shared_solids(d)[sname].verts)
    return [f"{s['Name']} {len(s['Parts'])}" for s in p["data"]["Slots"]], verts


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help") or "--medir" not in args:
        print(__doc__)
        return
    args.remove("--medir")
    if "--all" in args:
        import make_all
        cars = make_all.player_cars()
    else:
        cars = args
    total = 0
    print(f"{'auto':14} {'ranuras':32} {'vértices':>9} {'≈ MB png':>10}")
    for car in cars:
        slots, verts = medir(car)
        mb = verts * PNG_BYTES_PER_VERTEX / 1e6
        total += mb
        print(f"{car:14} {', '.join(slots) or '-':32} {verts:9d} {mb:10.2f}")
    print(f"{'total':14} {'':32} {'':9} {total:10.1f}")


if __name__ == "__main__":
    main()
