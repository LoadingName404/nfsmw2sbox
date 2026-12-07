# Car stats (`Handling`) — format reference

How to give a car its own handling in **MW Vehicle Base** (the s&box Sandbox port of Need for Speed: Most Wanted 1.3
physics). A car's stats are one JSON file, `data/handling.json`, packed into `data/handling.csx` and read by
`MWCarSpec` (`Assets/code/MWCarSpec.csx`) when the car spawns.

## Workflow

```powershell
# 1. Make the car: a COMPLETE copy of an MW car's stats + prefab + .sent (the MW car must already be converted in the base)
python -I tools/new_car.py bmwm3gtre46 myorg mycar --addon "C:\path\to\my_addon\Assets" --sound bmwm3gtre46 --camera

# 2. Edit  <Assets>/mwcar_myorg_mycar/data/handling.json  (this document explains every field)

# 3. Validate and repack the JSON into the .csx the game loads
python -I tools/new_car.py --pack "C:\path\to\my_addon\Assets\mwcar_myorg_mycar"
```

* **There is no inheritance and no partial file.** `handling.json` is always a full copy; every field must be present.
  Start from the MW car closest to what you want (list: `python -I tools/make_all.py --list`).
* Only the `.csx` is published (JSON files are not assets). Edit the `.json`, then run `--pack` again.
* `new_car.py` refuses to overwrite an existing car folder (`--force` starts over and loses your edits).
* Everything the file does not contain (model, sound, camera, effects) comes from `BaseCar` / `SoundCar` of the
  `MWCarDefinition` component in the prefab, unless the car brings its own slot (`Camera` with `--camera`).

## Units

The file uses **the units of the game's own data** (`attributes.bin`), not SI; the code converts exactly like the game:

| Unit | Used for | Converted as |
|---|---|---|
| `kg` | `Mass` | — |
| `m` | `WheelBase`, `FrontAxle`, `TrackWidth` | — |
| `in` | `Travel`, `RideHeight`, `RollCenter`, `ShockValving`, `RimSize` | × 0.0254 m |
| `mm` | `SectionWidth` | × 0.001 m |
| `lb/in` | spring, shock and swaybar stiffness | × 175.1268 N/m |
| `ft-lb` | engine `Torque`, brake torque | × 1.3558 N·m |
| `rpm` | `Idle`, `RedLine`, `MaxRpm`, `OptimalShift` | — |
| `mph` | `SpeedLimiter` | × 0.44703 m/s |
| `%` | `AspectRatio`, `FrontWeightBias`, `AeroCG` | ÷ 100 |

Pairs `[front, rear]` are per axle. "Seen in MW" = min–max over the 38 player cars of the game (so a value outside it
is not necessarily wrong, just never shipped). Field names map to `attributes.bin` by upper-snake-case in the class
named by the section: `Chassis.ShockExtStiffness` ↔ `chassis.SHOCK_EXT_STIFFNESS` (`tools/make_carspec.py` is the
exact mapping).

Edit column: **E** = safe to edit, **C** = edit with care (changes the feel a lot / coupled to other fields),
**D** = derived or identity, leave alone.

## Top level

| Field | Unit | Seen in MW | Edit | Meaning |
|---|---|---|---|---|
| `Name` | text | — | D | Identity. `new_car.py` sets it to the car's `CarId`; `MWCarDefinition.CarId` is what the base uses. |
| `Model` | text | — | D | Name of the MW model collection the stats came from. Not used by the physics. |
| `Mass` | kg | 861–1950 | E | Car mass (also sets the s&box `Rigidbody` mass). Also scales damper blow-out and the inertia tensor. |
| `TensorScale` | [x, y, z] | 1–3.6 | C | Scales the inertia of the car box on each axis (MW axes: x right, y up, z forward). Larger y = harder to yaw. |
| `Gravity` | m/s² | −9.813 | D | Same in every MW car. |

The inertia tensor itself is derived from `Mass`, the box of the car model and `TensorScale` (`MWBody.SetupInertia`).

## `Chassis` — body, suspension, aerodynamics

| Field | Unit | Seen in MW | Edit | Meaning |
|---|---|---|---|---|
| `WheelBase` | m | 2.35–2.88 | C | Distance between axles. **Physics geometry, separate from where the wheels are drawn.** |
| `FrontAxle` | m | 1.13–1.59 | C | Front axle distance from the centre of mass. Must be between 0 and `WheelBase`. Moves the centre of mass forward/back. |
| `TrackWidth` | m, `[f, r]` | 1.45–1.70 | C | Distance between the two wheels of an axle (`MWSuspensionRacer` puts each wheel arm at `(TrackWidth − SectionWidth)/2`). |
| `FrontWeightBias` | % | 51–54.75 | C | Static weight on the front axle (adds to the centre-of-mass position). |
| `RollCenter` | in | 8.7–11 | C | Sets the height of the centre of mass: `RollCenter − (half box height + max(RideHeight))` (`MWSuspensionRacer`). Higher = more body roll and weight transfer. |
| `SpringStiffness` | lb/in `[f, r]` | 250–700 | E | Spring rate. Force = `k · c · (c · SpringProgression + 1)` with `c` the compression in m. |
| `SpringProgression` | 1/m `[f, r]` | 5–9 | E | How much stiffer the spring gets as it compresses (0 = linear). |
| `ShockStiffness` | lb/in `[f, r]` | 30–65 | E | Damping when the wheel is compressing. |
| `ShockExtStiffness` | lb/in `[f, r]` | 35–80 | E | Damping when the wheel is extending (rebound). Usually a bit higher than `ShockStiffness`. |
| `ShockValving` | in `[f, r]` | 10–24 | C | Wheel speed above which damping stops being linear (digressive valving). |
| `ShockDigression` | 0–1 `[f, r]` | 0.1–0.8 | C | How strongly damping is reduced above `ShockValving` (0 = not at all). |
| `ShockBlowout` | g | 5–8 | C | If damping would exceed `ShockBlowout · 9.81 · Mass`, the damper "blows out" for that step (force 0). |
| `SwaybarStiffness` | lb/in `[f, r]` | 150–500 | E | Anti-roll bar: opposes left/right compression difference. |
| `Travel` | in `[f, r]` | 5.5–8.5 | E | Maximum compression; at the limit the wheel bottoms out. |
| `RideHeight` | in `[f, r]` | 6–9.5 | E | Static compression the car rides at (it can be larger than `Travel` in real MW cars). |
| `AeroCoefficient` | — | 0.13–0.30 | E | Downforce: `speed · 2 · coefficient · 1000` N-ish; more = more grip at speed. |
| `DragCoefficient` | — | 0.22–0.42 | E | Air drag, limits top speed. |
| `AeroCG` | % | 46–51.85 | C | Where the downforce is applied between the rear (0) and front (100) axle. |
| `RenderMotion` | — | 1 | D | Scale of the body-roll animation of the model (graphics only). |

## `Tires`

| Field | Unit | Seen in MW | Edit | Meaning |
|---|---|---|---|---|
| `StaticGrip` | `[f, r]` | 1.5–2.3 | E | Grip coefficient at low slip. |
| `DynamicGrip` | `[f, r]` | 1.3–2.0 | E | Grip coefficient when sliding. |
| `GripScale` | `[f, r]` | 1.0–1.225 | C | Overall multiplier on cornering force per axle (must be > 0: the code divides by it). |
| `YawControl` | list, speed curve | 0–1.25 (1 or 4 points) | C | Stability assistance against spinning, as a curve from 0 to top speed. The M3 GTR has 4 points. |
| `YawSpeed` | — | 0.25–0.725 | C | How fast the car is pulled out of a yaw. |
| `Steering` | — | 0.9–1.12 | E | Steering lock multiplier. |
| `SectionWidth` | mm `[f, r]` | 185–345 | E | Tyre width. |
| `AspectRatio` | % `[f, r]` | 30–60 | E | Sidewall height as % of width. |
| `RimSize` | in `[f, r]` | 15–20 | E | Rim diameter. |

Physical wheel radius is **derived**: `(RimSize·0.0254 + SectionWidth·0.001·2·AspectRatio/100) / 2`. It also sets the
speedometer and top speed for a given gear ratio.

## `Brakes`

| Field | Unit | Seen in MW | Edit | Meaning |
|---|---|---|---|---|
| `Brakes` | ft-lb `[f, r]` | 280–675 | E | Brake torque per axle. |
| `BrakeLock` | `[f, r]` | 1–3.6 | C | Multiplier on the axle's brake torque in the wheel-lock check (`MWTire.CheckForBrakeLock`): higher = the wheels stay locked more easily. |
| `EBrake` | ft-lb | 350–925 | E | Handbrake torque (rear). |

## `Engine`

| Field | Unit | Seen in MW | Edit | Meaning |
|---|---|---|---|---|
| `Torque` | ft-lb, list | 85–625 (9 points) | E | Torque curve. The points are spread **evenly from `Idle` to `MaxRpm`**; at least 2. Power = torque · rpm / 5252. |
| `Idle` | rpm | 800–950 | E | Idle speed (> 0). |
| `RedLine` | rpm | 5950–9000 | E | Rev limiter; shifts and cut-off happen here. Keep it ≤ `MaxRpm`. |
| `MaxRpm` | rpm | 6950–10000 | C | Where the torque curve ends. Must be > `Idle`. |
| `EngineBraking` | 0–1, list | 0.7–0.93 (3 points) | E | Fraction of engine torque applied as braking when off throttle, spread like `Torque`. |
| `FlywheelMass` | — | 8–15 | C | Engine inertia (rev-up/rev-down speed): `0.025 · FlywheelMass + 0.25` times a scale. |
| `SpeedLimiter` | mph, `[limit, cut-off]` | empty in all cars | E | Optional top-speed limiter; an empty list means none. |

## `Transmission`

Gear lists are indexed **0 = reverse, 1 = neutral (0), 2 = first gear, …** (the M3 GTR has 8 entries: reverse,
neutral, 6 gears; the game's reverse ratio is positive).

| Field | Unit | Seen in MW | Edit | Meaning |
|---|---|---|---|---|
| `GearRatio` | list | 0–4.38 (7–9 entries) | E | Ratio per gear. Gears 2.. must be > 0. |
| `FinalGear` | — | 2.65–4.44 | E | Final drive; multiplies every ratio. Sets top speed together with tyre size and redline. |
| `GearEfficiency` | 0–1, list | 0.9–1 (9 entries) | E | Drivetrain efficiency per gear (same indexing; if shorter than `GearRatio` the missing gears give no drive). |
| `Differential` | `[front, rear, centre]` | 0–0.85 | C | Differential lock/bias per axle; `centre` > 0 makes the centre split follow wheel speed (AWD). |
| `TorqueSplit` | 0–1 | 0–1 | E | Fraction of torque sent to the **front** axle: 0 = rear-wheel drive, 1 = front-wheel drive, between = AWD. |
| `TorqueConverter` | 0–1 | 0.1–0.9 | C | Torque-converter slip at launch. |
| `ClutchSlip` | 0–1 | 0.7–0.9 | C | Clutch slip factor. |
| `ShiftSpeed` | s | 0.1–0.25 | E | Shift duration scale (`ShiftSpeed · GearRatio` of the gear). |
| `OptimalShift` | rpm | 500 | D | 500 in every MW car; leave it. |

## `Induction` (turbo / supercharger) and `Nos`

`Induction` is all zeros in naturally aspirated cars. To make a car turbocharged, copy the whole `Induction` section
from an MW turbo car (e.g. `911turbo`): `Psi`, `Spool`, `LowBoost`, `HighBoost`, `Vacuum`, `SpoolTimeUp`,
`SpoolTimeDown` together define the boost curve (`MWPhysicsInfo.InductionBoostPsi`). Seen in MW: `Psi` 0–15,
`Spool` 0–0.2, `LowBoost`/`HighBoost` 0–0.2, `Vacuum` −0.1–0, `SpoolTimeUp` 0–2.5, `SpoolTimeDown` 0–1.

`Nos` (nitrous): `NosCapacity` (tank size; 0 = no nitrous, seen 0–2.5), `TorqueBoost` (extra torque as a fraction,
0.75 = +75 %), `FlowRate` (0–3), `NosDisengage` (0–2), `RechargeMin` / `RechargeMax` and `RechargeMinSpeed` /
`RechargeMaxSpeed` (how the tank refills with speed; seen 50/30 and 50/100). A car with `NosCapacity` 0 has no nitrous.

## `RigidBody` — collision response (do not edit)

`WallFriction`, `WallElasticity`, `WorldMomentScale`, `GroundFriction`, `GroundElasticity`, `GroundMomentScale`,
`ObjFriction`, `ObjElasticity`, `ObjMomentScale`, `SleepVelocity`: how the car bounces and slides when it hits walls,
the ground and other cars (`rigidbodyspecs` in the game). Identical across MW cars apart from small differences; keep
the copy from the starting car.

## Geometry of a car with its own model (`ModelType = Prefab`)

The physics comes from `WheelBase`, `FrontAxle` and `TrackWidth`; the wheels of your prefab (`Wheel_FL/FR/RL/RR`) are
only the picture (in MW the two are not tied either). When the car spawns the base measures your wheels and, if they
differ from `Handling` by more than 5 cm, prints a warning with the JSON to copy. To apply it:

1. In Play, read `MWCarModel.PrefabGeometryJson` (e.g. with `run_csharp`, reading the property by reflection) and save
   the text as `geometry.json`.
2. `python -I tools/new_car.py --fit <car>/data/handling.json geometry.json` copies `FrontAxle`, `WheelBase` and
   `TrackWidth` into the stats; then `--pack`.
3. The physical tyre radius comes from `SectionWidth`/`AspectRatio`/`RimSize`; if the model's wheel radius
   (`RenderTireRadius`) is very different, change those three until they agree.

## Validation when the car loads

`MWCarSpec.Load` checks the stats (the same rules run in `tools/new_car.py --pack`, mirrored from
`MWCarSpec.Validate`):

* **Error** (one message in the console listing every problem; the car's `MWVehicle` is disabled instead of throwing in
  the middle of the physics): a missing section or array, an array that is too short (`Tires.SectionWidth has 1
  numbers and needs 2`), `Mass`, `WheelBase`, `Travel`, `SpringStiffness`, grips, `Idle`, `FinalGear` ≤ 0,
  `MaxRpm`/`RedLine` not above `Idle`, a drive gear with ratio ≤ 0, invalid JSON.
* **Warning** (the car still works): values outside a sane range (`Mass` outside 300–8000 kg, `TrackWidth` outside
  0.8–3 m — often inches typed by mistake —, `RimSize` outside 10–30 in, `FrontAxle` outside the wheelbase,
  percentages outside 0–100, `RedLine` above `MaxRpm`, …).

`MWCarDefinition` also reports, when the car spawns: an empty or badly written `CarId`, a `BaseCar` / `SoundCar` that
the base does not have (typo, or the base addon is not active), and `FitPhysicsBox` off with `HalfExtents` zero.

## Not in this file

Model and materials (`MwModel`, `MwMesh`, or the prefab's `Body`/`Wheel_*`), sound (`Sound`, `SoundModules`, `SoundCar`),
effects (`CarFx`, `TireFx`, `CollisionFx`), body animation (`BodyMotion`) and the camera (`Camera`; with `--camera`
`new_car.py` copies the starting car's file to `data/camera.json` so you can adjust bonnet/bumper heights) are separate
slots of `MWCarDefinition`; each comes from the car's own resource or, if it has none, from `BaseCar` / `SoundCar`.
