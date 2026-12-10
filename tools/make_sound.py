"""
Exporta el sonido de motor de un auto de NFS:MW para s&box.

- engineaudio (attributes.bin): parámetros de la mezcla del motor (SFXCTL_HybridMotor).
- GINSU: copia los .gin de aceleración/desaceleración (síntesis granular, Ginsu/ginsudata.cpp).
- PhysicsRPM_Map (engineaudio): curva Bézier que remapea el % de RPM (SFXCTL_Physics::UpdateParams).
- shiftpattern (pvehicle.ShiftSND, EAXCar::EAXCar): parámetros de SFXCTL_Shifting + banco SOUND/SHIFTING/<BankName>.
- SweetBank (engineaudio): sweeteners de cambio (SWTN_CAR_xx) y whine de reversa (CAR_WHINE_xx).
- turbosfx (pvehicle.TurboSND): parámetros de CARSFX_Turbo + banco SOUND/TURBO/<BankName>.
- audiosystem/mostwanted: bancos de nitro (AEMS_NOSBanks), viento (AEMS_WNBanks) y rodadura (AEMS_RNBanks).
- Capa AEMS del motor (engineaudio.BankName_mainRAM, p. ej. CAR_66_ENG_MB_EE.abk): CARSFX_DualGinsuEng::SetupLoadData
  la carga con SPU_or_EE = 1; el módulo Csis::CAR de ese banco (tools/aems_sim.py) elige muestra/pitch/volumen.
- CAR_TRANNY.abk (AEMS_MiscBanks): silbido de la caja recta, solo si engineaudio.Tranny (el M3 GTR / tvr_cerb sí).
- simsurface.Aud_Roadnoise_LOOP: loop de rodadura de cada superficie.
Las muestras AEMS (.abk) se decodifican a WAV (abk.py) con sus puntos de loop.

Uso: python make_sound.py <assets_sbox> <auto> [--turbo <colección turbosfx>]
  --turbo fuerza un turbo de prueba (p. ej. turbo_sml1_00) para autos sin turbo como el M3 GTR
  (su TurboSND apunta a turbosfx/default, y CARSFX_Turbo::InitSFX se desactiva con default).
"""
import json
import os
import shutil
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import vlt_extract as v  # noqa: E402
import abk  # noqa: E402

GAME = os.path.join(HERE, "..", "nfsmw original compiled")


def find_sound(name):
    """Busca un archivo dentro de SOUND/ sin distinguir mayúsculas."""
    low = name.lower()
    for root, _, files in os.walk(os.path.join(GAME, "SOUND")):
        for f in files:
            if f.lower() == low:
                return os.path.join(root, f)
    raise FileNotFoundError(name)


def export_bank(assets, bank, subdir):
    """Decodifica todas las muestras de un .abk a WAV; devuelve [{File, Rate, LoopStart, LoopEnd}]."""
    outdir = os.path.join(assets, "mw", "sound", subdir)
    os.makedirs(outdir, exist_ok=True)
    base = os.path.splitext(bank)[0].lower()
    res = []
    for p in abk.patches(find_sound(bank)):
        pcm = abk.decode_xa_v2(p["buf"], p["data"], p["samples"])
        name = "%s_%02d.wav" % (base, p["index"])
        abk.write_wav(os.path.join(outdir, name), p["rate"], pcm)
        ls, le = p["loop"]
        res.append({"File": "mw/sound/%s/%s" % (subdir, name), "Rate": p["rate"],
                    "LoopStart": -1 if ls is None else ls, "LoopEnd": -1 if le is None else le})
    return res


def matrix(val):
    """Attrib::Types::Matrix -> 16 floats (filas = puntos de control)."""
    return list(struct.unpack("<16f", bytes.fromhex(val["hex"])))


def shift_pair(val):
    """stShiftPair: Int16 RPM, Int16 Time."""
    rpm, t = struct.unpack("<hh", bytes.fromhex(val["hex"]))
    return {"RPM": rpm, "Time": t}


def upgrade_item(spec):
    """UpgradeSpecs: RefSpec Item (clase, colección, puntero) + UInt8 Level."""
    b = bytes.fromhex(spec["hex"])
    cls, coll = struct.unpack_from("<II", b, 0)
    return cls, coll, b[12]


def pick_upgrade(specs, cur_upgrade):
    """EAXCar::EAXCar: el último nivel de audio con Level <= mejora actual."""
    chosen = 0
    for n, sp in enumerate(specs):
        if upgrade_item(sp)[2] > cur_upgrade:
            break
        chosen = n
    return upgrade_item(specs[chosen])


def scalars(d):
    return {k: val for k, val in d.items() if isinstance(val, (int, float)) and not k.startswith("_")}


def main():
    assets, car = sys.argv[1], sys.argv[2]
    force_turbo = sys.argv[sys.argv.index("--turbo") + 1] if "--turbo" in sys.argv else None
    names = v.Names()
    vault = v.Vault(os.path.join(GAME, "GLOBAL", "attributes.bin"), names)
    pv = vault.resolved(v.hash32("pvehicle"), v.hash32(car))
    ea_name = pv["engineaudio"][0]["collection"]
    ea = vault.resolved(v.hash32("engineaudio"), v.hash32(ea_name))

    outdir = os.path.join(assets, "mw", "sound", "engine")
    os.makedirs(outdir, exist_ok=True)
    files = {}
    for key in ("Filename_GinsuAccel", "Filename_GinsuDecel"):
        fn = ea.get(key)
        if fn:
            src = os.path.join(GAME, "SOUND", "ENGINE", fn)
            if os.path.exists(src):
                shutil.copyfile(src, os.path.join(outdir, fn.lower()))
                files[key] = "mw/sound/engine/" + fn.lower()

    # chirridos de neumáticos: muestras del banco AEMS SKID_BIG_MB (la lógica del módulo FX_SKID es código x86 compilado)
    skid_dir = os.path.join(assets, "mw", "sound", "skids")
    os.makedirs(skid_dir, exist_ok=True)
    skids = []
    for p in abk.patches(os.path.join(GAME, "SOUND", "SKIDS", "SKID_BIG_MB.abk")):
        pcm = abk.decode_xa_v2(p["buf"], p["data"], p["samples"])
        name = "skid_big_%02d.wav" % p["index"]
        abk.write_wav(os.path.join(skid_dir, name), p["rate"], pcm)
        skids.append("mw/sound/skids/" + name)

    # cur_upgrade = 4 - X_upgrades + X_current; el auto de la historia va sin mejoras (current = 0)
    shift = {}
    if pv.get("ShiftSND"):
        cls, coll, _ = pick_upgrade(pv["ShiftSND"], 4 - pv.get("transmission_upgrades", 0))
        sp = vault.resolved(cls, coll)
        shift = scalars(sp)
        shift["UpDisengageFall"] = [dict(shift_pair(pr), Curve=matrix(cv)) for pr, cv in zip(sp["Up_DisengageFall"], sp["Up_DisengageFall_Curve"])]
        shift["UpEngage"] = dict(shift_pair(sp["Up_Engage"]), Curve=matrix(sp["Up_Engage_Curve"]))
        shift["Collection"] = names(coll)
        shift["BankName"] = sp["BankName"]
        shift["Bank"] = export_bank(assets, sp["BankName"], "shifting")

    def turbo_for(level):
        """Turbo del nivel de inducción `level` (tarea 18). EAXCar::EAXCar: pick_upgrade con
        4 - induction_upgrades + nivel actual. {} si es turbosfx/default (CARSFX_Turbo::InitSFX lo desactiva)."""
        if not (pv.get("TurboSND") or force_turbo):
            return {}
        cls, coll, _ = pick_upgrade(pv["TurboSND"], 4 - pv.get("induction_upgrades", 0) + level) if pv.get("TurboSND") else (v.hash32("turbosfx"), 0, 0)
        if force_turbo:
            cls, coll = v.hash32("turbosfx"), v.hash32(force_turbo)
        if coll == v.hash32("default"):
            return {}
        tp = vault.resolved(cls, coll)
        t = scalars(tp)
        t["Collection"] = names(coll)
        t["BankName"] = tp["BankName"]
        t["Forced"] = bool(force_turbo)
        t["Bank"] = export_bank(assets, tp["BankName"], "turbo")
        return t

    # un turbo por nivel de inducción (0..máximo del auto); "Turbo" = el de serie (nivel 0)
    turbo_levels = [turbo_for(lv) for lv in range(pv.get("induction_upgrades", 0) + 1)]
    turbo = turbo_levels[0]

    sweet = ea.get("SweetBank") or []
    sweeteners = export_bank(assets, sweet[0], "sweeteners") if len(sweet) > 0 else []
    whine = export_bank(assets, sweet[1], "sweeteners") if len(sweet) > 1 else []

    aud = vault.resolved(v.hash32("audiosystem"), v.hash32("mostwanted"))
    nos = [export_bank(assets, b, "nos") for b in aud.get("AEMS_NOSBanks", [])]
    wind = [export_bank(assets, b, "wind") for b in aud.get("AEMS_WNBanks", [])]
    # CARSFX_GinsuEngine::InitializeEngine: CAR_TRANNY (silbido de la caja) solo si engineaudio.Tranny
    tranny = []
    if ea.get("Tranny"):
        tb = next((b for b in aud.get("AEMS_MiscBanks", []) if b.upper().startswith("CAR_TRANNY")), None)
        if tb:
            tranny = export_bank(assets, tb, "tranny")

    # capa AEMS del motor (CARSFX_DualGinsuEng::SetupLoadData: BankName_mainRAM)
    aems_bank = ea.get("BankName_mainRAM") or ""
    aems_engine = export_bank(assets, aems_bank, "engine_aems") if aems_bank else []

    rn = aud.get("AEMS_RNBanks")
    roadnoise = export_bank(assets, rn, "roadnoise") if rn else []

    surf_loops = {}
    surf_skid = {}
    ss = v.hash32("simsurface")
    for (c, k) in vault.collections:
        if c == ss:
            r = vault.resolved(c, k)
            if "Aud_Roadnoise_LOOP" in r:
                surf_loops[names(k)] = struct.unpack("<i", bytes.fromhex(r["Aud_Roadnoise_LOOP"]["hex"]))[0]
            if "Aud_Skid_Type" in r:
                val = r["Aud_Skid_Type"]
                surf_skid[names(k)] = struct.unpack("<i", bytes.fromhex(val["hex"]))[0] if isinstance(val, dict) else int(val)

    keep = {k: val for k, val in ea.items() if isinstance(val, (int, float)) and not k.startswith("_")}
    keep["Master_Vol"] = int.from_bytes(bytes.fromhex(ea["Master_Vol"]["hex"]), "little") if isinstance(ea.get("Master_Vol"), dict) else 32767
    out = {"EngineAudio": ea_name, "GinsuAccel": files.get("Filename_GinsuAccel"), "GinsuDecel": files.get("Filename_GinsuDecel"), "Skids": skids, "Params": keep,
           "PhysicsRPM_Map": matrix(ea["PhysicsRPM_Map"]) if isinstance(ea.get("PhysicsRPM_Map"), dict) else None,
           "Shift": shift, "Sweeteners": sweeteners, "Whine": whine, "Turbo": turbo, "TurboLevels": turbo_levels,
           "Nitrous": nos, "Tranny": tranny, "AemsEngineBank": aems_bank, "AemsEngine": aems_engine,
           "SurfaceSkidType": surf_skid,
           # bancos de cada módulo AEMS (los usa tools/make_engine_loops.py para exportar los módulos)
           "Banks": {"Shift": shift.get("BankName", ""), "Sweet": sweet[0] if sweet else "",
                     "Whine": sweet[1] if len(sweet) > 1 else "",
                     "Nitrous": (aud.get("AEMS_NOSBanks") or [""])[0], "Wind": (aud.get("AEMS_WNBanks") or [""])[0],
                     "RoadNoise": aud.get("AEMS_RNBanks") or "", "Skid": (aud.get("AEMS_SkidBanks") or [""])[0],
                     "Tranny": next((b for b in aud.get("AEMS_MiscBanks", []) if b.upper().startswith("CAR_TRANNY")), "") if ea.get("Tranny") else "",
                     "Engine": aems_bank}, "Wind": wind, "RoadNoise": roadnoise, "SurfaceRoadNoiseLoop": surf_loops}

    dst = os.path.join(assets, "data", "sound", "engine_%s.json" % car)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=2)
    print("escrito", dst, "| motor:", ea_name, files)


if __name__ == "__main__":
    main()
