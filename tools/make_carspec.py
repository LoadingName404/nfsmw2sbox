"""
Convierte la salida de vlt_extract.py (data/<auto>.json) en el JSON compacto que lee s&box.

Solo toma el nivel 0 (stock) de cada clase física. Los AxlePair quedan como [front, rear].
Uso:
  python make_carspec.py data/bmwm3gtre46.json <proyecto_sbox>/Assets/data/cars/bmwm3gtre46.json
"""
import json
import sys


def axle(v):
    return [v["front"], v["rear"]] if isinstance(v, dict) and "front" in v else v


def level0(d, cls):
    lv = d.get(cls) or []
    if not lv or not lv[0]:
        return {}
    return {k: axle(v) for k, v in lv[0]["values"].items() if not k.startswith("_")}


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
        "Chassis": {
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
        },
        "Tires": {
            "YawControl": ti["YAW_CONTROL"],
            "GripScale": ti["GRIP_SCALE"],
            "DynamicGrip": ti["DYNAMIC_GRIP"],
            "AspectRatio": ti["ASPECT_RATIO"],
            "RimSize": ti["RIM_SIZE"],
            "StaticGrip": ti["STATIC_GRIP"],
            "SectionWidth": ti["SECTION_WIDTH"],
            "Steering": ti["STEERING"],
            "YawSpeed": ti["YAW_SPEED"],
        },
        "Brakes": {
            "BrakeLock": br["BRAKE_LOCK"],
            "Brakes": br["BRAKES"],
            "EBrake": br["EBRAKE"],
        },
        "Engine": {
            "Torque": en["TORQUE"],
            "SpeedLimiter": en.get("SPEED_LIMITER", []),
            "EngineBraking": en["ENGINE_BRAKING"],
            "FlywheelMass": en["FLYWHEEL_MASS"],
            "MaxRpm": en["MAX_RPM"],
            "RedLine": en["RED_LINE"],
            "Idle": en["IDLE"],
        },
        "Transmission": {
            "GearRatio": tr["GEAR_RATIO"],
            "Differential": tr["DIFFERENTIAL"],
            "GearEfficiency": tr["GEAR_EFFICIENCY"],
            "TorqueConverter": tr["TORQUE_CONVERTER"],
            "TorqueSplit": tr["TORQUE_SPLIT"],
            "ClutchSlip": tr["CLUTCH_SLIP"],
            "OptimalShift": tr["OPTIMAL_SHIFT"],
            "ShiftSpeed": tr["SHIFT_SPEED"],
            "FinalGear": tr["FINAL_GEAR"],
        },
        "Induction": {
            "LowBoost": ind.get("LOW_BOOST", 0.0),
            "SpoolTimeDown": ind.get("SPOOL_TIME_DOWN", 1.0),
            "Vacuum": ind.get("VACUUM", 0.0),
            "Spool": ind.get("SPOOL", 0.0),
            "SpoolTimeUp": ind.get("SPOOL_TIME_UP", 1.0),
            "Psi": ind.get("PSI", 0.0),
            "HighBoost": ind.get("HIGH_BOOST", 0.0),
        },
        "Nos": {
            "NosDisengage": nos.get("NOS_DISENGAGE", 0.0),
            "TorqueBoost": nos.get("TORQUE_BOOST", 0.0),
            "FlowRate": nos.get("FLOW_RATE", 0.0),
            "RechargeMin": nos.get("RECHARGE_MIN", 0.0),
            "NosCapacity": nos.get("NOS_CAPACITY", 0.0),
            "RechargeMax": nos.get("RECHARGE_MAX", 0.0),
            "RechargeMaxSpeed": nos.get("RECHARGE_MAX_SPEED", 0.0),
            "RechargeMinSpeed": nos.get("RECHARGE_MIN_SPEED", 0.0),
        },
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
        },
    }
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(spec, f, indent=2)
    print("escrito", dst)


if __name__ == "__main__":
    main()
