---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [tools/make_car_model.py (frenos), tools/make_car_parts.py (llantas), Assets/code/MWCarModel.csx, Assets/code/MWCarParts.csx]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tarea 19: discos de freno y pinzas que sobresalen de la llanta

## Problema (lo vio el usuario, 2026-12-09)
Los discos de freno, con su pinza, suelen sobresalir de las llantas: están mal posicionados.

## Pistas (sin investigar)
- Frenos: `make_car_model.py` (`FRONT_BRAKE`, `rear_brake = solids.get(CAR+"_KIT00_REAR_BRAKE_A", front_brake)`, como
  `CarRender.cpp` ~1832) y dónde los pone `MWCarModel` (en el pivote de la rueda, con o sin giro).
- Llantas de tuneo (tuneo 05/06, ranura `Wheels`, `WheelOffset` en `parts_<auto>.json`): si cambian ancho/posición de
  la rueda, los frenos quizá no se mueven con ellas. Ver cómo lo hace MW (`CarRenderInfo`, decomp/Ghidra: posición del
  freno respecto de la llanta, escala por tamaño de llanta).
- Puede pasar también de serie (posición de origen del sólido del freno o lado izquierdo espejado).

## Qué hacer
1. Medir en Play (capturas de cerca de cada rueda; ver `tools/sbox/test_parts.cs` para la cámara extra) en 3 autos
   distintos, de serie y con 2 llantas de tuneo: ¿dónde sobresale, de serie o solo con llantas cambiadas, izquierda o
   derecha?
2. Comparar con cómo coloca MW los frenos (decomp/Ghidra) y corregir en la herramienta o en `MWCarModel`/`MWCarParts`.
3. Regenerar el BMW y probar; avisar qué autos aparte hay que regenerar.

## Estado
- [x] Medido: de serie el freno quedaba en el origen de la llanta (sin marcador), en los 4 lados; con llantas de tuneo igual (sin marcador de esa llanta). Probado numéricamente en bmwm3gtr, sin capturas de cerca.
- [x] Causa y regla de MW: marcador FRONT_BRAKE/REAR_BRAKE del modelo de la llanta × escala de ancho (ver BITACORA "Tarea 19").
- [x] Arreglado y probado en bmwm3gtr (`tools/sbox/test_brakes.cs`). Corvette regenerado y visto con capturas de cerca (`tools/sbox/shot_brakes.py corvette`: abre un editor propio de la base con el auto copiado, luz y cámara): disco y pinza detrás de los radios. El BMW de la base es `bmwm3gtre46` (BASE_CARS), no `bmwm3gtr`: también regenerado y visto (`shot_brakes.py bmw_m3_gtr`). Falta regenerar el resto de los autos.
