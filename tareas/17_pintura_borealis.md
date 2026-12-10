---
modelo: sonnet
esfuerzo: high
depende: []
toca: [Assets/code/MWCarPaint.csx, tools/make_car_model.py (paint.vmat), tools/carparts.py]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tarea 17: tipos de pintura con el renderizador Borealis

## Problema (lo vio el usuario, 2026-12-09)
Los tipos de pintura (menú de C, grupo "Paint") se ven cambiados: el **mate** refleja normal, el **gloss** parece
mate, el **cromo** parece mate oscuro, etc. s&box ya renderiza con **Borealis** (Vulkan): lo dicen los logs.

## Pistas
- `MWCarPaint.Metalness`/`Roughness` (valores a ojo, `APROXIMACIÓN:`) y `ApplyTo`: `g_flMetalness` y
  `g_flRoughnessScaleFactor = Roughness / BaseRoughness` con `BaseRoughness = 0.3` (rugosidad supuesta de la textura de
  `paint.vmat`).
- En el shader `complex` actual (descripción en `sbox-public`:
  `engine/Tests/Sandbox.Test.Integration/Data/MaterialDescriptions/complex.txt`): `TextureRoughness` tiene
  `processor=Inverse` (la imagen se invierte al compilar) y `g_flRoughnessScaleFactor` va de 0 a **2** (para el mate
  pasamos 3,3).
- Datos de las 202 pinturas de MW: `data/paint/paints.json` (tuneo 02, `tools/carparts.py`).

## Qué hacer
1. Leer cómo el shader `complex` de Borealis calcula rugosidad y metalicidad (archivos del shader en la instalación,
   `core/shaders/`, o en `sbox-public`) y qué hace con la textura de rugosidad de `paint.vmat`.
2. Cambiar `paint.vmat` (en la herramienta, no a mano) y/o `MWCarPaint` para controlar la rugosidad de forma directa
   (p. ej. textura de rugosidad constante conocida y un factor dentro de 0..2).
3. Recalibrar los 5 tipos (`Gloss`, `Metallic`, `Pearl`, `Chrome`, `Matte`) con capturas lado a lado en Play (mismo
   color, misma luz; `camera_screenshot`, ver `tools/sbox/test_tuning.cs`) y, si se puede, contra capturas de MW que
   pase el usuario. Seguirán siendo `APROXIMACIÓN:` (el shader de MW no es PBR).
4. Regenerar el BMW (`make_all.py bmwm3gtre46`) y avisar si los autos aparte necesitan regenerarse.

## Estado
- [x] Shader entendido (por medición en Play: el fuente de `complex` no está en `sbox-public`; el factor escala la suavidad:
  `rugosidad = 1 - textura × factor`). Detalle en BITACORA, "Tuneo 03", tarea 17.
- [x] Material y código ajustados (`paint.vmat` con textura 0,5 en `make_car_model.py`; `MWCarPaint.RoughnessFactor`). BMW
  regenerado (`make_all.py bmwm3gtre46`) y probado en Play.
- [~] 5 tipos revisados con capturas lado a lado (`tools/sbox/test_paint.cs`): se distinguen bien con la fórmula corregida; los
  valores por tipo no se tocaron. Sin capturas de MW para comparar: la metalicidad del cromo/metalizada puede necesitar ajuste.
- [ ] Probado por el usuario
- [x] Autos aparte regenerados (`make_car_project.py --all --regen`, 2026-12-09) y `MWCarPaint` lee de la ranura `Paint` qué textura trae cada auto (`VmatRoughness`; sin el dato = auto publicado antes, vmat 0,3). Falta republicar.
