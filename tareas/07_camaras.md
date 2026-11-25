# Tarea 07: cámaras de MW

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

## Objetivo
Las cámaras del juego: persecución lejana y cercana, parachoques y capó, con FOV según la velocidad, vibración y
la misma forma de seguir al auto. Cambio de cámara con una tecla, como en el juego.

## Contexto
- Hoy: `Code/MW/MWChaseCamera.cs`, sencilla.
- Juego: `Camera/ChaseCamAI.cpp`, `Camera/Movers/Cubic.cpp` + `CubicTweaks.hpp` (movimiento), 
  `Camera/Actions/CDActionDrive.cpp`, `Camera/CameraMover.cpp`, `Camera/Camera.cpp`, `Camera/CameraNoise.hpp`
  (vibración), `Camera/CameraInfo.hpp`. Los parámetros por vista probablemente están en `attributes.bin` (buscar la
  clase de cámara en `Generated/AttribSys/Classes/`) y se exportan con `tools/vlt_extract.py`.
- Posiciones de parachoques/capó: posiblemente en `ecar` o en la geometría del auto (`tools/make_car_model.py`).

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- `MWChaseCamera.csx` es el port completo. No hay `ICameraModifier`, pero implementa `Local.IPlayerEvents` de
  Sandbox: `OnCameraPostSetup( camera )` corre al final de `Player.ModifyCamera` (la cámara del jugador local) y ahí
  pisa posición, rotación y **FOV de MW** (con `FovAxis`) y oculta el auto en paragolpes (etiqueta propia del cliente en el GameObject de cada `ModelRenderer` del auto, salvo el
  cuerpo del jugador, excluida en la cámara; más `RenderType = Off` para la sombra; se restaura al salir de esa cámara).
  Corregido 2026-11-22: `RenderType = Off` solo apaga la sombra y el auto se seguía viendo.
- `MWSandboxCar.csx`: enciende la cámara solo para quien maneja, apaga la mirada del jugador y fija la primera persona
  (Sandbox oculta así el cuerpo, que en tercera persona asoma por el techo; además la tecla C de Sandbox, que cambia
  1.ª/3.ª persona, queda solo para la cámara de MW). Ya no se toca `BaseChair.EyePosition`.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `CubicCameraMover` (nombres a medio demanglear: `OutsidePOV__16CubicCameraMover`, `RenderCarPOV__16CubicCameraMover`,
  `SetPovType__16CubicCameraMoveri`, `MinDistToWall__16CubicCameraMover`), `CameraMover::*`
  (`ComputeBankedUpVector`, `MinDistToWall`, `IsSomethingInBetween`), `CameraAI::*`, `ChaseCam*`.
- Buscar también `POV` en el índice: los tipos de vista (lejana, cercana, parachoques, capó) se eligen con `SetPovType`.

## Cuidado
Multijugador: la cámara es local, solo para quien maneja ese auto (no para los proxies).

## Archivos
`MWChaseCamera.cs` (reemplazar o ampliar), datos exportados con una herramienta.

## Estado
(2026-11-18) Port de `CubicCameraMover` desde el código de PC. Ver BITACORA ("Cámara").
- [x] Persecución lejana (POV 3) — también súper lejos, drift y persecución (4–6) con sus datos, no seleccionables como en el juego
- [x] Persecución cercana (POV 2, la de inicio como PSC_DEFAULT)
- [x] Parachoques (POV 0, sin dibujar el auto propio)
- [x] Capó (POV 1, `bmwm3gtre46_hood`)
- [x] FOV (camerainfo + nitro +9°, cúbico de 1 s / 0,5 s) y vibración (TerrainVelocityNoise: velocidad, freno, nitro, sobrerrégimen; terreno según CAMERA_NOISE)
- [x] Tecla de cambio (`View` = C, ScrollDriveCam) y mirar atrás (`Duck` = Ctrl)
- [x] Sacudón por choques (2026-11-22): oyente de CDActionDrive FUN_00472460 → temporizadores +0x58/+0x5C/+0x60 → ancla +0xAC → dirección más lenta + `ImpactCurveH`. Choques por `MWVehicle.CollisionListeners` (host) + `[Rpc.Broadcast] CameraCollision`. Probado por script: frente 137 km/h, 20° a 121 km/h, paragolpes. Falta compararlo con el juego.
- [ ] La cámara de MW no corre si el conductor no es el host (`Target.IsProxy`)
- [ ] CAMERA_NOISE de la superficie real (tarea 04; hoy `asphalt` = 0)
- [ ] Inclinarse lejos de autos cercanos (FUN_0047c440) y bajar el ojo dentro de otro auto (FUN_004741f0): no hay tráfico
- [ ] Colisión de la cámara con el mundo: aproximada con trazas (FUN_00470fe0/0047c6f0 usan WCollider de MW)
- [x] (2026-11-23) Sacudón real de MW: `MaybeCameraShake` + `tShaker` + `UpdateCameraShakers` + `ApplyCameraShake` (antes faltaba: lo había tomado por un sacudón de guion). Ejes de la cámara de EA verificados (eCreateLookAtMatrix, eRotateX/Y): el ruido de cámara ya no usa ejes supuestos. Constantes en `make_camera.py` (`CameraShake`).
- [x] (2026-11-20, addon) FOV de MW aplicado y auto oculto en paragolpes vía `Local.IPlayerEvents.OnCameraPostSetup`;
  primera persona fija mientras se maneja. Probado por script en Play: cerca/lejos/capó/paragolpes, FOV 78→87 con
  nitro, la cámara se aleja ~1,2 m al acelerar y se acerca al frenar.
- [x] Altura del ancla: el juego usa la matriz del cuerpo (WorldConn), pero las alturas de capó de todos los autos
  (`*_hood` HEIGHT 1,17–1,50 m) coinciden con la altura del techo de cada auto si se miden desde el piso: se mantiene
  el ancla en el fondo de la caja de la física (APROXIMACIÓN deducida, sin cambio).
