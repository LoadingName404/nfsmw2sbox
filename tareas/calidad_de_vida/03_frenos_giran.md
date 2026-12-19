---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [Assets/code/MWCarModel.csx (Build, UpdateWheels, MoveBrake)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 03: los discos de freno giran con las ruedas

## Problema (lo vio el usuario, 2026-12-18)
El disco y la pinza de freno giran junto con la rueda. La pinza tiene que quedarse quieta y, como en MW, el conjunto
solo debe girar con la dirección (las delanteras).

## Causa (revisado el código, sin probar en Play)
En `MWCarModel.Build` cada rueda es un objeto `WheelFL/FR/RL/RR` con dos hijos, `Tire` y `Brake` (tarea 19). En
`UpdateWheels` ese objeto recibe `Rotation.FromYaw( steer ) * Rotation.FromPitch( roll )`: el giro de rodadura se le
aplica al padre, así que el freno gira igual que la llanta.

## Qué hacer
1. Comprobar en el decomp/PC cómo dibuja MW los frenos (`CarRenderInfo`, render de ruedas y `FRONT_BRAKE`/`REAR_BRAKE`):
   si el disco gira y la pinza no, o si todo el freno queda fijo salvo la dirección. Puede que el modelo del juego
   separe disco y pinza; si están en una sola malla, decidir y anotar la `APROXIMACIÓN:`.
2. Separar la rotación: el objeto de la rueda solo con la dirección (yaw) y la rodadura (pitch) solo en `Tire`
   (y en el disco si MW lo gira). Cuidado con `MoveBrake` (posición local del freno según el marcador de la llanta,
   tarea 19), con las llantas de tuneo (`ApplyParts`) y con `MWNetState.PlaceWheels` (ruedas de los proxies en
   multijugador), que no deben romperse.
3. Probar en Play con el BMW (capturas de cerca, `tools/sbox/shot_brakes.py`) a velocidad y girando.
   Es código de la base: los autos aparte se arreglan solos, sin regenerar.

## Estado
- [x] Causa encontrada en el código (2026-12-18)
- [ ] Regla de MW comprobada (disco/pinza)
- [ ] Arreglado y probado
- [ ] Probado por el usuario
