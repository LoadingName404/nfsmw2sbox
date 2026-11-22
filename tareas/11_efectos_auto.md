# Tarea 11: efectos del auto (luces, llamas, rastro del nitro)

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

**Método: portar 1:1.** Lo que sigue describe lo que el usuario ve en MW, solo para saber qué buscar. No se recrea
"a ojo": se encuentra la función del juego que lo hace (decomp o Ghidra), se traduce con sus mismos datos
(atributos, texturas, posiciones del modelo) y lo que no se pueda portar se marca `APROXIMACIÓN:`.

## Objetivo (lo que hace MW)
1. **Faros siempre encendidos.** Aunque el juego es de día, los faros delanteros están encendidos. No se ve en la
   textura del modelo, sino como un **efecto de destello (flare)** sobre el faro, igual que las luces traseras.
   Portar los flares de luces del auto: faros, traseras, freno y reversa.
2. **Fuego del escape con nitro.** El BMW M3 GTR tira llamas al usar nitro, **solo por el lado derecho** (en el auto
   real son ambos lados; se hace igual que MW, con las posiciones de escape que tenga el modelo de MW).
3. **Fuego al cambiar de marcha** (a veces, no siempre: portar la condición/probabilidad exacta).
4. **Rastro de las luces traseras con nitro:** los flares de las traseras dejan una estela, como si fueras tan rápido
   que la luz deja rastro.

## Dónde está en el juego
- **Flares de luces:** `World/CarRender.cpp`:
  - `CarRenderInfo::CreateCarLightFlares` (≈ 2190): crea un `eLightFlare` por cada posición de luz del modelo
    (`LIGHT_LHEAD`, `LIGHT_RBRAKE`, … tabla en `World/VehicleFX.cpp`; normales en `CarLightFlareNormals`).
  - `CarRenderInfo::RenderFlaresOnCar` (≈ 2440): qué luces se dibujan, con qué intensidad y tamaño
    (`HeadlightBaseIntensity`, `ForceHeadlightsOn`, freno, reversa), y llama a `eRenderLightFlare`.
  - `CarRenderInfo::RenderTextureHeadlights` (≈ 2330): el haz de los faros en el suelo (`2PLAYERHEADLIGHT1`).
  - Motor del flare: `eRenderLightFlare`, `UpdateLightFlareParameters`, `eInitLightFlarePool` (textura, tamaño y
    desvanecido por ángulo/distancia).
- **Rastro con nitro:** `World/VehicleRenderConn.cpp` (≈ 470-520): si `NOSstate != 0` y la velocidad > 0,2 guarda las
  últimas 3 matrices/posiciones (`LastFewMatrices`, `LastFewPositions`) y dibuja flares intermedios (`FlareDiv`).
  `NOSstate` lo llena `CarRenderConn.cpp:1054` (`data.mNos`). `UpdateCarStreakingFlares` sale vacía en el decomp:
  mirar en Ghidra (`VehicleRenderConn::RenderFlares` 0x744E20, `CarRenderInfo::RenderFlaresOnCar` 0x742950).
- **Llamas:** efectos `CARFX_NITRO`, `CARFX_NOS_BLOWOFF`, `CARFX_EXHAUST_BLOWOFF`, `CARFX_EXHAUST_SMOKE`
  (`CarRender.cpp` ≈ 932-960) en la posición `CARFXPOS_EXHAUST` (`STRINGHASH_EXHAUST` / `LEFT_EXHAUST` /
  `RIGHT_EXHAUST`, ≈ 87 y 126). Quién los dispara y cuándo: `VehicleRenderConn::Effect::Fire` (0x744980) y
  `Effect::Update` (0x744A50) en Ghidra; buscar el disparo del blowoff en el cambio de marcha (`EngineRacer` /
  `CarRenderConn`, evento de cambio) y su probabilidad. Los emisores son `emittergroup`/`emitterdata` de
  `attributes.bin` (como el humo de ruedas: reusar `tools/make_fx.py` + `MWParticles.csx`).
- Las posiciones (luces, escapes) vienen de los marcadores del modelo del auto (`.BIN` de `CARS/BMWM3GTRE46`):
  exportarlas con `make_car_model.py` (que el BMW solo tenga escape derecho debe salir de esos datos, no a mano).

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`). `nfsmw_handling/` es referencia.
- No hay `SceneWorld`/dibujo inmediato en `.csx`: los flares se dibujan con objetos de escena (sprite/`ParticleEffect`,
  o un `ModelRenderer` con quad mirando a la cámara, aditivo). Verificar primero qué sirve y anotarlo en `00_COMUN`.
- Llamas: `MWParticles.csx` + JSON de `make_fx.py` empaquetado con `make_addon_data.py`.
- El estado de nitro y cambio: `MWVehicle.Engine` (`IsNOSEngaged`, cambio de marcha). Ojo con la red: en los
  clientes que no son el host no hay simulación (tarea 15), así que esos estados no llegan a los proxies.
- Todo lo que se carga por ruta (texturas de flares, materiales) va en las listas de `make_addon_data.py`.
- La luz de freno por textura ya está en `MWCarModel.csx` (`MaterialOverride`); la tarea 16 arregla su transparencia.

## Archivos
Nuevos `MWCarLights.csx` (flares + rastro) y `MWExhaustFx.csx` (llamas). `make_car_model.py` / `make_fx.py` para
exportar posiciones y emisores (cambios pequeños y anotados; la tarea 16 también toca `make_car_model.py`).

## Qué debe probar el usuario
Comparar con MW: faros encendidos de día (destello delantero), traseras y freno, llamas solo a la derecha con nitro,
llamas ocasionales al cambiar, y la estela de las traseras con nitro a alta velocidad.

## Estado
(2026-11-22) Hecho en el addon: `MWCarLights.csx`, `MWExhaustFx.csx`, `CarFxData.csx` (agregados al prefab); datos de
`make_fx.py` (`carfx_bmwm3gtre46.json` + texturas `flare_*.png`) y `make_car_model.py` (`Markers`). Detalle y hallazgos en
BITACORA ("Luces y efectos del auto").
- [x] Flares de faros (siempre encendidos: `PVehicle::OnTaskFX` hace `GlareOn(LIGHT_HEADLIGHTS)` cada cuadro)
- [x] Flares de traseras / freno / reversa (traseras siempre a 0,5; freno +16; reversa 1+16)
- [x] Llamas con nitro (los dos marcadores de escape del M3 están del lado derecho)
- [x] Llamas al cambiar de marcha (no es azar: CF_BLOWOFF + `mShifting` ≠ 0, solo a > 10 m/s, 0,28 s)
- [x] Rastro de las traseras con nitro (3 últimas matrices × FlareDiv 8)
- [ ] No portado: `MissShiftEffect` (nadie manda `E_MISS_SHIFT`), reflejos de flares (`FLARE_REFLECT`), haz de faros en el
  suelo (`RenderTextureHeadlights`), luces de policía.
- [ ] Falta que el usuario compare con el juego (brillo de flares, tamaño de llamas, largo de la estela) y probar con un
  cliente que no sea el host.
