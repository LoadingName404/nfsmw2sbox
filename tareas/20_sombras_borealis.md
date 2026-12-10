---
modelo: sonnet
esfuerzo: high
depende: []
toca: [Assets/code/MWCarModel.csx (armado de mallas), tools/make_mwm_json.py, tools/make_car_model.py]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tarea 20: adaptar los autos a las sombras de Borealis

## Problema (lo vio el usuario, 2026-12-09)
Desde la update de s&box 26.12.08 la sombra de nuestros autos se dibuja rara: parece que solo aparece donde se cruzan
dos sombras. **El buggy de s&box no tiene ningún problema**, así que hay que adaptar nuestros modelos al renderizador
nuevo (no esperar un arreglo de Facepunch).

## Pistas
- El 2026-12-08 Facepunch cambió el filtrado de sombras del sol (`sbox-public`, commit `8fb33fc2`: "...skipping sun
  shadow filtering on opaque pixels facing away from the sun"). Si nuestras caras o normales apuntan al revés, el motor
  las trata como "de espaldas al sol".
- El buggy es un `.vmdl` compilado; nuestros autos se arman **en ejecución** con `Model.Builder` (`MWCarModel`, ~línea
  540-600): normales del JSON, tangente inventada (`Cross( nrm, Up )`), sin bitangente/signo. La conversión de ejes MW →
  s&box (`MWSpace`, cambio de mano) puede invertir el orden de los triángulos.
- Anotado en `MWCarModel`: `Model.Bounds` de un `Model.Builder` da ±`float.MaxValue`. Unos límites infinitos pueden
  romper el recorte de sombras / cascadas del renderizador nuevo.
- Si la tarea 15 pasa las mallas a `.vmdl`, esto puede arreglarse solo: coordinar (ver qué decidió la 15 antes de
  empezar).

## Qué hacer
1. Reproducir en Play con capturas (sol de costado): el BMW junto al buggy y junto a una prop; probar también un auto
   con modelo propio (`MWPrefabModel`, tarea 06 vieja) para ver si pasa solo con las mallas de `Model.Builder`.
2. Probar por partes, una cosa a la vez: dar límites reales al modelo (`Model.Builder` con bounds, si existe la API, o
   la caja de cada malla que ya guarda `_meshBounds`), orden de los triángulos, normales, tangentes con signo, que la
   malla proyecte sombra (`ModelRenderer.RenderType`/`CastShadows`).
3. Arreglar en el armado (`MWCarModel`) o en la herramienta (`make_mwm_json.py`), sin cambiar cómo se ve el auto con
   luz. Correr `python -I tools/sbox/smoke_test.py`.
4. Anotar la causa en BITACORA y, si fue una regla del motor, en `00_COMUN.md`.

## Estado
- [ ] Reproducido (BMW vs buggy vs auto Prefab)
- [ ] Causa encontrada
- [ ] Arreglado y probado
