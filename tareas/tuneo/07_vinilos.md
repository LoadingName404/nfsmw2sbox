---
modelo: opus
esfuerzo: high
depende: [01, 03]
toca: [herramienta nueva de vinilos, componente de pintura (03)]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tuneo 07: vinilos y calcomanías (opcional)

Lee `tareas/tuneo/README.md` y lo que la 01 encontró sobre vinilos. **Hacerla solo si el usuario la pide** después
de las demás.

## Objetivo
Los vinilos de MW (y calcomanías, si aplica) elegibles con C, como en el juego.

## Qué hacer
1. Formato (ubicado por la 01):
   - `CARS/<AUTO>/VINYLS.BIN` trae ~138 vinilos y sus `_MASK`, 512×512 P8; `PREVINYL.BIN` trae 3.
   - Se componen sobre `DUMMY_SKIN` en `CompositeSkin` (`CarSkin.cpp` ~715; PC `CompositeSkin32` 0073b010), con
     `REMAP` de hasta 4 colores (`VINYL_COLOUR0_0..3`, `NUMCOLOURS`).
   - Calcomanías: 224 piezas compartidas, en las ranuras 70–75.
   - ≈ 20 MB por auto en PNG. Componer 512² en `.csx` pasa el tope de 10 M instrucciones: repartirlo en varios cuadros.
2. Decidir con el usuario cuántos vinilos y dónde viven (son compartidos entre autos: ¿addon aparte?), midiendo el
   tamaño.
3. Componer el vinilo sobre la pintura (textura dinámica o material por capas, según lo que permita `.csx`: ver
   `MWHudMulti` para texturas dinámicas).
4. Red y guardado como la pintura (03).

## Estado
- [ ] Formato entendido
- [ ] Decisión de alcance con el usuario
- [ ] Vinilo aplicado y sincronizado

> **Pedido del usuario (2026-12-07):** el BMW de la base debe aparecer por defecto con el aspecto de la historia (gris `METAL_L1_COLOR41` + vinilo azul `BMW_24`, preset `M3GTRCAREERSTART`), no con la pintura de serie. Detalle en BITACORA, "Tuneo 02", "Pendiente". Aquí toca el vinilo.

## Estado (2026-12-08, a medias: se cortó por límite de uso)

- **Vinilos: hechos y probados en Play** (`tools/make_vinyls.py`, `MWCarVinyl.csx`, `MWCarPaint.SetColorInTexture`, ranura `Vinyls`).
  El BMW aparece con el vinilo de la historia (PSRTEST, preset M3GTRCAREERSTART). La composición coincide con la fórmula del
  juego sin ninguna diferencia (0 de 786 432 canales). Falta: BITACORA y regenerar los otros autos.
- **Calcomanías: hechas en parte** (`tools/make_decals.py`, mallas `decal_*` y materiales `dummy_*` en `make_car_model.py`,
  `MWCarDecals.csx`, `MWBase64.csx`, ranura `Decals`, dato común `decals`; prueba: `tools/sbox/test_decals.cs`).
  Funcionan los datos, el Sync, el límite de rango, la copia del auto y el parabrisas.
  **Bug pendiente:** en un `ModelRenderer`, `SetMaterial( mat, índice )` **no usa el índice**: solo pone `MaterialOverride`
  (visto en el IL). Por eso en cada puerta los 8 huecos muestran la última textura que se puso.
  Arreglos posibles:
  - probar `mr.Materials.SetOverride( i, mat )` (MaterialAccessor; en .csx puede no estar);
  - o que `make_car_model` saque cada hueco como malla propia (`decal_<ubicación>[_kit]__dummy_decalN`) y usar un
    `ModelRenderer` por hueco.
  Ojo: `MWCarPaint.FindTarget` (autos Prefab) también usa `SetMaterial( mat, i )`: tiene el mismo problema.
- Pendiente además: BITACORA (sección tuneo 07; el vinilo de la historia es PSRTEST, no BMW_24; agregar las herramientas a la
  tabla y a "Regenerar"); anotar en 00_COMUN.md que `Convert` no existe, que `Bitmap.CreateFromBytes` sí funciona y lo de
  `SetMaterial`; tuneo/README; regenerar los autos.
