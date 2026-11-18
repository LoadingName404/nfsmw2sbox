# Tarea 11: efectos del auto (luces y llamas)

Lee primero `tareas/00_COMUN.md` y `BITACORA.md`.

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

## Archivos
Nuevos `MWCarLights.cs` / `MWExhaustFx.cs`; `make_car_model.py` si hay que exportar posiciones (la tarea 10 también
toca el modelo: cambios pequeños y anotados).

## Estado
- [ ] Faros
- [ ] Traseras / freno / reversa
- [ ] Llamas (o confirmado que no existen)
