# Tarea 13: mandos (gamepad) y vibración

Lee primero `tareas/00_COMUN.md` y `BITACORA.md`.

## Objetivo
Manejar con gamepad como en MW: gatillos analógicos para gas y freno, stick con la zona muerta y la curva del juego,
botones de freno de mano, nitro, cambio de cámara y cambios manuales; y vibración como el juego.

## Contexto
- Hoy: teclado → `InputControls` en `MWVehicle.cs` (W/S, A/D, Espacio, Shift, R, rueda del ratón).
- Juego: `Physics/Behaviors/PInput.cpp` (filtros y ayudas de dirección, ya portado), `Input/` (`ActionData.h`,
  `IFeedBack.h`), `Misc/Rumble.cpp` (vibración), `Sim/Entities/LocalPlayer.cpp`.
- s&box: entrada analógica (`Input.AnalogMove`, gatillos), acciones en `ProjectSettings/Input.config`, vibración del
  mando. Verificar los nombres exactos en `Sandbox.Engine.xml`; no adivinar.

## Cuidado
No romper el teclado. Las acciones nuevas deben quedar configurables en `Input.config`.

## Estado
- [ ] Gatillos y stick
- [ ] Botones
- [ ] Vibración
