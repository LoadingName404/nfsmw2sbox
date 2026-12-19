---
modelo: sonnet
esfuerzo: high
depende: []
toca: [Assets/code/MWSandboxCar.csx (bajarse), quizás tools/make_car_project.py o tools/make_addon_data.py (asiento de los prefabs)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 06: salida del auto (el jugador aparece dentro del auto; en el SLR, en el centro del mapa)

## Problema (lo vio el usuario, 2026-12-19)
Con el SLR (`nfsmw_slr`), al bajarse el jugador aparece en el centro del mapa en vez de al lado del auto. Los demás
autos no lo hacen (o nadie lo notó: comprobar varios).

**Dato del usuario (2026-12-19): pasa con casi todos los autos.** Al bajarse, el jugador aparece **dentro** del auto (dentro de su caja de choque): o el jugador sale empujado o el que se mueve es el auto. Probablemente en el SLR el empujón es tan grande que lo manda a (0, 0, 0). Así que la tarea es arreglar la salida de **todos** los autos: el jugador tiene que aparecer al lado, lo bastante lejos para no quedar dentro de la caja de choque del auto (ni encajado en otra cosa), pero no lejos: pegado a la puerta del conductor, como al bajarse de un auto.

## Lo que se sabe (sin probar en Play)
- Bajarse: `MWSandboxCar.TryLeave` → `BaseChair.AskToLeave` (Sandbox, `[Rpc.Host]`). Dónde deja al jugador lo decide
  **Sandbox** (`BaseChair`), no nuestro código.
- El `BaseChair` del prefab del SLR es igual al de los demás (solo `SeatPosition` y `EyePosition`, sin más campos).
  Así que la diferencia tiene que estar en la geometría: posición del asiento/ojos, tamaño de la caja de choque, o
  algo que hace que todas las pruebas de salida de Sandbox fallen y use su posición de repuesto (¿el origen?).

## Qué hacer
1. Leer cómo elige `BaseChair` la posición de salida (código de Sandbox: `.bin/package.facepunch.sandbox.cll` del
   ítem 3832911306, gzip con los fuentes en JSON; ver 00_COMUN): pruebas de espacio libre, puntos de salida y
   repuesto cuando ninguna sirve.
2. Reproducir con el SLR (abrir su proyecto, o copiar el auto como hace `tools/sbox/shot_brakes.py`) y comparar
   con un auto que funciona (p. ej. `sl65`): `SeatPosition`/`EyePosition`, caja de choque, colisionadores hijos.
3. Arreglarlo para todos los autos, en la base o en la herramienta que genera el prefab (no a mano en el SLR). Idea:
   calcular el punto de salida desde la caja de choque del auto (`MWCarModel`, caja de la física): al costado del
   conductor, a la altura del piso, a la mitad del ancho + el radio del jugador + un margen chico; comprobar con un
   `Scene.Trace` del tamaño del jugador que esté libre y, si no (pared, otro auto), probar el otro costado, atrás y
   arriba. Ver si `BaseChair` deja indicar ese punto o si hay que mover al jugador justo después de que Sandbox lo
   baje (en el host, que es quien lo decide, y sin pelear con el `PlayerController`). Que el auto no reciba empujón.
4. Si el arreglo es de la base, los autos aparte lo toman solos; si es de la herramienta, regenerarlos
   (`python -I tools/make_car_project.py --all --regen`). Probar con el BMW, el SLR y un par más: subir, bajar
   (quieto y en movimiento lento), bajar con el auto pegado a una pared por el lado del conductor; el auto no debe moverse.

## Estado
- [x] Anotado (2026-12-19); el asiento del prefab es igual al de los demás; el problema de fondo (aparecer dentro del
  auto) es de casi todos los autos
- [ ] Regla de salida de Sandbox leída
- [ ] Causa encontrada
- [ ] Arreglado para todos los autos (y regenerados si hizo falta)
- [ ] Probado por el usuario
