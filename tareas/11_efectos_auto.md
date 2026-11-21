# Tarea 11: efectos del auto (luces y llamas)

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

## Objetivo
1. **Faros y luces traseras** encendidos: texturas `_ON` y luces reales (`SpotLight`/`PointLight`) donde las pone el
   juego, con su color e intensidad.
2. **Llamas del escape** con nitro y/o al cambiar de marcha, si MW las tiene para este auto (verificarlo primero).
3. Luz de reversa, si existe.

## Contexto
- Hoy: `MWCarModel.cs` ya cambia la textura de las luces de freno al frenar (`MaterialOverride`).
- Juego: `World/VehicleFX.cpp`, `World/CarRender.cpp`, `World/CarInfo.cpp`, `World/CarPartNames.cpp` (nombres y
  posiciones de piezas/luces), `World/VehiclePartDamage.cpp`. Buscar "headlight", "taillight", "exhaust", "flame"
  y "nos" en `World/` y en `Physics/Behaviors/Effects.cpp`. Las posiciones pueden estar en `ecar` (exportado en
  parte por `make_car_model.py`) o en la geometría del modelo.
- Partículas: reusar `tools/make_fx.py` + `MWParticles.cs`.

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- Luces: `PointLight`/`SpotLight` deberían poder crearse desde `.csx` (verificar). El cambio de textura de las luces de
  freno ya está en `MWCarModel.csx` (`MaterialOverride`).
- Llamas: `MWParticles.csx` + datos de `make_fx.py` (JSON empaquetado con `make_addon_data.py`).
- Todo lo que el código carga por ruta (materiales, texturas, sonidos) hay que pasarlo por `make_addon_data.py` / el
  script de publicación.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `CarRenderInfo::RenderTextureHeadlights` y el resto de `CarRenderInfo::*` (cómo y cuándo se encienden las luces).
  No hay funciones con `Exhaust`/`Flame` en el nombre: si existen llamas, buscar en `CarRenderInfo`, `VehicleFX`
  y `CarRenderConn` las referencias a emisores.

## Archivos
Nuevos `MWCarLights.cs` / `MWExhaustFx.cs`; `make_car_model.py` si hay que exportar posiciones (la tarea 10 también
toca el modelo: cambios pequeños y anotados).

## Estado
- [ ] Faros
- [ ] Traseras / freno / reversa
- [ ] Llamas (o confirmado que no existen)
