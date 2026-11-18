# Tarea 10: pintura y vinilos

Lee primero `tareas/00_COMUN.md` y `BITACORA.md` (fila de `make_car_model.py`).

## Objetivo
Que la carrocería se vea como en MW: pintura con su brillo y reflejos, y el vinilo del auto de la historia.

## Contexto
- Hoy: `<AUTO>_SKIN1` (pintura que el juego genera en tiempo de ejecución) → `paint.vmat` con color liso.
- Archivos: `CARS/BMWM3GTRE46/VINYLS.BIN` y `PREVINYL.BIN`; leerlos con `tools/bchunk.py` + `tools/tpk.py`.
- Juego: `World/CarRender.cpp` (cómo compone la pintura y el vinilo; buscar `SKIN1`, `vinyl`), `World/CarInfo.cpp`,
  `Ecstasy/` (materiales/shaders), `Frontend/MenuScreens/Safehouse/customize/CustomizeManager.cpp` (colores y
  capas del vinilo). El vinilo de la historia (BMW plateado y azul) sale de la configuración de ese auto.
- Shader: los `.vmat` actuales usan `complex.vfx`. La pintura puede necesitar metalness/clearcoat o un shader
  propio. Ver la skill del motor.

## Archivos
`tools/make_car_model.py` o una herramienta nueva `make_paint.py`, el material de pintura del auto, y
`MWCarModel.cs` solo si hace falta (la tarea 11 también toca ese archivo: cambios pequeños y anotados).

## Estado
- [ ] Composición de la pintura entendida
- [ ] Vinilo exportado
- [ ] Material de pintura
