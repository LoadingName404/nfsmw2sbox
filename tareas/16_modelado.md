# Tarea 16: errores del modelo del auto

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx", "Datos del addon" y "Operar el editor") y `BITACORA.md`.

## Objetivo
Arreglar los errores visibles del modelo del BMW M3 GTR en el addon. Los reportó el usuario al manejarlo en el juego:

1. **Conductor:** el modelo trae el conductor original de MW. Sacarlo, para que se vea el personaje (PJ) del
   jugador de s&box sentado en el auto.
2. **Ruedas transparentes:** la parte de la rueda donde deberían verse las marcas del neumático (el costado) es
   transparente.
3. **Luces de freno medio transparentes:** al frenar se cambia al material de luz encendida y queda medio
   transparente.
4. **Reversa:** al poner reversa sale un error y no se pone el modelo/material de reversa.
5. **Debajo del auto:** no hay nada, es todo transparente.

## Contexto (lo que se sabe)
- El modelo sale de `tools/make_car_model.py` (lee el `.BIN`/texturas del juego con `tpk.py`, escribe `.mwm`,
  `.vmat` y `.png` en `nfsmw_handling/nfsmw_handling/Assets/mw/cars/bmwm3gtre46/`). Para el addon:
  `tools/sync_addon.py` → `tools/make_mwm_json.py` (malla a `mw_addon/bmwm3gtre46.mwm.json`) →
  `tools/make_addon_data.py`. Lo dibuja `Assets/code/MWCarModel.csx` (partes `body`, `brakelights`, ruedas y
  frenos; `UpdateWheels`, luz de freno por `MaterialOverride`).
- **Causa probable de 2, 3 y 5 (verificar):** en `make_car_model.py` toda textura con alfa (`DXT3`, `DXT5`, `ARGB`,
  `P8`) que no esté en `TRANSLUCENT` recibe `F_ALPHA_TEST 1` con `TextureTranslucency` = la misma textura y umbral
  0,5. `tire_back.vmat`, `brakelight_on.vmat` y `carbottom.vmat` salen así. En MW el alfa de esas texturas
  probablemente no es "cobertura" (o el juego las dibuja con otro modo de mezcla/umbral), así que s&box recorta
  píxeles que en el juego se ven. Revisar:
  - Qué valores de alfa tienen esas `.png` (¿todo < 128? ¿alfa de PS2, 0x80 = opaco?).
  - Cómo decide el juego el modo de cada material: `eLightMaterial`/flags del `TextureInfo` en el `.BIN`
    (`AlphaUsageType`, `AlphaBlendType` en `nfsmw-main` → `Ecstasy`/`TextureInfo`). Usar esos flags en vez de
    "tiene alfa".
  - Debajo del auto: puede ser además una cara con la normal hacia adentro (culling) o una parte que no se agrega
    (`body_parts` en `make_car_model.py`: revisar qué `solids` del auto no entran).
- **Conductor:** `KIT00_DRIVER` está en `body_parts` (`make_car_model.py`), con el material `driver_player.vmat`.
  Sacarlo de la malla o, mejor, dejarlo como parte aparte (`driver`) y que `MWCarModel` la oculte, por si un día se
  quiere usar. El PJ de s&box lo dibuja Sandbox sentado en el `BaseChair`. Hoy `MWSandboxCar.LockLook` fuerza
  primera persona y Sandbox oculta el cuerpo del conductor local: habrá que revisar con la tarea 07 qué ve quien
  maneja y qué ven los demás. Ajustar `Seat` (hoy -14,15,-30, estimado a ojo) para que el PJ quede en el asiento y no
  atraviese el techo ni el piso.
- **Reversa:** el `.csx` no tiene nada de reversa (ni partes ni material). Reproducir: aparecer el auto, sentarse,
  poner reversa y leer la consola (`read_console '{"minimumLevel":"Warn"}'`) para ver el error exacto. Puede venir
  de otro componente (HUD, sonido) y no del modelo. En el juego las luces de reversa están en el `.BIN` (buscar
  `REVERSE` en los `solids`/texturas del auto y en `CarRenderConn`/`CarPartDatabase` del decomp).
- La tarea 11 (luces, faros) toca lo mismo: coordinar si corre a la vez. La tarea 10 (pintura) también usa
  `MWCarModel.csx`.

## Pasos
1. Reproducir cada error en Play y sacar capturas (`camera_screenshot`) desde abajo, de costado y de atrás frenando.
2. Leer el alfa de `tire_back.png`, `carbottom.png` y `brakelight_on.png` y los flags del `TextureInfo` del juego;
   corregir la elección de modo (opaco / alpha test / translúcido) en `make_car_model.py` a partir de esos flags.
3. Revisar caras/partes faltantes debajo del auto.
4. Conductor: parte aparte y oculta; ajustar el asiento para el PJ de s&box.
5. Reversa: encontrar el error en consola y arreglarlo; si el juego tiene luces de reversa, portarlas como las de
   freno (dato desde la herramienta, no a mano).
6. Regenerar: `make_car_model.py` → `sync_addon.py` → `make_mwm_json.py` → `make_addon_data.py`; probar en Play.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`:
- Render del auto: `CarRenderConn::*`, `CarRenderInfo::*` (luces de freno/reversa, partes ocultas), `eModel`,
  `eSolid`.
- Modo de los materiales: lo que lea `TextureInfo` (`AlphaUsageType`, `AlphaBlendType`, `ApplyAlphaSorting`) al
  preparar el render (`eViewPlatInterface::Render`, `elSetupLights`/`ePoly`).

## Archivos
`tools/make_car_model.py` (modos de material, partes), `Assets/code/MWCarModel.csx` (ocultar conductor, luces),
prefab (`Seat`). Cambios pequeños y anotados en `MWCarModel.csx` (tareas 10 y 11 también lo tocan).

## Qué debe probar el usuario
En el juego: mirar el auto de costado (costado de las ruedas con sus letras), desde abajo, de atrás frenando y en
reversa; subirse y ver que su PJ queda bien sentado sin el conductor de MW.

## Estado
- [ ] Conductor de MW fuera; PJ de s&box bien sentado
- [ ] Costado de las ruedas visible
- [ ] Luces de freno opacas
- [ ] Reversa sin error (y luces de reversa si el juego las tiene)
- [ ] Parte de abajo del auto visible
