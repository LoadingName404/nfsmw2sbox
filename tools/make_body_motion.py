"""
Movimiento visual de la carrocería de NFS:MW (World/CarRenderConn.cpp) para el port de s&box.

  python -I tools/make_body_motion.py <carpeta Assets> <auto>
      -> Assets/data/render/bodymotion_<auto>.json

Fuentes (copia limpia del juego):
- attributes.bin, `ecar` del auto: BodyRoll / BodySquat / BodyDive (CarBodyMotion = DegPerG, MaxGs, DegPerSec),
  ShiftAngle, ShiftSpeed, EngineRev, EngineRevAngle, EngineRevSpeed, EngineVibrationFreq/Max/Min, ExtraPitch,
  RideHeight (pulgadas), RoadNoise, WheelHopScale, WheelWell (pulgadas), TireOffsets (x, y, z, radio de render).
- attributes.bin, `simsurface`: RenderNoise (RoadNoiseRecord = Frequency, Amplitude, MinSpeed, MaxSpeed) por superficie.
- speed.exe: _Tweak_BlowOutNoise (0x9053D0); si en disco está a cero (se inicializa en runtime) se deja el valor
  del constructor estático del decomp (4, 1, 0, 10).

Los hashes de atributo que usa el código de PC (CarRenderConn::UpdateEngineAnimation @ 00745f20, UpdateRenderMatrix
@ 00747050, AddRoadNoise @ 007390b0, UpdateTires @ 00746750) se comprueban contra los nombres.
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, ".."))
sys.path.insert(0, HERE)
from vlt_extract import Vault, Names, hash32  # noqa: E402
from read_pc_consts import load_pe, va_to_off  # noqa: E402

ATTRIBUTES = os.path.join(ROOT, "nfsmw original compiled", "GLOBAL", "attributes.bin")
EXE = os.path.join(ROOT, "nfsmw original compiled", "speed.exe")

# hash que aparece en el código de PC -> nombre del atributo de ecar
PC_HASHES = {
    0xDA27CD35: "ShiftSpeed", 0x24E25513: "ShiftAngle", 0xE2C63383: "EngineRevAngle", 0xFAAD3E61: "EngineRevSpeed",
    0x564773BE: "EngineRev", 0xF947FE58: "EngineVibrationMax", 0xE91F59BD: "EngineVibrationMin",
    0x80E657FF: "EngineVibrationFreq", 0xE95257C2: "ExtraPitch", 0x24CB15EA: "WheelWell", 0x13EB7DA2: "RoadNoise",
    0x44E52948: "WheelHopScale",
}

FLOATS = ["ShiftAngle", "ShiftSpeed", "EngineRev", "EngineRevAngle", "EngineRevSpeed", "EngineVibrationFreq",
          "EngineVibrationMax", "EngineVibrationMin", "ExtraPitch", "RideHeight", "RoadNoise", "WheelHopScale",
          "WheelWell"]


def motion(x):
    deg_per_g, max_gs, deg_per_sec = struct.unpack("<3f", bytes.fromhex(x["hex"]))
    return {"DegPerG": deg_per_g, "MaxGs": max_gs, "DegPerSec": deg_per_sec}


def noise(x):
    f, a, mn, mx = struct.unpack("<4f", bytes.fromhex(x["hex"]))
    return {"Frequency": f, "Amplitude": a, "MinSpeed": mn, "MaxSpeed": mx}


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        return 1
    assets, car = sys.argv[1], sys.argv[2]

    bad = [(hex(h), n) for h, n in PC_HASHES.items() if hash32(n) != h]
    if bad:
        raise SystemExit("hash de atributo distinto al del código de PC: %s" % bad)

    names = Names()
    v = Vault(ATTRIBUTES, names)
    ecar = v.resolved(hash32("ecar"), hash32(car))

    out = {"Car": car}
    for k in ("BodyRoll", "BodySquat", "BodyDive"):
        out[k] = motion(ecar[k])
    for k in FLOATS:
        # sin el atributo, el juego usa Attrib::DefaultDataArea = 0
        out[k] = float(ecar.get(k, 0.0))
    out["TireOffsets"] = ecar["TireOffsets"]

    surfaces = {}
    for (c, k) in v.collections:
        if c == hash32("simsurface"):
            r = v.resolved(c, k)
            n = r.get("RenderNoise")
            surfaces[names(k)] = noise(n) if n else {"Frequency": 0.0, "Amplitude": 0.0, "MinSpeed": 0.0, "MaxSpeed": 0.0}
    out["SurfaceRenderNoise"] = surfaces

    data, secs = load_pe(EXE)
    off = va_to_off(secs, 0x9053D0)
    blow = struct.unpack_from("<4f", data, off) if off is not None else (0.0, 0.0, 0.0, 0.0)
    if not any(blow):
        blow = (4.0, 1.0, 0.0, 10.0)  # RoadNoiseRecord Tweak_BlowOutNoise(4, 1, 0, 10) del decomp
    out["BlowOutNoise"] = dict(zip(("Frequency", "Amplitude", "MinSpeed", "MaxSpeed"), blow))

    dst = os.path.join(assets, "data", "render")
    os.makedirs(dst, exist_ok=True)
    path = os.path.join(dst, "bodymotion_%s.json" % car)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("escrito", path)
    print({k: out[k] for k in ("BodyRoll", "BodySquat", "BodyDive", "ShiftAngle", "RideHeight", "WheelWell", "BlowOutNoise")})
    print("asfalto:", surfaces.get("asphalt"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
