---
modelo: sonnet
esfuerzo: medium
depende: [03, 04]
toca: [tools/make_addon_data.py, tools/make_all.py (nuevo), tools/make_engine_loops.py, tools/*.py con bmwm3gtre46 por defecto, Assets/entity/mw_base_files.prefab (nuevo), BITACORA.md]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 05: herramientas por auto

## Objetivo
Convertir cualquier auto de MW con un comando, y empaquetar sus datos para su propio prefab, sin nada fijo al BMW.

## Cómo está
- `tools/make_addon_data.py`: `CAR = "bmwm3gtre46"`, `PREFAB` fijo, lista `DATA` (componente, propiedad, JSON).
  Además rellena `MWAddonFiles` con todos los scripts, materiales, texturas y sonidos del addon.
- Las demás herramientas ya aceptan el auto por parámetro, con el BMW por defecto (`make_mwm_json.py`,
  `make_engine_loops.py`, `make_collision_sound.py`, `sound_previews.py`); `make_carspec.py` toma rutas.
- Cadena completa en `BITACORA.md` ("Regenerar") y en `00_COMUN.md` ("Datos del addon").

## Qué hacer
Rutas y ranuras: BITACORA, "Base de vehículos: diseño" (tarea 03), secciones "Dónde vive cada cosa" y "Sonido". La 04
ya dejó `make_addon_data.py` empaquetando el BMW en `mw_addon/cars/bmwm3gtre46/<ranura>.csx` y lo común en
`mw_addon/common/`; aquí se generaliza.
1. `make_addon_data.py <auto> [--prefab ruta]`: datos (`mw_addon/cars/<auto>/<ranura>.csx`) y `MWCarDefinition` del
   prefab por auto (recursos propios, `CarId`, `BaseCar` = el mismo auto). Su `MWAddonFiles` lista solo lo del auto; lo
   común (scripts, `mw_addon/common/`, texturas de fx/HUD, biblioteca de sonido, `skid_road.vmat`) va en el manifiesto
   de la base `entity/mw_base_files.prefab` (prefab sin `.sent`; `make_addon_data.py --base` o siempre). Parámetro de
   destino `--addon <carpeta Assets> --folder mwcar_<org>_<auto>` para generar un auto en el proyecto de otro addon
   (auto de tercero): todo bajo esa carpeta (`data/<ranura>.csx`, modelo, sonido si no usa uno de la base), nada de la
   base. Sin argumentos, que haga lo de hoy (el BMW) para no romper nada.
   **Motores GINSU por grabación:** `make_engine_loops.py` escribe los bucles en `mw_addon/engine/<engineaudio>/` (hoy
   van sueltos en `mw_addon/engine/` y el segundo motor pisaría al BMW); las rutas van en el `sound_<auto>.json`, el
   código no cambia. Los demás WAV ya llevan el banco en el nombre (biblioteca compartida, un banco se guarda una vez).
2. `tools/make_all.py <auto>` y `--list` (los `pvehicle` de jugador con `vlt_extract.py --list-class pvehicle`, sin
   policías, tráfico ni helicóptero): corre toda la cadena en orden y para en el primer error con un mensaje claro.
3. Correr `make_all.py bmwm3gtre46` y comprobar con `git status`/`git diff` que los datos del BMW no cambian (o
   explicar cada cambio).
4. Actualizar la tabla de herramientas y "Regenerar" en `BITACORA.md`, y "Datos del addon" en `00_COMUN.md`.

## Cuidado
Son muchos datos. No convertir todos los autos sin avisarle al usuario el tamaño. `python -I`, sin numpy ni PIL.
Medir y anotar cuánto ocupa el sonido de un auto (GINSU + AEMS + bancos nuevos): la 03 dejó para la 10/12 decidir con el
usuario si la base trae presets de **solo sonido** de más autos de MW (opción `make_all.py <auto> --solo-sonido`, sin
modelo; no hacerla sin que el usuario lo decida).

## Estado
- [x] make_addon_data por auto (+ `--addon/--folder`, `--prefab`, `--base`, manifiesto común `mw_base_files.prefab`).
  Probado: BMW (sin diferencias, ver abajo), `--addon` con una carpeta de prueba (datos + prefab con GUIDs nuevos, 0
  archivos de la base). Prefab de un auto nuevo = copia del BMW (probado el código; no hay otro auto convertido aún).
  **No probado:** que el editor abra `mw_base_files.prefab` y que la publicación en seco lea los dos manifiestos
  (los dos `.cs` se editaron pero no se corrieron: hay que hacerlo con `Publicar = false`).
- [x] GINSU en `mw_addon/engine/<engineaudio>/` (`tvr_cerb` para el BMW); las rutas van en `sound_<auto>.json`.
- [x] make_all (`--list` = 39 autos; `<auto>` toda la cadena; `--solo-sonido` no hecho a propósito).
- [x] BMW regenerado: único cambio real, `Class`/`DestructorAddr` en el módulo FX_Scrape (el archivo viejo era anterior
  a `aems_sim.py`) y las rutas GINSU. Segunda corrida: Assets idénticos.
- Pendiente: probar en Play que el BMW suena igual (rutas GINSU nuevas) y abrir el prefab del BMW sin avisos; tamaño por
  auto en BITACORA ("Herramientas por auto").
