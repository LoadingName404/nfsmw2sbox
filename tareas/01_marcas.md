# Tarea 01: marcas de neumático

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

## Objetivo
Que las marcas de neumático se vean como en NFS:MW: tamaño, opacidad, transición y desaparición.

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- Las marcas ya no son `SceneLineObject` (no existe en `.csx`): `SkidSet.Rebuild` en `Assets/code/MWTireEffects.csx`
  arma una **malla plana** por tramo con `Model.Builder` (dos vértices por punto: centro ± medio ancho; v = índice del
  punto) y material `mw_addon/skid_road.vmat` (complex translúcido con `skid_road_rot.png`).
- APROXIMACIÓN: la intensidad va como alfa del color de vértice **y** como `Tint` del tramo (promedio), porque no se
  verificó si el shader usa el color de vértice. Verificar con una captura y quitar lo que sobre.
- `LineRenderer` existe en `.csx`, pero su `Face` (enum de `SceneLineObject`) no se puede nombrar: no sirve para
  marcas planas. El ancho ahora lo controlas tú en la malla (`p.Side` = medio ancho en pulgadas).
- Las texturas que se cargan por ruta no se publican solas: si agregas texturas, corre `tools/make_addon_data.py` y
  revisa `tools/sbox/publish_sent_with_scripts.cs`.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- Todo Skids.cpp existe en PC con nombre: `SkidSet::AddSegment`, `SkidSet::Render`, `SkidSegment::GetEndPoints`,
  `SkidMaker::MakeSkid`, `CreateNewSkidSet`, `InitSkids`, y `TireState::DoSkids` (CarRenderConn).
- Úsalo para cerrar dos dudas sin adivinar: cómo convierte PC la intensidad a byte en `SkidSegment`/`AddSegment`
  (¿se limita o da la vuelta?) y si `SkidSet::Render` escala el alfa o el color (convención ×2) antes de dibujar.
- `RenderSkids` (atenuación por distancia) y los UV del `ePoly` (constructor `ePoly::ePoly`) también se pueden leer ahí.

## Estado actual (2026-11-17)
- `Code/MW/MWTireEffects.cs`: `DoSkids` (port de `TireState::DoSkids`, World/CarRenderConn.cpp ~l.275) y las clases
  `SkidMaker`/`SkidSet` (port de World/Skids.cpp). Cada tramo es un `SceneLineObject` con material copia de
  `materials/default/default_line.vmat` (`g_tColor` = textura, combo `D_BLENDMODE` = Normal).
- Textura `Assets/mw/textures/fx/skid_road_rot.png` (SKID_ROAD transpuesta, alfa ×2), generada por
  `tools/make_skid_tex.py`. El usuario confirmó que la orientación ya está bien.
- Alfa por punto = intensidad (interpolada en el segmento). Propiedad `SkidOpacity` (1 = alfa ×2 PS2, 0,5 = sin ×2).

## Problema reportado
**La marca se ve demasiado grande (ancha).** Datos: `TireSkidWidth` = 0,275 m adelante y 0,315 m atrás
(`Assets/data/fx/tirefx_bmwm3gtre46.json`). El código pasa `p.Side.Length * 2f` (= ancho completo en pulgadas) a
`AddLinePoint(pos, normal, color, width, texcoord)`.

Hipótesis a verificar, en este orden:
1. Que `SceneLineObject.AddLinePoint` interprete `width` como ancho completo y no como radio. Medirlo: dibujar una
   línea de prueba de ancho conocido junto a una caja de tamaño conocido y sacar una captura cenital.
2. Que el ancho del juego sea `SkidWidth * max(skid_dot, 0.5)` y el `* 0.5` del medio ancho esté bien aplicado.
3. Que la textura tenga columnas transparentes en los bordes: la parte visible es más angosta que el polígono.
4. Comparar con capturas del juego original (pídeselas al usuario: frenada recta vista desde arriba, junto a la rueda).

## Otros pendientes
- **Opacidad:** decidir con el usuario el valor de `SkidOpacity` comparando con el juego.
- **Intensidad >1:** el juego hace `(uchar)(intensity * 255)` sin limitar (Skids.cpp, `SetIntensity`). En x86 eso
  puede dar la vuelta (valores bajos) en derrapes fuertes. Hoy se limita a 1. Si se puede, verificarlo en
  `speed.exe` (símbolos en `nfsmw-main/config/SPEED_EXE_1_3/symbols.json`; `tools/read_pc_consts.py` tiene un lector PE).
- **Atenuación por distancia:** `RenderSkids` resta `intensityReduction` según el tamaño en píxeles (Skids.cpp
  ~l.353). Portarlo si el usuario lo nota.
- `SkidHeight` = 0,02 m (el juego usa 0,05): cambiar solo si hay parpadeo con el suelo.

## Archivos
Tuyos: `MWTireEffects.cs` (parte de marcas), `tools/make_skid_tex.py`, texturas `skid_*`.
No tocar el humo/partículas (mismo archivo) salvo bugs.

## Estado (2026-11-20, addon)
- [x] **Las marcas no se veían en el addon**: el material usaba `complex` con `TextureTranslucency` (opacidad = canal
  rojo de una textura casi negra ≈ 0,05) y el motor dibujaba la malla como opaca (pase de profundidad → se mezclaba
  contra el cielo). Ahora `skid_road.vmat` usa `shaders/line.shader` y el `SceneObject` va `IsTranslucent`.
- [x] Port 1:1 contra PC de DoSkids / SkidMaker / SkidSet / SkidSegment / Render (ver BITACORA "Marcas en el addon").
- [x] Tamaño: ancho = `TireSkidWidth · max(skid_dot, 0,5)`, medio ancho cuantizado a 1/64 m como `SkidSegment`.
- [x] Intensidad >1: en PC **da la vuelta** (`__ftol2` + byte bajo). Portado así.
- [x] Atenuación por distancia: en PC no actúa (argumentos de `GetPixelSize` al revés). No se porta.
- [x] Altura: plano del triángulo bajo la rueda (HeightAtPoint) + 0,05 m como el juego.
- [x] 128 tramos máx. (prefab tenía 80), borrado del menos visto recientemente (visibilidad aproximada).
- [ ] Opacidad acordada (`SkidOpacity` 1 = alfa ×2): comparar con capturas del juego.
- [ ] La versión `Code/MW/MWTireEffects.cs` (referencia) no se actualizó.
