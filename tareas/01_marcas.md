# Tarea 01: marcas de neumático

Lee primero `tareas/00_COMUN.md` y `BITACORA.md`.

## Objetivo
Que las marcas de neumático se vean como en NFS:MW: tamaño, opacidad, transición y desaparición.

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

## Estado
- [ ] Tamaño corregido
- [ ] Opacidad acordada
- [ ] Intensidad >1 resuelta
- [ ] Atenuación por distancia
