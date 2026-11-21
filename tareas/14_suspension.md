# Tarea 14: suspensión (física y movimiento visual de la carrocería)

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx"), `BITACORA.md` y `PLAN.md` (toca la física).

## Objetivo
Que la suspensión se comporte y **se vea** como en MW:
1. Física: confirmar que el port de muelles, amortiguadores, barras estabilizadoras, recorrido y topes es igual al de PC.
2. Ruedas: que suban y bajen con la compresión y queden apoyadas en el suelo (sin flotar ni hundirse).
3. Carrocería: balanceo en curva, hundimiento al frenar, levantamiento al acelerar, cabeceo al cambiar de marcha,
   vibración del motor y de la carretera, como hace el juego al dibujar el auto.
4. Saltos y aterrizajes: tope de suspensión (bottom out) estable, sin rebotes raros.

## Contexto (estado actual)
- **Física ya portada** en `Code/MW/SuspensionRacer.cs` (`DoWheelForces`, cerca de la línea 1180): muelle con
  progresión, amortiguador de compresión/extensión, `ShockBlowout`, barras estabilizadoras, recorrido máximo,
  `BottomOutTime`, `AirTime`, topes de vuelco (`ENABLE_ROLL_STOPS_THRESHOLD`). Datos del `chassis` en `CarSpec.cs`
  (`SpringStiffness`, `SpringProgression`, `Travel`, `RideHeight`, `SwaybarStiffness`, `RollCenter`, shocks), salen de
  `tools/make_carspec.py`. **No está verificada contra PC.**
- Suelo: `MWVehicle.Probe` hace un rayo vertical por rueda (`WWorldPos` aproximado). El juego usa la normal y altura
  del triángulo bajo la rueda; revisar que en bordes, rampas y cordones no salte (la tarea 04 también toca `Probe`).
- Ruedas visuales: `MWCarModel.UpdateWheels`: z = compresión − altura de manejo + radio (`DrawCar.cpp`).
- **Movimiento visual de la carrocería: no portado.** En el juego lo hace `World/CarRenderConn.cpp`:
  - `UpdateBodyAnimation` (≈ línea 763): balanceo y cabeceo extra según aceleración lateral y longitudinal en g, con los
    atributos `BodyRoll`, `BodyDive` (frenando) y `BodySquat` (acelerando) (`CarBodyMotion`: `DegPerG`, `DegPerSec`,
    `MaxGs`) y `mExtraBodyRoll`/`mExtraBodyPitch` del paquete del auto.
  - `UpdateEngineAnimation` (≈ 680-730): cabeceo al cambiar de marcha (`ShiftAngle`, `Tweak_EngineAnimShift*`) y
    vibración del motor (`mAnimatedCarPitch`).
  - `UpdateRoadNoise` / `AddRoadNoise` (≈ 600-635): vibración de la carretera según superficie.
  - `BuildRenderMatrix` / `UpdateRenderMatrix`: cómo se suma todo a la matriz del modelo. `Chassis::GetRenderMotion`
    (`RENDER_MOTION`, ya exportado como `RenderMotion` en `CarSpec`) escala el movimiento.
  - Los atributos (`BodyRoll`, `ShiftAngle`, …) son de otra clase de `attributes.bin` (probablemente `ecar` o la del
    render del auto); buscarlos con `tools/vlt_extract.py` y exportarlos con una herramienta, no a mano.
- Sonido del tope y del aterrizaje (`CARSFX_BottomOut`: `BottomOutPlay`, `LandJumpPlay`) es de la tarea 02; aquí solo
  dejar una propiedad pública de solo lectura con el evento (ej. último `BottomOutTime`, aterrizaje) si hace falta.

## Pasos
1. Comparar `SuspensionRacer::DoWheelForces` de PC con `SuspensionRacer.cs` (orden de fuerzas, signos, límites,
   unidades). Anotar diferencias en BITACORA.
2. Revisar el contacto con el suelo en el mapa del usuario (por script: pasar por un cordón o rampa y leer
   compresiones/`AirTime` en consola). Corregir `Probe` solo si hace falta y avisar a la tarea 04.
3. Portar el movimiento visual a un componente nuevo `MWBodyMotion.cs` que solo mueva el **modelo** (hijo visual),
   nunca el Rigidbody: balanceo/cabeceo, cambio de marcha, motor, carretera. Las ruedas no deben moverse con la
   carrocería (en el juego van en su propia matriz: ver `UpdateTires`).
4. Exportar los atributos de movimiento con una herramienta (`make_carspec.py` o nueva) y agregarla a BITACORA.

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- La suspensión y el movimiento de carrocería ya están en `Assets/code/SuspensionRacer.csx` y `MWBodyMotion.csx`
  (mismo código que `Code/MW`, con `ChassisState` como clase en vez del struct `SuspensionRacer.State`).
- Datos de `make_body_motion.py`: JSON empaquetado por `make_addon_data.py` (`MWBodyMotion.DataRes`).

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- Física: `SuspensionRacer::DoWheelForces` (0x6AA020), `SuspensionRacer::OnTaskSimulate`, `SuspensionRacer::Reset`,
  `GetWheelCenterPos`, `GetRideHeight`, `Chassis::GuessCompression`, `Chassis::ComputeState`, `Chassis::SetCOG`.
- Visual: `CarRenderConn::UpdateBodyAnimation` (0x746440), `UpdateEngineAnimation`, `UpdateRoadNoise`,
  `AddRoadNoise`, `UpdateTires`, `BuildRenderMatrix`, `UpdateRenderMatrix`, `Chassis::GetRenderMotion`.
- Sonido (solo referencia para la tarea 02): `CARSFX_BottomOut::*`.

## Archivos
Nuevo `MWBodyMotion.cs`. `SuspensionRacer.cs` solo para corregir diferencias con PC (anotadas). `MWCarModel.cs`:
cambios pequeños y anotados (las tareas 10 y 11 también lo tocan). `MWVehicle.Probe`: coordinar con la tarea 04.

## Qué debe probar el usuario
Comparar con el juego, con el mismo auto: balanceo en una curva rápida, hundimiento al frenar fuerte, levantamiento
al acelerar desde parado, cabeceo en cada cambio, y un salto con aterrizaje.

## Estado
- [x] Física comparada con PC (DoWheelForces, Reset, UpdatePosition: sin diferencias; ver BITACORA)
- [~] Contacto con el suelo revisado: w a lo largo de la normal corregido; reposo/reinicio con SetVehicleOnGround;
  falta probar cordones/rampas en el mapa del usuario (aviso a la tarea 04: `MWVehicle.Probe` cambió una línea)
- [x] Atributos de movimiento exportados (`tools/make_body_motion.py`)
- [x] Balanceo / cabeceo de la carrocería (`MWBodyMotion.cs`)
- [x] Cabeceo al cambiar y vibración de motor / carretera (carretera = 0 en asfalto; superficie fija hasta la tarea 04)
- [x] Addon: simulación a 1/60 s exacto dentro del paso de 50 Hz de Sandbox, con `RigidBody::DoIntegration` portado
  (`MWBody.IntegratePose`) y el Rigidbody siguiendo la pose de MW; choques y teletransportes resincronizan (2026-11-20)
- [~] Aterrizajes: rebote 1,5 m → 9 cm; queda el contacto de la caja de s&box en caídas fuertes. Falta portar el choque
  cuerpo-suelo del juego con las cajas de `CollisionGeometry` (tarea 05; ver BITACORA, pendiente 10)
