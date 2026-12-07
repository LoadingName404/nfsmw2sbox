---
modelo: sonnet
esfuerzo: high
depende: [01, 02]
toca: [Assets/code/MWCarPaint.csx (nuevo, o lo que decida la 01), Assets/code/MWCarModel.csx, prefab del BMW]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tuneo 03: pintura editable con C

Lee `tareas/tuneo/README.md` y en `BITACORA.md` "Tuneo: investigación" (de la 01).

## Objetivo
Con el auto seleccionado con C, el jugador cambia el **color** y el **tipo de pintura** (los tipos de MW que encontró
la 01) y todos los jugadores lo ven.

## Qué hacer
1. Componente de la base (en `Assets/code/`, prefijo `MW`) con las propiedades que muestra el menú de C según la 01:
   color y tipo de pintura (lista con los tipos de MW). Valor inicial = el color de serie (02).
2. Aplicar el cambio al material de la carrocería en vivo (copia del material, no el `.vmat` compartido), con los
   parámetros que la 01 asoció a cada tipo. Lo que no se pueda imitar con el material de s&box va `APROXIMACIÓN:`.
3. Red según la 01: quien edite, el valor llega a todos y a quien se una después (`[Sync]` en el objeto de red; la
   carrocería es un objeto local de cada cliente: cada uno aplica el valor sincronizado).
4. Que funcione también con autos `Prefab` (su material de carrocería) y que no rompa los autos sin el componente.
5. Agregar el componente al prefab del BMW y a la plantilla de los autos (`make_addon_data.py` /
   `make_car_project.py`), y correr `make_addon_data.py`.

## Qué prueba el usuario
Seleccionar el auto con C, cambiar color y tipo, verlo desde otro jugador y desde alguien que entra después. Comparar el
aspecto de cada tipo con MW.

## Estado
- [ ] Componente y propiedades en el menú de C
- [ ] Material en vivo por tipo
- [ ] Red (probado con `DebugAsProxy` en el editor)
- [ ] En el prefab del BMW y en la plantilla de los autos
