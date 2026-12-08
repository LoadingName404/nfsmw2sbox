---
modelo: sonnet
esfuerzo: medium
depende: [01]
toca: [tools/make_car_model.py (o herramienta nueva), Assets/code/MWCarModel.csx, datos de cada auto]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tuneo 02: color de serie

Lee `tareas/tuneo/README.md` y en `BITACORA.md` "Tuneo: investigación" (de la 01).

## Objetivo
Cada auto aparece con el color de serie que tiene en MW. Nada escrito a mano: el color sale del juego con una
herramienta.

## Qué hacer
1. Partir de `tools/carparts.py`, el lector de la base de piezas de `GLOBAL/GLOBALB.BUN` que dejó la 01.
   - Ya tiene `stock_paint(auto)`, y `python -I tools/carparts.py` lista la pintura de serie de cada auto.
   - Falta que escriba los datos.
   - Formato en BITACORA, "Tuneo: investigación". Los atributos de las piezas se leen como int32 con signo: los hashes
     van con `& 0xFFFFFFFF`.
   - Por auto: `CarTypeInfo.DefaultBasePaint` (+0xCC) → pieza de pintura → `RED`/`GREEN`/`BLUE`, `BRAND_NAME`
     (familia) y `LIGHT_MATERIAL_NAME` con sus parámetros.
   - El nombre del `CarTypeInfo` es el del auto en mayúsculas (`bmwm3gtre46` → `BMWM3GTRE46`).
   - Quitar el gris fijo `B9BCC2`.
2. Dónde se guarda: ranura nueva `paint` en los datos del auto (empaquetada por `make_addon_data.py`, leída con
   `MWCarDefinition.SlotOf`), con la pieza, el RGB, la familia y el material de luz. Además, `common/paints` con las 202
   pinturas de MW, que usará la 03. El color se aplica **al aparecer**, sobre la copia local del material de
   carrocería; no se hornea en el `.vmat`.
   - Color que se ve ≈ RGB de la pieza (sRGB 0–255) × escala del difuso del material de luz (0,5–1 según el ángulo).
     Elegir y anotar el criterio (`APROXIMACIÓN:` si no es 1:1).
3. El BMW de la base: **`GLOSS_L1_COLOR44` = RGB(143,14,21), rojo oscuro** (`REGPAINTRED`). Es el de serie de
   `RideInfo::SetStockParts`. El de la historia es el preset `M3GTRCAREERSTART` (`METAL_L1_COLOR41` y vinilo): no se
   usa aquí.
4. Regenerar un par de autos (`tools/make_car_project.py <auto> --regen`) y comparar el color con el juego.
5. Autos propios (`ModelType = Prefab`): que tengan una forma de indicar su color de serie (o que no se toque su
   material si no la indican).

## Qué compara el usuario
El color de cada auto al aparecer contra el mismo auto de serie en MW (concesionaria o carrera rápida).

## Estado
- [x] Herramienta que saca el color de serie (`tools/carparts.py <auto>`, paso de `make_all.py`)
- [x] La base lo aplica al aparecer (`MWCarModel.ReadMwm` + `MWPaint.csx`; ranura `Paint`, común `paints`)
- [~] Probado: BMW en Play sale rojo oscuro; `911turbo` solo se generaron los datos (su addon no está montado aquí; la
  regeneración de los 38 es la 08). Autos `Prefab`: no se toca su material (nota en BITACORA).
