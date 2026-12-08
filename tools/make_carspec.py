"""
Convierte la salida de vlt_extract.py (data/<auto>.json) en el JSON compacto que lee s&box.

Las secciones principales (Chassis, Tires, ...) son el nivel 0 (de serie) de cada clase física: el elemento 0 del
arreglo de piezas de pvehicle (pvehicle.chassis(0), como lo leen los comportamientos del juego). Los AxlePair quedan
como [front, rear].

Tuneo 04: "Upgrades" lleva, por paquete de Physics::Upgrades (TIRES, BRAKES, CHASSIS, TRANSMISSION, ENGINE, INDUCTION,
NOS), el nivel máximo (<x>_upgrades de pvehicle) y TODO el arreglo de piezas de pvehicle (<x>: [de serie, _base, _top] o
[de serie, _top]) con cada pieza en el mismo formato que su sección. La mezcla por nivel la hace MWUpgrades.csx
(UpgradeInternal / PUPartNode de PC). Si una pieza falta en attributes.bin (p. ej. rx8speedt) el paquete queda sin piezas.
Uso:
  python make_carspec.py data/bmwm3gtre46.json <proyecto_sbox>/Assets/data/cars/bmwm3gtre46.json
"""
import json
import sys


def axle(v):
    return [v["front"], v["rear"]] if isinstance(v, dict) and "front" in v else v


def values(lv):
    """Valores de una colección resuelta (sin las claves internas como _inherits)."""
    if not lv:
        return None
    return {k: axle(v) for k, v in lv["values"].items() if not k.startswith("_")}


def level0(d, cls):
    lv = d.get(cls) or []
    if not lv or not lv[0]:
        return {}
    return values(lv[0])


def chassis_section(ch):
    return {
        "ShockDigression": ch["SHOCK_DIGRESSION"],
        "SpringProgression": ch["SPRING_PROGRESSION"],
        "Travel": ch["TRAVEL"],
        "RideHeight": ch["RIDE_HEIGHT"],
        "TrackWidth": ch["TRACK_WIDTH"],
        "ShockExtStiffness": ch["SHOCK_EXT_STIFFNESS"],
        "ShockStiffness": ch["SHOCK_STIFFNESS"],
        "SpringStiffness": ch["SPRING_STIFFNESS"],
        "ShockValving": ch["SHOCK_VALVING"],
        "SwaybarStiffness": ch["SWAYBAR_STIFFNESS"],
        "RollCenter": ch["ROLL_CENTER"],
        "WheelBase": ch["WHEEL_BASE"],
        "ShockBlowout": ch["SHOCK_BLOWOUT"],
        "AeroCG": ch["AERO_CG"],
        "RenderMotion": ch["RENDER_MOTION"],
        "FrontAxle": ch["FRONT_AXLE"],
        "AeroCoefficient": ch["AERO_COEFFICIENT"],
        "FrontWeightBias": ch["FRONT_WEIGHT_BIAS"],
        "DragCoefficient": ch["DRAG_COEFFICIENT"],
    }


def tires_section(ti):
    return {
        "YawControl": ti["YAW_CONTROL"],
        "GripScale": ti["GRIP_SCALE"],
        "DynamicGrip": ti["DYNAMIC_GRIP"],
        "AspectRatio": ti["ASPECT_RATIO"],
        "RimSize": ti["RIM_SIZE"],
        "StaticGrip": ti["STATIC_GRIP"],
        "SectionWidth": ti["SECTION_WIDTH"],
        "Steering": ti["STEERING"],
        "YawSpeed": ti["YAW_SPEED"],
    }


def brakes_section(br):
    return {
        "BrakeLock": br["BRAKE_LOCK"],
        "Brakes": br["BRAKES"],
        "EBrake": br["EBRAKE"],
    }


def engine_section(en):
    return {
        "Torque": en["TORQUE"],
        "SpeedLimiter": en.get("SPEED_LIMITER", []),
        "EngineBraking": en["ENGINE_BRAKING"],
        "FlywheelMass": en["FLYWHEEL_MASS"],
        "MaxRpm": en["MAX_RPM"],
        "RedLine": en["RED_LINE"],
        "Idle": en["IDLE"],
    }


def transmission_section(tr):
    return {
        "GearRatio": tr["GEAR_RATIO"],
        "Differential": tr["DIFFERENTIAL"],
        "GearEfficiency": tr["GEAR_EFFICIENCY"],
        "TorqueConverter": tr["TORQUE_CONVERTER"],
        "TorqueSplit": tr["TORQUE_SPLIT"],
        "ClutchSlip": tr["CLUTCH_SLIP"],
        "OptimalShift": tr["OPTIMAL_SHIFT"],
        "ShiftSpeed": tr["SHIFT_SPEED"],
        "FinalGear": tr["FINAL_GEAR"],
    }


def induction_section(ind):
    return {
        "LowBoost": ind.get("LOW_BOOST", 0.0),
        "SpoolTimeDown": ind.get("SPOOL_TIME_DOWN", 1.0),
        "Vacuum": ind.get("VACUUM", 0.0),
        "Spool": ind.get("SPOOL", 0.0),
        "SpoolTimeUp": ind.get("SPOOL_TIME_UP", 1.0),
        "Psi": ind.get("PSI", 0.0),
        "HighBoost": ind.get("HIGH_BOOST", 0.0),
    }


def nos_section(nos):
    return {
        "NosDisengage": nos.get("NOS_DISENGAGE", 0.0),
        "TorqueBoost": nos.get("TORQUE_BOOST", 0.0),
        "FlowRate": nos.get("FLOW_RATE", 0.0),
        "RechargeMin": nos.get("RECHARGE_MIN", 0.0),
        "NosCapacity": nos.get("NOS_CAPACITY", 0.0),
        "RechargeMax": nos.get("RECHARGE_MAX", 0.0),
        "RechargeMaxSpeed": nos.get("RECHARGE_MAX_SPEED", 0.0),
        "RechargeMinSpeed": nos.get("RECHARGE_MIN_SPEED", 0.0),
    }


# Physics::Upgrades::Type (tabla put_maps de speed.exe @ 0x8f87a0): clase física, sección del JSON y armador.
PACKAGES = [
    ("tires", "Tires", tires_section),
    ("brakes", "Brakes", brakes_section),
    ("chassis", "Chassis", chassis_section),
    ("transmission", "Transmission", transmission_section),
    ("engine", "Engine", engine_section),
    ("induction", "Induction", induction_section),
    ("nos", "Nos", nos_section),
]


def upgrades(d):
    """Tuneo 04: máximo (<x>_upgrades) y arreglo de piezas de cada paquete, tal como están en pvehicle."""
    pv = d["pvehicle"]
    out = {}
    for cls, name, build in PACKAGES:
        mx = int(pv.get(f"{cls}_upgrades", 0) or 0)
        lv = d.get(cls) or []
        parts = []
        if any(x is None for x in lv):
            print(f"  aviso: {d['car']} {cls}: falta una pieza en attributes.bin, el paquete queda sin mejoras")
        else:
            parts = [build(values(x)) for x in lv]
        out[name] = {"Max": mx, "Parts": parts if mx > 0 else []}
    return out


def main():
    src, dst = sys.argv[1], sys.argv[2]
    d = json.load(open(src, encoding="utf-8"))
    pv = d["pvehicle"]
    ch = level0(d, "chassis")
    ti = level0(d, "tires")
    br = level0(d, "brakes")
    en = level0(d, "engine")
    tr = level0(d, "transmission")
    ind = level0(d, "induction")
    nos = level0(d, "nos")
    rb = level0(d, "rigidbodyspecs")

    spec = {
        "Name": d["car"],
        "Model": pv.get("MODEL"),
        "Mass": pv["MASS"],
        "TensorScale": pv["TENSOR_SCALE"][:3],
        "Gravity": rb.get("GRAVITY", -9.8128),
        "Chassis": chassis_section(ch),
        "Tires": tires_section(ti),
        "Brakes": brakes_section(br),
        "Engine": engine_section(en),
        "Transmission": transmission_section(tr),
        "Induction": induction_section(ind),
        "Nos": nos_section(nos),
        # tarea 05: respuesta a choques (RigidBody::ResolveWorldCollision / ResolveGroundCollision, ModifyCollision)
        "RigidBody": {
            "WallFriction": rb["WALL_FRICTION"][:2],
            "WallElasticity": rb["WALL_ELASTICITY"][:3],
            "WorldMomentScale": rb["WORLD_MOMENT_SCALE"][:3],
            "GroundFriction": rb["GROUND_FRICTION"][:2],
            "GroundElasticity": rb["GROUND_ELASTICITY"][:3],
            "GroundMomentScale": rb["GROUND_MOMENT_SCALE"][:3],
            "ObjFriction": rb["OBJ_FRICTION"][:2],
            "ObjElasticity": rb["OBJ_ELASTICITY"][:3],
            "ObjMomentScale": rb["OBJ_MOMENT_SCALE"][:4],
            "SleepVelocity": rb.get("SLEEP_VELOCITY", 1.0),
            # tarea 14: RigidBody::AddCollisionBox suma COLLISION_BOX_PAD a las cajas de la geometría de choque
            "CollisionBoxPad": (rb.get("COLLISION_BOX_PAD") or [0.0, 0.0, 0.0])[:3],
        },
        # tuneo 04: mejoras de rendimiento por paquete (Physics::Upgrades)
        "Upgrades": upgrades(d),
    }
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(spec, f, indent=2)
    print("escrito", dst)


if __name__ == "__main__":
    main()
