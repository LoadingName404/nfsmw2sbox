# Tarea 07: cámaras de MW

Lee primero `tareas/00_COMUN.md` y `BITACORA.md`.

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

## Cuidado
Multijugador: la cámara es local, solo para quien maneja ese auto (no para los proxies).

## Archivos
`MWChaseCamera.cs` (reemplazar o ampliar), datos exportados con una herramienta.

## Estado
- [ ] Persecución lejana
- [ ] Persecución cercana
- [ ] Parachoques
- [ ] Capó
- [ ] FOV y vibración
- [ ] Tecla de cambio
