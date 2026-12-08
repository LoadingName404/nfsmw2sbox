---
modelo: sonnet
esfuerzo: high
depende: [05]
toca: [tools/make_car_model.py, tools/make_mwm_json.py, tools/make_addon_data.py, tools/make_car_project.py]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tuneo 06: exportar las piezas de cada auto

Lee `tareas/tuneo/README.md` y en `BITACORA.md` "Tuneo: investigación" (01) y el formato de piezas de la 05.

## Objetivo
Que cada auto de MW traiga en **su proyecto** (`nfsmw_<auto>/`) los modelos de sus piezas de tuneo, en el formato de
la 05. La base no crece.

## Qué hacer
1. Exportar desde `CARS/<AUTO>/GEOMETRY.BIN` (y las carpetas compartidas que haya encontrado la 01) los kits y piezas
   de cada ranura, con sus texturas y materiales, a las rutas del auto (`mw/cars/<auto>/...`).
2. Piezas compartidas (existen, ver BITACORA "Tuneo: investigación" punto 4): alerones universales en `CARS/SPOILER*`
   (≈ 3,4 MB por familia), tomas de techo en `CARS/ROOF` (≈ 1,9 MB) y llantas de marca en `CARS/WHEELS` (≈ 23 MB +
   4,6 MB de textura). En total ≈ 40 MB.
   - Decidir con el usuario si van en un addon aparte de piezas o si se copian a cada auto (todas o una selección).
     **No** van a la base.
   - Los 6 autos de bonificación no tienen piezas propias.
3. `make_car_project.py` mueve todo lo nuevo al proyecto del auto (revisar que la lista de archivos del auto lo
   incluya) y llena su manifiesto.
4. Medir cuánto crece cada auto y avisar al usuario antes de exportar todo. Hoy cada auto publicado pesa ~4 MB; la
   01 estimó +2–4 MB por auto con kits y capós solo en LOD A.
5. Probar 2–3 autos distintos en Play: cada ranura cambia la pieza y se ve bien.

## Estado
Detalle en `BITACORA.md`, "Tuneo 06: piezas por auto". Herramienta: `tools/make_car_parts.py` (la usa `make_car_model.py`, o sea `make_all.py`).
- [x] Exportación de piezas propias por ranura (kits `Body`, `Hood`; alerón de serie): hecha y probada en 911 Turbo, 997S y A3 (2026-12-08).
      El resto de los autos se regenera con `python -I tools/make_car_project.py <auto> --regen` (≈ 50 s cada uno) cuando el usuario lo apruebe.
- [x] Piezas compartidas (alerones universales, techo, llantas): decidido con el usuario que **cada auto lleva su copia**; hechas (2026-12-08). Llantas: 41 diseños en 18" (`WHEEL_SIZES`); el BMW de la base no lleva.
- [x] Los 37 autos regenerados (`make_car_project.py --all --regen`): ≈ 16–17 MB de mallas por auto, ≈ 531 MB en total.
- [x] Tamaño medido y avisado: +2,3 a +3,5 MB por auto, ≈ 86 MB entre los 32 autos con piezas (la 01 estimaba +2–4 MB).
- [~] Probado en Play: solo el 911 Turbo con todo (alerones, techos, llantas, kits, capós; capturas). Antes 911, 997S y A3 con kits y capós (cada kit y capó cambia, escapes, ruedas y aero bien; capturas del 911). Faltan los kits uno por uno a ojo y el menú de C real.
