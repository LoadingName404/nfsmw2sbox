---
modelo: sonnet
esfuerzo: low
depende: [02, 03, 04, 05, 06]
toca: [nfsmw_handling_addon/nfsmw_*/, tools/sbox/publish_workshop.cs (notas)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **low**. Si tu modelo no es Sonnet, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tuneo 08: regenerar y dejar listo para publicar

Lee `tareas/tuneo/README.md`.

## Qué hacer
1. Regenerar los 37 autos aparte (`python -I tools/make_car_project.py --all --regen`) y el BMW de la base
   (`python -I tools/make_all.py bmwm3gtre46`). Revisar `tools/logs/` y arreglar o anotar los que fallen.
2. Prueba en seco de la publicación: `python -I tools/sbox/publish_cars.py --all` (abre y cierra un editor por auto,
   ~3 min cada uno; avisar al usuario antes porque ocupa la PC). Y la de la base (`publish_workshop.cs` con
   `Publicar = false`: **revisar el valor antes**, el usuario lo deja en `true`).
3. Escribir las notas de parche de la base en `publish_workshop.cs` (`Cambios`) y pasarle al usuario las de los autos
   para `--cambios "..."`.
4. **No publicar.** Darle al usuario los comandos: primero la base, después
   `python -I tools/sbox/publish_cars.py --all --publicar --cambios "..."`.

## Estado
- [x] Autos regenerados (2026-12-08: 37 autos + BMW de la base, sin fallos; el único log con error, `make_all_rx8speedt.log`, es del 6-dic y ese auto no está en la lista)
- [ ] Pruebas en seco (pendiente: `publish_cars.py --all`, ocupa la PC ~2 h; `publish_workshop.cs` ya quedó con `Publicar = false`)
- [~] Notas de parche: las de la base ya están en `publish_workshop.cs` (`Cambios`); faltan las de los autos para `--cambios`
