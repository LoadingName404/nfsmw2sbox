---
modelo: sonnet
esfuerzo: high
depende: []
toca: [tools/make_mwm_json.py, tools/make_car_model.py, tools/make_car_parts.py, Assets/code/MWCarModel.csx (solo si es del lado del código)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 07: Audi TT con el capó (y piezas de tuneo) invisibles

## Problema (lo vio el usuario, 2026-12-19)
El Audi TT (`nfsmw_tt`) se ve sin capó, y a varias piezas de tuneo les pasa lo mismo. Pero la malla **está**: con el
contorno de selección del editor se ven los bordes del capó, y al cambiar entre capós de tuneo el contorno cambia. Es
decir, la pieza se dibuja transparente o no se dibuja, pero existe.

## Lo que se sabe (revisado, sin probar en Play)
- Los materiales del TT que salen translúcidos o con recorte (`F_TRANSLUCENT` / `F_ALPHA_TEST`) son los esperables
  (vidrios, faros, calcomanías, parrilla, rotor): **ningún material del capó** está en esa lista. Así que no parece la
  máscara de alfa.
- Las piezas del capó sí están en los datos (`mw_addon/cars/tt/parts.csx`: `TT_KIT00_HOOD_A`, `TT_STYLE02_HOOD_A`…,
  `STYLE02_HOOD`…).

## Sospechas, en orden
1. **Caras al revés:** triángulos con el orden invertido (o normales hacia adentro) y el motor descarta las caras de
   atrás; desde afuera se ve a través. Mirar el capó desde abajo/adentro en Play: si se ve, es esto. Puede venir de
   un sólido reflejado (`solid_groups( mirror=True )`) o de un sólido del juego con otra convención.
2. **Material equivocado:** el grupo cae en un `.vmat` vacío o en el de calcomanía (`decal_empty`, translúcido), por un
   alias de textura (`aliases`, `REPLACETEX_*` del tuneo 05) que en el TT apunta mal.
3. **Vértices o UV dañados** en la cuantización de la malla (`mwmesh.png`, tarea 15) solo para esos sólidos.

## Qué hacer
1. Reproducir en Play (copiar el TT como hace `tools/sbox/shot_brakes.py` o abrir su proyecto) y ver el capó desde
   varios ángulos; leer qué material tiene cada `ModelRenderer` del capó.
2. Encontrar la causa y arreglarla en la herramienta (vale para todos los autos), no a mano en el TT.
3. Revisar si otros autos tienen piezas invisibles (un recorrido automático: piezas cuyo material o cuyas normales
   tengan lo mismo que el capó del TT).
4. Regenerar el TT (`python -I tools/make_car_project.py tt --regen`) y los afectados; capturas antes/después.

## Estado
- [x] Anotado (2026-12-19); descartados los materiales translúcidos
- [ ] Reproducido
- [ ] Causa encontrada
- [ ] Arreglado en la herramienta y regenerado
- [ ] Probado por el usuario
