# Tarea 05: colisiones

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx"), `BITACORA.md` y `PLAN.md`.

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

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- **`Collision` / `ICollisionListener` no existen en `.csx`.** Hoy `MWVehicle.DetectCollision`
  (`Assets/code/MWVehicle.csx`) deduce el choque del cambio de velocidad que hizo s&box entre pasos (no hay gravedad
  de s&box, así que el cambio solo viene de contactos): impulso = masa·|Δv|, normal = dirección de Δv, punto = centro
  de gravedad (APROXIMACIÓN). Mejorarlo (punto de contacto con trazas, separar suelo de pared) es parte de esta tarea.
- Chispas: `MWParticles.csx` sirve. Sonido: solo `Sound.PlayFile` (ver tarea 02).

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `RigidBody::*` (respuesta a choques), `SuspensionRacer::DoWallSteer` si existe con ese nombre (si no, buscar en el
  `.c` de `SuspensionRacer::OnTaskSimulate`/`DoWheelForces` las llamadas a funciones `FUN_`), `ResetCar::*`,
  `SFXObj_Collision::*`, `CARSFX_SparkChatter::*`, `CameraMover::OnWCollide`.

## Archivos
`MWVehicle.cs` (solo la parte de choques), nuevos `MWCollisionFx.cs` / `MWCollisionSound.cs`.

## Estado
- [ ] Respuesta a choques
- [ ] DoWallSteer
- [ ] Chispas
- [ ] Sonido
- [ ] Reinicio por vuelco
