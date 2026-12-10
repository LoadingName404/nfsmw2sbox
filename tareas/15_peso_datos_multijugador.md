---
modelo: opus
esfuerzo: high
depende: []
toca: [tools/make_addon_data.py, tools/make_mwm_json.py, tools/make_car_model.py, tools/make_car_parts.py, tools/make_vinyls.py, tools/make_car_project.py, Assets/code/MWCarModel.csx, Assets/code/MWCarVinyl.csx, Assets/code/MWData.csx]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tarea 15: peso de los datos y carga en multijugador (urgente)

## Problema (lo vio el usuario, 2026-12-09)
Con la base + los 35 autos instalados, un amigo que entra a la partida se queda en **68 %** de la pantalla de carga y no
avanza (pasa igual al entrar a la partida de otro con los 36 addons). La carga propia de la partida tarda ~90 s
(`game.load ... 90982ms`, `scripts=9830`, `resources=44971` en `logs/sbox.log` de la instalación).

## Lo que ya se sabe (2026-12-09)
- Los datos de cada auto viajan como `.csx` que son solo un comentario con JSON (`make_addon_data.py`, ver
  `00_COMUN.md` "Datos"), porque los `.json` no son assets. s&box/Breen los trata como **scripts**: todos van a un solo
  `Game.Scripting` y cada cliente los descarga y procesa.
- Con las piezas de tuneo (tuneo 05/06) la malla de cada auto (`mw_addon/cars/<auto>/mwmesh.csx`) pasó de ~1,3 MB a
  **~14 MB** (cada kit de carrocería es la carrocería entera). En total, los `mwmesh.csx` de los 38 autos pasaron de
  **49 MB** (commit `d0e41b0e`) a **536 MB**; más `vinyls.csx` 63 MB y el resto ~10 MB: **~609 MB de `.csx`**.
- Sospecha principal del 68 %: descarga y procesado de esos "scripts" (no comprobado). La sospecha alcanza también a
  parte de las caídas de FPS (strings de 14 MB, `Json.Deserialize` de mallas enormes: ver tarea 16).

## Objetivo
Que entrar a una partida con todos los autos sea rápido y no se trabe, sin perder piezas ni vinilos.

## Qué hacer
1. **Reproducir y medir:** dos instancias de s&box (o con el usuario y un amigo) con la base + varios autos; anotar en
   qué etapa queda el 68 % (log del cliente: `logs/sbox.log`) y cuánto pesa lo que descarga. Medir también la carga del
   host por etapas (`game.load ... [fetch, install, scripts, resources, ...]`) antes y después.
2. **Investigar en el motor** (`C:\Users\wilia\proyectos\sbox-public`, actualizar con `git fetch`): cómo se descargan y
   compilan los `.csx` de cada paquete ("Add cll compile caching" de la 26.12.08), si hay límites de tamaño o tiempo
   en la carga del cliente, y qué tipos de archivo viajan como asset comprimido.
3. **Elegir el formato** y justificarlo en BITACORA. Opciones a evaluar:
   - mallas como **modelos compilados** (`.vmdl` generado por herramienta, uno por pieza/kit), cargados con
     `Model.Load`: el motor los comprime, cachea y solo baja lo que usa el prefab (ojo: ver cómo se publican, que hoy
     solo viajan las dependencias del prefab y lo que lista `MWAddonFiles`);
   - mallas en binario dentro de una **textura** u otro asset que se lea en `.csx` (sin `BinaryReader`: ver
     `00_COMUN.md`, `Texture.GetPixels` sí anda);
   - JSON más compacto (cuantizar posiciones/UV, índices delta, sin LOD que no se usen, sin piezas duplicadas entre
     kits) si lo anterior no se puede.
   Lo mismo para los vinilos (hoy PNG en base64 dentro de un `.csx`: pasarlos a texturas `.png` normales).
4. **Implementar** en las herramientas (datos fuera del código, regla 3) y en `MWCarModel`/`MWCarVinyl`; la base y los
   autos con modelo propio (`MWPrefabModel`) no se rompen. Probar que la tarea 20 (sombras) no empeore: si las mallas
   pasan a `.vmdl`, comprobar si de paso se arreglan las sombras.
5. **Regenerar** los 38 autos (`make_car_project.py --all --regen`, `make_all.py bmwm3gtre46`), medir tamaños y la
   carga de nuevo, y correr `python -I tools/sbox/smoke_test.py`.
6. Prueba en seco de la publicación (`publish_cars.py --all`; avisar al usuario: ~2 h) y darle los comandos. **No
   publicar.**

## Verificación
Un cliente entra a la partida del host con la base + todos los autos sin trabarse (el usuario con un amigo). Tamaños
antes/después en BITACORA.

## Estado
- [x] Reproducido y medido (2026-12-09): causa leída en el código del motor y en el log del cliente ("Chunk total 1899 exceeds
  1024 limit" en la tabla "Scripts"); no se repitió con 2 clientes (hace falta publicar).
- [x] Formato elegido (BITACORA, "Peso de los datos en multijugador"): malla en `mwmesh.png` cuantizada + índice en `.csx`;
  vinilos en PNG sueltos. `.csx` de los 38 autos: 609 → 16,6 MB.
- [x] Herramientas y código (`make_mwm_json.py`, `make_vinyls.py`, `make_addon_data.py`, `make_car_project.py`,
  `MWCarModel`, `MWCarVinyl`; los autos viejos publicados se siguen leyendo).
- [x] Autos regenerados y medidos (BMW + 37 aparte; prueba en seco de la publicación de la base hecha).
- [ ] Probado con 2 jugadores: falta que el usuario republique base + autos y entre un amigo.
