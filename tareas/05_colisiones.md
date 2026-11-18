# Tarea 05: colisiones

Lee primero `tareas/00_COMUN.md`, `BITACORA.md` y `PLAN.md`.

## Objetivo
Que el auto responda a los choques como en MW, con chispas y sonido de impacto y de roce.

## Contexto
- Hoy s&box resuelve los choques del `Rigidbody` y `MWVehicle` le devuelve las velocidades de la física de MW.
  El impulso de choque (`OnCollision`) está convertido de forma aproximada (PLAN.md, "Pendientes").
- Juego: `Physics/Behaviors/RigidBody.cpp` (respuesta, `OnCollision`), `SuspensionRacer.cpp` (`DoWallSteer`,
  ayuda al rozar paredes), `RBVehicle.cpp`, `Sim/Common/Simulation.cpp`, `Physics/Behaviors/Effects.cpp`
  (efectos de choque), `ResetCar.cpp` (reinicio si queda volcado).
- Sonido: `EAXSound/CARSFX/SFXObj_Collision.cpp`, `sfxctl/SFXCTL_Collision.cpp`, `CARSFX_SparkChatter.cpp`.
- Chispas: emisores en `attributes.bin` (exportables ampliando `tools/make_fx.py`; dibujar con `MWParticles.cs`).

## Pasos
1. Leer cómo integra el juego los impulsos de choque y compararlo con lo que hace hoy `MWVehicle`.
2. Portar `DoWallSteer` y la parte de la respuesta que no dependa del mundo de MW.
3. Chispas y sonido de impacto/roce (sonido por `SincResampler` + `MWAudio`, como indica la tarea 02).
4. Reinicio automático si queda volcado (`ResetCar.cpp`).

## Archivos
`MWVehicle.cs` (solo la parte de choques), nuevos `MWCollisionFx.cs` / `MWCollisionSound.cs`.

## Estado
- [ ] Respuesta a choques
- [ ] DoWallSteer
- [ ] Chispas
- [ ] Sonido
- [ ] Reinicio por vuelco
