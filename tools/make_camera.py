"""
Datos de la cámara de manejo de NFS:MW (CubicCameraMover) para el port de s&box.

  python -I tools/make_camera.py <carpeta Assets> <auto>
      -> Assets/data/camera/camera_<auto>.json

Fuentes:
- attributes.bin: `ecar` del auto -> CameraInfo_{Bumper,Hood,Close,Far,SuperFar,Drift,Pursuit} (RefSpec a `camerainfo`),
  y `simsurface` -> CAMERA_NOISE (ruido de terreno por superficie). Se exporta el índice 0 de cada arreglo
  (pantalla completa; el 1 es pantalla dividida, GetPov__12CameraAnchori elige 1 solo con eViewMode 3).
- speed.exe (PC 1.3): tablas y constantes leídas del código de PC (direcciones abajo). Las cabeceras de las tablas
  (cantidad, mínimo, máximo) que el juego arma en la pila con inmediatos se copian aquí con la dirección de la
  instrucción, porque no están en la sección de datos.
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

# POVTypes (Camera/CameraInfo.hpp) y el atributo de ecar que elige su camerainfo (GetPov__12CameraAnchori @ 004713c0)
POVS = [("Bumper", "CameraInfo_Bumper"), ("Hood", "CameraInfo_Hood"), ("Close", "CameraInfo_Close"),
        ("Far", "CameraInfo_Far"), ("SuperFar", "CameraInfo_SuperFar"), ("Drift", "CameraInfo_Drift"),
        ("Pursuit", "CameraInfo_Pursuit")]


class Exe:
    def __init__(self, path):
        self.data, self.secs = load_pe(path)

    def raw(self, va, fmt):
        off = va_to_off(self.secs, va)
        if off is None:
            # .bss: MSVC deja ahí los globales inicializados a cero
            return struct.unpack("<" + fmt, bytes(struct.calcsize("<" + fmt)))
        return struct.unpack_from("<" + fmt, self.data, off)

    def floats(self, va, n):
        return list(self.raw(va, "%df" % n))


def table(exe, va, count, lo, hi, width=1):
    """tTable<T> (GetValue__t6tTable1ZfPff @ 0046f410 y variantes): count valores entre lo y hi, interpolación lineal."""
    vals = exe.floats(va, count * width)
    if width > 1:
        vals = [vals[i * width:(i + 1) * width] for i in range(count)]
    return {"Min": lo, "Max": hi, "Values": vals}


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        return 1
    assets, car = sys.argv[1], sys.argv[2]
    names = Names()
    v = Vault(ATTRIBUTES, names)
    exe = Exe(EXE)

    ecar = v.resolved(hash32("ecar"), hash32(car))
    povs = []
    for i, (pname, attr) in enumerate(POVS):
        ref = ecar.get(attr)
        coll = ref["collection"] if ref else "far"  # sin RefSpec: GetPov usa camerainfo/0xeec2271a con POV 3
        ci = v.resolved(hash32("camerainfo"), hash32(coll))
        povs.append({
            "Type": i, "Name": pname, "Collection": coll,
            "Lag": ci["LAG"][0], "Height": ci["HEIGHT"][0], "LatOffset": ci["LATOFFSET"][0],
            "Angle": ci["ANGLE"][0], "Fov": ci["FOV"][0], "Stiffness": ci["STIFFNESS"][0],
            "Tilting": bool(ci["TILTING"][0]), "Selectable": bool(ci["SELECTABLE"][0]),
        })

    # Tablas de ajuste por POV (CubicTweaks): tTable<0xb0 bytes> en 0x8ee040 + pov*20, indexadas por
    # velocidad/71 m/s (Update__16CubicCameraMoverf @ 0047d3c0). Entrada (FUN_0046ab60): 4 floats + 10 bVector3.
    tweaks = []
    for p in range(7):
        cnt, lo, hi, _scale, ptr = exe.raw(0x8ee040 + p * 20, "ifffI")
        entries = []
        for k in range(cnt):
            e = exe.floats(ptr + k * 0xB0, 44)
            entries.append({"Durations": e[:4], "Vectors": [e[4 + j * 4:4 + j * 4 + 3] for j in range(10)]})
        tweaks.append({"Min": lo, "Max": hi, "Entries": entries})

    # CAMERA_NOISE por superficie (sin el atributo = DefaultDataArea = 0)
    surf_noise = {}
    for (c, k) in v.collections:
        if c == hash32("simsurface"):
            r = v.resolved(c, k)
            n = r.get("CAMERA_NOISE")
            surf_noise[names(k)] = list(n) if n else [0.0, 0.0]

    out = {
        "Car": car,
        "POV": povs,
        "Tweaks": tweaks,
        # CameraAccelCurve__16CubicCameraMoverP8bVector3 @ 0047cdd0: tTable(5, -30, 30) en 0x8ede54, ×30 (0x894d58)
        "AccelCurve": table(exe, 0x8EDE54, 5, -30.0, 30.0),
        "AccelCurveScale": exe.floats(0x894D58, 1)[0],
        # Update @ 0047d3c0: CameraGearChangingCurve tTable(9, 0, 1.5)
        "GearCurve": table(exe, 0x8EDE68, 9, 0.0, 1.5),
        # Update: CameraImpcatCurveH/V tTable(5, 0, 1) (la V está en .bss: todo cero)
        "ImpactCurveH": table(exe, 0x8EDE8C, 5, 0.0, 1.0),
        "ImpactCurveV": table(exe, 0x91107C, 5, 0.0, 1.0),
        # FUN_0047ce80: tTable<bVector2>(5, 0, velocidad máxima) en 0x8ee0cc: x escala LAG, y escala HEIGHT
        "LagSpeedCurve": table(exe, 0x8EE0CC, 5, 0.0, 1.0, 2),
        # FUN_0047bec0 (TerrainVelocityNoise): tTable<bVector4>(5, 0, 80 m/s) en 0x8edfb0
        "TerrainNoiseCurve": table(exe, 0x8EDFB0, 5, 0.0, 80.0, 4),
        # FUN_0047bec0: frecuencia1, amplitud1 (velocidad), frecuencia2, amplitud2 (terreno) en 0x8edf70
        "TerrainNoise": exe.floats(0x8EDF70, 16),
        # FUN_00468870 (ruido "cámara en mano") en 0x8edf30 con escala por POV en 0x911060 (.bss = 0: apagado)
        "HandheldNoise": exe.floats(0x8EDF30, 16),
        "HandheldScale": exe.floats(0x911060, 7),
        "TerrainScale": exe.floats(0x8EDE1C, 7),
        "TerrainScale2": exe.floats(0x8EDE38, 7),
        # FUN_00884ee0: Graph(0x8ee02c, 2): peso de la dirección de la velocidad frente al frente del auto
        "DirectionGraph": [exe.floats(0x8EE02C, 2), exe.floats(0x8EE034, 2)],
        # FUN_00884f00 / f10 / f30 (inicializadores estáticos)
        "ImpactThreshold": 24.0,
        "BurnoutAngle": 0x0BBB,
        "NitroFovAdd": 0x0666,
        # FUN_0047cf00: ojo fijo en burnout/drag (0x8ee120)
        "BurnoutEye": exe.floats(0x8EE120, 3),
        # FUN_004673c0: FOV de referencia del ruido (bAngle en 0x8edf1c)
        "NoiseReferenceFov": exe.raw(0x8EDF1C, "H")[0],
        # Oyente de choques de CDActionDrive (FUN_00472460, 1.ª entrada del vtable de Sim::Collision::IListener en
        # 0x895130): por tipo de COLLISION_INFO, temporizador = clamp((|ClosingVel| − umbral)·escala, ≤1)·duración.
        # Umbral/escala: constantes de .rdata leídas por la instrucción (direcciones en FUN_00472460). Duración
        # (CDActionDrive+0x64) = 2,0: inmediato 0x40000000 del constructor @ 00484c20. Destino: OBJECT → +0x60,
        # WORLD → +0x58, GROUND → +0x5C; Update__13CDActionDrivef los baja con dT y los pasa al ancla ÷ duración
        # (+0x58 → ancla +0xAC, +0x5C → +0xB4, +0x60 → +0xB8).
        "CollisionTimers": {
            "Duration": 2.0,
            "Object": {"Threshold": exe.floats(0x894B64, 1)[0], "Scale": exe.floats(0x890DC4, 1)[0]},
            "World": {"Threshold": exe.floats(0x894820, 1)[0], "Scale": exe.floats(0x8916CC, 1)[0]},
            "Ground": {"Threshold": exe.floats(0x8945EC, 1)[0], "Scale": exe.floats(0x890EA8, 1)[0]},
        },
        # Sacudón por aceleración (choques): MaybeCameraShake @ 0064c5f0 (lo llama CDActionDrive::Update con la
        # aceleración del ancla), tShaker (FUN_0064c1d0 = arranque, tShaker::GetValue @ 0064c270,
        # UpdateCameraShakers @ 0064c2d0) y ApplyCameraShake @ 0064c420. Direcciones = operandos de las instrucciones;
        # la frecuencia es el inmediato PUSH 0x413be1e5 @ 0064c6da.
        "CameraShake": {
            "AccelScale": exe.floats(0x8F8380, 3),
            "Threshold": exe.floats(0x890FC8, 1)[0],
            "Max": exe.floats(0x891988, 1)[0],
            "RangeScale": exe.floats(0x897188, 1)[0],
            "AmpScale": exe.floats(0x894B58, 1)[0],
            "AmpBase": exe.floats(0x890CD4, 1)[0],
            "DurationScale": exe.floats(0x8A89E4, 1)[0],
            "DurationBase": exe.floats(0x894B58, 1)[0],
            "Frequency": struct.unpack("<f", struct.pack("<I", 0x413BE1E5))[0],
            "MagScale": exe.floats(0x890DA8, 1)[0],
            "RotScale": exe.floats(0x8F8370, 3),
            # tEnvelope en 0x8f83d0 = {puntero a (x, y)[], cantidad}
            "Envelope": (lambda p, n: [exe.floats(p + i * 8, 2) for i in range(n)])(*exe.raw(0x8F83D0, "Ii")),
        },
        # Update: 1/71 m/s (0.014084507) para indexar las tablas de ajuste
        "TweakSpeedScale": 0.014084507,
        "SurfaceCameraNoise": surf_noise,
    }

    dst = os.path.join(assets, "data", "camera")
    os.makedirs(dst, exist_ok=True)
    path = os.path.join(dst, "camera_%s.json" % car)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("escrito", path)
    return 0


if __name__ == "__main__":
    sys.exit(main())
