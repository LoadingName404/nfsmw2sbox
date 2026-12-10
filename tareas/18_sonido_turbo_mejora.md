---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [tools/make_sound.py, Assets/code/MWCarSound.csx, Assets/code/MWCarSfx.csx (MWCarSfxTurbo), Assets/code/MWCarTuning.csx (solo leer)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tarea 18: sonido del turbo según la mejora de inducción

## Problema (lo vio el usuario, 2026-12-09)
Al subir la mejora de inducción (turbo) con C, la física cambia pero **no se escucha el turbo**. Ejemplo del usuario:
el Ford Mustang GT en MW trae supercargador con su propio sonido, pero en los datos del juego sigue siendo la
estadística de turbo (y su banco de sonido).

## Causa (confirmada en el código, 2026-12-09)
- `tools/make_sound.py` (línea ~136) elige el sonido del turbo **al generar los datos**, con el auto de serie:
  `pick_upgrade(pv["TurboSND"], 4 - induction_upgrades)`. Si el de serie no tiene turbo (M3 GTR: `turbosfx/default`),
  queda sin banco.
- `MWCarSfxTurbo` (en `MWCarSfx.csx`) se crea una vez en `MWCarSound` y se desactiva si no hay banco
  (`_enabled = _d.Bank != null && ...`). Al cambiar `MWCarTuning.InductionLevel` nada lo rehace.
- En MW, `TurboSND` tiene un sonido por nivel de mejora (de ahí `pick_upgrade`); ver cómo el juego lo cambia al
  instalar la pieza (decomp / Ghidra: `CARSFX_Turbo::InitSFX`, `pvehicle.TurboSND`).

## Qué hacer
1. Confirmar en el decomp/Ghidra cómo MW elige `TurboSND` según el nivel de inducción (y el caso del Mustang).
2. `make_sound.py`: escribir el turbo de **cada** nivel (0..máx) en el dato de sonido del auto (o lo mínimo para
   elegirlo en ejecución), con sus bancos WAV.
3. `MWCarSound`: al cambiar el nivel (la propiedad de `MWCarTuning`, por `SpecVersion` o similar) rehacer
   `MWCarSfxTurbo` con el turbo de ese nivel (en todos los clientes: el sonido es local).
4. Probar en Play: M3 GTR (de serie sin turbo → con turbo al subir la mejora) y Mustang (supercargador); `smoke_test.py`.
5. Regenerar el BMW y avisar al usuario que los autos aparte necesitan `make_car_project.py --all --regen` (o hacerlo,
   coordinando con la tarea 15 que también regenera).

## Estado
- [x] Cómo lo hace MW (decomp): `EAXCar::EAXCar` elige `TurboSND` con `4 - induction_upgrades + nivel instalado` (`pick_upgrade`). Mustang GT: `induction_upgrades` 2 → nivel 0 `default` (sin turbo), 1 `superchrg_must`, 2 `superchrg_mbz`. M3 GTR / 911gt2: solo `default`. `CARSFX_Turbo::InitSFX` se desactiva con `default`.
- [x] Datos por nivel: `make_sound.py` escribe `TurboLevels` (índice = nivel de inducción, `{}` = sin turbo, con sus WAV); `Turbo` sigue siendo el nivel 0. `make_engine_loops.py` convierte los bancos de cada nivel. BMW regenerado.
- [x] Cambio en ejecución: `MWCarSound.CheckTurboLevel()` (cada cuadro, todos los clientes, también autos de IA/remotos) rehace `MWCarSfxTurbo` al cambiar `MWCarTuning.InductionLevel`; `MWCarSfxTurbo.Dispose()` suelta sus voces. Compila y carga en el editor.
- [ ] Probado en Play: **no**. El M3 GTR no tiene mejora de inducción (solo nitro; el host baja el nivel a 0), así que solo sirve el Mustang (`nfsmw_mustanggt`), que necesita `python -I tools/make_car_project.py mustanggt --regen` (y los demás autos aparte con turbo: `--all --regen`; coordinar con la tarea 15). Pendiente de que el usuario pruebe: Mustang, C → Turbo 1 y 2.
