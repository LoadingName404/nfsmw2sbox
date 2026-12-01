# 03: ruedas de los autos de otros

Lee `tareas/multijugador/README.md`. Hacer después de la 01.

## Lo que quiere el usuario
Para un auto que maneja otro jugador:
- **No** mandar ni calcular la suspensión.
- Lo mínimo para que las ruedas queden **apoyadas en el suelo**, sin tocarlo de forma exacta. Cuando el auto va en el
  aire, que cuelguen dentro del auto, no que se vayan.
- Que **giren** al avanzar y **doblen** con la dirección.

Hoy se ven casi siempre "en el aire", porque `MWNetState` manda la compresión de la simulación y el proxy la aplica sin
simular (y el modelo puede ni moverse, ver 01).

## Qué hacer
1. Sacar de `MWNetState` lo de suspensión que ya no se use (compresión por rueda y lo que sobre de cuerpo). Dejar lo
   mínimo: velocidad o giro de rueda para rodar, ángulo de dirección y lo que pidan humo/marcas (deslizamiento).
2. En el proxy, la posición vertical de cada rueda:
   - con un trazo corto hacia abajo desde su punto de montaje (`TireOffsets` del modelo, ejes MW → s&box con
     `MWSpace`), limitado entre la extensión máxima y la compresión máxima de la suspensión del auto (datos de
     `CarSpec`/`Chassis`, no números a mano);
   - sin contacto: extensión máxima (la rueda cuelga dentro del auto).
   Marcar con `APROXIMACIÓN:` (el juego no tiene este caso).
3. Giro: con la velocidad que ya llega (o la del Rigidbody del proxy) / radio de render, con el tope de 17° por
   cuadro de `UpdateWheels`. Dirección: suavizar el ángulo recibido.
4. Que el conductor y el host sigan usando `UpdateWheels` tal cual (con la simulación real).
5. Revisar qué otros componentes leen compresión o carga en el proxy (`MWBodyMotion`, `MWTireEffects`, sonido de
   rodadura) y qué les queda.

## Qué debe probar el usuario
Mirar desde afuera a otro jugador: ruedas en el suelo en plano, en rampas y en saltos (colgando en el aire); que giren
al avanzar y en reversa y que doblen.

## Estado
- [x] `MWNetState` recortado (2026-12-01): fuera `Comp0..3`. Quedan por rueda `Av` (giro visible, con patinadas),
  `Slip`, `Lat`, `MaxSlip` (humo, marcas, sonido) y `Steer0/1`. `LinVel`/`AngVel` se quedan: velocidad para sonido,
  carrocería y `ctx.Speed`, y para arrancar la simulación al cambiar de dueño.
- [x] Apoyo mínimo en el suelo: `MWNetState.PlaceWheels` (llamado desde `ApplyTo`). En vez de `TireOffsets` usa el brazo
  de la simulación (`Tire.LocalArm`) y la consulta del juego (`Tire.UpdatePosition` → `MWVehicle.Probe`), y la compresión
  de `DoSprings` sin fuerzas, limitada a [0, `Chassis.Travel`]; `MWCarModel.UpdateWheels` la dibuja igual que en el auto
  propio (0 = extensión máxima, cuelga dentro del auto). Marcado `APROXIMACIÓN:`.
- [x] Giro y dirección: ya estaban (`Av` recibido / radio de render con el tope de 17°, `Steer` suavizado ~65 ms). El
  conductor y el host siguen con `UpdateWheels` y la simulación real (no se tocó `MWCarModel`).
- [x] Revisado quién lee en el proxy: `IsOnGround` (= compresión > 0) lo usan `MWBodyMotion`, `MWTireEffects`,
  `MWCarSound`/`MWCarSfx`; `NumWheelsOnGround` la cámara y `MWCollisionFx`; `Tire.Load` la rodadura → ahora salen del
  trazo local (`Load` = fuerza del resorte, sin amortiguador ni barra). La superficie sigue fija en asfalto.
- [x] Probado en el editor como host con `MWVehicle.DebugAsProxy = true` y el cuerpo quieto: en reposo compresión 0,073 m y
  carga ≈ las de la simulación; +40 in en el aire: compresión 0, ruedas colgando (captura); ±1-3 in, rolido 6° y
  cabeceo 4°: se comprimen o cuelgan las que corresponden.
- [ ] Probado con dos jugadores
