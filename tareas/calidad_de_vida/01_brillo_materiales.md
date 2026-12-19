---
modelo: opus
esfuerzo: medium
depende: []
toca: [tools/make_car_model.py (vmat, material), tools/make_car_parts.py (materiales de llantas y piezas), tools/carparts.py]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **medium**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 01: brillo y reflejo de los materiales del auto

## Problema (reporte de un jugador, 2026-12-18)
> "All of them seem to be missing phong or roughness shaders."

Se refiere a todos los autos: se ven mates salvo la pintura. Cromados, llantas, vidrios, faros, escapes y plásticos
brillantes no tienen brillo especular ni reflejo.

## Lo que ya está comprobado (2026-12-18)
- **Es cierto que falta.** `vmat()` en `tools/make_car_model.py` escribe todos los materiales del auto con
  `complex.vfx`, solo `TextureColor` y `g_flMetalness 0`, **sin `TextureRoughness`**. El único con rugosidad y
  metalicidad propias es `paint.vmat` (tareas 17 y tuneo 03, y `MWCarPaint` en ejecución). Lo mismo los materiales
  de llantas y piezas de tuneo, que pasan por la misma función.
- **El juego sí tiene el dato, y ya lo leemos a medias.** Cada grupo de triángulos del sólido trae su material de
  luz (`g.light_index` → hash en la tabla 0x00134013, en `solid_groups`), y `read_light_materials()` lee los
  `eLightMaterial` de `GLOBAL/GLOBALB.BUN` (chunk 0x135200)… pero solo usa `DiffuseMinA/MaxA` para el alfa
  (tarea 16). El resto de `eLightMaterialData` (`nfsmw-main/src/Speed/Indep/Src/Ecstasy/eLight.hpp`, 0x78 bytes) no
  se usa: `SpecularPower`, `SpecularMin/Max` (escala y RGB), `EnvmapPower`, `EnvmapMin/Max` (escala y RGB),
  `MetallicScale`, `SpecularHotSpot`.
- Valores de ejemplo de GLOBALB.BUN (escala del máximo): `CHROME` envmap 2,0; `MAGCHROME` envmap 2,0, especular
  potencia 4,5; `HEADLIGHTGLASS` envmap 3,0; `CLEARPLASTIC` / `BRAKELIGHTGLASS` envmap 0,4-0,5 (mín. 3,0);
  `MAGSILVER` metálico 1,0; `EXHAUST_TIP` especular 1,0; `INTERIOR` / `DULLPLASTIC` casi sin especular. Hay más de 60.

## Qué hacer
1. **Medir el punto de partida:** qué rugosidad usa `complex.vfx` cuando el `.vmat` no trae `TextureRoughness`
   (Borealis; el fuente no está en `sbox-public`, medir en Play como en la tarea 17 con `tools/sbox/test_paint.cs`).
2. **Ver cómo usa MW esos campos en PC:** el shader del auto (vs/ps de `speed.exe`, ya desensamblado en la tarea 16
   para el alfa) y `eLightMaterialPlatInterface::UpdatePlatInfo` (PC @ 006be1b0) / `FUN_006c76e0`: cómo se combinan
   especular (Phong con `SpecularPower`), envmap (con su mínimo/máximo según N·V, tipo Fresnel) y `MetallicScale`.
   Código de PC en `re/speed_decomp/`.
3. **Traducirlo a PBR** (rugosidad y metalicidad de `complex.vfx`, y quizás tinte especular si el shader lo tiene):
   una regla por material de luz, sacada de los datos (nada escrito a mano por material). Marcar con `APROXIMACIÓN:`
   lo que no tenga equivalente (envmap según el ángulo de vista, como ya pasó con el alfa: `LIGHT_NDOTV`).
4. **Generarlo:** que `vmat()` reciba rugosidad/metalicidad del material de luz del grupo. Ojo: hoy el nombre del
   `.vmat` sale de la textura (y del material de luz solo cuando cambia el alfa); si una textura se dibuja con dos
   materiales de luz distintos, hacen falta dos `.vmat`. No tocar `paint.vmat` (lo maneja `MWCarPaint`).
5. **Probar:** regenerar el BMW (`python -I tools/make_all.py bmwm3gtre46`) y un auto con mucho cromo (p. ej.
   `corvette`), capturas lado a lado antes/después (llantas, faros, escapes, parrilla, interior). Si queda bien,
   regenerar los autos aparte (`python -I tools/make_car_project.py --all --regen`). Republicar lo decide el usuario.

## Estado
- [x] Comprobado que falta (2026-12-18): materiales sin rugosidad; datos de `eLightMaterial` sin usar salvo el alfa.
- [x] Rugosidad por defecto de `complex.vfx` medida (2026-12-19): ≈ 0,5 (`default_rough.tga` gris 128, factor 1; el shader es
  `core/shaders/standard.shader` desde el motor 26.12.18). Comprobado en Play que `TextureRoughness` = rugosidad.
- [x] Regla de MW leída en el código de PC: shader del auto de `speed.exe` desensamblado (Phong fijo 16 con color especular según
  N·V, envmap aditivo sin desenfoque) + `FUN_006c76e0`. Detalle en BITACORA, "Calidad de vida 01", y en `make_car_model.py`.
- [x] Generado y probado: `light_pbr` en `make_car_model.py`, un `.vmat` por textura y material de luz. BMW regenerado, capturas
  antes/después en flatgrass (`tools/sbox/test_materials.cs`). Corvette generada solo en una carpeta temporal (192 `.vmat`, valores
  revisados; no se puede ver en el editor de la base).
- [ ] Autos aparte regenerados (`make_car_project.py --all --regen`): pendiente de que el usuario dé el visto bueno.
- [ ] Probado por el usuario (comparar con MW)
- Duda para otra tarea: la fórmula de rugosidad de `MWCarPaint` con el shader nuevo (BITACORA, pendiente 29c).
