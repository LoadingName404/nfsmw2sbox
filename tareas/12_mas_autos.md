# Tarea 12: más autos

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md` ("Regenerar todos los datos del auto").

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

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- Cada auto en Sandbox es un **`.sent` + prefab propios** (un paquete por auto). Hoy `tools/make_addon_data.py` tiene
  el auto fijo (`CAR = "bmwm3gtre46"`) y el prefab fijo: generalizarlo (auto por parámetro, prefab por auto).
- Cadena por auto: herramientas de datos (escriben en `nfsmw_handling/Assets`) → `sync_addon.py` →
  `make_mwm_json.py <auto>` → `make_engine_loops.py <gin>` → `make_addon_data.py`. Publicar cada `.sent` con
  `tools/sbox/publish_sent_with_scripts.cs` (cambiando `Sent`); solo el usuario publica.
- Los `.csx` de código son los mismos para todos los autos: si van en el paquete de cada auto se repiten; verificar
  qué pasa con dos paquetes que declaran las mismas clases antes de publicar un segundo auto.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `CarLoader::*`, `RideInfo::*` (qué piezas, texturas y LOD carga cada auto), `Physics::Tunings::*`,
  `PhysicsUpgrades` si hace falta.

## Cuidado
Son muchos datos: no publicar nada. Revisar el tamaño de `Assets/` y avisar al usuario antes de exportar todos.

## Estado
- [ ] make_all
- [ ] Autos de prueba funcionando
- [ ] Selector en s&box
