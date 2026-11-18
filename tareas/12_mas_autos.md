# Tarea 12: más autos

Lee primero `tareas/00_COMUN.md` y `BITACORA.md` ("Regenerar todos los datos del auto").

## Objetivo
Que cualquier auto de MW se convierta con un solo comando y se pueda elegir en s&box.

## Pasos
1. Script `tools/make_all.py <auto>` que ejecute toda la cadena (vlt_extract → make_carspec → make_car_model →
   make_fx → make_sound), y `--all` para todos los `pvehicle` de jugador (`vlt_extract.py --list-class pvehicle`;
   excluir policías, tráfico y helicóptero).
2. Arreglar lo que falle por auto: texturas que faltan, alias de nombres, autos con turbo, tracción delantera o 4×4,
   bancos de sonido distintos. Probar al menos uno con turbo, uno de tracción delantera y uno muy distinto
   (buscar los nombres exactos con `--list-class pvehicle`).
3. En s&box: que `MWVehicle`, `MWCarModel`, `MWTireEffects` y los sonidos lean el auto desde una sola propiedad
   (nombre de la colección), y un prefab o selector simple para cambiar de auto.
4. Tuning y piezas (`Physics/PhysicsUpgrades.cpp`, `PhysicsTunings.cpp`): fuera de alcance salvo que el usuario lo pida.

## Cuidado
Son muchos datos: no publicar nada. Revisar el tamaño de `Assets/` y avisar al usuario antes de exportar todos.

## Estado
- [ ] make_all
- [ ] Autos de prueba funcionando
- [ ] Selector en s&box
