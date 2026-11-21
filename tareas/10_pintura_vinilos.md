# Tarea 10: pintura y vinilos

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md` (fila de `make_car_model.py`).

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

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- El modelo se arma en `Assets/code/MWCarModel.csx` desde `mw_addon/bmwm3gtre46.mwm.json` (empaquetado en
  `mw_addon/data/`); los `.vmat` del auto se publican como dependencias del prefab (`MWAddonFiles.Materials`, lo
  rellena `make_addon_data.py`). Un material o textura nueva: correr `make_addon_data.py`.
- Texturas `.png` que el código cargue por ruta no se suben solas: el script de publicación sube las de
  `mw/textures/fx`; si usas otra carpeta, agrégala ahí (`tools/sbox/publish_sent_with_scripts.cs`).

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `GetVinylLayerHash`, `GetVinylLayerMaskHash`, `GetTempCarSkinTextures`, `CarLoader::LoadSkinLayers`,
  `CarLoader::LoadedSkinLayers` (cómo se arma la textura `SKIN1` con capas y máscaras), `CustomizePaint::*`.

## Archivos
`tools/make_car_model.py` o una herramienta nueva `make_paint.py`, el material de pintura del auto, y
`MWCarModel.cs` solo si hace falta (la tarea 11 también toca ese archivo: cambios pequeños y anotados).

## Estado
- [ ] Composición de la pintura entendida
- [ ] Vinilo exportado
- [ ] Material de pintura
