# 04: simulación y choques solo con alguien al volante

Lee `tareas/multijugador/README.md` y `tareas/05_colisiones.md`.

## Lo que quiere el usuario
- La simulación de MW y la detección de choques (`MWVehicle.DetectCollision`, `MWCollision*`) solo funcionan cuando hay
  alguien sentado.
- Las calcula el **conductor**, que manda solo su posición. El host no simula autos ajenos ni verifica nada (sin
  anti-trampas).

## Cómo está
- Con conductor: ya simula el conductor (dueño del objeto) y la pose viaja por s&box.
- Sin conductor: simula el **host** con freno de mano (`MWVehicle` con `OverrideControls = null`), con detección de
  choques, `MWResetCar`, `MWNetState.Capture` y los `[Sync]` de HUD, luces y escape.

## Qué hacer
1. Decidir con el usuario qué es un auto vacío:
   a. un objeto físico normal de s&box (gravedad y amortiguación de s&box, sin MW, sin choques de MW), o
   b. MW quieto con freno de mano (como hoy) pero sin choques.
   Sugerido: (a), es más barato para el host y es lo que pide. Lo físico (cuerpo con gravedad) lo resuelve s&box.
2. Al subirse: resincronizar la simulación desde la pose de s&box (ya existe `SyncFromSbox`, y la velocidad de
   `MWNetState` al cambiar de dueño). Al bajarse: devolver el Rigidbody a modo normal (gravedad, amortiguación).
3. Que sin conductor no corran `DetectCollision`, los oyentes de choques, `MWResetCar` ni `MWNetState.Capture`.
4. Ojo con la physgun (`PhysgunHeld`) y con autos aparcados uno encima de otro.

## Qué debe probar el usuario
Auto vacío: empujarlo, chocarlo con otro auto, levantarlo con la physgun y soltarlo; que se comporte como un objeto y
no dispare chispas, sonidos ni sacudones de choque. Subirse a un auto que está cayendo o moviéndose: que siga sin saltar.

## Estado (2026-12-01)
- [x] Decisión del usuario: **(a)** objeto físico normal de s&box.
- [x] Hecho: `MWVehicle.HasDriver` (lo pone `MWSandboxCar` en todos los clientes) y `MWVehicle.Parked`: sin conductor
  gravedad/amortiguación del prefab, sin simulación de MW, `DetectCollision`, oyentes, `MWResetCar` (borra migas) ni
  `MWNetState.Capture`; reposo visual en todos los clientes con `MWNetState.ApplyParked`; el host al quedar dueño
  toma la velocidad del conductor y escribe el reposo una vez (`WriteParked`). Al subirse: modo MW, velocidad
  estimada de la pose (`TrackPoseVelocity`), `SuspensionRacer.Reset` + `MatchSpeed`. Al bajarse casi quieto: 0,5 s
  inmóvil (`ExitHoldSeconds`) para que el jugador que sale no lo meza.
- [x] Probado en el editor (host, por script): cae y se apila sin contactos de MW; empujado desliza; un auto manejado
  lo arrastra (el vacío no registra choques); subirse en el aire conserva la velocidad; bajarse no lo mueve.
- [ ] Probado con dos jugadores (y la physgun a mano).
- Nota: el auto vacío desliza como una caja (no rueda). Ver BITACORA, pendiente 15.
