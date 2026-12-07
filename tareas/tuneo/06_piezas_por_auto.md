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
2. Piezas que comparten varios autos (llantas o alerones de marca, si existen): decidir con el usuario si se copian a
   cada auto que las usa o van en un addon aparte de piezas; **no** a la base.
3. `make_car_project.py` mueve todo lo nuevo al proyecto del auto (revisar que la lista de archivos del auto lo
   incluya) y llena su manifiesto.
4. Medir cuánto crece cada auto y avisar al usuario antes de exportar todo (hoy ~4 MB por auto publicado).
5. Probar 2–3 autos distintos en Play: cada ranura cambia la pieza y se ve bien.

## Estado
- [ ] Exportación de piezas por ranura
- [ ] Piezas compartidas decididas con el usuario
- [ ] Tamaño medido y avisado
- [ ] Probado con 2–3 autos
