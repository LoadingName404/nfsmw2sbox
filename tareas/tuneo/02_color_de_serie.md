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
1. Sacar el color (y el tipo de pintura, si la 01 lo encontró) de serie de cada auto con una herramienta en `tools/`
   (nueva o dentro de `make_car_model.py`), según lo que encontró la 01. Quitar el gris fijo `B9BCC2`.
2. Dónde se guarda: en los datos del auto (que la base lea con `MWCarDefinition`) o en el material del auto, según el
   diseño de la 01. Si la 03 va a hacer la pintura editable, conviene que el color sea un dato que se aplica al
   aparecer, no algo horneado en el `.vmat`.
3. El BMW de la base también (su color de serie de MW, que no es el de la historia si el juego los distingue: anotar
   cuál se usa).
4. Regenerar un par de autos (`tools/make_car_project.py <auto> --regen`) y comparar el color con el juego.
5. Autos propios (`ModelType = Prefab`): que tengan una forma de indicar su color de serie (o que no se toque su
   material si no la indican).

## Qué compara el usuario
El color de cada auto al aparecer contra el mismo auto de serie en MW (concesionaria o carrera rápida).

## Estado
- [ ] Herramienta que saca el color de serie
- [ ] La base lo aplica al aparecer
- [ ] Probado con un par de autos (la regeneración de los 38 es la 08)
