# Bitácora técnica: NFSMW → s&box

Documento de traspaso: todo lo hecho hasta el 2026-11-17, cómo regenerarlo, y lo pendiente.
El plan por fases y su estado están en [PLAN.md](PLAN.md). El trabajo pendiente está repartido en tareas por chat: [tareas/README.md](tareas/README.md).

## Carpetas

| Ruta | Qué es |
|---|---|
| `nfsmw-main/` | Decomp comunitario (dbalatoni13/nfsmw). Referencia; no se modifica. |
| `nfsmw original compiled/` | **Copia limpia** del juego (PC 1.3, sin mods). `speed.exe` = 1.3 sin SecuROM (6.029.312 bytes). |
| `E:\Program Files (x86)\EA GAMES\Need for Speed Most Wanted` | Instalación para jugar (con mods). |
| `tools/` | Extractores en Python (ver abajo). Ejecutar con `python -I`. |
| `data/` | Salidas intermedias de `vlt_extract.py` (autos completos). |
| **`nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`** | **Proyecto principal (desde 2026-11-20):** addon de Sandbox. Código en `Assets/code/*.csx`, entidad `Assets/entity/bmw_m3_gtr.sent`. Publicado como `azx.bmw_m3_gtr` (oculto); funciona en el juego. |
| ~~`nfsmw_handling/nfsmw_handling/`~~ | Versión anterior en C# compilado. **Borrada el 2026-12-03** (sigue en el historial de git); las herramientas escriben directo en el addon. |
| `previews/` | Imágenes de inspección (p. ej. textura de marcas ampliada). |

Auto de referencia: **BMW M3 GTR de la historia = colección `bmwm3gtre46`** (`bmwm3gtr` es una versión más débil).

## Regenerar todos los datos del auto

```
python -I tools/vlt_extract.py "nfsmw original compiled/GLOBAL/attributes.bin" --car bmwm3gtre46 --out data/bmwm3gtre46.json
python -I tools/make_carspec.py data/bmwm3gtre46.json nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets/data/cars/bmwm3gtre46.json
python -I tools/make_car_model.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets bmwm3gtre46 [color_hex]   # (tarea 14: incluye la geometría de choque, tools/collision_geom.py)
python -I tools/make_fx.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets bmwm3gtre46
python -I tools/make_sound.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets bmwm3gtre46
python -I tools/sound_previews.py bmwm3gtre46            (opcional: WAV de prueba en previews/sonido/)
python -I tools/mixmap.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets
python -I tools/make_skid_tex.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets
python -I tools/make_camera.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets bmwm3gtre46
python -I tools/make_body_motion.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets bmwm3gtre46
python -I tools/make_hud.py nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets      # HUD: texturas mw/textures/hud + data/hud/hud_singlerace.json
python -I tools/make_decals.py --common            # tuneo 07: catálogo común de calcomanías (data/decals/decals.json)
python -I tools/make_vinyls.py bmwm3gtre46         # tuneo 07: vinilos del auto (data/vinyls/vinyls_<auto>.json + mw_addon/cars/<auto>/vinyls/*.png; después de carparts.py)
python -I tools/ghidra/ghidra_decomp.py build     # código de PC decompilado en re/speed_decomp/ (lento)
# addon de Sandbox (después de lo anterior; desde 2026-12-03 todo escribe directo en el addon):
python -I tools/make_mwm_json.py bmwm3gtre46      # modelo .mwm -> índice JSON + mw_addon/cars/<auto>/mwmesh.png (tarea 15; --check compara)
python -I tools/make_collision_sound.py          # sonido de choques (después de make_fx.py): stitches, FX_Scrape, mw_addon/sound/collision/
python -I tools/make_engine_loops.py              # (también exporta los módulos AEMS con aems_sim.py) sonido del addon: bucles GINSU acel./desacel., muestras CARSFX a 48 kHz, mw_addon/sound/*.json (después de make_sound.py y mixmap.py)
python -I tools/make_addon_data.py [auto]         # JSON -> mw_addon/cars/<auto>/<ranura>.csx, mw_addon/common/*.csx, prefab del auto (MWCarDefinition + su MWAddonFiles) y manifiesto de la base entity/mw_base_files.prefab
# todo lo anterior para un auto, en orden y parando en el primer error (tarea 05):
python -I tools/make_all.py --list                # autos de jugador (38, sin policías ni tráfico ni rx8speedt)
python -I tools/make_all.py <auto>                # p. ej. bmwm3gtre46 (~50 s); deja el BMW sin diferencias (ver tarea 05)
# auto propio sobre la base (tarea 07; ver docs/car_stats.md):
python -I tools/new_car.py <auto_mw_base> <org> <auto_nuevo> [--addon <Assets>] [--sound <auto_mw>] [--camera] [--model prefab]
python -I tools/new_car.py --pack <carpeta mwcar_...>     # valida y re-empaqueta data/*.json tras editar
python -I tools/new_car.py --fit <handling.json> <geometria.json>   # copia la geometría de las ruedas (06) a las estadísticas
# publicar (solo el usuario): tools/sbox/publish_sent_with_scripts.cs con run_csharp, Publicar = true
```
`make_skid_tex.py` exporta SKID_ROAD (InGameA.bun) con alfa ×2 y **transpuesta** → `skid_road_rot.png` (la que se usa).
`skid_dirt/grass.png` son de un script suelto anterior y **no se usan**: `InitSkids` carga SKID_ROAD para los 29 terrenos.

## Herramientas (`tools/`)

| Archivo | Función |
|---|---|
| `vlt_extract.py` | Lee `attributes.bin` (VPAK → vault con chunks DepN/StrN/DatN/ExpN/PtrN; fixups de punteros; ClassLoadData/CollectionLoadData; herencia). `--list-class X`, `--car X`. Hash de claves = `hash32` (Bob Jenkins, init 0xABCDEF00). Nombres desde `symbols/vlt.txt`, `hashes.txt` y headers `Generated/AttribSys/Classes`. Clase `Vault` reutilizable (`vault.resolved(hash32(clase), hash32(colección))`). |
| `make_carspec.py` | JSON compacto de física para s&box (chassis, tires, brakes, engine, transmission, induction, nos, gravity, tensor; tarea 05: `RigidBody` = rigidbodyspecs de choques; tarea 14: `RigidBody.CollisionBoxPad` = COLLISION_BOX_PAD).; tuneo 04: `Upgrades` = piezas y máximo de cada paquete de rendimiento). |
| `collision_geom.py` | (tarea 14) Geometría de choque del auto (`CollisionGeometry`): chunk 0x8003B900 de `GLOBAL/GLOBALB.BUN`, un hijo 0x3B901 por modelo (nombre = hash32 de `pvehicle.MODEL`), `Bounds` de 0x30 bytes (cuaternión/32767, posición y media caja/1000, banderas, hijos, nube de puntos) y nubes `PCloud`; `Collection::AddTo` → primitivas (caja/esfera con VsWorld/VsObjects/VsGround; salta `Internal`) + malla de suelo (`MeshVsGround`). Ejes del cuerpo de MW y `Pivot` (origen del RigidBody en el modelo). La llama `make_car_model.py` (`"Collision"` del JSON del modelo → ranura `MwModel`); suelta: `python -I tools/collision_geom.py BMWM3GTRE46`. Todos los autos de jugador probados tienen 2 cajas + 6 esferas VsWorld y 16 puntos de malla, sin cajas VsGround. |
| `sbox/test_collisions.cs` | (tarea 14, `run_csharp` en Play) Mediciones de choques en una zona de prueba (piso y paredes `BoxCollider` en y = 40000): `frente`, `roce20`, `caida3m`, `aterrizaje`, `prop`, `auto`, `vacio` y `rendimiento` (6 autos con y sin la detección propia). Filtro: `%TEMP%/mw_test_only.txt` con "frente,roce20". Salida: `%TEMP%/mw_test_collisions.json` (muestras, `ContactLog` de `MWVehicle.RecordContacts`, contadores `OwnWallContacts`/`OwnGroundContacts`/`SafetyNetContacts`/`StuckSweeps`). Recién recargados los scripts el editor da tirones y el primer escenario puede cortarse (pocas muestras): repetir sin recargar. |
| `read_pc_consts.py` | Lee constantes de `speed.exe` usando `config/SPEED_EXE_1_3/symbols.json` (lista `names`, campo `addr`). Incluye lector PE mínimo (`load_pe`, `va_to_off`). |
| `sbox/test_tuning.cs` | (tuneo 04, `run_csharp` en Play) Gas a fondo en recta en tiempo de simulación: 0–100, 0–200, velocidad a 10/20/30 s, marchas y datos mezclados. Corridas `bmw_serie`, `bmw_nos0_nitro`, `bmw_nos3_nitro`, `911_serie`, `911_tope`, `911_motor1`, `911_motor2` (filtro: `%TEMP%/mw_tuning_only.txt`). Las `911_*` usan el prefab del BMW con `BaseCar = 911turbo`: hace falta copiar **temporalmente** `nfsmw_911turbo/Assets/mw_addon/cars/911turbo/handling.csx` a la base (y borrarlo después: no se publica). |
| `sbox/test_tuning_props.cs` | (tuneo 04) Lo mismo que el menú de C (`GameManager.ChangeProperty` por reflexión) con el auto andando: nitro 1 + ajuste bloqueado, niveles intermedios del 911, altura y ángulo de dirección con los ajustes. La altura se mide parado: con el freno puesto `DoSleep` congela el cuerpo (dar un poco de gas para verla). |
| `make_test_parts.py` | (tuneo 05, prueba) `mw [auto]`: copia el proyecto `nfsmw_<auto>` a la base y exporta piezas de prueba (kits, capós, alerones, toma de techo) + `data/parts/parts_<auto>.json`; `buggy`: `test/mwtest_prefab_buggy_parts.prefab` con dos kits y un alerón; `clean [auto]`: borra lo agregado y rehace el manifiesto. |
| `sbox/test_parts.cs` | (tuneo 05, `run_csharp` en Play) Aparece el 911 de prueba, el BMW y el buggy, cambia piezas con `GameManager.ChangeProperty` y lista piezas, marcadores, escapes, flares, ruedas y aero; `MODE = "shot:..."` deja una cámara para `camera_screenshot`. |
| `carparts.py` | (tuneo 01) Lector de la base de piezas de `GLOBAL/GLOBALB.BUN`: piezas (`DBCarParts`), `CarTypeInfos`, materiales de luz y `PresetRides`; `stock_paint(auto)`. Solo (`python -I tools/carparts.py`) lista la pintura de serie de cada auto. Con `<auto>` escribe `data/paint/paint_<auto>.json` y `data/paint/paints.json` (tuneo 02; `make_all.py` lo corre). Formato en "Tuneo: investigación". |
| `bchunk.py` | Árbol de bChunks (u32 id, u32 tamaño; bit 31 = contenedor). Nombres de `symbols/bchunks.txt`. |
| `make_mwm_json.py` | `.mwm` → malla del addon (tarea 15): índice chico `mw_addon/<auto>.mwm.json` (ranura `MwMesh`) + datos binarios cuantizados a 16 bits en `mw_addon/cars/<auto>/mwmesh.png` (los `.csx` no leen binarios, pero sí los píxeles de un PNG). Formato en su docstring; `--check` decodifica y da el error máximo. |
| `make_engine_loops.py` | Sonido del addon (`MWCarSound.csx`): bucles GINSU cortos (ciclos completos ≥ 45 ms desde la posición de la RPM, cruce de 0,5 ms en la unión como el salto de GINSU) cada 3 % de RPM para las grabaciones de aceleración (61) y desaceleración (46) → `mw_addon/engine/<engineaudio>/{accel,decel}_<rpm>.wav` (una carpeta por grabación GINSU; el BMW usa `tvr_cerb`; los `.meta` con GUID se conservan al regenerar); muestras de los CARSFX que se usan, remuestreadas a 48 kHz con bucle en el `.meta` → `mw_addon/sound/<tipo>/`; `sound_<auto>.json` (engine_<auto>.json con rutas nuevas + `Ginsu`) y `mixmap.json` (palabras del `.mxb`, reverb y bASin). |
| `make_addon_data.py` | (tareas 04/05) `make_addon_data.py [auto] [--prefab ruta] [--base] [--addon <Assets> --folder <carpeta>]`. Empaqueta los JSON del auto en `mw_addon/cars/<auto>/<ranura>.csx` (ranuras sin fuente se omiten: caen a `BaseCar`/`SoundCar`) y lo común en `mw_addon/common/`; rellena `MWCarDefinition` y el `MWAddonFiles` del prefab del auto **solo con lo suyo** (datos + materiales; si el prefab no existe lo crea copiando el del BMW con GUIDs nuevos: `entity/nfsmw_<auto>.prefab`). Lo común (todos los `code/*.csx`, `mw_addon/common/`, texturas fx/HUD, `skid_road.vmat`, biblioteca de sonido y bucles GINSU) va en el manifiesto `entity/mw_base_files.prefab` (prefab sin `.sent`; se regenera siempre, `--base` = solo eso). `--addon <Assets> --folder mwcar_<org>_<auto>` = auto de un tercero: todo bajo esa carpeta del otro proyecto (`data/<ranura>.csx` + `<auto>.prefab`), sin tocar la base; **no copia modelo ni sonido propios** (usan `BaseCar`/`SoundCar`). Los publicadores `tools/sbox/publish_sent_with_scripts.cs` y `publish_workshop.cs` suman los dos manifiestos. `publish_workshop.cs` además **quita** del paquete `test/`, el buggy y los materiales de construcción que arrastran sus prefabs, y `mw/sound/` (WAV intermedios): el proyecto publica todo `Assets` y `FromProject` no aplica las reglas `Resources` del `.sbproj` (2026-12-10: 55,5 → 12,1 MB). |
| `make_all.py` | (tarea 05) `--list` y `<auto>`: vlt_extract → make_carspec → make_car_model → make_fx → make_sound → mixmap → make_skid_tex → make_camera → make_body_motion → make_hud → make_mwm_json → make_collision_sound → make_engine_loops → make_addon_data; para en el primer error nombrando el paso. `--list` filtra `pvehicle` por nombre (sin `cop*`, `cs_*`, `traf*`, `semi*`, `trailer*` ni clases padre). `--solo-sonido` **no implementado** (lo decide el usuario). |
| `make_car_project.py` | (2026-12-06) Un proyecto de addon por auto de MW en `nfsmw_handling_addon/nfsmw_<auto>/` (Ident `nfsmw_<auto>`), que usa la base. `<auto>...`, `--all`, `--list`, `--regen`. Corre `make_all.py` si hace falta (escribe en la base) y MUEVE al proyecto lo del auto con las mismas rutas (`mw/cars/<auto>/`, `mw_addon/cars/<auto>/`, JSON intermedios, prefab/`.sent`, bancos de `mw_addon/sound/` y `mw_addon/engine/` que la base no usa; `BASE_CARS` = los que quedan en la base). Escribe `.sbproj` (conserva `WorkshopId`), `.sent` con el nombre del juego (`LANGUAGES/Labels.bin` + `English.bin`, etiquetas `CARNAME_*`), `code/nfsmw_<auto>_basecheck.csx` y `thumb.png` (la de la base). Al final `make_addon_data.py --base`. Logs en `tools/logs/`. |
| `sbox/publish_cars.py` + `sbox/publish_car.cs` | (2026-12-06) Publica los proyectos de autos en lote: abre el editor de cada uno con `sbox-cli --project` (MCP por stdio), espera la compilación, corre `publish_car.cs` y lo cierra. En seco salvo `--publicar`; `--visibilidad` (Unlisted), `--cambios`, `--solo-nuevos`, `--sin-requerido`. Ítem nuevo si el `.sbproj` no tiene `WorkshopId`; ids en `tools/sbox/autos_workshop.json`. Marca la base como ítem requerido y pone la descripción de los ítems nuevos envolviendo `ProjectPublisher.WorkshopSubmit` (interno) con `Storage.Publisher.ChangeDependency`/`SetDescription` por reflexión (probado en seco que se arma; **sin probar** que Steam lo aplique). |
| `sbox/smoke_test.py` + `sbox/test_spawn_drive.cs` | (2026-12-08) Prueba de humo tras una update de s&box: abre un editor propio de la base, entra en Play, aparece el BMW (8 s quieto) y lo maneja 40 s; muestra los avisos. Si el editor se cae, el motivo está en el Visor de eventos de Windows (".NET Runtime"). |
| `new_car.py` | (Tarea 07) Crea un auto propio: copia COMPLETA de `Assets/data/cars/<auto_mw>.json` (con `Name` = CarId = `<org>_<auto>`) en `<Assets>/mwcar_<org>_<auto>/data/handling.json` (el que se edita) + `handling.csx` (empaquetado), prefab del BMW con GUIDs nuevos y `MWCarDefinition` (`BaseCar`, `SoundCar`, `ModelType`, solo `Handling` y opcional `Camera` propios), `.sent` y `code/<org><auto>basecheck.csx` (clase `<Org><Auto>BaseCheck`). `--pack` valida (regla espejo de `MWCarSpec.Validate`) y re-empaqueta; `--fit` copia `FrontAxle`/`WheelBase`/`TrackWidth` de `MWCarModel.PrefabGeometryJson` al JSON. Sin `--addon` escribe en el addon de la base (solo para pruebas). |
| `make_test_rx8_addon.py` | (Tarea 02, prueba) Arma el proyecto `nfsmw_handling_addon/mwtest_rx8/`: addon aparte con el manejo del RX-8 (`rx8.json` de `make_carspec.py`), el prefab del BMW con GUIDs nuevos apuntando a los recursos de la base por ruta y el componente `MwTestRx8BaseCheck`. Todo bajo `Assets/mwtest_rx8/`. |
| `make_test_prefab_car.py` | (Tarea 06, prueba) `make_test_prefab_car.py [x,y,z]`: escribe `Assets/test/mwtest_prefab_buggy.prefab`, un auto `ModelType = Prefab` (copia del prefab del BMW con GUID nuevos y sin recursos propios) con `Body` = buggy de Facepunch (`vehicles/buggy/buggy_rigged.vmdl`, montado con Sandbox; sus ruedas de la malla escondidas con huesos procedurales a escala 0,01), ruedas `models/construction/wheels/off_road_30/40`, marcadores y un `BRAKELIGHT_ON`. El argumento corre todos los hijos (el vector del aviso de `MWCarModel` lo centra: `-3.0092,0,-37.0843`). No se publica. |
| `tools/sbox/publish_sent_with_scripts.cs` | (C# para `run_csharp`) Publica el `.sent` del addon agregando los `.csx` y todo lo que lista `MWAddonFiles` en el prefab (texturas de partículas y HUD, sonidos, materiales), que la publicación normal no sube. Prueba en seco por defecto. |
| `ealz.py` | Descompresores EA: JDLZ (v2), HUFF, RAWW, COMP. Portados de `Misc/LZCompress.cpp`. Cabecera LZHeader 16 bytes. |
| `tpk.py` | Texturas TPK (0xB3300000). Variante comprimida (autos: 0x33310003 entradas de 24 bytes → blob JDLZ/HUFF = píxeles + TextureInfo 124 + formato 32) y normal (GLOBAL: 0x33310004 TextureInfo[124], 0x33310005 formato[32], datos 0x33320002). Formatos DXT1/3/5, ARGB(0x15), P8(0x29, paleta en +0x34/+0x3C; en la variante comprimida +0x34 es absoluto y la paleta va detrás de los píxeles del blob: offset − imagen, corregido 2026-11-20). Solo mip 0. `write_png` propio. Tarea 16: lee también `ApplyAlphaSorting`, `AlphaUsageType`, `AlphaBlendType` y `Flags` del TextureInfo (+0x54..0x57). `geometry.py` (tarea 16): `Group.light_index` (+0x1D del grupo). |
| `geometry.py` | GEOMETRY.BIN (0x80134000 → solids 0x80134010). SolidInfo = 12 bytes plataforma + eSolid (nombre en +0x94). Vértices 36 bytes (pos 3f, normal 3f, color BGRA, uv 2f) tras relleno 0x11. Índices u16 globales, lista de triángulos. Grupos 0x68 bytes: +0x18 índice de textura, +0x3C nº vértices, +0x40 nº triángulos, +0x5C nº índices. Ejes del modelo: X adelante, Y izquierda, Z arriba, metros. Marcadores de posición (tarea 11): chunk 0x0013401A, `ePositionMarker` de 0x50 bytes tras relleno 0x11 (hash `bStringHash` del nombre, i32, 2 floats, bMatrix4 en filas, v3 = posición) → `Solid.markers`. |
| `make_car_model.py` | Exporta LOD A: `body` (BASE, KIT00_BODY, ventanas, INTERIOR, faros), `brakelights`, `driver` (KIT00_DRIVER aparte, tarea 16), `tire_left/right`, `brake_*`. **La geometría de rueda/freno es la del lado derecho; la izquierda se refleja.** Texturas: busca en el TPK del auto, `CARS/TEXTURES.BIN`, `GLOBALB.BUN`, `InGameA.bun`. Alias de nombres genéricos (HEADLIGHT_LEFT → `<AUTO>_KIT00_HEADLIGHT_ON`, BRAKELIGHT_* → `_BRAKELIGHT_OFF/ON`, etc.). `<AUTO>_SKIN1` = pintura (generada en runtime por el juego) → material `paint.vmat` (color liso). Hash de nombres de textura = `bStringHash` (h=0xFFFFFFFF; h=h*33+c). Salida: `.mwm` binario + `.json` (TireOffsets de `ecar`, bounds, `Markers` = marcadores LOD A con nombre y matriz: luces y escapes, tarea 11) + `tex/*.png` + `mat/*.vmat` (complex.vfx). **Modo de material (tarea 16)** según el TextureInfo como `FUN_006c68b0` de PC: `AlphaUsageType` 1 → alpha test con `ALPHAREF` 0x5F (0,373, `FUN_006c67c0(1, 0x5f)`); si no, `AlphaBlendType` 0 → opaco, 1 → translúcido (SRCALPHA/INVSRCALPHA); otros → translúcido (APROXIMACIÓN, no hay en el auto). La translucidez sale de `<tex>_alpha.png` (gris = alfa): `complex` arma su alfa con `Box(TextureTranslucency)`, que de una PNG RGBA toma el canal rojo, y recortaba todo lo oscuro (antes toda textura con canal alfa iba a alpha test 0,5 con la propia textura: bajos `CARBOTTOM`, costado de rueda `TIRE_BACK`, luz de freno encendida y ventanas salían transparentes). Resultado M3: opacos CARBOTTOM, DRIVER_PLAYER, luces de freno, WINDOW_MASK (antes forzada a translúcida a mano); alpha test TIRE_BACK y ROTOR4; translúcidos WINDOW_FRONT, BADGING, DOORLINE y el vidrio del faro. **Alfa del material de luz:** cada grupo del sólido tiene su `eLightMaterial` (byte +0x1D = índice en la tabla 0x00134013; materiales en `GLOBALB.BUN`, chunk 0x135200). Shader del auto de PC (desensamblado del exe con `D3DDisassemble`): `oD0 = DiffuseMin + max(N·V, 0,01)·DiffuseRange` y alfa final = alfa de textura·`oD0.w`; `FUN_006c76e0` arma `DiffuseRange.w = (MaxA − MinA)·0,25`; `eLightMaterialPlatInterface::UpdatePlatInfo` (006be1b0) pisa MinA/MaxA de WINDSHIELD/WINDOWMASK (0,3/1,0), HEADLIGHTGLASS (0,4/0,8) y los tintes con constantes del exe (tabla de direcciones en la herramienta). La máscara se multiplica por ese alfa (material `<tex>__<material de luz>`). APROXIMACIÓN: `complex` no tiene alfa por ángulo; se usa N·V = 0,5 (WINDSHIELD: 0,388, de frente 0,475, rasante 0,30). Ventanas: 0,93 × 0,388 ≈ 0,36 de opacidad. Sin pieza de tinte (M3 de serie) las ventanas usan WINDSHIELD. La reversa no cambia texturas en el juego (`UpdateLightStateTextures` de PC solo cambia freno y faros; no hay texturas de reversa en los TPK): solo los flares LEFT/RIGHT_REVERSE (tarea 11). **Brillo (calidad de vida 01):** rugosidad y metalicidad por material de luz (`light_pbr`, regla del shader de PC), un `.vmat` por textura y material de luz (`<tex>__<material>`); ver la sección "Calidad de vida 01". |
| `make_fx.py` | (tarea 05) además `data/fx/collisionfx_<auto>.json`: registros `pvehicle.OnHit*/OnScrape*/OnBottom*`, colecciones `effects` (cuadráticas, distancias, `AudioFX_*`), grupos/emisores, cadena de superficies; cuadros de texturas animadas. Efectos de neumático: `simsurface` (TireSlip/Slide/DriveEffects = {grupo, min, max}), `emittergroup`, `emitterdata`, `ecar` (TireSkidWidth, SlipFX, SkidFX). Sprites recortados de `EMITTER_SYSTEM_TEXTURE_` usando la tabla de rangos UV del chunk 0x3BD00 (TexturePageRange 32 bytes); enum de texturas en `texenumgen_particletextures.h`. Además (tarea 11) `data/fx/carfx_<auto>.json`: grupos `ecar.NOSEffect`/`MissShiftEffect` con sus emisores, `ShiftAngle/Speed`, `Blowoff` (CF_BLOWOFF: `engine_current` != 0 o `pvehicle.engine_upgrades` == 0, de `put_maps` de PC) y `LightFlares`: las 22 colecciones `light_flares_cg` en el orden de `UpdateLightFlareParameters` (claves inmediatas del código), capas por tipo de flare (`LightFlareParameterIndicies`), `FlareSweep`, `FlareDiv`, `BrakeLightScaleFactor` (del exe) y las texturas `HEADLIGHTFLAREINNER/OUTER`, `HEADLIGHTGLOW` (GLOBALB.BUN, aditivas; la de 128×64 se guarda cuadrada porque el juego la estira a un cuadrado) → `mw/textures/fx/flare_*.png`. |
| `abk.py` | Bancos AEMS `.abk` (ModuleBank): código x86 + banco `BNKl` en +0x20. Parches `PT` con etiquetas (0x84 frecuencia, 0x85 muestras, 0x86/0x87 loop, 0x88 offset de datos rel. al BNKl). Códec EA-XA v2: bloques 15 bytes/28 muestras, `s = ((nib<<28)>>shift + c1*h1 + c2*h2 + 128) >> 8`, shift = (info&0xF)+8, coef (0,0)(240,0)(460,-208)(392,-220); 0xEE = bloque crudo. |
| `ghidra/` | Ghidra sin interfaz para `speed.exe`: nombres de `symbols.json` → proyecto analizado (`re/ghidra_project`) → una función decompilada por archivo en `re/speed_decomp/` (+ `index.tsv`). `ghidra_decomp.py build/export/func <regex>`; `disasm "<regex>~<regex>"` vuelca el desensamblado (`DumpDisasm.java`) cuando el decompilador pierde el `this` de una llamada. Ver `tools/ghidra/README.md`. Las rutas se pasan en formato 8.3 porque los `.bat` de Ghidra fallan con el `&` de la carpeta. |
| `qwen/` | (tarea 01) Ejecutor de tareas `modelo: qwen` con Ollama local. `ejecutar.ps1 <tarea.md>`: lee el encabezado (`destino`, `plantillas`, `verificar: json\|compilar\|ninguno`), manda al modelo el cuerpo hasta la primera `---` + plantillas, escribe el destino (`.bak` si existía; GUIDs nuevos en `.prefab`/`.sent`), verifica (JSON o `sbox-cli`: `editor_status` + `read_console` buscando el archivo) y reintenta hasta 3 veces con el error exacto; si falla restaura el `.bak`. Deja `respuestas/` y `reportes/` (en `.gitignore`). `contexto.txt` = reglas de Qwen (resumen de `00_COMUN.md`); `Modelfile` = modelo `qwen-nfsmw` (`ollama create qwen-nfsmw -f tools/qwen/Modelfile`; sin crearlo usa `qwen2.5-coder:7b` con `contexto.txt` como system). Si cambias `contexto.txt`, copia el texto al `SYSTEM` del `Modelfile`. `keep_alive` 1 min y descarga el modelo al terminar. Probado: JSON desde plantilla (1 intento, 10 s) y `.csx` con `compilar` (el error de sintaxis aparece en la consola con el nombre del archivo en minúsculas). |
| `make_body_motion.py` | Movimiento visual de la carrocería → `Assets/data/render/bodymotion_<auto>.json`: `ecar` (BodyRoll/Squat/Dive = DegPerG, MaxGs, DegPerSec; ShiftAngle/Speed, EngineRev*, EngineVibration*, ExtraPitch, RideHeight, RoadNoise, WheelHopScale, WheelWell, TireOffsets), `simsurface.RenderNoise` por superficie (en asfalto es 0) y `_Tweak_BlowOutNoise`. Comprueba que los hashes de atributo del código de PC coinciden con los nombres. |
| `make_camera.py` | Cámara de manejo → `Assets/data/camera/camera_<auto>.json`: `ecar` CameraInfo_* → `camerainfo` (LAG, HEIGHT, LATOFFSET, ANGLE, FOV, TILTING, SELECTABLE; índice 0 = pantalla completa) por POV; de speed.exe: tablas de ajuste por POV (tTable de entradas de 0xB0 bytes en 0x8EE040, por velocidad/71 m/s), CameraAccelerationCurve, GearChanging, ImpactH/V, lag según velocidad (0x8EE0CC), ruido (0x8EDF30/70/B0), Graph de dirección (0x8EE02C), umbrales/escalas del oyente de choques de CDActionDrive (FUN_00472460: 0x894B64/0x890DC4, 0x894820/0x8916CC, 0x8945EC/0x890EA8); `simsurface` CAMERA_NOISE. Los inmediatos (cantidad/mín/máx de tablas armadas en la pila) van en la herramienta con su dirección. |
| `feng.py` | Paquetes FEng (`.fng`, chunk 0x30203 o 0x30210 comprimido en los `.BUN`), port de `FEPackageReader`: recursos (`RsNm`/`RsRq`), objetos (`ObjD`: tipo, hash, GUID, padre, datos estáticos `SA` = FEObjData/FEImageData/FEMultiImageData, texto, justificación, texturas de multiimagen) y scripts (`Sh`, pistas `FI` + offset `To` = u32 en PC, claves `Kd`: la 1.ª es la base, el resto deltas; colores b,g,r,a). Pose inicial = script Init. Nombres quitados: solo hash `FEHashUpper`. `python -I tools/feng.py <bun> [paquete] [regex]`. |
| `make_hud.py` | HUD (tarea 08): texturas de `HUDS_Custom_00.bin` (TACH_FILL/TACH_NEEDLE/<rpm>_LINES/TURBO_*), `HUDTEXRACE.BIN` (Redline_Color/REDLINE_MASK, Meter_Backing2/HEATMETERMASKTOP) e `InGameA.bun` (Shift_Up_Icon, N20_Icon) → `Assets/mw/textures/hud/`; layout de `HUD_SingleRace.fng` (InGameB.bun) → `Assets/data/hud/hud_singlerace.json` (posición absoluta en 640×480 con origen al centro, ángulo, escalas, color, z, máscara y PivotRot de multiimágenes, scripts de la luz de cambio, ícono de nitro y fundido). |
| `make_vinyls.py` | (tuneo 07) Vinilos de `CARS/<AUTO>/VINYLS.BIN` (P8 512², textura + `_MASK`) → `Assets/data/vinyls/vinyls_<auto>.json`: por vinilo grupo, número, `Remap`, paleta y la ruta de su PNG RGB en `mw_addon/cars/<auto>/vinyls/<nnn>_<nombre>.png` (R = índice de color, G = máscara 0..128; hasta la tarea 15 iba en base64 dentro del JSON); `Default` = vinilo del preset de la historia (`PresetRides`, ranuras 77 y 79–81). `--medir` da tamaños. `make_all.py` lo corre (paso "vinilos"). |
| `make_decals.py` | (tuneo 07) Calcomanías. `--common`: las 204 (102 marcas × color/blanca) y los dígitos `NUMBER_LEFT/RIGHT_0..9` de `CARS/TEXTURES.BIN` (DXT3) → `Assets/data/decals/decals.json` (PNG RGBA base64, versiones `_RECT` y `_WIDE`). `plan(auto)` (lo llama `make_car_model.py`): modelos de calcomanía del auto por ubicación y kit → mallas `decal_<ubicación>[_kitxx]` del `.mwm` + `data/decals/decals_<auto>.json`. `--medir <auto>...`. |
| `make_skid_tex.py` | Textura de marcas: SKID_ROAD con alfa ×2, transpuesta para `SceneLineObject` (que pone la coordenada a lo largo de la línea en V). |
| `make_sound.py` | Copia los `.gin` (GINSU) del auto según `engineaudio`, extrae chirridos de `SKID_BIG_MB.abk`, vuelca parámetros de mezcla a `Assets/data/sound/engine_<auto>.json`. Además: `PhysicsRPM_Map` (16 floats), `Shift` (shiftpattern elegido con `ShiftSND`/UpgradeSpecs como `EAXCar::EAXCar`; stShiftPair = Int16 RPM, Int16 Time; curvas Bézier 4×4), `Sweeteners`/`Whine` (`SweetBank`), `Turbo` (turbosfx de `TurboSND`; vacío si es `default`), `Nitrous`/`Wind`/`RoadNoise` (audiosystem/mostwanted `AEMS_NOSBanks`/`AEMS_WNBanks`/`AEMS_RNBanks`) y `SurfaceRoadNoiseLoop` (simsurface → loop). Cada muestra = `{File, Rate, LoopStart, LoopEnd}` (WAV en `Assets/mw/sound/<tipo>/`). `--turbo <colección>` fuerza un turbo de prueba. |
| `mixmap.py` | Mapas del mezclador dinámico `SOUND/MIXMAPS/MAPOUTPUT{,DRG,2CR,2DR}.mxb` → `Assets/data/sound/mixmap_<mapa>.json`: `Words` = el `.mxb` como int32 (lo que lee `MWMixMap.cs`) + `States` legible (controles, 3D, eventos, sub/maestros, presets) con nombres del `.dyn`. **El `.dyn` del juego está dañado: tiene un 0x0D antes de cada 0x0A (copia en modo texto); se quitan.** Cada registro del `.dyn` = el del `.mxb` + nombre de 32 bytes (los controles de mezcla y entradas de canal tienen 4/8 bytes extra antes del nombre); todos coinciden. IDs: tipo (0x40 SFXOBJ, 0x60 SFXCTL, 0x00 control, 0x20 canal, 0x80 3D, 0xA0 evento) \| estado<<16 \| instancia<<11 \| nº de objeto<<4 \| índice; números de objeto del auto = `DEFINE_CREATABLE(0x20xx0, …)`. |
| `mw_live.py` | Lee **en vivo** (solo lectura, ReadProcessMemory) el mezclador del NFS:MW original corriendo (`speed.exe` 1.3 sin modificar, mismo MD5 que la copia limpia; sirve la instalación de juego del usuario en `E:/Program Files (x86)/EA GAMES/Need for Speed Most Wanted`). Entradas/salidas de cada SFXOBJ/SFXCTL del auto del jugador, entradas de eMM_MAIN y valores internos de `NFSMixMap` (controles, eventos, subcanales, maestros, 3D, identificados por su offset en el `.mxb`). Direcciones de `symbols.json`; offsets leídos del código de PC (SndBase +0x0C entradas, +0x10 salidas, +0x20 id; CSTATE_Base +0x20/+0x24 listas; EAXSound+0x84 NFSMixMaster; NFSMixMap igual que el decomp). `--wait-game --duration 90 --log x.jsonl` (el juego se pausa minimizado). Grabaciones en `previews/mezclador/`. `MWMixReplay.Run(líneas)` (C#, vía run_csharp) pasa esas entradas por el port y compara etapa por etapa. |
| `make_collision_sound.py` | (tarea 05) Sonido de choques: stitches de colisión (chunk 0x8003B500 de `GLOBAL/InGameB.bun`: `SND_Stich` + `SND_SampleRef`), `audioimpact`/`audioscrape` que usan los efectos de `collisionfx_<auto>.json`, muestras usadas de `Stich_Collision_MB.abk` y las de `FX_Scrape` a 48 kHz (`mw_addon/sound/collision/`), `collision_sound.json` y `aems_fx_scrape.json`. |
| `aems_sim.py` | **Módulos AEMS** (el código x86 de cada `.abk`): decodifica el subconjunto de x86 que genera el compilador de AEMS (mov/add entre campos de nodos + `call` a `sndaemsfuncs[N]`, fixup = int32 en PC) y lo emula con las primitivas de `saems.c` (tabla, escala, mux, rampa, disparadores, generador de estados, envolvente, oscilador, reproductor; tarea 05: `merge` y `randomshuffle`). Bancos con varios módulos: `AemsModule(banco, índice)` (ABKC+0x0A = cantidad, entradas de 0x44 bytes desde +0x1C; `FX_Misc_MB`: 0 FX_UVES, 1 FX_Scrape, 2 FX_Radar). Instancia = pdata (empieza con MODULEINSTANCE, el código recibe pdata+0x18). Temporizador AEMS 20 ms (PC: `SNDSYS_getopts` deja −1 y `FUN_0081ed47` pone 20). Muestras: SAMPLEENTRY guarda el índice de la tabla de parches del BNKl (BNKl+0x14, entrada 0 vacía). `export` → `mw_addon/sound/aems_<módulo>.json` (programa, memoria inicial, nodos con campos tipados) para `MWAems.csx`. Sin argumentos hace un barrido de CAR_TRANNY. |
| `ghidra/aems_module.py` | (Opcional, verificación) importa un `.abk` como binario x86 en Ghidra (`re/ghidra_aems`) y vuelca cabecera, datos, fixups, desensamblado y decompilado a `re/aems/<banco>.txt` (script `AemsModule.java`). Da las mismas 206 instrucciones que el decodificador de `aems_sim.py`. |
| `sound_previews.py` | WAV de prueba en `previews/sonido/` (cambios, sweeteners, whine, nitro, rodadura a 30/60/100 mph, viento, turbo de prueba y cada muestra cruda de los bancos). |

## Código s&box (`Code/MW/`)

Física (fases 2-3, ver PLAN.md):
- `MWMath.cs` (V3, Basis, U conversiones, Table, Graph, AverageWindow), `CarSpec.cs`, `MWBody.cs`, `PhysicsInfo.cs`,
  `Controls.cs`, `Tire.cs`, `SuspensionRacer.cs` (incluye Chassis), `EngineRacer.cs`, `MWSpace.cs`, `MWVehicle.cs`, `MWChaseCamera.cs`.
- La simulación corre en ejes MW (X derecha, Y arriba, Z adelante). MW↔s&box es una **reflexión**: vectores
  `(x,y,z)_mw → (z,-x,y)`, velocidad angular `→ (-z, x, -y)` (rad/s confirmado).
- `MWVehicle`: cada paso fijo (60 Hz, `ProjectSettings/Physics.config`) lee el Rigidbody, corre Engine → Suspension, integra velocidades como `RigidBody::DoIntegration` y se las devuelve al Rigidbody (sin gravedad ni damping de s&box). `OverrideControls` para maniobras por script. `ShowDebug` (HUD) / `ShowForces`.

Visual y sonido:
- `MWCarModel.cs`: lee `.mwm` en runtime (Model.Builder, una malla por material). Origen del modelo = (-centroX, 0, -halfHeight) respecto a la física; si `FitPhysicsBox`, ajusta `HalfExtentsMeters` al modelo (≈0.937, 0.630, 2.292). Ruedas: x,y de TireOffsets; z = compresión − altura de manejo + radio (DrawCar.cpp); giro con `GetWheelAngularVelocity`; mapa de índice física(FL,FR,RL,RR) → TireOffsets(FL,FR,RR,RL) = {0,1,3,2}. Luz de freno: `MaterialOverride` al frenar.
- `TireFxData.cs`, `MWParticles.cs`, `MWTireEffects.cs`: partículas simuladas a mano (como EmitterSystem.cpp: emisión NumParticles×intensidad/s, rangos aleatorios, arrastre cuadrático, gravedad o aceleración, curvas de 4 claves con interpolación cúbica) dibujadas con ParticleEffect + ParticleSpriteRenderer (`Sprite.FromTexture`). Ejes de render MW = ejes s&box. Skid = |vel. lateral|; slip = |slip| − MaxSlip (DrawCar.cpp). Marcas: port de `SkidMaker`/`SkidSet` (Skids.cpp): tramos de ≤8 segmentos (se alarga el último si mide <0,25 m o es casi recto, nunca >3 m; si la curva es muy cerrada se corta el tramo), 128 tramos máx. (World.cpp). Cada tramo es un `SceneLineObject` con material copia de `materials/default/default_line.vmat` (`g_tColor` = textura, combo `D_BLENDMODE` = Normal, como hace TrailRenderer por dentro). La intensidad es el **alfa por punto** (interpolado a lo largo del segmento = la transición) y la textura se repite una vez por segmento (ePoly 0..1). Antes se usaba `TrailRenderer` con un solo alfa (el máximo) para todo el rastro → todo salía negro.
- **Marcas en el addon** (tarea 01, 2026-11-20, `MWTireEffects.csx`): port verificado contra PC (`TireState::DoSkids` @ 00745580, `SkidSet::AddSegment` @ 0072b780, `SkidSet::Render` @ 00722140, `RenderSkids` @ 007267c0, `ePoly::ePoly`, `bNormalize`, `WWorldPos::HeightAtPoint`). Hallazgos de PC: la intensidad se guarda con `__ftol2` y se queda el byte bajo → **más de 1,0 da la vuelta** (1,1 → 24), no se limita; `RenderSkids` llama a `GetPixelSize( distancia, 1.0 )` con los argumentos al revés, así que la reducción de alfa por distancia nunca actúa (no se porta); un Δ nulo se normaliza a (1,0,0); SkidSegment guarda el medio ancho en int8 de 1/64 m; los bordes van a la altura del plano del triángulo bajo la rueda y +0,05 m; UV del ePoly (0,0)(1,0)(1,1)(0,1) = u a lo largo; SKID_ROAD es `TEXBLEND_BLEND` (alfa normal), uso modulado. Dibujo: malla por tramo con `mw_addon/skid_road.vmat` = `shaders/line.shader` (textura × color de vértice, sin luz) y `SceneObject.Flags.IsTranslucent = true` (sin eso el motor la mete en el pase de profundidad y se ve azulada/casi invisible: era el fallo del addon, con `complex` además la translucidez salía del canal rojo de la textura). 128 tramos (World.cpp). APROXIMACIONES: se corre en `OnFixedUpdate` (la posición de la rueda solo cambia por paso de física; por cuadro daba Δ = 0 y marcas cruzadas), visibilidad para el orden LRU de borrado = caja delante de la cámara local, sRGB/lineal del motor.
- `Ginsu.cs`, `MWEngineSound.cs`: GINSU portado completo (EA-XA de 19 bytes/32 muestras + síntesis por paquetes de 11 ms con saltos de ciclo). Frecuencias del `.gin` en RPM. RPM sonido: pct=(rpm−idle)/(redline−idle); aems=1000+pct·9000; ginsu = MinRPM + pct·(MaxRPM−MinRPM). Mezcla de `SFXCTL_HybridMotor::UpdateDualMixEng` (torque del sonido ≈ acelerador·100). Salida por `SoundStream` a **48 kHz**: `MWResampler.cs` (sinc con ventana Blackman, 16 coef.) convierte 24 kHz→48 kHz y aplica el pitch (por debajo de la grabación), para que s&box no remuestree (sonaba áspero, "8 bits"). `MWAudio.Configure`: voces en 2D (sin HRTF/oclusión/atenuación; propiedad `Spatial`). La grabación decodificada es correcta (RMS ≈ −6 dBFS, 0,08 % de muestras recortadas en la de aceleración, igual que el decodificador del decomp).
- Sonidos del auto (tarea 02, 2026-11-17). `MWSfxCtl.cs` porta los controladores `SFXCTL_Physics` (RPM 1000..10000 con `PhysicsRPM_Map`, torque = acelerador·100 con smooth), `SFXCTL_Shifting` (completo: curvas de subida/bajada, LFO post-cambio, pedidos de sonidos, pisotón de freno, whine de reversa) y `SFXCTL_Engine` (RPM/torque/volumen del sonido, LFO, embrague < 2500, compresión en crucero, corte). `MWSndUtil.cs`: `cInterpLine`, `cPathLine`, `Average`, `Slope`, curvas de `NFSMixShape` y `g_nArrayCosTable` (= `(int)(32767·cos(i·π/1022))`, verificado contra el decomp), `smooth`, Bézier. `MWEngineSound` corre los controladores en **paso fijo de 60 Hz** (el juego los corre por cuadro) y dispara `SoundTick`; mezcla de `UpdateDualMixEng` con `smooth` lineal (0,2 y 7000 por paso) y promedio de ΔRPM de 4 pasos como el juego. Sonidos sobre la base `MWCarSfx` (init diferido, voces `PcmVoice` de `MWPcm.cs` = muestra AEMS una vez o en loop por `SincResampler`): `MWShiftSound` (CARSFX_Shift), `MWTurboSound` (CARSFX_Turbo), `MWNitrousSound` (CARSFX_Nitrous), `MWRoadNoiseSound` (CARSFX_RoadNoise), `MWWindSound` (CARSFX_WindNoise), `MWTrannySound` (silbido de la caja recta, `CAR_TRANNY` de `CARSFX_GinsuEngine`: solo engineaudio con `Tranny` = tvr_cerb (M3 GTR) y for_mus_gt_a_tranny; Magnitude = |v| m/s·15; Single_Shot durante el cambio). Aproximaciones (marcadas `APROXIMACIÓN:`): salidas del mezclador dinámico (`GetDMixOutput`, datos de SOUND/MIXMAPS) = 0x7FFF; cada módulo AEMS (x86) reemplazado por "id = índice de muestra, pitch 0x1000 = 1"; whine con pitch 0,6–1,6 supuesto; silbido de turbo con volumen × carga y pitch 0,7–1,2 supuestos; nitro: 1 = arranque, 0 = loop, 2 = cola (por la envolvente); viento: 0/1 suaves, 2/3 fuertes, 4 rumble; caja: `CAR_TRANNY.abk` tiene 2 loops (uno por auto, lo elige el módulo con car_class) → `SampleIndex` 0 = la del M3 (confirmado de oído por el usuario; la 1 sería la del Mustang), pitch = Magnitude/600, volumen sube con el pitch, se apaga en 60 ms durante el cambio; `SFXCTL_AccelTrans` no portado (inactivo); los lados izq./der. se suman en mono. El M3 GTR **no tiene turbo** (su `TurboSND` apunta a `turbosfx/default` y `CARSFX_Turbo::InitSFX` se desactiva). El atenuado del motor en el corte (`RedLineEngFactor`) está apagado (`RedlineDuck`) porque falta la muestra de corte de la capa AEMS.
- `MWSkidSound.cs` (sobre `MWCarSfx`): entradas de `CARSFX_Skids`/`SFXCTL_Wheel` portadas exactas (slip normalizado por eje ×200/×81 → ±1023, carga 4000..10000 N → 0..1023, sub/sobreviraje de `Chassis`, entradas del mezclador `max|FB|·32`, `smooth(max|LR|·32, 500)`, `smooth(…, 3000)`). APROXIMACIÓN: módulo FX_SKID no portado → loops `SKID_BIG_MB` 3 (lateral) y 0 (longitudinal) con ganancia = intensidad × VOL del mezclador (VOL_Side 7; max(VOL_Fwd 5, VOL_Back 6)); pitch 0,9–1,1 según velocidad × PITCH_OFFSET (8).
- **Mezclador dinámico** (2026-11-17): `MWMixShape.cs` = `NFSMixShape` completo (10 curvas, Q15↔dB, cents↔pitch, tablas del decomp copiadas por script). `MWMixMap.cs` = `NFSMixMap` + `NFSMixMapState` (PreProcess, Create*, Initialize*Channels, ConnectMixMap, ProcessMixMap con curvas → controles → 3D → eventos AR/ASR/ATR → subcanales → maestros → presets) caminando las palabras del `.mxb` como el juego; punteros = `DmxRef` (arreglo+índice). `MWMixer.cs` = NFSMixMaster + callbacks de EAXSound + SFXCTL que solo alimentan al mezclador: `SFXCTL_MasterVol` (con `AudioSettings::Default`: Master/Speech/SFX/Car 1, música 0,8), `SFXCTL_Physics::UpdateMixerOutputs`, `SFXCTL_Shifting`, `SFXCTL_Engine` (UGL, compresión, Master_Vol), `SFXCTL_HybridMotor` (calculado en MWEngineSound), `SFXCTL_Tunnel`, y los 3D `SFXCTL_3DObjPos` (CarPos = auto+adelante·0,2; RearPos; ruedas ±5 m lado +3 m adelante; viento en círculo de radio (1−v/40)·65 m; distancias/ángulos a la cámara y al auto, Doppler). Se crea solo desde `MWEngineSound` (`UseMixer`). Orden por paso (60 Hz) como `EAXSound::Update`: `SoundUpdate` (UpdateParams + SetDMIX_Input) → `MWMixer.Process` → `SoundTick` (ProcessUpdate + GetDMixOutput). Estados con instancias: eMM_MAIN y eMM_PLAYERCAR = 1, el resto 0. Todos los `DMIX = 0x7FFF` se reemplazaron por las salidas del juego: motor GINSU (obj. 2, VOL 2 y PITCH 4: reemplaza a multiplicar por Master_Vol), caja (obj. 2, VOL 3, PITCH 4), cambios (obj. 3: 1/2 golpe, 3/4 sweeteners, 8 whine, 10 freno; entrada 7), turbo (obj. 4: 1 silbido, 2/3 blow-off), nitro (obj. 5: 1 loop, 2 purge, 3 pitch; entradas 1/2), chirrido (obj. 7), rodadura (obj. 8: salida según loop, asfalto 10), viento (obj. 9: 2/3/4 × velocidad, pitch 5). Probado en el editor: con cámara exterior el rumble del viento queda en −100 dB ("Camera View MAX duck", es así en el juego) y el viento es suave a baja velocidad (fuentes lejos); el nitro sube el pitch del motor ~1 semitono. **Validado contra el juego real** (2026-11-18, `mw_live.py` + `MWMixReplay`, 175 lecturas a 6–140 mph): sin el tramo en pausa (`juego2_sinpausa.jsonl`), 142 elementos idénticos y el resto de los canales del auto con error medio de 0,03–0,3 dB (efecto de leer cada 0,5 s: un subcanal lee el valor del cuadro anterior); los maestros de eMM_MAIN dan −100 dB en el port porque esos objetos (voces, música, HUD) no existen. En el juego el viento también es bajo: ≈ −31 dB a 75 mph, −16 dB a 140 mph. **Verificado contra el código de PC (Ghidra, 2026-11-18):** todo NFSMixMap/NFSMixMapState/NFSMixShape (incluidas CreateMixCtls y CreateSubMixChannels, UNSOLVED en el decomp), las cinco tablas (iguales byte a byte al exe), SFXCTL_MasterVol, _GameState, _Physics, _Shifting, _Engine, _HybridMotor, _Tunnel, _3DObjPos, SndCamera, CARSFX_WindNoise, _Skids y _GinsuEngine. Única diferencia encontrada con el decomp de GameCube: `GetCurveOutput` interpola con `(q & 0x1E) << 9` (GC: `& 0x1F`); corregido (MixShape de MWSndUtil ahora delega en NFSMixShape). Reverb: `g_REVERBFXMODULES` y `bASinTable` se exportan del exe (`reverbfx.json`, `basin_table.json`); seco/húmedo AEMS = estado estable de RVRB_CITYOPEN (tipo por defecto sin zona), con el +1 alterno del húmedo que hace PC; `bASin` portado 1:1 para el ángulo de cámara. Detalle de endianness: el decomp (GameCube) lee `*(short*)&MixData` = 16 bits altos; en el `.mxb` de PC la ganancia base del canal también está arriba (p. ej. 0xFE70 = −4 dB; abajo siempre 0xD8F0), así que se usa `MixData >> 16`.
- **Sonido en el addon (.csx, 2026-11-20):** `MWCarSound.csx` reemplaza a `MWSimpleSound` (borrado el 2026-11-20 junto con `mw_addon/loops/`). Porta a `.csx` todo lo de arriba: `MWSndUtil.csx` (cInterpLine, cPathLine, Average, Slope, smooth, Bézier), `MWSfxCtl.csx` (SFXCTL_Physics/Shifting/Engine), `MWMixShape.csx` y `MWMixMap.csx` (NFSMixShape/NFSMixMap/NFSMixMapState, conversión mecánica + `DmxRef` como clase, sin `out`, estructuras sacadas de NFSMixMap), `MWMixer.csx` (clase, no componente; POV desde `MWChaseCamera.CurrentPov`), `MWCarSfx.csx` (CARSFX_Shift, _Turbo, _Nitrous, _WindNoise, _RoadNoise, _Skids, caja; clases sueltas sin herencia) y `MWCarSound.csx` (paso fijo de 60 Hz, UpdateDeltaRPM, UpdateDualMixEng, UpdateMixerOutputs, orden UpdateParams → ProcessMixMap → ProcessUpdate). Voces = `SoundHandle` (`Sound.PlayFile`, WAV de 48 kHz, bucle por `.meta`). APROXIMACIÓN propia del addon: GINSU sin síntesis (no hay `SoundStream`): `GinsuLoopBank` funde los dos bucles más cercanos (igual potencia) con `SoundHandle.Pitch` = rpm / rpm del bucle (≤ ±1,5 %; por debajo de la grabación baja el pitch como `SetGinsuParams`); se crean y paran voces al moverse la RPM (2 por grabación). Las demás aproximaciones son las de la versión `.cs`, salvo la caja: **`CarSfxTranny` corre el módulo `CAR_TRANNY` real** (2026-11-21) con `MWAems.csx` (intérprete del programa exportado por `aems_sim.py`) y las entradas de `CARSFX_GinsuEngine::SetEngineParams` de PC (004ee3e0: Magnitude = velocidad hacia adelante·15, VOL/AZIM/PITCH_OFFSET/LoPass = salidas 3/0/4/5 del motor, seco/húmedo de SFXCTL_Tunnel, Single_Shot = cambio activo). Lo que hace el módulo: tres reproductores (uno nunca suena); la muestra 0 suena siempre (pitch ≈ 0,22 parado, 1,0 a ~60 km/h, 1,47 a 200 km/h; vol ≈ 0,5·VOL hasta ~250 km/h) y la 1 entra con la velocidad (pitch 0,12 menos); con Single_Shot, a los ~140 ms una envolvente de 4 tramos (619→583→142→0 en ~0,7 s) y dos osciladores bajan ~3 dB y hacen temblar la muestra 0: **no silencia** (la versión `.cs` lo apagaba en 60 ms y usaba pitch = Magnitude/600 con una sola muestra: suposiciones, ya reemplazadas en el addon). Comparado en Play contra el emulador: mismos valores. Probado en Play por script (2026-11-20): acelerar en 2.ª–5.ª, cambios (golpe, LFO, UpDisengage/UpEngaging), soltar (entra la grabación de desaceleración, vol ≈ 9100), derrape (LR 1023), freno, nitro (entrada/salida del mezclador), 33–39 voces activas sin fugas. WAV de comparación: `previews/sonido/addon_motor_{acel,desacel,crucero}.wav` (`sound_previews.py`). Falta que el usuario lo escuche.
- **Capa AEMS del motor (addon, 2026-11-25):** `CarSfxAemsEngine` (MWCarSfx.csx) corre el módulo `Csis::CAR` del banco `engineaudio.BankName_mainRAM` (`CAR_66_ENG_MB_EE.abk` en el M3; `CARSFX_DualGinsuEng::SetupLoadData` lo carga con `SPU_or_EE = 1`) con `MWAems.csx`. `aems_sim.py` ahora decodifica también `sub`, `imul`, `mov ecx`, mín/máx en línea (`cmp eax,ecx; jl/jg; mov eax,ecx`) y las primitivas `divide` y `random` (APROXIMACIÓN: `iSNDrandom` → generador de Python/System.Random); el módulo tiene 813 operaciones, 201 nodos y 8 reproductores. Entradas como `CARSFX_GinsuEngine::SetEngineParams` de PC (004ee3e0; datos Csis::CAR = car_class, RPM, TRQ_ENG, TORQUE, VOL_ENG, VOL_EXH, LFOs, SPU_or_EE, FX_DRY, FX_AMOUNT, AZIMUTH, PITCH_OFFSET, ROTATION, XOVER×3, FILTER×4, MAX_RPM): VOL_ENG = VOL_EXH = (m_EngVolAEMS·salida 1 >> 15) − 0x7FFF; MAX_RPM = m_EngVolRedLine·salida 1 >> 15; RPM = RPM de GINSU (m_GinsuScaledRPM, 1500..7784); TORQUE = torque·10,24; PITCH_OFFSET = (salida 4/4096)·16383 − 0x3FFF; ROTATION = 150 (solo lo pone `SFXCTL_Engine::InitSFX`); FX_DRY = seco − 0x7FFF; FX_AMOUNT = húmedo·salida 1 >> 15; FILTER = salida 5. `MWCarSound.UpdateDualMixEng` agrega la mezcla AEMS de PC (004bd650): THRESHOLDMIX(AEMS) / THRESHOLDMIX_DECEL con `FILTER_SCALE` de la ventana de desaceleración, volumen = mezcla·lerp(DECEL_AEMSVol, AEMSVol)·factor, `m_EngVolRedLine` = AEMSVol·factor, y **`UpdateVolumeRedlining` ya siempre activo** (antes `RedlineDuck`, quitado): en el corte GINSU y AEMS bajan con `RedLineEngFactor` y la muestra de corte sube con `RedLineSampFactor`. Lo que hace el módulo (emulado y visto en Play): acelerando, muestras 4 → 5 → 6 por bandas de RPM (pitch ≈ 0,5–2,2); soltando, 0 → 1 → 2 → 3; en el corte la 7. `make_sound.py` exporta el banco (`AemsEngineBank`, `AemsEngine` → `mw/sound/engine_aems/`); `make_engine_loops.py` lo pasa a 48 kHz y exporta `aems_car_tranny.json` y `aems_engine_<auto>.json`. WAV: `previews/sonido/motor_aems_{acel,desacel}.wav`. Falta que el usuario lo escuche junto con GINSU.
- **Todos los módulos AEMS del auto (addon, 2026-11-30):** cada sonido corre ahora el módulo real de su banco en `MWAems.csx`: golpe de cambio y freno (`FX_SHIFTING_01`, GEAR_MED_Lev3), sweeteners (`CAR_SWTN`, SWTN_CAR_66_MB), whine de reversa (`CAR_WHINE`, CAR_WHINE_00), nitro (`FX_NITROUS` + `FX_PURGE`, los dos de Nitrous_00_MB: `CARSFX_Nitrous::SetupLoadData` carga un solo banco según la mejora; antes la purga usaba Nitrous_01 por error), viento (`FX_WIND`), rodadura (`FX_ROADNOISE`) y chirrido (`FX_SKID`), además de caja y motor. Entradas de cada CARSFX según el decomp (y PC donde se comparó: CARSFX_Shift); límites de los setters de `SND_GEN/*.h`. Cada `new Csis::Clase` = instancia nueva (`MWCarSound.NewModule`); `delete` = `AemsRuntime.Release()` (dispara el destructor de clase del módulo) y `GetRefCount() < 2` = `Finished` (el módulo llamó a `updatedestroy`). Los CARSFX que el juego crea en UpdateParams (cambios, nitro) usan las salidas del mezclador del paso anterior, y `CARSFX_Skids::UpdateMixerOutputs` los valores de FX_SKID del paso anterior, como el juego. `aems_sim.py`: módulos por clase Csis (`module_list`: el siguiente módulo está en +0x3C + 4·(numPlayers + numClassControllers); la clase sale de la referencia de interfaz al classHandle), `mov byte [esi+d], imm` (op 9), primitivas `max`, `counter`, `delayline`, y destructor de clase / `updatedestroy` reales (antes devolvían 0). `MWAems.csx`: lo mismo, y **cada instancia copia el estado de los nodos** (antes dos instancias del mismo módulo —p. ej. los roces de la tarea 05— compartían rampas, envolventes y disparadores). Todos los módulos van en `mw_addon/sound/aems_modules_<auto>.json` (propiedad `MWCarSound.AemsModulesData`). Emulados: viento (capas 0/1 suaves, 2 fuerte, 4 rumble según la intensidad, pitch 0,7–1,5), rodadura (loop 5, pitch del juego), chirrido (lateral 3 con 2 en derrapes leves, longitudinal 0), nitro (arranque 2, loop 0 que sube en ~1 s, cola 1 al soltar), whine (pitch 0,71 a 2000 rpm, 1,0 a 4500), sweeteners y golpe de cambio (muestra = id; el golpe sale a ≈0,48 del volumen pedido). Superficie del chirrido: `simsurface.Aud_Skid_Type` (`SurfaceSkidType`, asfalto 0). APROXIMACIONES que quedan: turbo (el M3 no tiene; `CarSfxTurbo` sigue con la versión anterior), transiciones de rodadura, AccelTrans (PlayAccelSnd/PlayDecelSnd), generador aleatorio, y en los reproductores solo pitch y volumen. **Sin probar en el editor** (estaba cerrado).

Cámara (tarea 07, 2026-11-18): `MWChaseCamera.cs` = port de `CubicCameraMover` desde el código de PC (el decomp no lo tiene): `Update__16CubicCameraMoverf`, FUN_0047cf00 (destinos), FUN_0046b1f0/0046b410 (dirección y marco), GetPov, SetPovType, ScrollDriveCam, TerrainVelocityNoise; `MWCubic.cs` = tCubic1D/3D (Hermite que se retraza cada cuadro) y tTable; `MWCameraData.cs`. Ancla = CDActionDrive/CameraAnchor (velocidad, aceleración longitudinal, deriva, nitro, freno, sobrerrégimen, cambio de marcha). Afuera: el ojo va en un marco con la dirección suavizada (velocidad ↔ frente del auto según Graph 8–13 m/s, duraciones v9 + deriva); ojo/mira se desplazan con la aceleración promediada (5 cuadros, curva ×30, límites de la tabla); FOV 78/90/80/83 (cerca/lejos/capó/paragolpes) +9° con nitro; tirón de cámara al cambiar de marcha (1,5 s); ruido de velocidad (frecuencia/amplitud del exe; freno/nitro/sobrerrégimen la cambian). Paragolpes/capó: matriz del auto, todo instantáneo. Tecla `View` (C) = siguiente cámara SELECTABLE (paragolpes → capó → cerca → lejos); `Duck` (Ctrl) = mirar atrás. Paragolpes no dibuja el auto propio (etiqueta excluida solo en esta cámara). Le pasa el POV a `MWMixer.POV`. Hallazgos: la "cámara en mano" está a 0 para todos los POV (arreglo en .bss) y en asfalto no hay CAMERA_NOISE (solo tierra/pasto/etc.); ImpactCurveV también es 0. FOV: horizontal del juego en 4:3 → se usa el vertical equivalente (Hor+, `HorPlusFov`). En el addon (2026-11-20) la vista se aplica en `Local.IPlayerEvents.OnCameraPostSetup` de Sandbox (posición, rotación, FOV de MW con `FovAxis`; auto oculto en paragolpes: etiqueta propia del cliente en el GameObject de cada pieza + `RenderExcludeTags` de la cámara, y `RenderType = Off` para la sombra; corregido 2026-11-22: antes solo se usaba `RenderType = Off`, que apaga la sombra pero sigue dibujando el auto) y `MWSandboxCar` fija la primera persona mientras se maneja. **Choques (2026-11-22):** port del oyente `Sim::Collision::IListener` de CDActionDrive (FUN_00472460, vtable 0x895130): con m = |ClosingVel| del COLLISION_INFO, OBJECT (>20 m/s, ×0,01) → +0x60, WORLD (>5 m/s, ×0,025) → +0x58, GROUND (>3 m/s, ×0,05) → +0x5C, cada uno min(·,1)·2 s y se queda el mayor; `Update__13CDActionDrivef` los baja con dT y los pasa al ancla ÷2 (+0xAC, +0xB4, +0xB8). `CubicCameraMover` solo lee +0xAC (pared): alarga el suavizado de la dirección y, si en ese cuadro la curva de aceleración pasa de 24, arranca `ImpactCurveH` (el ojo se acerca hasta 25 %·impacto durante 1 s). Suelo/objeto quedan en el ancla sin uso en esta cámara. En el addon: `MWChaseCamera` escucha `MWVehicle.CollisionListeners` en el host, filtra con los umbrales y lo manda con `[Rpc.Broadcast] CameraCollision`. Constantes del exe en `make_camera.py` (`CollisionTimers`). **El sacudón visible (2026-11-23)** es otro sistema, que antes faltaba: `MaybeCameraShake` @ 0064c5f0 (CDActionDrive::Update lo llama cada cuadro con la aceleración del ancla): v = acel·(0,7; 0,7; 1), si |v| ≥ 100 (tope 600) f = (|v|−100)·0,002, amplitud f·0,3+0,1, y si la envolvente actual es menor arranca el `tShaker` (FUN_0064c1d0): magnitud = −normalizar(v)·amplitud, duración f·0,4+0,3 s, frecuencia 11,74; `tShaker::GetValue` da 0 cuando ftol(frec·t) es impar (parpadea) y si no magnitud·envolvente (0x8F7FC8: 1 → 0,7 → 0,5 → 0,4 → 0 en t normalizado); `UpdateCameraShakers` avanza t += dT/duración después de los movers; `ApplyCameraShake` @ 0064c420 (justo después de eCreateLookAtMatrix): t_cám = valor en ejes de la cámara (EA: X derecha, Y abajo, Z adelante), W2C = W2C·T(t)·Rx((t.y+t.z)·−1200)·Ry(t.x·2000) en bAngle (eRotateX/Y y D3DXMatrixMultiply verificados en el exe). Medido: frente a 137 km/h → 540 m/s², amplitud 0,4 m, 0,7 s, la cámara retrocede ~0,35 m y cabecea 2,3° parpadeando. El ruido de cámara (FUN_00467420) usa la misma construcción y ahora va con los ejes del exe (antes eran supuestos). Medido: frente a 137 km/h → temporizador 1,64 s, impacto 0,83, el ojo de la cercana pasa de −5,8 a −4,5 m en 0,25 s y vuelve; a 20° y 121 km/h → 0,36 s / 0,19; paragolpes: el ojo se corre 8 cm. Aproximaciones (marcadas): origen del ancla = fondo de la caja de la física (origen del modelo; el juego usa la matriz del cuerpo, pero las alturas `*_hood` de todos los autos ≈ altura del techo medida desde el piso), colisión con el mundo por trazas de s&box, sin inclinarse ante autos cercanos, sin bajar el ojo dentro de otro auto, superficie fija `asphalt`, la colisión de la cámara con el mundo se aplica antes del sacudón y el ruido (en el juego, después), sin sacudón por explosiones.

Suspensión y movimiento de la carrocería (tarea 14, 2026-11-18):
- **Addon (2026-11-20): paso de 1/60 s.** El juego simula a 1/60 s exacto (`Scheduler::Init(0x3c888889)` en `InitializeEverything`; `Sim::GetTimeStep` = ese valor × escala de tiempo). Sandbox corre el paso fijo a **50 Hz** (`ProjectSettings.Physics.FixedUpdateFrequency`, no se puede cambiar sin afectar a todos), y eso cambia resortes, amortiguadores (`rise = Δc/dT`), neumáticos y `DoSleep`. Ahora `MWVehicle.csx` corre 1 o 2 pasos de 1/60 por paso de s&box (tiempo pendiente acumulado, máx. 4) con la integración completa del juego: `MWBody.IntegratePose` = parte de posición de `RigidBody::DoIntegration` (x += v·dT con la v nueva, cuaternión + ½·(ω·dT)⊗q normalizado, giro alrededor del COG, + `ModifyYPos`). El Rigidbody solo sigue: se le da la velocidad lineal/angular que lleva su centro de masa a la pose de MW interpolada en el instante real. Si s&box cambia esa velocidad (≥ 0,05 m/s o rad/s) hubo contacto: el estado de MW pasa a la pose de s&box con la velocidad de MW + Δv (y `OnCollision` como antes); si la pose no quedó donde se pidió sin cambio de velocidad (≥ 1 in o 1°), fue un teletransporte y se toma la pose de s&box. Medido en Play: tiempo simulado = real, 0 contactos falsos y error de pose 0 manejando; caída de 1,5 m: rebote 9 cm (antes ~55 cm); 3 m: llega al tope (20,3 cm, `BottomOutTime`) y rebota a +3 m/s. `Body.InGroundContact` ya no se borra antes de que lo lea la suspensión. `.csx`: `?.`/`??` que dan `float?` asignado a `float` fallan en Breen (MWCarModel lanzaba "Cannot assign Nullable`1 to Single"): corregido.
- `SuspensionRacer::DoWheelForces` comparado con PC (@ 006aa020) línea a línea: mismo orden, signos, unidades (×175.1268, ×0.0254), digresión de amortiguadores, blowout, barras, tope (`maxDelta` → `ModifyYPos`), carga ×(4·cos−3, mín. 0,3), límite de tracción lateral, guiñada y amortiguado de aterrizaje (×0,5). **Sin diferencias.** Única diferencia de datos: PC suma el RIDEHEIGHT de los tunings a `GetRideHeight` (el port no tiene tunings). `SuspensionRacer::Reset` y `Wheel::UpdatePosition` (tolerancia) también coinciden.
- Contacto (`MWVehicle.Probe`): `WWorldPos::Update` da w = distancia al plano del triángulo (`(P0 − pos)·n`), no la vertical → corregido (Δz·n.z; igual en plano, menos compresión en rampas). Diferencias que quedan (APROXIMACIÓN, tarea 04): sin cara bajo la rueda el juego conserva la cara anterior (`keep_valid`) y deja w = −1, el port pone normal arriba y w = −1000; el juego acepta caras hasta 1 m por encima del punto elevado.
- `SuspensionRacer::DoSleep` (igual que PC) anula la velocidad con |v| < 0,5 m/s, 4 ruedas en el suelo y freno: un auto que cae queda congelado en el punto más bajo del primer rebote (salía con 7,3 cm de compresión en vez de ~2,7). Se agregó `MWVehicle.SetVehicleOnGround` (PVehicle::SetVehicleOnGround: compresión = `Chassis::GuessCompression(peso)`, portada) al empezar y en el reinicio (antes subía 40 in y lo dejaba caer). Además el Rigidbody de s&box se mantiene despierto (al dormirse congelaba la pose).
- `MWBodyMotion.cs` (nuevo): CarRenderConn verificado contra PC: UpdateBodyAnimation (balanceo/cabeceo por g; **en PC la aceleración longitudinal se divide dos veces por 9,8**, así que el cabeceo por frenada/aceleración es chico: ~1° a 2 g), UpdateEngineAnimation (cabeceo al cambiar ShiftAngle·0,95^marcha·rampa(|g|, 0,1–0,5), ×0,25 al bajar; torque/vibración del motor **solo en neutro/reversa o en la largada**, como DrawPerformanceCar), UpdateRoadNoise/AddRoadNoise (en asfalto 0), salto de ruedas traseras al patinar (UpdateTires), UpdateRenderMatrix (roll suma `mRoadNoise.y`, no `.x`: así está en PC; ride = ecar.RideHeight −3,25 in + ruido; tope WheelWell). Solo mueve `MWCarModel.BodyPivot`; las ruedas son hermanas del pivote y no se mueven con la carrocería. Ruedas: z = TireOffsets.z + compresión − altura de manejo + radio de render (antes radio físico), giro limitado a 17°/cuadro. Rotaciones comprobadas: +roll levanta el lado izquierdo, +pitch baja la trompa (= eRotateX/Y). APROXIMACIONES: aceleración medida por paso de física (el juego por cuadro de render), evento de cambio = cambio de marcha de EngineRacer (no se encontró quién manda E_UPSHIFT al render), superficie fija (`SurfaceOverride`), sin pinchazos.
- Probado por script (mundo plano): 1,2 g acelerando → −1,1°; 2 g frenando → +1,0°; 1,7 g lateral → −2,7° (= 2,75°·RenderMotion); cambio a 75 km/h → 0,6°.

Addon de Sandbox (tarea 15, 2026-11-20): **proyecto principal**. `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` = entidad "BMW M3 GTR" (categoría Vehicle) para `facepunch.sandbox`, publicada como `azx.bmw_m3_gtr` (oculta) y probada en el juego real. Los addons no pueden llevar C# compilado: el código es una **copia portada a scripts `.csx`** en `Assets/code/` (física, cámara, modelo, efectos + `MWSandboxCar`, `MWCarSound`, `MWData`, `MWAddonFiles`); los cambios de `Code/MW` hay que portarlos a mano. Reglas de `.csx` en `tareas/00_COMUN.md`; diseño, aproximaciones (choques por Δv, cámara por punto de ojos del asiento, sonido por bucles, marcas por malla) y publicación (los `.csx` se agregan a mano con `tools/sbox/publish_sent_with_scripts.cs`) en `tareas/15_addon_sandbox.md`. Sentado, el jugador apunta a su propio `BaseChair` y Sandbox mostraba "[E] Sit": `MWSandboxCar` vacía `PlayerController.Tooltips` cada cuadro mientras maneja el jugador local (2026-11-22). No se apaga `EnablePressing`, porque bajarse depende de él: Usar sin nada que presionar → `SitMoveMode` (`FailPressing`) → `BaseChair.AskToLeave`.

**Multijugador (2026-11-30):** simula el **conductor**, no el host. `MWSandboxCar` (en el host) le pasa la propiedad del objeto a quien se sienta (`Network.AssignOwnership`; al bajarse `DropOwnership`, y `NetworkOrphaned.Host` si se desconecta) y en el cliente del conductor lee las teclas (`ClientInput.LocalDown/LocalPressed` + `Player.ActionAmounts` para gatillos) → `OverrideControls`. Bajarse también se lee en el cliente del conductor (ver multijugador 02). El dueño copia en `MWNetState.csx` (`[Sync]`) motor, controles, velocidades del cuerpo y por rueda compresión/giro/deslizamiento/dirección; en los demás `MWVehicle` no simula y `MWNetState.ApplyTo` carga esos valores (suavizados ~65 ms) en EngineRacer/SuspensionRacer/MWBody/VehicleContext, así modelo, carrocería, marcas, humo, sonido y efectos funcionan sin cambios (`EngineRacer.SetNetState`). Al recibir la propiedad, `MWVehicle` se resincroniza con la pose de s&box y la velocidad de `MWNetState`. La cámara escucha choques en todos los clientes (dispara solo donde se simula). Probado en el editor solo como host; sin probar con 2 clientes.
Multijugador 02 (2026-12-01): bajarse siendo cliente no andaba porque `BaseChair.AskToLeave` es `[Rpc.Host]` y descarta la llamada si `Rpc.Caller` no es el dueño del jugador, y se llamaba desde el host (`OnControl`). Ahora lo llama el cliente del conductor (`MWSandboxCar.TryLeave`, `Leave.LocalPressed()`); `OnControl` quedó vacío. Sin probar con 2 clientes.
Multijugador 01 (2026-12-01): el modelo, sus piezas, flares, partículas y marcas se crean en ejecución y eran `NetworkMode.Snapshot`: viajaban como copias y un refresco de red borraba los del cliente (modelo que desaparece, ruedas/carrocería quietas, sin flares ni llamas). Ahora son locales (`NotNetworked` + `NetworkMode.Never`, `MWCarModel.MakeLocal`). Sin probar con 2 clientes.
Multijugador 03 (2026-12-01): la compresión ya no viaja por `MWNetState` (quedan giro, deslizamiento, velocidad lateral, tolerancia y dirección por rueda). En los autos ajenos `MWNetState.PlaceWheels` apoya cada rueda con la consulta al suelo del juego (`Tire.UpdatePosition` → `MWVehicle.Probe`) y la compresión de `DoSprings` sin fuerzas (altura de manejo·inclinación + penetración, entre 0 = colgando y `TRAVEL`); también pone `NumWheelsOnGround`, el punto de contacto y `Tire.Load` = fuerza del resorte (APROXIMACIÓN, para la rodadura). Así humo, marcas, sonido y cámara usan el suelo que ve cada cliente. Giro y dirección: sin cambios (`UpdateWheels` con el giro y el ángulo recibidos, suavizado). `MWVehicle.DebugAsProxy` (sin `[Property]`, por script) hace que el host recorra el camino del proxy: en reposo da la misma compresión y carga que la simulación. Sin probar con 2 clientes.
Multijugador 04 (2026-12-01): **la simulación de MW y sus choques solo corren con alguien al volante** (decisión del usuario: opción a). `MWSandboxCar` pone `MWVehicle.HasDriver` = asiento ocupado en todos los clientes (al apagar el componente vuelve a `true`: las pruebas por script siguen andando). Sin conductor (`MWVehicle.Parked`) el auto es un objeto de s&box: el Rigidbody toma la gravedad y la amortiguación del prefab y no corren `DetectCollision`, los oyentes de choques, `MWResetCar` (borra sus migas) ni `MWNetState.Capture`; cada cliente carga un reposo en los objetos de simulación (`MWNetState.ApplyParked`: ralentí, freno de mano, ruedas apoyadas con `PlaceWheels` y rodando a velocidad/radio, sin deslizamiento). El host, al quedar dueño, le da al Rigidbody la última velocidad del conductor y escribe el reposo una vez en `MWNetState` (`WriteParked`). Al subirse: modo MW, `SyncFromSbox` con la velocidad estimada de la pose recibida (`TrackPoseVelocity`, el Rigidbody de un proxy no la tiene; antes se usaba la de `MWNetState`) y `SuspensionRacer.Reset` + `MatchSpeed` de motor y ruedas. Al bajarse con el auto casi quieto queda 0,5 s inmóvil (`ExitHoldSeconds`, `MotionEnabled` apagado): el jugador sale desde dentro de la caja (asiento bajo el piso) y lo hacía mecerse hasta ~15°. Probado en el editor (host): cae y se apila sin contactos de MW, empujado desliza, un auto manejado lo arrastra (el vacío: 0 contactos), subirse en el aire conserva la velocidad. APROXIMACIÓN: vacío desliza como una caja (sin ruedas ni freno; para s&box es un `BoxCollider`). Sin probar con 2 clientes.
Multijugador 05 (2026-12-01): **el sonido corre solo con alguien al volante** y lo calcula cada cliente con lo que llega en `MWNetState`. `MWCarSound` mira `MWVehicle.HasDriver`: sin conductor `Shutdown` corta todas las voces (GINSU, CARSFX, AEMS, choques vía `MWCollisionSound.StopAll`) y suelta controladores y mezclador; al subirse `Init` arranca de cero (estado reiniciado, JSON en caché). Lo que lee el sonido de la simulación: motor (RPM, marcha, NOS, carga de NOS), controles (gas, freno), velocidad (`Context.Speed/AbsoluteSpeed`), por rueda deslizamiento, velocidad lateral, MaxSlip, en el suelo y carga (las dos últimas del trazo local, multijugador 03), dirección delantera y **tracción** (nuevo: `Trac0..3` en `MWNetState`, la rodadura la usa y en el auto ajeno `Tire.Traction` queda en 0). El resto de `MWNetState` lo usan otros sistemas. Choques: los golpes llegan por la RPC de `MWCollisionFx` desde quien simula y el roce por sus `[Sync]`; con el sonido apagado se ignoran. **Costo** (editor, host, 13,3 ms/cuadro sin autos): con el mezclador, 2 autos ya daban 32 ms y 8 autos ~470 ms (espiral: el bucle de recuperación hacía hasta 15 pasos por cuadro). APROXIMACIONES: tope `MaxTicksPerUpdate` = 3 pasos por cuadro; un auto ajeno corre sin el mezclador (es el del auto del jugador, `eMM_PLAYERCAR`; en MW los otros autos son `EAXAITunerCar`/`eMM_AIRACECAR`, sin portar) y se apaga a más de `RemoteMaxDistance` = 150 m de la cámara. Así: 2 ajenos 13,4 ms, 4 ajenos 29 ms, 8 ajenos 59 ms (16 ms sin AEMS: el intérprete de módulos AEMS es lo que queda caro). Sin probar con 2 clientes.
Multijugador 06 (2026-12-01): luces (`MWCarLights`) y escape (`MWExhaustFx`) ya no tienen `[Sync]` propios (`NetBrake/NetReverse/NetNos/NetBlowoff`, fuera): en **todos** los clientes leen freno, marcha y nitro del motor y los controles, que en los demás carga `MWNetState.ApplyTo`/`ApplyParked` (`Brake`, `Gear`, `NosOn`), y el blowoff de `MWBodyMotion.Shifting`, que cada cliente saca del cambio de marcha recibido. Un solo lugar con el estado de red. Quedan propiedades de solo lectura `BrakeOn/ReverseOn/NosOn` (luces; `MWCarModel` usa `BrakeOn` para la textura de freno) y `NosOn/BlowoffOn` (escape). `HidingCar` solo lo enciende la cámara del conductor local (`RunCamera = IsLocalDriver`), así que no apaga los flares de otros autos. Probado en el editor (host) con `DebugAsProxy`: freno, reversa y nitro desde `MWNetState` → 6/6 flares y llamas; cambio 2→3 a 20 m/s → llamas 0,28 s. Sin probar con 2 clientes.
Multijugador 07 (2026-12-01): **los autos de otros jugadores suenan como los autos de IA de MW.** En MW todo auto sin conductor humano local, también el rival online (DRIVER_REMOTE), es `CONTEXT_AIRACER` (`SoundRacer::Construct`) y lo suena un `EAXAITunerCar` de `CSTATEMGR_AICar`. Portado desde el código de PC (difiere del decomp): `MWSndAI.csx` = `SndAITrigger` (004b1040), `SndAIStateManager` (004c4380/004ba7b0/004b14e0, umbrales de 004b1340) y `SfxAIPhysics` = `SFXCTL_AIPhysics` (004c8b40): **la RPM y la marcha del sonido no son las del motor**, se inventan con la velocidad, su variación por paso y la dirección (estados ACCEL/DECEL/IDLE/CURVA; sube por `SND_AI_RPM_Lengths_FINE`·3,02, cambia arriba a 9300, durante el cambio arriba 3000/MaxRPM·10000 + azar(700) + 100 —PC usa 3000 fijo—, abajo 8000; marcha sugerida = v/100 m/s·1,22·8 hasta relaciones − 1). Tablas del exe verificadas con `read_pc_consts.py`. `SFXCTL_AIShifting` = `SFXCTL_Shifting`; `SFXCTL_Engine` sin embrague ni corte (`SfxEngine.IsAI`); `SFXCTL_AccelTrans` no corre en IA. SFX (`CSTATEMGR_AICar::EnterWorld` 004f3000, máscaras 0x91/0x92): **solo motor, turbo y chirrido** (sin cambios, nitro, rodadura, viento ni caja: `CAR_TRANNY` solo en CONTEXT_PLAYER). Motor: con GINSU (`QueueSlots`: menos de 3 motores de IA) `CARSFX_SingleGinsuEng` (solo la grabación de aceleración + capa AEMS, `SFXCTL_HybridMotor::UpdateSingleMixEng` 004bd160) y si no `CARSFX_AEMSEngine` (`CarSfxAiAemsEngine`, 004edd90: solo el módulo Csis::CAR, desplazamiento de pitch por estado ±1500). `MWAiCarSound.csx` = `CSTATEMGR_AICar`: objeto local creado en ejecución, 4 estados, conecta autos a menos de 135 m de la cámara (`CSTATEMGR_CarState::UpdateParams`, sin histéresis) y corre su paso de 60 Hz con **su propio mezclador** (`MWMixer` con eMM_MAIN + 4 instancias de eMM_AIRACECAR; 3D "AI Car Pos" 8–130 m, Doppler). Con mezclador, s&box solo ubica la voz (sin su atenuación). `MWCarSound.RemoteAsAICar` (por defecto sí) vuelve al camino anterior. APROXIMACIONES: dos mezcladores si además manejas (el juego uno); a pie, la cámara hace de "auto del jugador" en el mezclador; cantidad de rivales y GINSU se deciden al conectar cada auto (MW al entrar a la carrera, sin policías = carrera rápida); FILTER del motor AEMS sin `m_DistanceFltr`. Medido en el editor (host, `DebugAsProxy`, autos ajenos andando, 13,3 ms sin autos): 1 auto 13,9 ms (antes 14,1); 4 autos 21,5 ms (antes 25,8); 8 autos 22,8 ms (antes 59,1; suenan los 4 más cercanos, como en MW). Conectar un auto: tirón ≤ 57 ms. La primera vez que suena el motor solo AEMS el editor compila sus WAV (tirón de segundos, solo en el editor). Sin probar con 2 clientes.

Choques (tarea 05, 2026-11-22, solo addon): `MWCollision.csx`, `MWCollisionFx.csx`, `MWResetCar.csx` y la parte de choques de `MWVehicle.csx`.
- **Respuesta**: `Dynamics::Collision::Moment` no está en el decomp (Collision.cpp vacío): portado del código de PC (constructor FUN_00487160, `React(Plane, n)` FUN_00488830 con FUN_00486e30/004886f0/00486da0 y `Tensor::GetInverseWorldTensor` @ 00486bd0). `React` es iterativo: el paso 0 solo mide (cierre, deslizamiento, fricción estática/dinámica) y cada paso i ≥ 1 aplica i/n del impulso −masa·v_n del punto (sin masa efectiva de rotación) + fricción hasta que el punto deja de acercarse; a las velocidades originales se suma lo acumulado con la parte normal × (1 + e). `RigidBody::ResolveWorldCollision` (PC @ 00699410: WALL_FRICTION × WORLD_FRICTION, elasticidad |normal local × WALL_ELASTICITY|, 16 pasos), `ResolveGroundCollision` (GROUND_*; sin ModifyCollision) y `RBVehicle::ModifyCollision(SimSurface)` (PC @ 0068bd60: escala de inercia WORLD_MOMENT_SCALE (3; 1,5; 3), CG.y = 0, jugador de frente: inercia de guiñada × (rampa(nariz, −1, 1)·rampa(cierre, 0, 5)·8 + 1) y elasticidad 0). En el M3 GTR (rigidbodyspecs "racers") WALL/GROUND_ELASTICITY = 0. Datos: `CarSpec.RigidBody` (`make_carspec.py`).
- **Detección (APROXIMACIÓN)** (desde la tarea 14 solo para objetos dinámicos y como red de seguridad, ver "Choques: una sola respuesta" abajo): s&box sigue resolviendo el contacto del `BoxCollider`; si cambió la velocidad pedida, `FindContact` barre la caja (`Scene.Trace.Sweep(Rigidbody, ...)`) hacia −Δv y corrige la normal con un rayo corto (el barrido da normales de arista); el punto (`ContactPoint`) es la cara/arista/esquina de la caja que mira al obstáculo (en los ejes alineados, el punto de s&box si está dentro de la cara, si no el centro: con cara contra cara s&box da una esquina cualquiera y el auto se encabritaba 19°). Suelo si la normal tiene ≥ 0,7 hacia arriba (`GroundNormalMinUp`), si no pared; contra cuerpos dinámicos se queda la respuesta de s&box (React de dos cuerpos no portado) y se informa como OBJECT. Un contacto por paso de s&box (el juego resuelve uno por cuadro en el suelo).
- `COLLISION_INFO` (`CollisionInfo`) → `SuspensionRacer.OnCollision` (ahora con el Info completo; comparado con PC @ 0069e530: 10/40, 7,5², 2,5², mLastGroundCollision) y `MWVehicle.CollisionListeners` (lista de `Action<CollisionInfo>`, host).
- Medido en Play (piso y pared de `BoxCollider`): de frente a 137 km/h se detiene en seco (brazo en el centro del paragolpes, sin rolido); roce a 133 km/h contra pared a 20°: desliza a ~31 m/s, baja a ~98 km/h y se alinea, rolido máx. ~4°; empujando contra la pared, gas + dirección pivota ~17°/s (DoWallSteer); caída de 3 m: golpe de suelo 2,6 m/s sin rebote (antes salía a +3 m/s); de techo apoyado tiembla ±4 cm; de techo desde 2 m se dio vuelta solo (impulso de React en una arista).
- **Efectos** (`MWCollisionFx.csx`): `Effects`/`EffectsCar` (golpe si |v cierre|² > 1, intensidad rampa(impulso, Min, Max); roce con (|v desl.| − Min)/(Max − Min) en 0,1..1, se pausa 0,2 s después; con > 2 ruedas en el suelo y normal·arriba > 0,2 → OnBottomOut/OnBottomScrape en −arriba·dim.y − adelante·0,75·dim.z), `EffectLookup` (registro "default" y luego la cadena de la superficie), `World_OneShotEffect`/`WorldEffectConn::Update` (SolveEffectQuadratic, VisualCullDist, giro mínimo arriba→normal, InheritVelocity) y `EmitterControl::Update` (retardo, ciclos, one-shot; `MWFxEmitter`). M3: pared → `carhitwall` (fxcar_impactl) y `carscrapewall` (fxcs_sc_metal); suelo/panza → `carhitpavement` / `carscrapepavement` (FxCS_Sc_Stone); auto → `carhitcar`/`carscrapecar`. Red: golpes por `[Rpc.Broadcast]`, roce en `[Sync]`. `make_fx.py` escribe `data/fx/collisionfx_<auto>.json` y guarda cada cuadro de las texturas animadas (`<sprite>_f<k>.png`, cuadrícula AnimType×AnimType de GetAnimatedUVs); `EmitterFx` tiene ahora los campos de ciclo y cuadros.
- **Sonido** (`MWCollisionSound.csx`, 2026-11-22): port de la parte de audio de `World_OneShotEffect`/`WorldEffectConn::Update` (AudioQuadratic, AudioCullDist, `ChooseAudioAttributes`: FRONT/REAR si adelante·n < −0,707 / > 0,707, TOP/BOTTOM con arriba·n, si no SIDE; vacío → DEFAULT), `Sound::CollisionEvent` (descripción SD_*, intensidad ·127, `InitAsImpact`: nivel = round(mag·(niveles−1)), variante = contador % n, volumen del nivel), `CSTATEMGR_Collision` (10 estados, `GetFreeState` con `GetCollisionPriority`), `SFXObj_Collision` (entradas 0/1/2/4 del mezclador en el primer cuadro, salidas `eVOL_COLLISION_*` según el tipo; el roce sigue 0,25 s y se corta: el `Owner` del evento nunca se asigna) y `cStichWrapper`/`cSampleWarpper` (vol/pitch locales con azar; pitch × (4096 − pitch de SndParams)/4096 al arrancar —en PC el stitch se toca al principio del `EAXSound::Update` siguiente, con los SndParams de `Play(0,0,0)`, verificado en `cSampleWarpper::Play` @ 004c7a00—; volumen = local·vol del evento cada cuadro). Cada muestra suena con el módulo `AEMS_StichCollision` (`Stich_Collision_MB.abk`): emulado, solo espera `Offset` ms (+40 ms de su grafo) y toca la muestra con ese pitch/vol, así que se hace directo. El roce corre el **módulo real `Csis::FX_Scrape`** (módulo 1 de `FX_Misc_MB.abk`: una muestra en bucle; pitch y volumen por tabla de la intensidad con vaivén aleatorio) en `MWAems.csx` (nuevas primitivas `randomshuffle` y `merge`). Mezclador: `MWMixer` ahora crea el estado `eMM_COLLISION` con 10 instancias (SFXOBJ #0, SFXCTL_3DColPos/3DScrapePos con la instancia en los bits 11..15 del id); eso además activa los "duck" del juego sobre el motor y el viento al chocar. Corre en el paso de 60 Hz de `MWCarSound` (`UpdateParamsHooks`/`ProcessUpdateHooks`); golpes por el `[Rpc.Broadcast]` de `MWCollisionFx` (`HitListeners`), roce por su `[Sync]`. Datos: `tools/make_collision_sound.py`. Probado en Play por script: pared a 20° a 117 km/h → `car_2_wall_side` nivel 2 y golpecitos nivel 0, roce `carscrapewall` (vol del mezclador 10737) que se suelta 0,25 s después; de frente → `car_2_wall_front` nivel 3. APROXIMACIONES: sin azimut/reverb/filtros (2D para quien maneja, 3D para los demás), sin el stream "sweetener" de choques entre autos (`EMomentStrm`), sin la poda de "smokables" repetidos ni el tope de 25 muestras por tipo; `iSNDrandom` → `System.Random`.

**Choques: una sola respuesta (tarea 14, 2026-12-07).** `MWWorldCollision.csx` (nuevo) + `MWVehicle.csx`; datos con `tools/collision_geom.py`.
- **Motor (sbox-public 9693aca, instalado 26.12.01):** desde `.csx` se puede tocar `Collider.Friction/Elasticity/Surface/IsTrigger`, `Rigidbody` (`MotionEnabled`, `Gravity`, `RigidbodyFlags` = solo `DisableCollisionSounds`, `EnhancedCcd`, `InertiaTensor`/`MassCenterOverride`, `Touching` = lista de colisionadores sin punto ni impulso) y `Scene.PhysicsWorld.CollisionRules` (get/set público, pero es de toda la escena: cambiarlo afecta a todos los jugadores y addons). Sandbox ya trae la etiqueta `nocollide_world` (par con `world` = Ignore). No hay forma de recibir contactos sin `ICollisionListener` (no está en `.csx`). Trazas: `Scene.Trace.Box( BBox, desde, hasta ).Rotated( rot )`, `Sphere`, `Ray`, `Sweep( body, ... )` (solo con la rotación inicial) e `IgnoreStatic/IgnoreDynamic/IgnoreKeyframed`: andan en `.csx`.
- **Enfoque elegido: C (mixto).** A (fricción/elasticidad 0) no sirve: s&box igual separa la penetración y frena (segunda respuesta). B (sin choque con el mundo vía `nocollide_world` o reglas) depende de que el mapa y sus props tengan la etiqueta `world` y, si la detección propia falla, el auto atraviesa el piso; las reglas globales tocan a todos. C: **lo estático lo detecta y resuelve MW** dentro de cada paso de 1/60 y **lo dinámico/cinemático (props, otros autos, jugadores) lo resuelve s&box** con colisionadores metidos dentro de la geometría de MW, que no llegan a tocar lo estático antes de que MW saque el auto; la caja de s&box queda de red de seguridad. Nada global, nada que cambie al subirse salvo los colisionadores del propio auto.
- **Geometría** (`collision_geom.py` → `"Collision"` de la ranura `MwModel`): la `CollisionGeometry` del juego. BMW: caja 1 (VsWorld|VsObjects) centro (−0,004; −0,244; −0,001) media (0,934; 0,376; 2,289), caja 2 (techo) (0; 0,384; −0,968) media (0,598; 0,232; 1,308), 6 esferas VsWorld (frente bajo/alto r 0,328, techo r 0,236) y 16 puntos `MeshVsGround` (el más bajo y = −0,56). `MWVehicle.LoadCollisionGeometry` la corre del origen de MW (`Pivot`) al de s&box (`MWCarModel`); `COLLISION_BOX_PAD` (0 en el BMW) se suma a las cajas. Sin datos (autos con modelo propio o autos de MW sin regenerar) usa la caja por defecto de `RigidBody::CreateGeometries` con `HalfExtentsMeters` (las tres banderas y sus 8 esquinas de suelo).
- **Paredes** (`MWWorldCollider.DoBarrierCollision`, port de `DoWorldCollisions` → `WCollisionMgr` → `OnWCollide`): cada primitiva VsWorld se barre (caja girada o esfera) desde la pose del paso anterior (ya resuelta) hasta la actual contra lo **estático** (`IgnoreDynamic/IgnoreKeyframed`); normal con < 0,7 hacia arriba = pared; penetración = lo que falta recorrer sobre la normal; empuje `n·(pen + 1 mm)` y `ResolveWorldCollision` (sin cambios). APROXIMACIONES: una pared por primitiva y paso; si el barrido empieza dentro (giró contra la pared) se barre desde afuera con la última normal (30 pasos); **formas de barrido levantadas** hasta 5 cm sobre los puntos de suelo (`PrepareSweepShapes`: en el juego las VsWorld solo chocan con barreras, y las esferas bajas del BMW llegan ~5 cm bajo el piso; un barrido que empieza dentro del piso no ve la pared); **punto de contacto** = centro del parche (caja: caras que miran a la pared, en los ejes paralelos el punto del barrido si cae dentro de la cara, si no el centro; esfera: centro − n·r). `Geometry::FindIntersection` de PC despacha por una tabla (0x895408) a rutinas sin nombre: no portadas.
- **Suelo** (`DoInstanceCollision2d`, PC @ 006ba510 + decomp): puntos = esquinas de cajas VsGround + malla; tolerancia por velocidad (speedXZ·dT + giro + profundidad, tope al techo, mínimo 0,25 m); rayo vertical por punto contra lo estático (APROXIMACIÓN de `WWorldPos::Update`; superficie asfalto); paquetes ordenados de más a menos profundo y `ResolveGroundCollision` **reacciona con el primero que se acerca y corta** (`break` del decomp, `Tweak_SingleGroundCollisions`); después el cuerpo sube por la normal la penetración más profunda. `leversInContact` → `MWBody.InGroundContact` (lo lee la suspensión el paso siguiente).
- **Orden del paso:** integración (fuerzas del paso anterior) → `OnBeginFrame` → motor, suspensión → `DoWorldCollisions`. Es la misma secuencia de antes cortada en otro lugar: así la pose que se dibuja y se le pide al Rigidbody ya salió de paredes y suelo (antes podía estar metida y la tocaba s&box). `ClearPendingForces` al aparecer/reiniciar/volver a manejar.
- **Colisionadores de s&box** (`BuildObjectColliders`/`ApplyColliderShapes`, hijo local `MWCollision` como el modelo): manejando, una `BoxCollider` por caja VsObjects metida `SboxColliderInset` = 3 cm y con el fondo sobre los puntos de suelo (`MWCollisionGeom.BodyFloorY`: el mayor de los más bajos de cada cuadrante, para que con cabeceo no baje de la línea entre puntos); la caja del prefab se apaga. Sin conductor vuelve la caja entera del prefab (`HalfExtentsMeters`) y se apagan las otras (APROXIMACIÓN: no es del juego).
- **Objetos dinámicos** (`DetectCollision` como antes, con la respuesta lineal de s&box): el giro ya no es el de s&box sino el del juego para ese impulso (`ObjectAngularResponse`): J = masa·Δv en el punto de contacto, inercia × `OBJ_MOMENT_SCALE` (4, 15, 3) y, auto contra auto con más de 2 ruedas en el suelo los dos, CG a la altura del contacto + `Tweak_PlayerCogModifire` (−0,125) (`RigidBody/RBVehicle::ModifyCollision(RigidBody)`). APROXIMACIÓN: React de dos cuerpos sigue sin portar.
- **Depuración:** `RecordContacts`/`ContactLog`/`LogNote`, `OwnWallContacts`, `OwnGroundContacts`, `SafetyNetContacts` (contactos de s&box contra lo estático: deberían ser 0), `StuckSweeps`, `WorldCollisions` (apagarla deja solo la red de seguridad).
- **Medido** (`tools/sbox/test_collisions.cs`, antes → después): de frente ~158 km/h: antes se detenía en seco y después rebotaba en el lugar con 57 contactos de s&box; ahora 0 de s&box, para en seco (43,96 → 0,13 m/s), sale +1,6 m/s hacia arriba y cabecea 7° (la caja 1 toca 0,18 m bajo el CG de `ModifyCollision`). Roce a 20° ~144 km/h: antes 18 contactos de s&box, ~110 km/h, rolido 2,5°; ahora solo MW, baja a ~101–110 km/h, rolido 1,3–1,7°, cabeceo 0,2°. Caída de 3 m: antes la caja de s&box cortaba la bajada (−2,4 → 0) y rebotaba 21 cm; ahora tope de suspensión + 1 contacto de carrocería (−4,7 → −3,4 m/s), rebota ~29 cm con rolido 5,7° y queda quieta a 1,2 s. Aterrizaje (6 m, 25 m/s, 8°): antes un contacto de s&box anulaba la bajada (−15,7 → 0); ahora 5 contactos de carrocería en 5 pasos (−16,2 → −2,5 m/s) + tope de suspensión (`ModifyYPos`) y empuje por penetración; la velocidad de MW nunca sube (el Rigidbody llega a +6,8 m/s por esas correcciones de pose), rolido hasta 11,6° (un solo punto por cuadro). Prop de 100 kg: igual que antes (la empuja, los dos a ~90 km/h). Otro auto quieto: los dos se detienen como antes, cabeceo 3,7° y rolido 2,6° (con el giro de s&box daba 20° y 12°). Vacío: igual (cae y duerme). Red de seguridad: 0 contactos en todo. Costo: 6 autos con y sin la detección propia, sin diferencia apreciable (medida gruesa).
- **Multijugador** (sin probar con 2 clientes): cada conductor simula su auto; el otro auto es un proxy (cinemático) que las trazas ignoran y s&box resuelve con sus colisionadores (cada cliente arma los suyos, `NotNetworked`; el estado manejando/vacío sale de `HasDriver`, igual en todos). Cada conductor ve su propia respuesta (como antes; sin React de dos cuerpos). Physgun con conductor: la simulación se pausa mientras lo agarra (como antes).
- **Reinicio** (`MWResetCar.csx`, ResetCar comparado con PC): tarea cada 1 s, migas (4) si se movió > 2 m con las 4 ruedas en el suelo; volcado (no todas las ruedas, arriba·normal < 0,5, arriba.y < 0,5) > 4 s o fuera del mundo → miga más vieja (`MWVehicle.ResetTo` + `SetVehicleOnGround`), 2 s de invulnerabilidad. La tecla de reinicio usa lo mismo si hay migas. Probado: de techo, a los ~4 s vuelve a la miga más vieja.

Luces y efectos del auto (tarea 11, 2026-11-22, solo addon): `MWCarLights.csx` y `MWExhaustFx.csx` (datos en `CarFxData.csx`; `carfx_<auto>.json` de `make_fx.py` y `Markers` de `make_car_model.py`). Verificado contra PC:
- **Flares** (`CarRenderInfo::CreateCarLightFlares` @ 0074df10, `RenderFlaresOnCar` @ 00742950, `eRenderLightFlare` @ 00505380, `UpdateLightFlareParameters` @ 00502640). Luces encendidas según `PVehicle::OnTaskFX` @ 006703b0 (no está en el decomp): `GlareOn(LIGHT_HEADLIGHTS)` cada cuadro salvo en NIS (**faros siempre encendidos**), freno con `fBrake > 0` (jugador; sin jugador tras 0,5 s), reversa con la transmisión. Intensidades: faros 1; traseras **0,5 siempre** y +16 (`BrakeLightScaleFactor`) al frenar; reversa 1+16; todo limitado a 1. Por capa de `light_flares_cg`: I = (dir. de la luz · dir. a la cámara)^Power × intensidad, tamaño = lerp(MinSize, MaxSize, I) × clamp(z de vista / H, MinScale, Maxscale), corrido ZBias m hacia la cámara, color = I·colour·255, alfa = 2·I·colour.a·255·fundido (distancia² 32000→40000), giro FlareSweep (240°)·x de pantalla. `eView::H` = (ancho de ventana/2)/tan(FOV horizontal/2) (FUN_006be9f0). Hallazgos: el faro tiene 2 capas (headlight_inner con alfa 0 = invisible pero define el tamaño; headlight_outer) y **en PC los vectores derecha/arriba se escalan y giran en el lugar, así que la 2.ª capa mide tamaño₁·tamaño₂** (outer tiene MinScale 1 > Maxscale 0,015: factor fijo); `local_344` (z/H) también se va limitando capa por capa. Freno = brakelight_inner (textura HEADLIGHTGLOW), reversa = reverselight_inner (OUTER). En el M3 los marcadores son LEFT/RIGHT_HEADLIGHT, _BRAKELIGHT (BASE) y _REVERSE (BASE y KIT00_BODY, misma posición: se usa uno). Dibujo: un `ParticleEffect` aditivo por textura (sprites mirando a la cámara, recreados cada cuadro); el sprite aditivo de s&box es `SRC_ALPHA, ONE` como D3D, el alfa del vértice se aplica al color.
- **Estela con nitro** (`VehicleRenderConn::RenderFlares` @ 00744e20): 3 últimas matrices de render; con `NOSstate` y |v| > 0,2 m/s, 3 tramos × `FlareDiv` (8) posiciones con `RenderFlaresOnCar(..., force 8, flags 2)` = solo las luces de freno (tipo 1). Los tramos son viejo→medio, nuevo→viejo y medio→nuevo (así está en PC). Cubre los 2 últimos cuadros de render: su largo depende de los FPS, igual que en el juego.
- **Llamas** (`CarRenderConn::UpdateEffects` @ 007561c0, `VehicleRenderConn::Effect::Update` @ 00744a50, `OnLoaded`): un efecto por marcador EXHAUST/LEFT_EXHAUST/RIGHT_EXHAUST; en el M3 **los dos están en el lado derecho** (escape lateral bajo la puerta, apuntando afuera y atrás). Con nitro → `ecar.NOSEffect` (`fxcar_nos`: emcar_nos_fire aditivo 500/s, vida 0,075 s, 6 m/s por el eje Z del marcador; emcar_nos_glow = humo). **Al cambiar de marcha**: no es azar; con CF_BLOWOFF (el M3 lo tiene: `engine_upgrades` = 0) y `mShifting != 0` sale el mismo `NOSEffect` mientras dura la animación de cambio (`UpdateEngineAnimation`: solo con > 10 m/s y en 1.ª o más; 2,25°/8 °/s = 0,28 s). `MissShiftEffect` (Fire, one-shot) no se porta: nadie manda `E_MISS_SHIFT`. Corta a 80 m de la cámara (`Tweak_MaxDistanceForVehicleEffects`). `MWParticles.csx` ahora porta las ramas de `Emitter::SpawnParticles` con `Speed` (GetConeVelocity / GetDiscVelocity) y `EliminateUnnecessaryRandomness` (velocidad sin girar); el humo de neumáticos no las usa (Speed 0, EUR 0).
- Red: el host copia freno, reversa, nitro y blowoff a `[Sync]`; cada cliente dibuja con su cámara. Sin flares propios con la cámara que no dibuja el auto (`RenderCarPOV`, `MWChaseCamera.HidingCar`).
- APROXIMACIONES (marcadas): orden de argumentos de `__CIpow` (se usa dot^Power), signo del giro FlareRot, ejes de giro de `GetConeVelocity`, velocidad del auto medida por cuadro con la posición, todo auto en Sandbox cuenta como de jugador, visibilidad solo por distancia, reversa duplicada elegida sin la tabla de ranuras, sin reflejos (`FLARE_REFLECT`) ni haz de faros en el suelo (`RenderTextureHeadlights`).
- Probado en Play por script: 6 flares, 2 escapes; faros con destello azulado de frente, traseras rojas siempre, freno y reversa (blanco); llamas en cada cambio (> 36 km/h) y con nitro (partículas a y = −0,84 m, lado derecho); estela roja de las traseras con nitro (52 flares por cuadro).

HUD (tarea 08, 2026-11-20): `MWHud.csx` en el hijo "Hud" del prefab (con `ScreenPanel`). Port de `Tachometer::Update` (aguja `CalcAngleForRPM` 66°..294° sobre `ChooseMaxRpmTextureNumber`, letra de marcha y color 0xFF/0x88 al cambiar, luz de cambio con potencial > 1), `Speedometer::Update` (tres dígitos con su lógica de visibilidad, km/h o mph), `NitrousGauge` (máscara girada `nos·−175+175`, scripts del ícono: sin nitro / gastando / disponible), `TurboMeter` (`CalcNeedleAngle(psi, −45, 45)`, visible si `InductionType != None`, como `FEngHud::SetHasTurbo`) y `HudResourceManager::ChooseLoadableTextures` (textura de líneas y giro de la zona roja: 145° para el M3, 9500/8500 rpm), con los valores que pasa `LocalPlayer::UpdateHud` (PC @ 006f13f0). En PC el HUD de carrera siempre carga `HUDS_Custom_XX.bin` (`GetCustomHudTexPackFilename` @ 0058c8b0; 00 = de serie). Dibujo: `PanelComponent` con un `Image`/`Label` por objeto de FEng (en `.csx` no hay Razor ni `HudPainter`); multiimagen (`cFEngRender::RenderMultiImage` + `rotate_uvs`: alfa de la textura × alfa de la máscara con las UV giradas alrededor de PivotRot) compuesta en CPU solo en los píxeles con alfa (~1100 de 16 384). Red: el host copia RPM, velocidad, marcha, potencial, cambio, nitro y PSI a propiedades `[Sync]`; se dibuja solo para `MWSandboxCar.IsLocalDriver`, con el fundido de 600 ms del grupo raíz. Probado por script en Play (idle, 1.ª–6.ª, 164 km/h, nitro al 52 %, luz de cambio en manual). APROXIMACIONES (marcadas en el código): fuente TAC_NUMBERS no portada (texto del motor en celdas de 17 unidades), aguja con las RPM del motor (el juego usa las del sonido, `ICarAudio::GetRPM`), `hasGoodEnoughTraction` = true, sin largada perfecta ni piezas de HUD, anclado abajo a la derecha.

Escena `minimal`: suelo 400×, auto "BMW M3 GTR" con MWVehicle, MWCarModel, MWTireEffects, MWEngineSound, MWSkidSound, MWShiftSound, MWTurboSound, MWNitrousSound, MWWindSound, MWRoadNoiseSound (la caja azul vieja "Body" está desactivada), cámara con MWChaseCamera.

Controles: W/S gas/freno (reversa automática), A/D, Espacio freno de mano, Shift nitro, R reiniciar, rueda del ratón = cambios.

Ajustes del jugador (tarea 18, controles 01, 2026-12-03): página en el menú de utilidades de Sandbox, **NFS Most Wanted →
BMW M3 GTR** (`MWSettingsPage.csx`, hereda `UtilityPage`; Sandbox la encuentra por tipo, no va en el prefab). Un
`UISheet` de Sandbox dibuja `MWControlsSettings.csx` (`PropertiesAndButtons`): un selector de teclas del juego por
acción (12: gas, freno, izq., der., freno de mano, nitro, subir/bajar marcha, cámara, mirar atrás, reiniciar,
bajarse), el interruptor **Manual Transmission** y el botón **Reset to Defaults** (borra el archivo; la página rearma
la hoja porque los controles no releen el valor solos). Se guarda por jugador en `FileSystem.Data`,
`nfsmw_bmw_m3_gtr_controls.txt` (`<id>.key`, `<id>.action`, `opt.manual`). `MWControls.csx` es el lado del auto y el
**único lugar** con ids y valores por defecto (las acciones de Sandbox que tenía `MWSandboxCar`/`MWChaseCamera`:
Forward, Backward, Left, Right, Jump, Run, SlotNext, SlotPrev, View, Duck, Reload, Use; caja manual = no): instancia con
caché que relee el archivo como mucho cada 1 s (`Get( MWControls.Gas )`, `ManualTransmission`, `Invalidate()`). Sin
campos `static` (todo por instancia). Textos solo en inglés (los títulos son atributos y la carpeta `Localization` del
addon no se publica). La caja (`ManualTransmission`) la conecta la subtarea 03.
Probado en el editor (Play): la página arma sus 12 selectores + interruptor + botón, guardar/leer/restablecer andan y
`MWControls` ve el cambio.
Controles 02 (2026-12-03): **el auto y la cámara leen las teclas de `MWControls`**. `MWSandboxCar` perdió sus 10
propiedades `ClientInput` (los valores por defecto viven solo en `MWControls`) y `MWChaseCamera` sus `ChangeCameraAction`/
`LookBackAction` (también quitadas del prefab); cada uno tiene su instancia de `MWControls` y lee con
`LocalDown`/`LocalPressed` en el cliente del conductor (un cambio en la página llega en ≤ 1 s). Mando: si la asignación
es una acción de Sandbox, gatillos y stick siguen siendo progresivos (`Player.ActionAmounts`); una tecla suelta vale 1.
Teclas repetidas: no se bloquean (las dos acciones se activan juntas); la página muestra "Same key: …" arriba de la
hoja (`MWControls.Duplicates`: compara la tecla, o la tecla que Sandbox tiene en esa acción por
`Input.GetButtonOrigin`, así `W` choca con `Forward`). Bajarse: `TryLeave` sigue exigiendo 0,5 s sentado, así la tecla
con que se sube (Use de Sandbox) no baja al instante si se deja igual. `MWVehicle.ReadInput` (camino viejo, apagado en el
addon) quedó con sus teclas fijas. Probado en el editor (Play): con `nitro.key=w` y `leave.key=q` en el archivo, el auto
y la cámara cargan esas asignaciones y la página avisa "Accelerate, Nitrous". Falta probar manejando (teclas y mando).
Controles 03 (2026-12-03): **caja manual**. En MW la opción es `PlayerSettings::Transmission` (`TRANSMISSION_MANUAL`) y
solo la lee `InputPlayer::IsAutomaticShift` (PC @ 0068d090: IA al mando → automática; ajuste manual → manual; estilo
drag → manual), en cada llamada (cambiarla en pausa vale al momento). Efectos, todos ya en el port: `EngineRacer::
DoShifting` (PC @ 006af670) no llama a `AutoShift` (ni pasa solo de N a 1.ª; en el corte se queda cortando), e
`InputPlayer::DoShifting` (PC @ 0069ce20) usa `ITransmission::Shift` = `DoGearChange` sin las restricciones de
`SportShift` (se puede bajar de 1.ª a N). La reversa es la misma `DoAutoReverse` en los dos modos. El evento
`EPlayerShift` (su `automatic` no lo lee nadie; el manejador @ 0063a890 solo avisa al render de subida/bajada) y la luz
de cambio con cambio perfecto/fallido son de `EngineDragster` (drag), no de `EngineRacer`: en circuito no cambian con
la caja. Nada de sonido ni cámara depende de la caja. Lo nuevo: `MWSandboxCar.ReadDriverInput` pone
`MWVehicle.AutomaticShift = !MWControls.ManualTransmission` en el cliente del conductor (el ajuste de quien maneja; al
cambiar de conductor vale el del nuevo; un cambio en la página llega en ≤ 1 s), y `MWVehicle.Shift` agrega el tope de
la largada de `DoShifting` (staging: no pasa de 1.ª). Probado en Play por script: en manual, 1.ª a fondo se queda en
8500 rpm con potencial Up sin cambiar; `Shift(+1)` → 2.ª; `Shift(−1)` ×2 → N; freno parado → R y a −30 m/s; `Shift(+1)`
en R no hace nada; gas → sale a 1.ª; archivo en automática → `AutomaticShift` vuelve a true.

## Operar el editor (sbox-cli)

- `"C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"`, ejecutar desde la carpeta del proyecto abierto en el editor (hoy el addon). Cómo probar en Play dentro de Sandbox y los problemas conocidos (prefab en caché, no usar `Game.Scripting.LoadFiles`): `tareas/00_COMUN.md`.
- `--call editor_status`, `compile_status`, `play_start`, `play_stop`, `camera_screenshot`, `read_console`, `run_csharp {"path": ...}`.
- Tras editar la escena por script: `Editor.SceneEditorSession.Active.HasUnsavedChanges = true` antes de `save_scene` (si no, no guarda).
- APIs sin documentar se consultan con reflexión vía `run_csharp`.

## Hallazgos

- `GripFactor = 2.5` confirmado en speed.exe. Otras constantes de SuspensionRacer/EngineRacer coinciden con el decomp.
- PC: `ComputeLateralForce` multiplica por `pLatForceMultipliers[2]` (0x8F8A98+8, entero). En disco vale **-2** (sabotaje DRM); el código protegido lo corrige al arrancar. Se asume 1.
- Paso de simulación no está en el decomp: se asume 60 Hz.
- El M3 GTR de MW usa la grabación de motor del **TVR Cerbera** (`engineaudio` = `tvr_cerb`, banco CAR_66).
- Agarre muy alto en curva (~4 g a 85 km/h) sale de los datos: downforce lineal `speed·2·AERO_COEFFICIENT·1000`.

## Base de vehículos (enfoque desde 2026-12-06)

El addon pasa a ser una base de vehículos con la física de MW (como simfphys/WAC); el BMW M3 GTR queda como auto de
ejemplo incluido. Tareas nuevas en `tareas/README.md` (cada una con modelo y esfuerzo; las viejas 01–18 se borraron y
siguen en git, commit `1a701c6` y anteriores). Qwen local (`qwen2.5-coder:7b`, Ollama) se usa para tareas mecánicas,
siempre supervisado por un chat de Claude (tarea 01).

- **Distribución** (tarea 02): decidida, ver "Base de vehículos: distribución" abajo.
- **Diseño** (tarea 03): decidido, ver "Base de vehículos: diseño" abajo. Nombre de la base: **MW Vehicle Base**.
- **Definición de auto** (tarea 04, 2026-12-06): implementada, ver "Base de vehículos: implementación de la definición".

## Base de vehículos: distribución (tarea 02, 2026-12-06)

### Decisión
**Un addon base de Workshop con todo el código, los datos comunes y los autos de MW que hagamos nosotros (el BMW y los
que vengan, tarea 10). Los autos de terceros son addons aparte que traen solo su prefab, su `.sent` y sus datos, y
usan las clases de la base sin copiarlas** (como simfphys). Condición: quien hospeda la partida tiene que tener la base
suscrita y activada; el motor no la instala solo (ver evidencia). Por eso el addon de un auto declara la base como
"ítem requerido" en Steam y trae un aviso propio si la base no está cargada.

Descartadas:
- **Cada auto copia los componentes en su addon:** todos los `.csx` montados van a un solo espacio de nombres por ruta
  (`code/mwvehicle.csx`). Dos addons con la misma ruta → queda uno solo, sin aviso, y un auto corre con la versión de
  la base que trajo otro auto. Con rutas distintas y las mismas clases, el resultado no está probado (ver pendientes)
  y el prefab no sabría a cuál `MWVehicle` se refiere. Renombrar todas las clases por auto es inmanejable (~45
  archivos por auto, dos páginas de ajustes, dos HUD).
- **Paquete de sbox.game (`sent`) con dependencia:** `Cloud.Load` sí instala las `PackageReferences` de un paquete
  del backend, pero publicar un asset no las llena: lo que el asset usa de otro paquete va a `EditorReferences` y se
  **copia** dentro (`ProjectPublisher.AddCodePackageReference` instala el asset ajeno y lo agrega al manifiesto). No
  encontramos forma de que un `.sent` dependa de otro paquete sin copiarlo. El paquete `azx.bmw_m3_gtr` (`sent`) puede
  seguir existiendo como "BMW suelto", pero no sirve como base para otros (decisión de la 12).
- **Un solo addon con todos los autos y sin autos de terceros:** es lo que hacemos con los autos de MW, pero cerrarlo
  a terceros contradice el enfoque de "base de vehículos".

### Qué va en cada paquete
- **Base** (el addon actual, ítem 3843708092): todos los `.csx` (`code/`), los datos comunes (mezclador y `mixmap`,
  HUD, texturas de partículas y marcas, sonidos de choques y CARSFX comunes, cámara si es común), la página de ajustes y
  los controles, y los autos de MW nuestros completos (BMW hoy). Su `.sbproj` no cambia de `Ident` ni de ítem (la 03 y
  la 12 deciden el título).
- **Auto de tercero** (addon aparte, `ParentPackage: facepunch.sandbox`): prefab con los componentes de la base por
  nombre de tipo + `MWCarDefinition` (tarea 03/04), `.sent`, sus datos (JSON empaquetado en `.csx` de comentario),
  modelo, materiales y sonidos. **Nada de la base**: ni `.csx` de `code/`, ni datos comunes. **Todas sus rutas bajo
  una carpeta propia** (p. ej. `mwcar_<org>_<auto>/...`), porque comparte el sistema de archivos con la base y con
  otros autos. Lleva un `.csx` chico con nombre de clase único (`<Auto>BaseCheck`) que, si
  `TypeLibrary.GetType( "MWVehicle" )` es null, avisa "falta la base de NFSMW" (sus scripts sí cargan aunque falte la
  base). En Steam marca la base como ítem requerido.
- Los autos de MW nuestros siguen la misma regla de rutas (el nombre interno del auto ya va en cada archivo:
  `bmwm3gtre46`), así que un auto nuestro se puede sacar a su propio addon más adelante sin cambiar código.

### Evidencia (motor 26.12.01, leída en el editor por reflexión y en el código de Sandbox)
1. **Scripts de varios paquetes:** `Game.Scripting` es un solo `Sandbox.ScriptSystem` por partida con un solo ensamblado
   (`Sandbox.Game.Scripts`). En el editor tenía a la vez nuestros `.csx` (`code/` y `mw_addon/data/`), los de Sandbox
   (`postprocess/`, `tools/`) y los del Cessna de Junior (`scripts/*.csx`), con 208 tipos en el espacio global. Las
   claves son la ruta relativa sin paquete (`_namedFiles`: `code/mwvehicle.csx`). Por eso un prefab de otro addon
   encuentra `MWVehicle` por nombre si la base está montada, y Junior prefija sus clases (`JuniorsControls`). Los
   clientes usan los scripts del host (`GlobalContext.ReceivesNetworkScripts`, `ScriptSystem.ReceivesNetworkFiles`).
2. **Cómo se montan los addons:** al cargar un juego con `AllowsAddons`, el host llama
   `WorkshopAddons.GetEnabledAddonsAsync` (ítems **suscritos** con etiquetas `addon` y `target_ident:facepunch.sandbox`
   que el usuario no desactivó) y monta cada uno con `WorkshopItems.LoadAsync( id, "addon" )` (IL de
   `GameInstance.LoadAsync`). `WorkshopItems.InstallItemAsync` solo comprueba que el ítem sea addon de este juego y lo
   monta: **no mira dependencias**. Los ítems requeridos de Steam (`Storage.QueryItem.Children`) solo los usa
   `WorkshopServerItems.ExpandCollectionsAsync` (servidor dedicado). Los clientes montan los addons del host
   (`WorkshopItems.LoadAsync` con `Networking.IsClient`; `GetMountedAddonIds`). El menú de entidades de Sandbox
   (`EntityListCloud`) lista los `.sent` montados (`ResourceLibrary.GetAll<ScriptedEntity>()`) y los paquetes `sent` de
   sbox.game (`EntitySpawner`: `Cloud.Load<ScriptedEntity>( ruta, true )`).
3. **Dependencias de paquetes del backend:** `PackageManager.InstallAsync` → `InstallDependencies` →
   `Package.EnumerateInstallDependencies` = `PackageReferences` del backend (`RemotePackage.UpdateFromDto`), con orden
   por referencias y aviso de ciclos (`Package.SortByReferences`). Consultados: `azx.bmw_m3_gtr` (tipo `sent`),
   `facepunch.sandbox`, tres mapas: todos `PackageReferences = []`; `facepunch.construct` tiene cientos de
   `EditorReferences` (assets usados, copiados).
4. **Junior:** el Cessna (ítem 3848484778) es un addon autocontenido (`scripts/*.csx`, `CodePackageReferences: []`);
   no reparte código. El addon "Rust Vehicles" (3842105935) es un solo addon con 14 vehículos.
5. Código de Sandbox para leer (no copiar): `workshop/content/590830/3832911306/.bin/package.facepunch.sandbox.cll` es
   gzip con los fuentes en JSON (`"Text"`, `"LocalPath"`). IL del motor: reflexión con `run_csharp`
   (`MethodBody.GetILAsByteArray` + `Module.ResolveMember`).

### Respuestas a las preguntas de la tarea
1. **¿Un addon puede depender de otro?** En código, sí: comparten clases si los dos están montados. Como paquete, no
   hay dependencia automática para addons del Workshop: el usuario (el host) tiene que suscribirse a los dos.
2. **Mismos `.csx` en dos paquetes:** misma ruta → uno tapa al otro sin aviso (claves por ruta; ya visto con el `sent`
   publicado tapando archivos locales). Distinta ruta y misma clase: **sin probar** (la prueba en el editor compartido
   quedó bloqueada por permisos; ver pendientes). En cualquier caso, copiar la base en cada auto queda descartado.
3. **Junior:** no lo resolvió; un addon por vehículo, todo adentro.
4. **Datos por ruta:** `FileSystem.Mounted` es la unión de todo lo montado, así que un auto lee archivos de la base y
   la base del auto (`MWData.Text` con ruta). Cuidados: (a) rutas únicas por auto; (b) el prefab del auto no debe
   referenciar recursos de la base (`ScriptResource` apuntando a un `.csx` de la base): al publicar, el editor
   copiaría ese archivo al addon del auto con la misma ruta → choque del punto 2. Lo común lo carga la base por su
   cuenta; el auto solo referencia sus archivos. `MWAddonFiles` del auto lista solo lo suyo.
5. **Versiones:** Steam actualiza la base sola a todos. Un auto hecho contra una base vieja se rompe si la base
   renombra o quita un componente, una propiedad `[Property]` que el prefab guarda, o un campo del formato de datos
   (el prefab guarda tipos y propiedades por nombre: lo que no existe se pierde en silencio). Reglas para la base:
   no renombrar ni quitar lo que usa un prefab de auto (solo agregar, con valor por defecto); `MWCarDefinition` con
   `FormatVersion` y la base con una constante de versión: si el auto pide una versión mayor, aviso en consola y en el
   HUD. Los cambios que rompen se anotan en las notas de parche del Workshop.

### Addon de prueba `mwtest_rx8` (2026-12-06)
Para la prueba real se armó `nfsmw_handling_addon/mwtest_rx8/` con `tools/make_test_rx8_addon.py`: proyecto addon
aparte (`Ident mwtest_rx8`, `ParentPackage facepunch.sandbox`, sin ítem de Workshop todavía) con solo cuatro archivos
propios bajo `Assets/mwtest_rx8/`: el manejo del RX-8 de MW (`rx8.json` + su `.csx` de comentario; 1631 kg, 192 Nm,
corte a 9000 rpm, contra 1300 kg y 467 Nm del BMW), el prefab y el `.sent`, y `MwTestRx8BaseCheck` (busca `MWVehicle`
por nombre con `TypeLibrary.GetType`; si falta, aviso en consola y texto sobre el auto 15 s; `Analyze` sin errores).
Modelo, sonido, efectos, cámara y HUD son los del BMW, leídos de la base por las rutas del prefab (20 recursos), que
no existen en el proyecto de prueba y por eso no se copian al publicar. Se ve como el BMW pero maneja como el RX-8.
El sonido es el del BMW con un motor que llega a 10 000 rpm (puede sonar raro arriba: no es parte de la prueba).
**Resultado en el juego real (2026-12-06, el usuario):** publicado con `tools/sbox/publish_mwtest_rx8.cs` (Workshop,
no listado). Sin la base: el `.sent` aparece y muestra el texto "Falta el addon base" encima. Con la base: aparece el
BMW manejando con las estadísticas del RX-8. Confirma la decisión: un addon aparte usa las clases y lee los recursos
de la base sin copiarlos, el editor publica un prefab con componentes que no conoce, y el `BaseCheck` funciona.

### Riesgos
- Auto sin base (el jugador se suscribe solo al auto): el auto aparece sin componentes; lo cubre el `BaseCheck` y el
  ítem requerido de Steam (Steam suele avisar al suscribirse desde la página web, sin probar; el menú del juego no
  los instala: evidencia 2).
- Choques de rutas o de nombres de clase con otros addons de Sandbox: nuestras clases ya llevan prefijo `MW` salvo
  algunas (`CarSpec`, `Tire`, `Gear`, `Table`, `U`, `V3`...); decidido en la 03: se prefijan todas en la 04.
- Todo lo de arriba sale del código del motor de hoy; el juego real puede diferir. Falta la prueba con dos addons
  reales (pendientes).

## Base de vehículos: diseño (tarea 03, 2026-12-06)

### Resumen
- Nombre de la base: **MW Vehicle Base** (elegido por el usuario). Cambian títulos y textos; el `Ident`
  (`nfsmw___bmw_m3_gtr`), la carpeta y el ítem del Workshop 3843708092 **no** cambian.
- Un componente **`MWCarDefinition`** en la raíz del prefab junta todo lo que es del auto. Los demás componentes no
  tienen rutas ni datos propios: leen de la definición.
- Cada dato del auto es una **ranura** (`Handling`, `CarFx`, `Sound`…). Se toma (1) del recurso propio del auto
  (`ScriptResource` de la definición) o, si falta, (2) del auto de MW de la base que nombra `BaseCar` (`SoundCar` para el
  sonido), por ruta fija `mw_addon/cars/<auto>/<ranura>.csx`. Así el auto mínimo es "mis estadísticas + todo lo demás
  como el BMW", y nunca referencia archivos de la base.
- Dos tipos de auto según `ModelType`: **`Mw`** (malla y marcadores de MW, como hoy) y **`Prefab`** (modelo de s&box;
  carrocería, ruedas, luces y escapes son hijos del prefab con nombre fijo). Solo cambia `MWCarModel`; física, sonido,
  cámara, red, choques y HUD son iguales para los dos.
- Lo común lo carga la base sola por ruta (`mw_addon/common/*.csx`): mezclador, HUD, sonido de choques, roce.
- Prueba (2026-12-06): `FileSystem.Mounted.ReadAllText( "mw_addon/data/...csx" )` anda en el editor, y la copia
  instalada del ítem 3843708092 (`steamapps/workshop/content/590830/3843708092/`) guarda los `.csx` de datos como
  archivos sueltos (`mw_addon/data/*.csx`, `code/*.csx`): el addon montado los tiene en su sistema de archivos. Falta
  confirmarlo leyendo por ruta en el juego real (ver pendientes).

### `MWCarDefinition` campo por campo
Todos `[Property]`. Los nombres son **permanentes** desde que un auto de tercero los guarde (regla de la 02: solo se
agrega, con valor por defecto). Los valores iniciales son literales (regla de `.csx`); el enum no lleva inicializador
(su primer valor es el por defecto).

| Campo | Tipo | Por defecto | ¿Obligatorio? | Qué es → quién lo lee |
|---|---|---|---|---|
| `FormatVersion` | int | 1 | sí (lo pone la herramienta) | Versión del formato con que se hizo el auto. Si es mayor que `MWBaseInfo.FormatVersion` (constante de la base): aviso en consola y texto sobre el auto (como el `BaseCheck`), y el auto intenta andar igual. |
| `CarId` | string | "" | sí | Id único: minúsculas, dígitos y `_` (`bmwm3gtre46`, `azx_rx8`). Autos de MW = nombre de la colección. Mensajes y nombres en ejecución. |
| `DisplayName` | string | "" | no | "BMW M3 GTR". Mensajes (y menú/HUD si algún día hace falta). |
| `BaseCar` | string | "bmwm3gtre46" | no | Auto de MW **de la base** del que salen las ranuras que el auto no trae. En un auto de MW de la base = él mismo. |
| `SoundCar` | string | "" | no | Auto de MW de la base para `Sound` y `SoundModules` si el auto no los trae ("suena como el Porsche"). Vacío = `BaseCar`. |
| `ModelType` | enum `MWModelType { Mw, Prefab }` | `Mw` | — | `Mw`: `MWCarModel` arma la malla de `MwModel` + `MwMesh`. `Prefab`: hijos del prefab (ver "Tipo Prefab"). |
| `Handling` | ScriptResource | — | no (cae a `BaseCar`) | Estadísticas: `CarSpec` (`data/cars/<auto>.json`) → `MWVehicle` (y por él suspensión, motor, choques). |
| `MwModel` | ScriptResource | — | solo `Mw` (cae a `BaseCar`) | `mw/cars/<auto>/<auto>.json`: TireOffsets, caja, marcadores, material de freno → `MWCarModel`. |
| `MwMesh` | ScriptResource | — | solo `Mw` (cae a `BaseCar`) | `<auto>.mwm.json` → `MWCarModel` (tarea 15: índice; los datos van en el PNG que nombra `Data`). |
| `CarFx` | ScriptResource | — | no | `carfx_<auto>.json`: flares, `NOSEffect`, blowoff → `MWCarLights`, `MWExhaustFx`. |
| `TireFx` | ScriptResource | — | no | `tirefx_<auto>.json` → `MWTireEffects`. |
| `CollisionFx` | ScriptResource | — | no | `collisionfx_<auto>.json` → `MWCollisionFx`. |
| `BodyMotion` | ScriptResource | — | no | `bodymotion_<auto>.json` → `MWBodyMotion`. |
| `Camera` | ScriptResource | — | no | `camera_<auto>.json` → `MWChaseCamera`. |
| `Sound` | ScriptResource | — | no (cae a `SoundCar`) | `sound_<auto>.json` (rutas a WAV de la biblioteca de la base o de la carpeta del auto) → `MWCarSound`, `MWAiCarSound`. |
| `SoundModules` | ScriptResource | — | no (cae a `SoundCar`) | `aems_modules_<auto>.json` → `MWCarSound`. |
| `EngineUpgradeLevel` | int | 0 | no | Hoy `MWCarSound.EngineUpgradeLevel` (mejora de motor para el sonido). |
| `FitPhysicsBox` | bool | true | no | Hoy `MWCarModel.FitPhysicsBox`: caja de la física = caja del modelo (`Mw`: bounds del `.json`; `Prefab`: bounds de `Body`). |
| `HalfExtents` | Vector3 | 0,0,0 | si `FitPhysicsBox` = false | Media caja en m, ejes MW (hoy `MWVehicle.HalfExtentsMeters`, que queda como valor de ejecución sin `[Property]`). |

Resolución de una ranura (`MWCarDefinition`, con caché por ranura): recurso propio → `mw_addon/cars/<BaseCar o
SoundCar>/<ranura en minúsculas>.csx` por `FileSystem.Mounted` (quitando el comentario, como `MWData.Text`) → si no
está, `Log.Error( "<CarId>: falta <ranura> y la base no tiene mw_addon/cars/<x>/<ranura>.csx" )` y el componente que la
pidió se desactiva (nada de `NullReferenceException` cada cuadro). Con `ModelType = Prefab` no se consultan `MwModel`
ni `MwMesh`. Los componentes encuentran la definición con `Components.Get<MWCarDefinition>()` (misma raíz). Sin
definición en el prefab: error claro (los prefabs anteriores a este formato, como el `mwtest_rx8` publicado, dejan de
andar hasta regenerarlos).

### Dónde vive cada cosa
- **Base:** `code/*.csx` (todo el código); `mw_addon/common/{mixmap,hud,collision_sound,aems_fx_scrape}.csx` (datos
  comunes empaquetados); `mw_addon/skid_road.vmat`; texturas `mw/textures/{fx,hud}/`; **biblioteca de sonido** por banco
  (`mw_addon/sound/<tipo>/<banco>_NN.wav`, como hoy, y choques en `mw_addon/sound/collision/`) y motores GINSU por
  grabación en `mw_addon/engine/<engineaudio>/{accel,decel}_<rpm>.wav` (**cambio**: hoy van sueltos en
  `mw_addon/engine/` y un segundo motor pisaría los del BMW); los autos de MW incluidos: datos empaquetados en
  `mw_addon/cars/<auto>/<ranura>.csx` (handling, mwmodel, mwmesh, carfx, tirefx, collisionfx, bodymotion, camera, sound,
  soundmodules) y modelo/materiales/texturas en `mw/cars/<auto>/` (como hoy).
- El prefab y el `.sent` del BMW **no se mueven** (`entity/nfsmw_bmw_m3_gtr.prefab`, `entity/bmw_m3_gtr.sent`): el
  `.sent` y lo que guarde Sandbox de autos aparecidos los nombran por ruta.
- **Manifiesto (`MWAddonFiles`):** hoy el del BMW lista todo el addon. Pasa a: lo común en un prefab propio de la base
  `entity/mw_base_files.prefab` (sin `.sent`) y el de cada auto solo lo suyo. El publicador de la base (12) suma los dos.
- **Auto de tercero:** todo bajo `mwcar_<org>_<auto>/`: `data/<ranura>.csx` (las que trae), modelo, materiales, sonidos
  propios, prefab, `.sent` y `<Org><Auto>BaseCheck.csx` (clase única por auto).
- Datos fuente sin empaquetar (`data/`, `mw/cars/<auto>/<auto>.json`, `mw_addon/*.json`): siguen donde los dejan las
  herramientas; solo viajan los `.csx`.

### Prefab de un auto
**Tipo `Mw`** (autos de MW de la base; lo genera la herramienta, 05/09). Es el del BMW de hoy más la definición:
```
<DisplayName>                     raíz (objeto de red)
  Sandbox.Rigidbody, Sandbox.BoxCollider     MWVehicle pone masa (CarSpec.Mass) y escala (HalfExtents)
  MWCarDefinition                 primero de la lista; ModelType Mw, CarId, BaseCar = CarId, recursos propios
  MWVehicle, MWNetState, MWResetCar, Sandbox.BaseChair, MWSandboxCar
  MWCarModel, MWBodyMotion, MWCarLights, MWExhaustFx, MWTireEffects, MWCollisionFx
  MWCarSound, MWCollisionSound
  MWAddonFiles                    solo los archivos del auto
  Seat, Eye                       hijos: asiento y ojos (BaseChair), por auto
  ChaseCamera                     hijo: MWChaseCamera
  Hud                             hijo: Sandbox.ScreenPanel + MWHud
```
**Tipo `Prefab`** (modelo de s&box): lo mismo con `ModelType = Prefab`, `Handling` propio (copia editada de un auto de
MW, 07) y el resto de `BaseCar`/`SoundCar` salvo lo que el auto traiga, más estos hijos (nombres fijos y permanentes;
detalle y ejes en la 06):
- `Body`: carrocería (uno o más `ModelRenderer`, con hijos si quiere). Es el pivote que mueve `MWBodyMotion`.
- `Wheel_FL`, `Wheel_FR`, `Wheel_RL`, `Wheel_RR`: rueda con su modelo, colocada en reposo. Su posición hace de
  `ecar.TireOffsets` (posición de render) y el tamaño de su modelo da el radio de render.
- Marcadores con los nombres de MW (los que ya leen `MWCarLights`/`MWExhaustFx`): `LEFT_HEADLIGHT`, `RIGHT_HEADLIGHT`,
  `CENTRE_HEADLIGHT`, `LEFT_BRAKELIGHT`, `CENTRE_BRAKELIGHT`, `RIGHT_BRAKELIGHT`, `LEFT_REVERSE`, `RIGHT_REVERSE`,
  `EXHAUST`, `LEFT_EXHAUST`, `RIGHT_EXHAUST`. Posición y dirección = las del objeto (convertidas a la matriz del
  marcador de MW en la 06). Normalmente hijos de `Body`, para que se muevan con la carrocería.
- Opcional: luz de freno con textura (en MW, `BRAKELIGHT_ON`): decidido en la 06, un hijo `BRAKELIGHT_ON` que se prende
  con las luces de freno (ver "Modelo propio").

**Componentes que faltan:** `MWCarDefinition` crea en `OnAwake` (`Components.GetOrCreate`) los componentes de la base que
no estén en el prefab y avisa en consola. Es una red de seguridad para autos hechos con una base vieja cuando la base
agrega un componente; el camino normal sigue siendo el prefab completo que escribe la herramienta. Hay que probar que un
componente creado así antes de `NetworkSpawn` funciona en red (`[Sync]`, `[Rpc]`).

### Qué componente lee qué
`MWCarModel` pasa a ser la única puerta al modelo: expone `BodyPivot`, las ruedas y **`Markers`** (lista de `MWMarker`:
nombre + matriz en ejes del modelo de MW), armada desde `MwModel` (tipo `Mw`) o desde los hijos del prefab (tipo
`Prefab`). `MWCarLights` y `MWExhaustFx` dejan de leer el modelo por su cuenta.

| Componente | De la definición | Común (base, por ruta) | Del prefab / otros componentes |
|---|---|---|---|
| `MWVehicle` | `Handling` | — | Rigidbody, BoxCollider; caja de `MWCarModel` |
| `MWCarModel` | `ModelType`, `MwModel`, `MwMesh`, `FitPhysicsBox`, `HalfExtents` | — | tipo `Prefab`: `Body`, `Wheel_*`, marcadores |
| `MWBodyMotion` | `BodyMotion` | — | `MWCarModel.BodyPivot` |
| `MWCarLights` | `CarFx` | texturas de flares | `MWCarModel.Markers`, `BodyPivot` |
| `MWExhaustFx` | `CarFx` | sprites de partículas | `MWCarModel.Markers`, `BodyPivot` |
| `MWTireEffects` | `TireFx` | `skid_road.vmat`, sprites | — |
| `MWCollisionFx` | `CollisionFx` | sprites | — |
| `MWChaseCamera` | `Camera` | — | — |
| `MWCarSound` | `Sound`, `SoundModules`, `EngineUpgradeLevel` | `mixmap` | biblioteca de WAV |
| `MWAiCarSound` | (de cada auto, por su `MWCarSound`) | `mixmap` | — |
| `MWCollisionSound` | — | `collision_sound`, `aems_fx_scrape` | — |
| `MWHud` | — | `hud` | motor del auto |
| `MWSandboxCar`, `MWNetState`, `MWResetCar` | — | — | `BaseChair`, `Seat`, `Eye` |
| `MWControls`, `MWSettingsPage`, `MWControlsSettings` | — | archivo de controles de la base | — (no van en el prefab) |

### `[Property]` de los componentes
Un prefab guarda el valor de **todas** las `[Property]` de sus componentes. En un auto de tercero esos valores quedan
congelados: si la base cambia un valor por defecto, el auto no se entera. Regla:
- Lo que es del auto → a la definición (`CarFile`/`CarData`, `ModelFile`/`ModelData`/`MeshData`, `FxFile`/`FxData`,
  `DataFile`/`DataRes`, `SoundFile`/`SoundData`, `AemsModulesFile`/`AemsModulesData`, `CameraFile`/`CameraData`,
  `FitPhysicsBox`, `HalfExtentsMeters`, `EngineUpgradeLevel`). Se **quitan** de los componentes ahora, antes de que haya
  autos de terceros (último momento para quitar sin romper a nadie).
- Lo común (`MixMapFile`/`MixMapData`, `HudFile`/`HudData`, `SoundFile`/`ScrapeModuleFile` de `MWCollisionSound`) →
  la base lo lee por ruta; se quitan.
- Referencias entre componentes (`Vehicle`, `CarModel`, `ChaseCamera`, `Seat`, `SandboxCar`, `Fx`, `CarSound`, `Target`)
  → siguen como `[Property]` opcionales (todas se buscan solas si están vacías).
- Depuración, ajustes finos y opciones del jugador (`ShowDebug`, `ShowForces`, `ReadLocalInput`, `AutomaticShift`,
  `StabilityControl`, `ExitHoldSeconds`, `IsPlayer`, `GroundNormalMinUp`, `Surface`/`SurfaceOverride`, `Raining`,
  `MaxSkidSets`, `Smoke`, `SkidMarks`, `SkidOpacity`, `HorPlusFov`, `WorldClearance`, `CameraNoise`, `CameraShake`,
  `RunCamera`, `PovType`, `Volume`, `UseMixer`, `RemoteMaxDistance`, `MaxTicksPerUpdate`, `RemoteAsAICar`, `Metric`,
  `Scale`, `DigitFontSize`, `DigitAdvance`, `AlwaysShow`) → propiedades públicas **sin** `[Property]` (por script siguen
  andando). Las que son del jugador (km/h o mph, cámara inicial) pueden ir a la página de ajustes (08).

### Estadísticas (qué se edita y qué se deriva)
- Formato = el JSON de `CarSpec` de hoy, en las **unidades de MW** (las de `attributes.bin`; el código convierte como el
  juego: lb/in, pulgadas, Nm, rpm, %). No se pasa a SI: sería inventar conversiones en el medio del port.
- Un auto propio **parte siempre de una copia completa** de un auto de MW (`new_car.py`, 07) y se edita. Sin herencia ni
  JSON parciales: un archivo completo por auto, validado al cargar (07).
- Editables a mano (la 07 documenta cada campo con su origen y rango): masa; motor (`Torque` por rpm, `RedLine`,
  `MaxRpm`, `Idle`, `FlywheelMass`, `EngineBraking`); caja (`GearRatio`, `FinalGear`, `GearEfficiency`, `ShiftSpeed`,
  `OptimalShift`, `ClutchSlip`, `TorqueConverter`), tracción (`TorqueSplit`, `Differential`); turbo (`Induction`); nitro
  (`Nos`); neumáticos (agarre `StaticGrip`/`DynamicGrip`/`GripScale`, `YawControl`, `YawSpeed`, `Steering`, medidas
  `SectionWidth`/`AspectRatio`/`RimSize`); frenos; suspensión (resortes, amortiguadores, barras, `RideHeight`, `Travel`,
  `RollCenter`); aerodinámica (`AeroCoefficient`, `DragCoefficient`, `AeroCG`, `FrontWeightBias`).
- Geometría (`WheelBase`, `TrackWidth`, `FrontAxle`): en MW son datos de la física, separados de la posición de render de
  las ruedas (`TireOffsets`); aquí igual. En un auto `Prefab` las ruedas del prefab son el render y la física sigue en
  `CarSpec`; la herramienta (06/07) puede copiar la geometría de las ruedas al JSON, y al cargar se avisa si difieren
  más de unos cm.
- Se derivan o no se tocan: radio físico de la rueda (de `SectionWidth`·`AspectRatio` + `RimSize`, como MW), media caja
  (del modelo), masa del Rigidbody (de `Mass`), `Name`/`Model` (identidad: manda `CarId`), `Gravity`, `RigidBody`
  (respuesta a choques de rigidbodyspecs, copia del auto de partida) y `TensorScale` (copia).

### Sonido
- La **base** trae: la biblioteca de WAV por banco y por grabación GINSU, el código, `mixmap`, el sonido de choques y
  roce, y el preset de sonido (`sound.csx` + `soundmodules.csx`) de cada auto de MW que incluye.
- Un auto propio **elige el sonido por nombre de auto de MW** (`SoundCar`): el `sound_<auto>.json` de MW junta motor
  (GINSU + AEMS), caja, cambios, turbo y nitro según los datos de ese auto; elegir "el banco del motor" suelto no sirve
  porque el patrón de cambios, el turbo y las mejoras son del auto. Solo puede elegir autos cuyo sonido esté en la base.
- Si quiere un banco que la base no trae: lo convierte con las herramientas (05, `--addon`) y lo lleva en su carpeta
  (`Sound`/`SoundModules` propios y WAV en `mwcar_<org>_<auto>/sound/`).
- Opción a decidir con el usuario en la 10/12, midiendo antes el tamaño: presets de **solo sonido** en la base para más
  motores de MW (sin modelo), para que los autos propios tengan dónde elegir.

### Lo común (una sola vez, en la base)
Controles y página de ajustes (`MWControls`, `MWSettingsPage`, `MWControlsSettings`; no van en el prefab), HUD (código,
layout y texturas), cámara (código; los datos de cámara son por auto), red (`MWNetState`, traspaso de propiedad en
`MWSandboxCar`), choques (`MWCollision*`; los efectos son datos por auto), mezclador, sonido de autos ajenos
(`MWAiCarSound`), marcas y partículas (material y texturas).

### Compatibilidad del BMW
Mismo prefab y `.sent` (mismas rutas), con `MWCarDefinition` (`CarId` y `BaseCar` = `bmwm3gtre46`, todos sus recursos
propios puestos por la herramienta para no depender de la lectura por ruta). La 04 mide antes y después: `CarSpec`
cargado, velocidad máxima, 0–100, sonido, luces, efectos, sin errores. El auto no debe cambiar en nada visible.

### Nombre: qué se renombra y cuándo
| Qué | Hoy | Nuevo | Cuándo |
|---|---|---|---|
| Página de ajustes | "NFS Most Wanted" → "BMW M3 GTR" | "MW Vehicle Base" → "Settings" | 08 |
| Archivo de controles | `nfsmw_bmw_m3_gtr_controls.txt` | `mw_vehicle_base_controls.txt` (copia el viejo si no existe el nuevo) | 08 |
| Código y comentarios que hablan del BMW como si fuera la base | — | genéricos ("p. ej. el M3 GTR" solo como ejemplo) | 04 |
| Clases sin prefijo (`CarSpec`, `Tire`, `Gear`, `Table`, `U`, `V3`, `EngineRacer`, `NFSMixMap`… ~120) | — | todas con prefijo `MW` | 04 (paso 0) |
| Título del proyecto (`.sbproj`) | "NFSMW - BMW M3 GTR" | "MW Vehicle Base" | 12 |
| Ítem del Workshop 3843708092 | título y miniatura del BMW | "MW Vehicle Base - NFS Most Wanted handling", miniatura de la base (con el BMW) | 12 (lo publica el usuario) |
| `.sent` del BMW | "BMW M3 GTR (NFS Most Wanted)" | sin cambio (es el auto) | — |
| `Ident`, carpeta del addon, ítem del Workshop | `nfsmw___bmw_m3_gtr`, 3843708092 | **sin cambio** (cortaría las actualizaciones) | — |
| Paquete `azx.bmw_m3_gtr` (sbox.game, oculto) | copia vieja del código con las mismas rutas | recomendar al usuario archivarlo: si alguien lo aparece con la base montada, sus `code/*.csx` tapan o son tapados por los de la base | 12 |

Clases: no se guardan en los prefabs (solo los componentes, que ya empiezan con `MW`), así que renombrarlas no rompe
autos; se hace ya porque todos los addons montados comparten un ensamblado y un `Tire` o `Table` de otro addon chocaría.

### Orden de implementación
1. **04** (sonnet/high): paso 0, prefijo `MW` en todas las clases (con un script; commit aparte). Después `MWBaseInfo` +
   `MWCarDefinition` + resolución de ranuras; `MWCarModel` con `Markers`; componentes leyendo de la definición; quitar
   y degradar `[Property]` según la lista; datos empaquetados en `mw_addon/cars/<auto>/` y `mw_addon/common/` (ajuste
   mínimo de `make_addon_data.py`); red de seguridad de componentes; regresión del BMW; probar en el editor un auto con
   solo `Handling` propio (resto por ruta desde `BaseCar`); regenerar `mwtest_rx8` con el formato nuevo.
2. **08** (sonnet/medium): en paralelo con la 04 una vez hecho su paso 0 (toca otros archivos).
3. **05** (sonnet/medium): después de la 04 (los dos tocan `make_addon_data.py`). Por auto, `--addon`, GINSU en
   `mw_addon/engine/<engineaudio>/`, manifiesto común en `entity/mw_base_files.prefab`, `make_all.py`.
4. **06** (opus/high): después de la 04; puede ir en paralelo con la 05.
5. **07** (después de 04 y 05), **09 → 10**, **11** (después de 06 y 07), **12** al final.
Pruebas en el juego real (las hace el usuario cuando publique la base con el formato nuevo, antes de anunciarla para
autos de terceros): la lectura por ruta (`mw_addon/cars/...`, `mw_addon/common/...`) con `mwtest_rx8` regenerado sin
recursos de la base, y un auto con un componente faltante con dos jugadores.

## Base de vehículos: implementación de la definición (tarea 04, 2026-12-06)

- **Prefijo `MW`:** las 145 clases y enums de nivel superior de `Assets/code/*.csx` lo llevan ya (script one-shot, no se
  versionó; se reemplazó por palabra completa fuera de cadenas, `.` y comentarios, revisando a mano `U`, `Table`, `Gear`).
  Los 8 archivos sin prefijo se renombraron: `MWCarFxData`, `MWCarSpec`, `MWEngineRacer`, `MWInputControls` (era
  `Controls.csx`), `MWPhysicsInfo`, `MWSuspensionRacer`, `MWTire`, `MWTireFxData` (con sus `.meta`, mismo guid). Quedaron
  sin renombrar los enums anidados (`DriftState`, `ShiftPotential`…, no chocan entre addons). El `TypeLibrary.GetType(...)`
  por nombre ahora usa `MWInputControls`.
- **`MWBaseInfo`** (`FormatVersion = 1`) y **`MWCarDefinition`** (todos los campos de la tabla de la 03, primero del prefab).
  `Slot( ranura )` devuelve el JSON del recurso propio o de `mw_addon/cars/<BaseCar|SoundCar>/<ranura>.csx` (caché por
  ranura; error de consola una sola vez y el componente se apaga con `Enabled = false`); `SlotOf( this, ranura )` es el
  atajo de los componentes. Lo común: `MWData.Common( "mixmap" | "hud" | "collision_sound" | "aems_fx_scrape" )`.
  Aviso si `FormatVersion` > la de la base. Red de seguridad: crea (aviso) los componentes de la raíz que falten
  (`FindMode.EverythingInSelf`: un componente apagado cuenta como presente).
- **`MWCarModel`** expone `Markers` (de `MwModel.Markers`; vacío con `ModelType = Prefab`) y lee `FitPhysicsBox` /
  `HalfExtents` de la definición; `MWCarLights` y `MWExhaustFx` toman los marcadores de ahí (se quitó `MWCarMarkers`).
  Las rutas `data/...` ya no están en ningún componente (`grep bmwm3gtre46 Assets/code` → solo el valor por defecto de
  `MWCarDefinition.BaseCar`). Las `[Property]` de datos se quitaron y las de depuración/ajustes pasaron a propiedades
  normales; **`MWVehicle.ShowDebug` ahora es `false` por defecto** (el prefab del BMW lo tenía en false).
- **`make_addon_data.py`** reescrito: empaqueta en `mw_addon/cars/bmwm3gtre46/*.csx` y `mw_addon/common/*.csx`, borra
  `mw_addon/data/`, pone `MWCarDefinition` en el prefab y limpia las propiedades obsoletas (`OBSOLETE`). Los publicadores
  `tools/sbox/publish_*.cs` ahora recorren `code`, `mw_addon/cars` y `mw_addon/common`. Lo de por auto (generalizar `CAR`) es de la 05.
- **`make_test_rx8_addon.py`** regenerado: el prefab del `mwtest_rx8` solo trae `MWCarDefinition` con `Handling` propio
  (`mwtest_rx8/data/handling.csx`) y `BaseCar = bmwm3gtre46`; no referencia ningún archivo de la base (0 rutas).
- **Regresión (editor, mismo Play, suelo plano, gas a fondo, medición en tiempo real con ruido de ±0,5 s):**
  `Json.Serialize( MWVehicle.Spec )` idéntico antes y después (3327 caracteres, hash 417277618); antes: 0–100 km/h 2,9 s
  y 4,0 s en dos corridas, vmáx 390–395 km/h (≥ 40 s); después: 0–100 2,6 / 3,1 / 3,9 s, vmáx 353–359 km/h en 25 s
  (todavía acelerando; las corridas largas antes llegaban a ~390); 12 marcadores, 6 flares, 2 escapes; sonido, cámara,
  HUD, efectos de choque, ruedas y movimiento de carrocería cargados; sin errores en consola; con `DebugAsProxy` no
  simula (como antes) y sin errores.
- **Auto con solo `Handling` (por ruta):** el prefab de prueba (RX-8: masa 1631, `Name = rx8`) se ve, suena y maneja con
  el modelo y el sonido del BMW (170 km/h en 12 s). Sin `MWTireEffects` en el prefab: la base lo crea (aviso) y anda.
  `BaseCar = "noexiste"`: un error claro por ranura (`falta la ranura X y la base no tiene mw_addon/cars/noexiste/x.csx`),
  los componentes de esas ranuras quedan apagados y el auto maneja sin errores por cuadro.
- **Lección del editor:** renombrar clases/archivos o cambiar firmas en muchos archivos deja el hot-reload atascado: hubo que
  cerrar y reabrir el editor dos veces (ver `00_COMUN.md`).

## Base de vehículos: modelo propio (tarea 06, 2026-12-06)

Formato `ModelType = Prefab`. Lo implementan `MWCarModel` y el ayudante `MWPrefabModel.csx` (nombres, búsqueda, cajas,
matriz de marcador); ningún otro componente distingue el tipo. Nombres fijos y permanentes en `MWPrefabModel`.
- **Búsqueda de hijos:** nombre exacto, a cualquier profundidad bajo la raíz, en profundidad y en el orden de los hijos;
  se usa el primero y se avisa si hay repetidos. Sin `Body`: aviso (sin carrocería; flares y escape siguen al pivote).
  Falta una rueda o no tiene `ModelRenderer`: error, esa rueda no se dibuja y no se mide la geometría (la física sale
  igual de `Handling`). Sin marcadores de luces o sin marcadores de escape: un aviso por grupo.
- **Copias locales:** los hijos del prefab son la descripción y **no se mueven nunca**. `Body`, cada rueda y
  `BRAKELIGHT_ON` se copian (`GameObject.Clone()` + `NotSaved`/`NotNetworked`/`NetworkMode.Never` en todo el árbol) al
  mismo árbol local del tipo Mw (`Model > BodyPivot > Body`, `Model > WheelXX > Wheel_XX`) y los originales se apagan.
  Motivo: quien entra tarde recibe el auto ya andando; si se animaran los originales, le llegarían corridos y su reposo
  saldría mal. Las ruedas que cuelguen de `Body` se borran de la copia de la carrocería. **`Seat`, `Eye`, `ChaseCamera`
  y `Hud` no van dentro de `Body` ni de una rueda** (se apagarían con el original). Los colliders de `Body` no se usan
  (la física es la caja).
- **Ejes y caja:** ejes de la raíz = ejes del modelo de MW (X adelante, Y izquierda, Z arriba). Caja en reposo =
  `Model.Bounds` de cada `ModelRenderer` (también apagados) de `Body` (sin las ruedas) y de las ruedas, en ejes de la
  raíz. `FitPhysicsBox` → media caja = la mitad de esa; si no, `HalfExtents`. Origen del modelo = centro de la caja en X
  e Y y su fondo en Z (como en el tipo Mw, donde el fondo de la caja de la física es el origen del modelo; ahí gira
  `MWBodyMotion`). **La raíz del prefab va en el centro de esa caja** (como el BMW). Si está corrida más de 1 in, carrocería,
  ruedas y marcadores se dibujan corridos (`PrefabShift`) y un aviso da el vector para mover todos los hijos; `Seat`/`Eye`
  no se corren (no se puede hacer en red sin correrlos dos veces).
- **Ruedas:** centro = centro de la caja de su modelo; radio de render = mitad de su alto (Z). `ecar.TireOffsets` =
  (x, y, centro − radio, radio): con compresión = altura de manejo la rueda queda donde está en el prefab. El soporte
  local está en el centro (gira bien aunque el origen del modelo de la rueda no esté en el eje) y giro/dirección van
  encima de la rotación de reposo (una rueda izquierda puede ir girada 180°).
- **Marcadores:** posición y giro del objeto → matriz de MW: **v2 = +X del objeto** (flecha roja: hacia donde apunta la
  luz o salen las llamas; `MWCarLights` usa v2 como dirección del flare y `MWParticles` echa las partículas por v2),
  v0 = +Z (arriba), v1 = derecha (v0 × v1 = v2, como los faros del M3).
- **Luz de freno:** hijo opcional `BRAKELIGHT_ON` (lo que sea: modelo emisivo, copia con otro material, luz): se prende
  con `MWCarLights.BrakeOn`, como `UpdateLightStateTextures`. No necesita campo en la definición.
- **Geometría (APROXIMACIÓN):** como en MW, la física sale de `Handling` y las ruedas son solo el render (en MW no están
  atadas: el M3 dibuja las ruedas a ±0,91 m con `TRACK_WIDTH` 1,608 m). Medido en las ruedas: `FrontAxle` = eje
  delantero respecto del centro de la caja, `WheelBase`, `TrackWidth` = distancia entre centros de las ruedas de un eje
  (el sentido real de trocha), radio de render. Aviso si algo difiere más de 5 cm de `Handling` (también el radio físico
  de `SectionWidth`/`AspectRatio`/`RimSize`), con el JSON para copiar. **Para la 07:** `MWCarModel.PrefabGeometryJson`
  (propiedad con valor, se lee por reflexión con `run_csharp` en Play) tiene `FrontAxle`, `WheelBase`, `TrackWidth`,
  `RenderTireRadius` y `HalfExtents`.
- **`MWBodyMotion`:** toma `TireOffsets` de las ruedas del prefab. Si el auto no trae su `BodyMotion` (usa el de
  `BaseCar`), `RideHeight`, `ExtraPitch` y `WheelWell` van a 0 (APROXIMACIÓN: son retoques de pose de la malla de otro
  auto; la carrocería queda como en el prefab). Balanceo, cabeceo, cambios y vibración siguen.
- **Red:** como el BMW: cada cliente coloca las ruedas con el estado de la suspensión (simulada o `MWNetState.PlaceWheels`).
- Otros archivos: `MWCarDefinition.HasOwn( ranura )` (solo lectura); `make_addon_data.py` corrido (el manifiesto de la base
  suma `code/mwprefabmodel.csx`; el prefab del BMW quedó igual byte a byte).
- **Pruebas (editor, Play, 2026-12-06)** con `tools/make_test_prefab_car.py` (buggy de Facepunch + ruedas de construcción,
  estadísticas del BMW por `BaseCar`): sin centrar avisa el corrimiento (−3,0; 0; −37,1 in) y centrado no; caja
  1,29 × 1,00 × 2,42 m (media); aviso de geometría con los valores esperados (FrontAxle 1,98, WheelBase 3,35, trocha
  2,12/2,13, radios 0,44/0,58 contra los del BMW). Maneja con el manejo del BMW (0→212 km/h en ~7 s con cambios, giro con
  balanceo, compresión distinta por rueda al girar, ruedas que giran y doblan), 6 flares (2 faros, 2 freno, 2 reversa),
  `BRAKELIGHT_ON` prendido al frenar, llamas del escape en cada cambio desde `EXHAUST` (24 de 250 cuadros). Copia del auto
  andando (= cliente que entra tarde: originales apagados): mismas caja, geometría y marcadores. `DebugAsProxy`: ruedas
  apoyadas por `PlaceWheels`. **BMW:** mismo árbol, 12 marcadores, cabeceo, textura de freno y datos de `BodyMotion` sin
  tocar; sin errores en consola.

## Base de vehículos: estadísticas editables (tarea 07, 2026-12-06)

- **`docs/car_stats.md`** (en inglés, para modders): flujo de trabajo, unidades, y cada campo de `handling.json` con su
  unidad, rango visto en los 38 autos de jugador de MW, si se edita (E), con cuidado (C) o se deja (D), y qué hace en la
  física (leído de `MWSuspensionRacer`/`MWPhysicsInfo`/`MWEngineRacer`/`MWTire`). La 12 decide si se copia a la guía.
- **`tools/new_car.py`**: ver la tabla de herramientas. Un auto de tercero sale en `<Assets>/mwcar_<org>_<auto>/`
  (prefab y `.sent` en la raíz de la carpeta, `data/` con JSON + `.csx`). `--camera` copia la cámara del auto de partida.
  `--fit` recibe el texto de `MWCarModel.PrefabGeometryJson`, no el prefab (las medidas solo existen en ejecución).
  Pruebas: creado en una carpeta de prueba (`--addon`), `--pack` rechaza `Mass = -5`, `--fit` y `--pack` ok, se niega a
  pisar una carpeta existente y a partir de un auto no convertido.
- **Validación al cargar:** `MWCarSpec.Load` ya no lanza; valida (`MWCarSpec.Validate( errors, warnings )`), deja **un**
  `Log.Error` con todos los problemas y devuelve `null`; `MWVehicle` se apaga (`Enabled = false`, como cuando falta la
  ranura) y `MWCarModel.MeasurePrefabGeometry` no mide la geometría si hay errores. Avisos: valores fuera de rango.
  `MWCarDefinition.Validate()` (en `OnAwake`): `CarId` vacío o mal escrito, `BaseCar`/`SoundCar` que no están en la base,
  `FitPhysicsBox` apagado con `HalfExtents` en 0. **Probado en el editor (Play):** un auto con `Torque` borrado,
  `SectionWidth` de 1 número y `WheelBase` 0 → un solo error claro con los tres problemas y `MWVehicle` apagado, sin
  errores por cuadro; con `BaseCar`/`SoundCar` inexistentes y `CarId` "Bad-Id" → los avisos; el BMW igual que antes.
  Las reglas de `MWCarSpec.Validate` y `check_spec` de `new_car.py` están duplicadas: si cambia una, cambia la otra.
  Se probaron contra los 38 autos de MW: **0 errores y 0 avisos** (la regla "RideHeight > Travel" daba aviso en 26 autos
  y se quitó: en MW es normal).
- Se tocaron fuera de lo previsto, mínimo: `MWVehicle.OnStart` (una línea: apagar si `Spec` es null) y
  `MWCarModel.MeasurePrefabGeometry` (usa `Validate` en vez de comprobar nulos a mano).
- No quedó tarea `qwen` de comentarios `/// <summary>`: los archivos chicos ya los tienen.

## Auto de ejemplo con modelo propio: Buggy (tarea 11, 2026-12-06)

Auto de tercero hecho solo con lo que tendría un modder, en un proyecto aparte: **`nfsmw_handling_addon/mwcar_azx_buggy/`**
(`.sbproj` con `ParentPackage: facepunch.sandbox`; todo en `Assets/mwcar_azx_buggy/`). Modelo elegido con el usuario: el
buggy de Facepunch (`vehicles/buggy/buggy_rigged.vmdl`, ya montado con Sandbox, sin descargas) con ruedas
`models/construction/wheels/off_road_30.vmdl`. `CarId = azx_buggy`, `BaseCar = bmwm3gtre46` (sonido, cámara, efectos y
resto de ranuras salen de ahí, sin `SoundCar` propio), `Handling` propio, `AzxBuggyBaseCheck`. **No se tocó ninguna línea
de la base** (`Assets/code/`, `tools/`).

**Pasos, en orden (borrador de la guía de la 12):**
1. Crear el proyecto addon (`.sbproj`, `Type: addon`, `ParentPackage: facepunch.sandbox`, carpeta `Assets/`).
2. `python -I tools/new_car.py bmwm3gtre46 azx buggy --addon <Assets> --model prefab --name "Buggy (MW example)"`: crea
   `mwcar_azx_buggy/` con `data/handling.json` (copia completa de las estadísticas del BMW) + `.csx`, `buggy.prefab`,
   `buggy.sent`, `code/azxbuggybasecheck.csx`.
3. Poner estadísticas propias en `handling.json` (aquí: `Mass` 900, `Torque` ×0,6) y `python -I tools/new_car.py --pack <carpeta>`.
4. Al prefab (con el editor; aquí por script) agregar los hijos del tipo `Prefab`: `Body` (carrocería; con el buggy hubo que
   esconder las ruedas de la malla achicando sus huesos `wheel_*`), `Wheel_FL/FR/RL/RR` (modelos sueltos, mismo modelo en las
   cuatro: con dos tamaños distintos el radio físico no puede coincidir con los dos), marcadores `LEFT/RIGHT_HEADLIGHT`,
   `LEFT/RIGHT_BRAKELIGHT`, `LEFT/RIGHT_REVERSE`, `EXHAUST` (+x del objeto = hacia donde apunta la luz/salen las llamas),
   `BRAKELIGHT_ON` opcional, y mover `Seat` y `Eye` al lugar del auto (la herramienta los deja en los del BMW).
5. Spawnear en Play: `MWCarModel` avisa (a) cuánto correr los hijos para centrar la caja y (b) las medidas de las ruedas
   (`PrefabGeometryJson`). Mover **todos** los hijos espaciales (`Body`, ruedas, `Seat`, `Eye`) el vector del aviso (aquí
   2 vueltas: el primer vector venía de la prueba de la 06 y quedó (1,5046, 0, −0,0069) in), repetir hasta que no avise.
6. Copiar el JSON de medidas a un archivo y `python -I tools/new_car.py --fit data/handling.json medidas.json` (copia
   `FrontAxle`, `WheelBase`, `TrackWidth`), y a mano `Tires.SectionWidth/AspectRatio/RimSize` para que el radio físico =
   `RenderTireRadius` (aquí 270 mm / 84 % / 17": 0,4427 m contra 0,4432). `--pack` otra vez. Sin avisos de geometría.
7. Probar: aparecer, manejar, ver ruedas y luces, otro cliente (`DebugAsProxy`).

**Resultado en Play (editor, 2026-12-06):** cero errores y cero avisos nuevos en consola (solo el "No SpawnPoint" de
siempre). Maneja con la base: sale de 0 a los ~4 s del log (la primera corrida se quedó ~4 s quieta: el editor compilaba y avisó
"Stall"), 100 km/h ≈ 2,4 s después, 200 ≈ 7 s después, 295 km/h a los 24 s del log (aún subiendo; sin dirección va derecho). Ruedas, faros y luces en su sitio; con el
jugador sentado se ve el interior del buggy con el HUD; con `DebugAsProxy` las ruedas siguen puestas. No se oyó el
sonido (lo comprueba el usuario). **Cómo se probó:** el editor solo abre un proyecto (el de la base), así que se copió
`mwcar_azx_buggy/` a `Assets/` de la base para la prueba y se borró después; no se probó el montaje real de un addon
aparte (pendiente 19).

**Problemas encontrados (de la base/herramientas; no se arreglaron, para la 12 o una tarea nueva):**
- `new_car.py --model prefab` deja el prefab **sin** `Body`/`Wheel_*`/marcadores y con `Seat`/`Eye` del BMW: un modder
  sin script tiene que armarlos en el editor y adivinar nombres y ejes. Idea: que la herramienta cree un esqueleto con
  los hijos vacíos y los marcadores en lugares razonables (y que `--fit` también corra el prefab).
- El aviso de centrado no dice que `Seat`/`Eye` también se mueven (las copias de render sí se corren solas, ellos no).
- `--fit` no toca el radio físico (`SectionWidth`/`AspectRatio`/`RimSize`): se calcula a mano
  (`RimSize·0,0127 + SectionWidth·AspectRatio/100000`); la herramienta podría ofrecerlo.
- `run_csharp`: en el editor `Game.ActiveScene.GetAllComponents<Component>()` devuelve 0 aunque el auto exista; buscar con
  `GetAllObjects( true )` y `go.Components.GetAll()`.
- El auto sigue sonando como el BMW (sin `SoundCar` propio); si usa `911turbo` sonaría con turbo sin `Induction` (ver tarea 10).

## Autos de MW como addons aparte (2026-12-06)

Decisión del usuario: cada auto de MW (menos el BMW, que queda en la base) es un addon propio, **no listado** en el
Workshop (proyecto personal, por copyright), que usa la base. Herramientas: `tools/make_car_project.py` y
`tools/sbox/publish_cars.py` (tabla de herramientas).
- Rutas: iguales a las que tendría el auto en la base; son únicas por auto. Un banco de sonido que usan dos autos y no
  la base va en los dos (mismo contenido y misma ruta: uno tapa al otro sin diferencia).
- `make_car_model.py`: si el auto no tiene `KIT00_REAR_BRAKE`, atrás va el freno delantero (como `CarRenderInfo`,
  `CarRender.cpp` ~1832; Gallardo). `tpk.write_png` reintenta si el editor de la base tiene el PNG abierto y no reescribe
  si es igual.
- Nombres: `CARNAME_*` de `Labels.bin` → texto de `English.bin` (tabla 0x39000: cantidad, offset de la tabla de
  (hash, offset) y de los textos). Alias a mano para `corvette`, `imprezawrx`, `rx8speedt`, `a3`, `a4`, `is300`;
  `bmwm3gtr` lleva "(bmwm3gtr)" porque el juego lo llama igual que el BMW de la base.
- Publicación en seco probada con el 911 Turbo: el editor abre, compila (~3 min la primera vez), 174 archivos, 3,9 MB.
- Sin probar: publicar de verdad, que Steam marque el ítem requerido, y un auto aparte montado desde el Workshop junto a
  la base en el juego real (sí se probó con `mwtest_rx8`).
- Miniatura: todos usan la de la base hasta que haya capturas por auto (`thumb.png` del proyecto).
- Publicación real (2026-12-07, el usuario): 35 de 37 publicados (no listados); en los 35 el envoltorio dijo "base marcada como ítem requerido; descripción puesta". Fallaron `punto` y `camaro` con "Couldn't create a workshop item" (`ProjectPublisher.CompleteWorkshopUpload`, al crear el ítem en Steam; el addon no tiene que ver). Reintentar solo esos: `python -I tools/sbox/publish_cars.py punto camaro --publicar --solo-nuevos`. Antes, mirar en Steam (Workshop > Tus archivos) que no hayan quedado ítems vacíos a medio crear.
- Tuneo y color de serie: tarea 13 (`tareas/tuneo/`). Hoy todos salen grises porque `make_car_model.py` usa un gris fijo (`B9BCC2`).

## Tuneo: investigación (tuneo 01, 2026-12-07)

Solo investigación (subtareas en `tareas/tuneo/`). El lector de la base de piezas usado aquí es `tools/carparts.py`.
Números de línea del decomp aproximados (`~`).

### Base de piezas de MW (`GLOBAL/GLOBALB.BUN`)
- **`DBCarParts`, chunk 0x80034602.** Subchunks:
  - 0x34603 cabecera, 0x34606 textos, 0x3460C tablas de atributos, 0x34605 atributos (hash + valor, 8 bytes).
  - 0x3460A tablas de modelos, 0x3460B hashes de tipo de auto.
  - 0x34604 piezas: 14 bytes cada una, **11 925 piezas**. Campos: `PartNameHashBot/Top`, `PartID` (ranura),
    `GroupNumber_UpgradeLevel` (nivel = `>>5 & 7`), `CarTypeNameHashIndex`, `NameOffset` (×4), `AttributeTableOffset`
    (×2: cantidad i16 + índices i16) y `ModelNameHashTableOffset`.
  - Los nombres de atributo usan `bStringHash` (h = 0xFFFFFFFF; h = h·33 + c).
- **`CarTypeInfos`, chunk 0x34600:** 84 registros de 0xD0 bytes (datos alineados a 16). Campos útiles:
  - +0x90 tipo, +0x94 uso (racer, policía, tráfico), +0xC7 `Skinnable`.
  - +0x5C..0x5E radios de llanta mínimo y máximo.
  - **+0xCC `DefaultBasePaint`** (hash del nombre de la pieza de pintura).
- **`PresetRides`, chunk 0x30220:** 82 registros de **0x290** bytes (no 0x28C). Campos: auto en +8, nombre del preset
  en +0x28, y desde +0x60 un hash de pieza por ranura (la ranura 76 es `BASE_PAINT`).
- **`SlotTypes`, chunk 0x34607:** el tipo por defecto de cada ranura y excepciones por auto (alerones: `911TURBO`/`TT`/
  `997S`/`CAYMANS` → `SPOILER_PORSCHES`; `CARRERAGT`/`FORDGT` → `SPOILER_CARRERA`; `A3`/`GTI`/`CLIO`/`PUNTO` →
  `SPOILER_HATCH`).

### 1. Color de serie
- **De dónde sale:** de `CarTypeInfo.DefaultBasePaint`.
  - `RideInfo::SetStockParts` (`World/CarInfo.cpp` ~928; PC 007594a0) pone en la ranura 76 `BASE_PAINT` la pieza
    `DefaultBasePaint`.
  - `FEPlayerCarDB::CreateCar` (`Frontend/Database/VehicleDB.cpp`) llama a `SetRandomPaint` y después a
    `SetStockParts`, así que gana la de serie.
  - `pvehicle.DefaultPresetRide` está vacío; los presets son solo de la historia y de la demo.
- **El color** está en la pieza de pintura: atributos `RED`/`GREEN`/`BLUE` (0–255), `GLOSS` (siempre 128),
  `LIGHT_MATERIAL_NAME`, `BRAND_NAME` (familia) y `SPEECHCOLOUR`.
  - `CompositeSkin` (`CarSkin.cpp` ~715; PC `CompositeSkin32` 0073b010) llena la textura `DUMMY_SKIN` (que reemplaza a
    `<AUTO>_SKIN1`) con ese color y compone el vinilo encima.
  - El material de luz de la carrocería es el de la pintura (`CarRender.cpp` ~1390,
    `GetLightMaterialNameHash()` de la capa de pintura base).
- **BMW de la base (`BMWM3GTRE46`): `GLOSS_L1_COLOR44` = RGB(143,14,21), rojo oscuro, `REGPAINTRED`.**
  - El auto de la historia es otro: el preset `M3GTRCAREERSTART` (y `E3_DEMO_BMW`) usa `METAL_L1_COLOR41` y un vinilo
    (existe la pieza `BMW_24`; **corrección de la 07:** el vinilo del preset es `PSRTEST`, no `BMW_24`).
  - Decisión: se usa la pintura de serie, como pide la tarea. El preset de la historia sería una opción de la 03.
- **Pintura de serie de los demás autos:**
  - `911TURBO` GLOSS75, `CARRERAGT` METAL22, `VIPER` GLOSS44, `RX8` GLOSS44, `IMPREZAWRX` GLOSS16, `LANCEREVO8` GLOSS03.
  - `MUSTANGGT` GLOSS44, `CAMARO` METAL35, `GTO` GLOSS28, `SLR` METAL41, `CORVETTE` GLOSS64, `TT` METAL44, `A3` GLOSS72.
  - `BMWM3GTR` METAL02, `SL500` METAL21, `997S` GLOSS24, `911GT2` GLOSS03, `IS300` METAL41, `MONARO` GLOSS44.
  - `SL65` GLOSS62, `ELISE` GLOSS26, `FORDGT` GLOSS24, `ECLIPSEGT` GLOSS26, `SUPRA` GLOSS62, `CORVETTEC6R` GLOSS08.
  - `RX7` GLOSS74, `RX8SPEEDT` GLOSS41, `MURCIELAGO` GLOSS62, `A4` GLOSS75, `GTI` GLOSS40, `CAYMANS` GLOSS27.
  - `CLK500` METAL41, `CTS` GLOSS55, `DB9` METAL42, `GALLARDO` GLOSS28, `COBALTSS` GLOSS55, `BMWM3` GLOSS41.
  - `CLIO` GLOSS34, `PUNTO` GLOSS01.
  - Policías: `COP_L1_COLOR01`. Tráfico: `TRAFFIC_L1_COLOR01`.

### 2. Tipos de pintura
**202 pinturas, todas genéricas** (tipo de auto 0x377653b, sirven para cualquier auto). El menú filtra por
`BRAND_NAME` (`CarCustomize.cpp` ~420).

| Familia | Piezas | Material de luz | Nivel |
|---|---|---|---|
| Brillante (`GLOSS`) | `GLOSS_L1_COLOR01..80` | `REGPAINT{BLACK,BLUE,GRAY,GREEN,ORANGE,PINK,RED,WHITE,YELLOW}` | 1 |
| Metalizada (`METAL`) | `METAL_L1_COLOR01..80` | `METPAINT{BLACK,BLUE,GOLD,GREEN,RED,SILVER,YELLOW}` | 2 |
| Perlada (`PEARL`) | `PEARL1..20_PAINT` | `PEARL`, `PEARL1..9`, `CUSTOMPAINT_1..10` | 3 |
| Cromo (marca `PEARL`) | `CHROME01..10_PAINT` | `CUSTOMPAINT_11` | 3 |
| Mate (marca `PEARL`) | `MATTE01..10_PAINT` | `CUSTOMPAINT_12` | 3 |

`COP` y `TRAFFIC` tienen una pintura cada una.

- **Material de luz (`eLightMaterial`):** chunk 0x135200 de `GLOBALB.BUN`, 0xA8 bytes; ya lo lee
  `make_car_model.py read_light_materials`. Desde +0x30 tiene 30 floats:
  - difuso mínimo/máximo (escala + RGB) y su alfa;
  - especular: potencia, mínimo y máximo;
  - envmap: potencia, mínimo y máximo;
  - `MetallicScale` y `SpecularHotSpot`.
- **Cómo lo usa el shader de PC:** "mínimo" y "máximo" son los valores según el ángulo de vista.
  - PC `FUN_006c76e0` arma las constantes: difuso mín. y rango; especular mín. y rango × hora del día; envmap mín. y
    rango × (0,5 o 1); potencias.
  - `MetallicScale` no aparece en esa función.
- **Ejemplos:**
  - `REGPAINTRED`: difuso blanco 0,8→1,0; especular 0,2→0, potencia 5; envmap 3,5→0,3, potencia 0,2; metálico 0.
  - `METPAINTSILVER`: difuso 0,75→1; especular 0,7→0,3, potencia 3; envmap 3,5→0,2; metálico 1.
  - `PEARL`: difuso y especular de **colores distintos** según el ángulo (iridiscente); envmap tintado.
  - `CUSTOMPAINT_11` (cromo): difuso 0,5, sin especular, envmap ×2.
  - `CUSTOMPAINT_12` (mate): sin envmap, especular 0,1.
- **Qué se puede imitar con el material `complex` de s&box:**
  - Color del difuso ≈ RGB de la pieza × escala del difuso. En brillante y metalizada el difuso es blanco, así que el
    color se ve tal cual con el ángulo.
  - Familias:
    - brillante → metalness 0, rugosidad baja;
    - metalizada → metalness alto, rugosidad baja-media;
    - cromo → metalness 1, rugosidad casi 0;
    - mate → metalness 0, rugosidad alta.
  - **No se puede imitar** el cambio de color con el ángulo de la perlada (y de `CUSTOMPAINT_*`), la curva propia del
    envmap ni el `SpecularHotSpot`. Esto va como `APROXIMACIÓN:`, con un color medio entre mínimo y máximo y metalness
    intermedio.
  - Los valores de metalness y rugosidad por familia los decide la 03 comparando capturas: también son `APROXIMACIÓN:`
    (el juego no tiene PBR).

### 3. Rendimiento
**Mejoras por paquete:** `Physics::Upgrades` (`Physics/PhysicsUpgrades.hpp`). El `.cpp` del decomp está vacío, así que
se leyó el código de PC.

- **Tipos:** `TIRES` 0, `BRAKES` 1, `CHASSIS` 2, `TRANSMISSION` 3, `ENGINE` 4, `INDUCTION` 5, `NOS` 6.
- **Tabla `put_maps` en speed.exe** (0x8f87a0, 7 dwords por entrada): tipo, nombre, atributo de piezas,
  `<x>_upgrades` (nivel máximo) y `<x>_current` (nivel actual).
- **Cómo se aplica:**
  - `SetLevel` (00678ad0) → `UpgradeInternal` (00678730), con porcentaje = nivel / máximo.
  - `PUPartNode` (00677ce0) arma una colección que **mezcla linealmente** cada atributo float, `AxlePair` o int:
    `BlendParts_float_` (00676280) = `top·p + (1−p)·stock`.
  - Si el arreglo de piezas tiene 3 entradas `[default, _base, _top]`, mezcla `_base`→`_top`; si tiene 2
    (`[stock, _top]`), mezcla esas. Nivel 0 = de serie.
  - `DowngradeInternal` (00677a80) quita la pieza. Junkman: `junkman.default` con arreglos `*_package` de multiplicadores
    (×1,15 por ejemplo): no hace falta.
- **Niveles por auto** (`data/*.json`):
  - Los 6 autos de bonificación (`bmwm3gtre46`, `bmwm3gtr`, `camaro`, `corvettec6r`, `sl65`, `911gt2`): **todo 0 salvo
    nitro = 3**. **El BMW de la base solo mejora el nitro.**
  - Los demás: neumáticos 1–3, frenos 1–4, chasis 1–3, caja 1–4, motor 1–4, turbo 1–3, nitro 3.
- **Datos:** `tools/vlt_extract.py --car` ya exporta todos los niveles (`stock`, `_base`, `_top`) de cada clase física;
  `make_carspec.py` solo usa el de serie.
  - Ejemplo, 911 Turbo de serie → tope: más par en toda la curva, más agarre, muelles y amortiguadores más duros.
  - `AERO_COEFFICIENT` 0,21 → 0,265; capacidad de nitro 2,5 → 5; `PSI` 12 → 13.
- **Ajustes finos (`Physics::Tunings`, `PhysicsTunings.h`, sí en el decomp):** `Value[7]` en −1..1 (`TuningLimits`
  0x8A9350, todos ±1).
  - `STEERING`: `max_steering *= v·0,2 + 1` (`SuspensionRacer.cpp` ~1239).
  - `HANDLING`: círculo de tracción (v·0,2 + 1, 1 − v·0,2) (~1658).
  - `BRAKES`: reparto ±v·0,5 (~1598).
  - `RIDEHEIGHT`: `+INCH2METERS(v)` (~907, ~950, ~1838).
  - `AERODYNAMICS`: arrastre y carga aerodinámica × (1 + 0,25v) (`Chassis.cpp` ~387, ~423).
  - `NOS`: empuje +0,25v y capacidad −0,25v (`PhysicsInfo.cpp` 41–55).
  - `INDUCTION`: rango de carga y presión baja/alta ±0,25v (`PhysicsInfo.cpp` 60–110).
  - Hoy el port no los tiene (comentarios en `MWSuspensionRacer.csx` y `MWPhysicsInfo.csx`).
- **Cuándo se puede usar cada ajuste** (`CustomTuningScreen::IsTuningAvailable`, PC 00593f20):
  - dirección, manejo y altura: nivel de chasis > 0;
  - frenos: nivel de frenos > 0;
  - aerodinámica: alerón (ranura 44) o carrocería (23) que no sean de serie;
  - nitro: nivel de nitro > 0; turbo: nivel de turbo > 0.
  - **En el BMW de la base solo el nitro tendría ajuste** (salvo que la 04 decida mostrarlos todos con una
    `APROXIMACIÓN:`).
- MW no tiene mejora de peso ni ajuste de marchas.

### 4. Piezas visuales
| Ranura (id) | Qué | Dónde vive |
|---|---|---|
| `BODY` 23 | Kits `KITxx` (paragolpes, faldones, etc.) | `CARS/<AUTO>/GEOMETRY.BIN` |
| `SPOILER` 44 / `UNIVERSAL_SPOILER_BASE` 45 | Alerón propio (`KIT00_SPOILER`) y universales: `SPOILER`, `_PORSCHES`, `_CARRERA`, `_HATCH`, 60 cada familia, con variantes `_CF` de carbono | Propio en el auto; universales en `CARS/SPOILER*` |
| `ROOF` 62 | 67 tomas de techo | `CARS/ROOF` (compartidas) |
| `HOOD` 63 | `STYLExx_HOOD`, 18 por auto | `GEOMETRY.BIN` del auto |
| `FRONT/REAR_WHEEL` 66/67 | 164 llantas de marca, 17–20" (`INNER/OUTER_RADIUS`); límites del auto en `CarTypeInfo` | `CARS/WHEELS` |
| `BRAKE` | `KIT00` y `STYLE01–03` según nivel de frenos | `CARS/BRAKES` |
| `WINDOW_TINT` 81 | 31 polarizados (`WINDSHIELD_TINT_L1..L3_*`) | Solo material |
| `RIM_PAINT` 78 | 60 colores de llanta | Solo color |
| `DECAL` 70–75, `VINYL` 77/79 | 224 calcomanías y 155 vinilos | Pregunta 5 |

Lo mismo dicen `CarPartID.h` y el tipo por ranura de `SlotTypes`.

- **Universales:**
  - Alerones y tomas de techo se colocan en marcadores del sólido `BASE`: `SPOILER`, `SPOILER2` (si la pieza tiene
    `USEMARKER2`) y `ROOF_SCOOP` (`CarRender.cpp` ~1880, ~3264, ~3296). Por eso valen en cualquier auto con esos
    marcadores.
  - Las llantas se escalan al radio del auto.
- **Por auto:**
  - **Los 6 autos de bonificación (incluido el BMW de la base) solo tienen `KIT00`, sin capós ni marcadores:** no tienen
    piezas para cambiar salvo llantas, polarizado y color de llanta.
  - Los otros 32 tienen 3–6 kits, 18 capós y marcadores.
- **Tamaño:**
  - `GEOMETRY.BIN` 1,5–8,5 MB por auto (todos los LOD; 215 MB en total).
  - Las piezas extra en LOD A, por ejemplo en el 911: ~24,9 mil vértices (el kit de serie tiene 13,3 mil ≈ 1,08 MB de
    `mwmesh` JSON). **≈ +2–4 MB por auto.**
  - Compartidas: alerones ≈ 3,4 MB por familia (~42 mil vértices), techo ≈ 1,9 MB, **llantas ≈ 23 MB + 4,6 MB de
    textura** (283 mil vértices). Todo lo compartido ≈ 40 MB.

### 5. Vinilos y calcomanías
- **Vinilos:** `CARS/<AUTO>/VINYLS.BIN` trae ~276 texturas (138 vinilos + `_MASK`), 512×512 con paleta P8.
  `PREVINYL.BIN` trae 3 de 256×256.
- Se componen sobre `DUMMY_SKIN` (`CompositeSkin`) con `REMAP` de hasta 4 colores (`VINYL_COLOUR0_0..3`, atributo
  `NUMCOLOURS`).
- **Trabajo:** ≈ 20 MB por auto en PNG. Componer en ejecución a 512² pasa el tope de 10 M instrucciones de `.csx`, así
  que hay que repartirlo en varios cuadros o precomponer los colores.
- **Calcomanías:** 224 piezas compartidas, en las ranuras 70–75 (posiciones fijas en la textura). Mismo costo, menor.
  **Corrección de la 07:** no van en la textura, son modelos de calcomanía del auto con huecos (ver "Tuneo 07").
- Es la 07, opcional y grande.

### 6. Editar con C (código de Sandbox, ítem 3832911306)
- **Qué se selecciona:** la **raíz de red** (`FindNetworkRoot`). `CanSelect` solo excluye la etiqueta `world` y
  `NetworkMode.Never`.
- **Qué se muestra:** `GameObjectInspector.razor` lista `Components.GetAll()` **de la raíz** (no los hijos) y muestra
  solo las propiedades con **`[ClientEditable]`** (atributo del motor, `Sandbox.ClientEditableAttribute`).
  - Lo hace con `UISheet` y `MultiSerializedObject`, así que valen `Title`, `Description`, `Group`, `ToggleGroup`,
    `Range`, `Step` y `ShowIf`.
  - Controles de `UISheet.CreateControl`: bool, **enum (lista)**, **`Color` (selector)**, números con `Range`
    (deslizador), cadenas con `ResourceSelect`.
  - También muestra materiales, grupos de material y bodygroups de los `ModelRenderer` de la raíz.
  - Para limitar qué se ve: solo se muestra lo que lleva `[ClientEditable]`, y se puede ocultar con `ShowIf`/`Hide`.
- **Pestañas propias del inspector:** se pueden hacer con una clase `[InspectorEditor(Tipo)]` que implementa
  `IInspectorEditor` (`TrySetTarget(List<GameObject>)`, `Title`) y es un `Panel`. Se descubren por
  `TypeLibrary.GetTypesWithAttribute<InspectorEditorAttribute>()` (`InspectObjectTab.razor`).
  - **Comprobado en el editor (26.12.01):** `Game.Scripting.Analyze` acepta un componente `.csx` con
    `[Property, ClientEditable, Sync( SyncFlags.FromHost ), Range, Step, Group, Title]` (int y `Color`).
  - `[InspectorEditor]` **no** lo resolvió el análisis del editor ("Attribute type 'InspectorEditor' is unavailable"):
    habría que probarlo en Play.
- **Quién puede editar:** **cualquier jugador, cualquier objeto**. No hay chequeo de dueño ni de permisos.

### 7. Red
- **Quién cambia el valor:** `GameManager.ChangeProperty` (`GameLoop/GameManager.cs` ~330) es `[Rpc.Host]`: el valor se
  pone **en el host** por `TypeLibrary`. Después llama a `GameObject.Network.Refresh()`, el refresco completo del
  objeto.
- **Motor** (clon `sbox-public`, HEAD 2026-12-07):
  - `Refresh()` lo pueden hacer el dueño o el host.
  - Quien recibe acepta el refresco del dueño o del host.
  - Si no viene del host, `PreserveFromHostSyncMembers` conserva las `[Sync(SyncFlags.FromHost)]` locales.
  - Un refresco del host deserializa **todas** las propiedades de todos los componentes, también en el dueño (el
    conductor).
- **Para nosotros:** propiedad `[Property, ClientEditable, Sync( SyncFlags.FromHost )]` en un componente **de la
  raíz** del auto. Es el patrón del motor (`BaseNpc.Health`). La pone el host, viaja a todos, incluido el conductor
  aunque sea el dueño, y la recibe quien entra después en el snapshot.
- **Riesgo:** el `Refresh()` completo que hace Sandbox tras cada cambio puede pisar el estado que simula el conductor
  (velocidad, `MWNetState`) o dar un tirón. **Probar con 2 jugadores.** Si molesta, la alternativa es una pestaña
  propia (`IInspectorEditor`) que mande un RPC nuestro sin refresco.
- Cada cliente aplica lo visual (pintura, piezas) leyendo el valor sincronizado, porque la carrocería es local
  (`MakeLocal`). La física la aplica quien simula (el conductor), al ver que cambió el valor.

### 8. Guardado y duplicado
- **Guardar partida** (`Save/SaveSystem.cs`):
  - Serializa la escena (`child.Serialize()`) como diferencia contra la escena base, así que las `[Property]` se
    guardan.
  - Las `[Sync]` sin `[Property]` van aparte (`CollectSyncState`/`RestoreSyncState`).
  - Los hijos `NotSaved` no se guardan (`GameObject.Serialize.cs`: es lo que ya pone `MWCarModel.MakeLocal`).
- **Duplicador** (`Weapons/ToolGun/Modes/Duplicator/DuplicationData.cs` ~54): `obj.Serialize()`, así que copia las
  `[Property]`, **no** las `[Sync]` que no son `[Property]`.
- La physgun mueve el mismo objeto: no copia nada.
- **Hace falta:** que cada valor de tuneo sea `[Property]` (además de `[Sync]` y `[ClientEditable]`) y que el
  componente lo aplique en `OnStart` y al cambiar (no solo en un callback de cambio).

### Diseño propuesto
**Componentes nuevos de la base** (todos en la raíz del auto, para que el menú de C los vea):

| Componente | Qué hace | Subtarea |
|---|---|---|
| `MWCarPaint` | `PaintColor` (`Color`), `PaintType` (enum: `Gloss`, `Metallic`, `Pearl`, `Chrome`, `Matte`), opcional `RimColor`/`WindowTint`. Valor inicial = el de serie del auto. Aplica a la copia local del material de carrocería en cada cliente. | 02 (dato) + 03 |
| `MWCarTuning` | Nivel por paquete (`int` con `Range(0, máx)`; se esconde con `ShowIf` si el auto tiene máx 0) y los 7 ajustes finos (−1..1). Recalcula la física en quien simula. | 04 |
| `MWCarParts` | Una propiedad por ranura que el auto tenga: índice o nombre de pieza, en lista (enum no sirve porque es por auto: ver la 05). Arma la carrocería local. | 05 |

**Datos que genera cada herramienta:**
- `tools/carparts.py` (lector hecho en la 01; la 02 le agrega la salida): lector de `GLOBALB.BUN`.
  - Escribe `paint.json` por auto (pieza de serie, RGB, familia, material de luz).
  - Escribe `common/paints.json` con las 202 pinturas y los parámetros de su material de luz, para la lista de la 03 y
    sus `APROXIMACIÓN:`.
  - Lo empaqueta `make_addon_data.py` como siempre.
- `make_carspec.py` (04): agrega a `handling` los niveles `_base`/`_top` y el máximo de cada paquete (los datos ya los
  saca `vlt_extract.py`).
- `make_car_model.py`/`make_mwm_json.py` (06): exportan los kits, capós y piezas por ranura al proyecto de cada auto,
  más una lista de ranuras y piezas.

**Qué va en cada proyecto de auto:** sus datos de pintura de serie, de mejoras y su lista de piezas, y los modelos de
sus kits y capós. **Las piezas compartidas (alerones universales, tomas de techo, llantas, ≈ 40 MB) no van en la base:**
la 06 decide con el usuario un addon de piezas aparte o copiarlas por auto.

## Tuneo 02: color de serie (2026-12-07)
- **Datos:** `python -I tools/carparts.py <auto>` (paso "color de serie" de `make_all.py`) escribe
  `Assets/data/paint/paint_<auto>.json` (pieza, RGB, familia, material de luz, `Tint`, `Metalness`) y
  `data/paint/paints.json` (las 202 pinturas de `BASE_PAINT` + sus materiales de luz). `make_addon_data.py` los empaqueta:
  ranura `Paint` del auto (`mw_addon/cars/<auto>/paint.csx`) y común `paints` (`MWData.Common( "paints" )`, para la 03).
- **Aplicación:** `MWCarModel.ReadMwm` hace, al aparecer, una copia local del material `paint.vmat` (`Material.CreateCopy`)
  y le pone `g_vColorTint` y `g_flMetalness` de la ranura. El `.vmat` de la carrocería queda blanco (la herramienta ya no
  usa el gris `B9BCC2`). Código: `MWPaint.csx` (`MWPaintInfo`), `MWCarDefinition.SlotQuiet` (ranura opcional, sin error).
- `APROXIMACIÓN:` `Tint` = RGB/255 × punto medio del difuso mínimo/máximo del material de luz (en MW cambia con el
  ángulo); `Metalness` = `MetallicScale` del material de luz. La 03 los afina con capturas.
- **Autos propios (`ModelType = Prefab`):** no se toca su material. Declarar su color de serie se hará con la ranura
  `Paint` propia cuando la 03 haga la pintura editable (hoy el modelo de prefab no tiene un material "paint" identificado).
- **Probado:** BMW de la base en Play: sale rojo oscuro (`GLOSS_L1_COLOR44`, tint 0,50/0,05/0,07). `carparts.py` genera los
  datos de otros autos (p. ej. `911turbo`: `GLOSS_L1_COLOR75`, azul oscuro). Falta regenerar los 38 (tarea 08).

### Pedido del usuario (2026-12-07): el BMW de la base sale con su aspecto de la historia
En MW el M3 GTR de carreras nunca se ve de serie (rojo): siempre se ve ya tuneado, gris medio con vinilo azul. **El BMW de la
base (`bmwm3gtre46`) aparece por defecto así**, no con la pintura de serie (`GLOSS_L1_COLOR44`, que queda para los demás autos).
Dato: preset `M3GTRCAREERSTART` de `PresetRides` (y `E3_DEMO_BMW`): pintura `METAL_L1_COLOR41` (RGB 183,183,183) + vinilo
(pieza `PSRTEST`, corregido en la 07; antes decía `BMW_24`) + piezas de ese preset.
- **Pintura: hecha en la 03** (`carparts.py`, tabla `STORY_PRESET`: solo `BMWM3GTRE46`; el preset se lee de `PresetRides`, no está
  escrito a mano). Vinilo: **hecho en la 07** (`PSRTEST` con sus colores, ver "Tuneo 07"). **Falta** el resto de piezas del preset (05/06).

## Tuneo 03: pintura editable con C (2026-12-07)
- **`MWCarPaint`** (`Assets/code/MWCarPaint.csx`, en la **raíz** del auto; lo agrega `make_addon_data.py` al prefab de cada auto,
  también al del BMW y a los que clone `new_car.py`). Propiedades `[Property, ClientEditable, Sync( SyncFlags.FromHost )]` en el
  grupo "Paint": `PaintColor` (`Color`: selector), `PaintType` (`MWPaintType`: `Gloss`, `Metallic`, `Pearl`, `Chrome`, `Matte`:
  lista) y `PaintPreset` (1..202 = una de las pinturas de MW, 0 = ninguna: al cambiarlo el host copia su color y su tipo). Sin
  `ClientEditable` (no salen en el menú, sí se guardan/duplican): `Initialized`, `HasStock`, `PrefabMaterial`.
- **Valor inicial:** el host lo pone una vez en `OnStart` desde la ranura `Paint` (02; en el BMW, la del preset de la historia) y
  marca `Initialized`; el que aún no lo recibió deja la pintura de serie que puso `MWCarModel`. Guardar partida y duplicador copian
  las `[Property]`, así que un auto editado conserva su color (probado clonando uno editado: mismos valores y material).
- **Aplicación (cada cliente, `OnUpdate`, compara con lo último aplicado):** a la copia local del material de carrocería
  (`MWCarModel.PaintMaterial`, antes solo se creaba si había ranura `Paint`; ahora siempre que el modelo tenga `paint.vmat`):
  `g_vColorTint` = color × difuso medio del material de luz del tipo (`MWPaintCatalog.LightMaterialOf`: `REGPAINTRED`,
  `METPAINTSILVER`, `PEARL`, `CUSTOMPAINT_11` cromo, `CUSTOMPAINT_12` mate; del dato común `paints`), `g_flMetalness` y
  `g_flRoughnessScaleFactor` (**corregido en la tarea 17**, ver abajo; antes = rugosidad deseada / 0,3). **El `Vector4` del tinte lo
  interpreta el shader como sRGB**: medido con mate gris 0,2 y 0,8 en el capó (69 y 207 de 255, lo que da sRGB y no lineal).
- `APROXIMACIÓN:` por tipo (metalicidad / rugosidad): brillante 0 / 0,1; metalizada 0,9 / 0,35; perlada 0,5 / 0,2 (sin el cambio de
  color con el ángulo; usa el material `PEARL` genérico aunque cada preset de perlada tiene el suyo); cromo 1 / 0,02; mate 0 / 1.
  Elegidos mirando capturas del BMW (rojo de serie en los cinco tipos: brillante y mate se parecen porque el especular es poco
  visible con la luz de Sandbox; metalizada y cromo se oscurecen y reflejan). **No** comparados con MW: eso lo hace el usuario.
- **Tarea 17 (2026-12-09): rugosidad con Borealis.** El usuario vio los tipos cambiados (mate brillante, gloss mate, cromo mate oscuro).
  Causa, medida en Play con `tools/sbox/test_paint.cs` (autos en fila con `g_flMetalness`/`g_flRoughnessScaleFactor` a mano): en el
  shader `complex` actual el factor escala la **suavidad**, no la rugosidad (`rugosidad = 1 - textura × factor`; más factor = más
  espejo; el 0,3 de `TextureRoughness` queda 0,7 por el `processor=Inverse`). El código suponía lo contrario, así que el gloss (0,1)
  salía con rugosidad ≈ 0,77 y el mate (factor 3,3) con rugosidad ≈ 0 (brillante). **Arreglo:** `paint.vmat` lleva textura constante
  **0,5** (la inversión la deja igual; `make_car_model.py`) y `MWCarPaint.RoughnessFactor( r ) = 2·(1 - r)` (0..2, sin saturar).
  Los valores por tipo (`Roughness`/`Metalness`) **no cambiaron**: con la fórmula bien, gloss 0,1 sale con brillo especular claro,
  metalizada y perlada medias, cromo espejo, mate plano. `APROXIMACIÓN:` sigue igual (MW no es PBR) y **no se comparó con capturas de
  MW**. En el entorno gris del editor el cromo/metalizada salen oscuros (un espejo solo refleja el suelo y el cielo grises): si el
  usuario los ve oscuros frente a MW, el ajuste es bajar `Metalness` del cromo (~0,85) o de la metalizada (~0,7). **Autos aparte:** sus
  `paint.vmat` siguen con 0,3 (37 en `nfsmw_<auto>/`): hasta regenerarlos con `make_car_project.py` salen ~40 % más brillantes.
  **Arreglo (2026-12-09, tras las tareas 15-19):** con la fórmula de 0,5 los autos con vmat 0,3 (el shader ve 0,7) salían casi
  espejo en brillante, metalizada y perlada (lo vio el usuario). Ahora la ranura `Paint` lleva `VmatRoughness` (el valor del vmat,
  `carparts.PAINT_VMAT_ROUGHNESS` = el de `make_car_model.py`) y `MWCarPaint.ShaderRoughnessTexture` da 1 - ese valor, o 0,7 si no
  viene (autos publicados antes): factor = (1 - rugosidad) / textura. Así los autos viejos se ven bien con solo actualizar la base.
  Ojo: un auto con vmat 0,5 y ranura `Paint` vieja (sin el dato) sale mal: regenerar los dos juntos (`make_car_project.py --regen`).
- **Autos `Prefab`:** `MWCarPaint` busca en las copias locales del modelo (`MWCarModel.PaintRoot`) los materiales cuyo nombre
  lleve `PrefabMaterial` (por defecto `paint`; el buggy de prueba: `exterior`) y les pone una copia con `ModelRenderer.SetMaterial(
  mat, índice )`. Sin ranura `Paint` (`HasStock` falso) y mientras nadie lo edite (blanco brillante) **no toca** el material del
  modelo (el buggy sale como es). Probado con `test/mwtest_prefab_buggy.prefab` + el componente agregado por script.
- **Sin el componente** el auto se ve igual (color de serie de `MWCarModel`); `MWCarDefinition.EnsureComponents` no lo crea (un
  componente creado en ejecución no sincroniza bien).
- **Probado (editor, Play, host):** BMW sale gris metalizado (`METAL_L1_COLOR41`, preset 121); cambiar color/tipo por script
  (`TypeLibrary` `SetValue`, lo que hace `ChangeProperty`) se ve al instante en los cinco tipos; elegir el preset 5 copia su color
  (naranja) y tipo; clonar un auto editado; los atributos `ClientEditable`/`Sync`/`Property`/`Title`/`Group` están en las
  propiedades; sin errores nuevos en consola. Recorté lo que no hice: **`RimColor` y `WindowTint`** (necesitan los materiales de
  llantas y ventanas, no están en `MWCarModel`).
- **Lo que no se pudo probar aquí:** el menú de C real (mantener C sobre el auto), dos clientes (que el `Refresh()` completo de
  Sandbox no le dé un tirón al conductor que no es host: pendiente 24 a), `[Sync( FromHost )]` con un cliente que entra después.

## Tuneo 04: rendimiento (2026-12-07)
- **Datos** (`make_carspec.py`): `handling` lleva `Upgrades` = `{ Tires, Brakes, Chassis, Transmission, Engine, Induction, Nos }`,
  cada uno `{ Max, Parts: [secciones completas como las de serie] }` (orden de `put_maps`: `[stock, _top]` o `[default, _base, _top]`;
  `Parts` vacío si `Max` es 0). Sin `Upgrades` (autos viejos) no hay mejoras. Con todo en 0 el resto del JSON es idéntico al de antes.
- **Mezcla** (`MWUpgrades.csx`, de PC: `SetLevel` 00678ad0 → `UpgradeInternal` 00678730 → `PUPartNode` 00677ce0 → `BlendParts_float_`
  00676280): nivel ≤ 0 = de serie (`RemovePart`); 0 < nivel ≤ máx → p = nivel/máx; nivel > máx no hace nada; hacen falta ≥ 2 piezas;
  de = `Parts[len == 3 ? 1 : 0]`, a = la siguiente; cada float/`AxlePair`/int = `a·p + (1−p)·de`; con p ≥ 1 se usa la pieza de arriba tal
  cual. **Arreglos:** el resultado tiene el largo de la pieza "de" y un índice que falta en "a" cuenta como 0 (`Array::GetData` fuera de
  rango); por eso los 6 autos con una marcha más en el tope (`cobaltss`, `cts`, `is300`, `lancerevo8`, `mustanggt`, `rx7`: 7 → 8
  `GEAR_RATIO`) la ganan recién en el nivel máximo. `MWUpgrades.Apply( stock, niveles )` devuelve una copia del `MWCarSpec`.
- **Ajustes finos** (`MWTunings` en `MWVehicleContext.Tunings`, null = sin ajustes; fórmulas comprobadas en el código de PC): dirección
  (`CalculateMaxSteering` ×(0,2v+1)), manejo (círculo de tracción 1±0,2v), frenos (reparto ±0,5v), altura (`GetRideHeight` +v pulgadas,
  `SetCOG( 0, v )`, `DoWheelForces`), aerodinámica (arrastre y carga ×(1+0,25v)), nitro (empuje +0,25v, capacidad −0,25v), turbo
  (`InductionRPM` corre el rango ±v, presión baja −0,25v y alta +0,25v; `ShiftPoints` y los máximos de potencia usan la de serie, como
  el juego). Con todo en 0 cada ajuste es la identidad.
- **`MWCarTuning`** (`Assets/code/MWCarTuning.csx`, en la raíz; lo agrega `make_addon_data.py` como `MWCarPaint`): grupo "Performance"
  (`TiresLevel` … `NosLevel`, `int` 0..4) y "Tuning" (7 `float` −1..1, paso 0,05), todas `[Property, ClientEditable, Sync( FromHost )]`.
  **Cada cliente** recalcula la mezcla al ver niveles nuevos (es solo datos: el proxy usa `Spec` en `MWNetState.PlaceWheels` y el HUD, y
  hace falta al pasar a ser dueño) con `MWVehicle.ApplySpec` (motor: `SetSpec` recalcula cambios y potencia máxima; suspensión: radio
  y datos de neumáticos/frenos, posición de las ruedas; `SpecVersion` para que `MWHud` vuelva a mirar si hay turbo). Los ajustes se
  leen en vivo.
- `APROXIMACIÓN:` (1) `ShowIf` no existe en `.csx` ("Attribute type 'ShowIf' is unavailable"): se muestran los 14 valores; el host
  recorta cada nivel al máximo del auto y vuelve a 0 los ajustes que `IsTuningAvailable` (PC 00593f20) no permite. Disponibilidad a la
  vista en `CanUpgrade*` / `*Available`. Aerodinámica queda bloqueada hasta que la 05 ponga `HasAeroParts` (alerón o carrocería no de
  serie). (2) En MW se cambia en el garaje; aquí se puede con el auto andando (nitro: si el auto no tenía, se llena; marcha actual
  recortada a la última). (3) Junkman no portado.
- **Medido** (editor, Play, host; tiempo de simulación, recta a fondo):
  - Regresión BMW de serie: 0–100 2,58 s, 0–200 6,38 s, 334 km/h a 20 s, 369 a 30 s (antes ≈2,5 / 6,5 s).
  - BMW nitro apretado: nivel 0 → 1,92 / 4,72 s; nivel 3 (capacidad 5, empuje 1) → 1,75 / 3,63 s.
  - 911 de serie 3,08 / 10,68 s, máx 296 km/h en 30 s; todo al tope (niveles 9 recortados a 2,2,1,2,2,1,3) 2,20 / 6,70 s, máx 364;
    solo motor 2: 2,28 / 6,88 s, máx 360. 911 motor 1 y caja 1: par y relaciones a mitad de camino (p. ej. reversa 3,2 → 3,1).
  - Con `ChangeProperty` andando: nitro 1 da capacidad 3,333 y empuje 0,8333; dirección 0,5 en el BMW (sin chasis) vuelve a 0; nitro
    +1 llega a la física; sin saltos de velocidad ni contactos.
  - 911 a ~75 km/h, ángulo máximo de las ruedas con dirección −1 / 0 / +1: 22,6° / 26,9° / 30,2°.
  - Altura (911, chasis 1, rodando despacio): +1 sube la caja 1,0 in y −1 la baja 1,0 in. Parado con freno no se mueve hasta rodar
    (`DoSleep` del juego anula velocidades y fuerzas).
- **Autos aparte:** solo `nfsmw_911turbo` está regenerado con `Upgrades` y `MWCarTuning`; los demás (`nfsmw_<auto>/`) lo reciben al
  regenerarlos (`make_car_project.py --all --regen`, tuneo 08).
- **Sin probar:** el menú de C real, 2 jugadores (pendiente 24 a), y comparar cada mejora con MW.

## Tuneo 05: piezas visuales (2026-12-08)
- **Formato** (ranura `Parts` de `MWCarDefinition`, `data/parts/parts_<auto>.json`, empaquetada por `make_addon_data.py`
  como las demás; sin la ranura el auto no lleva `MWCarParts` y no cambia nada): `{ Slots: [ { Name, MwSlot, Aero, Stock,
  Parts: [ { Name, Meshes, RearMeshes, MarkerMeshes, Marker, Solids, WheelOffset, Objects } ] } ] }`.
  - `Name` de la ranura = propiedad de `MWCarParts` (`Body`, `Spoiler`, `Hood`, `Roof`, `Wheels`); `MwSlot` informativo
    (23, 44, 63, 62, 66); `Aero` = una pieza que no es la de serie habilita aerodinámica; `Stock` = índice de serie.
  - Auto de MW: `Meshes` = partes del `MwMesh` en el origen del modelo; `MarkerMeshes` van en el primer marcador de `Marker`
    que tenga el modelo (`SPOILER2` si la pieza tiene `USEMARKER2`, si no `SPOILER`; `ROOF_SCOOP`), o en el origen si no
    hay (como `CarRenderInfo::Render`); `Solids` = sólidos de MW de la pieza: sus marcadores (luces, escapes) cuentan solo
    con la pieza puesta; `WheelOffset` = [delante, detrás] en m (ecar `KitWheelOffsetFront/Rear[KITNUMBER]` × 0,001, ruedas
    hacia afuera); en `Wheels`, `Meshes`/`RearMeshes` = [izquierda, derecha].
  - Auto `Prefab`: `Objects` = nombres de hijos del prefab que se prenden con la pieza y se apagan con las otras de la
    ranura (dentro de `Body` o en cualquier parte del prefab: los de afuera se copian a la carrocería local). Pieza sin
    mallas ni objetos = "nada" (no cuenta para la aerodinámica).
- **`MWCarParts`** (`Assets/code/MWCarParts.csx`, en la raíz; lo agrega `make_addon_data.py` solo si hay ranura `Parts`):
  cinco `int` `[Property, ClientEditable, Sync( FromHost )]` (grupo "Parts"); el host pone la pieza de serie la primera vez
  (`Initialized`) y recorta cada valor a la ranura del auto; **cada cliente** arma su carrocería al ver que cambió
  (`MWCarModel.ApplyParts`, objetos locales bajo `BodyPivot`: `Part_<ranura>` y `AtMarker`) y copia `HasAeroParts` a
  `MWCarTuning` (aerodinámica de la 04 = `IsTuningAvailable` PC 00593f20: alerón o carrocería existente y distinta de la de
  serie). Al cambiar de pieza se rehacen los marcadores (`MarkersVersion`): `MWCarLights` y `MWExhaustFx` vuelven a armar
  flares y escapes.
- **Prueba** (`tools/make_test_parts.py mw 911turbo` copia el 911 a la base y exporta kits 00–04, 3 capós, alerón propio y
  universal y una toma de techo; `... buggy` escribe `test/mwtest_prefab_buggy_parts.prefab`; `... clean` borra todo;
  `tools/sbox/test_parts.cs` en Play con `GameManager.ChangeProperty`). `make_car_model.py` ganó `export(..., split, extra)`
  para separar sólidos de la carrocería y agregar sólidos de carpetas compartidas, y los marcadores `SPOILER`, `SPOILER2`,
  `ROOF_SCOOP` (para la 06).
- **Medido** (editor 26.12.01, Play, host): BMW sin piezas igual que antes (sin `MWCarParts`, 12 marcadores, 2 escapes,
  6 flares). 911: kit 2 → ruedas +75 mm y escapes del KIT02; kit 4 → 4 escapes, +65 mm; kit 3 → +55 mm; alerón universal en
  el marcador `SPOILER`, toma en `ROOF_SCOOP`; Body 9 → 4, Wheels 5 → 0; aero sí con kit o alerón no de serie, no al volver a
  serie; la copia del auto editado conserva las piezas. Capturas: kit, alerón, capó con tomas y toma de techo calzan. Buggy:
  `Kit_A`/`Kit_B` (uno fuera de `Body`), su `LEFT_EXHAUST` cambia con el kit, alerón prende/apaga, caja de física igual que en
  la 06. Sin errores ni tope de instrucciones.
- **Arreglado de paso:** con piezas exportadas, el 911 ya no junta los 10 marcadores de escape de todos los kits (salían
  escapes de más); sin ranura `Parts` (autos aparte de hoy) sigue como antes hasta que la 06 los exporte.
- `APROXIMACIÓN:` (1) sin `ShowIf` en `.csx`: se ven las cinco propiedades en todos los autos con piezas y el menú muestra el
  número, no el nombre (`MWCarParts.Summary` lo tiene). (2) Llantas: escaladas a `TireOffsets.w` (radio) y al ancho de la
  rueda de serie, pivote en el centro de la malla (MW escala también la de serie a `TireSkidWidth`; el port no). (3) Fibra de
  carbono (`SPOILER_SKIN1`/`ROOF_SKIN`) con la textura del auto/pintura, no la de carbono. (4) Polarizado (81) y color de
  llanta (78) **no hechos** (necesitan los materiales de ventana y llanta de la 06).

## Tuneo 06: piezas por auto (2026-12-08, en curso)
- **Herramienta:** `tools/make_car_parts.py` (`plan`) decide qué sólidos de `CARS/<AUTO>/GEOMETRY.BIN` van como pieza de cada ranura y
  arma el JSON de la 05; `make_car_model.export(..., parts=True)` (el paso "modelo y texturas" de `make_all.py`, desde ahora con
  piezas; `--sin-piezas` = como antes) los separa del `body` como partes aparte del `.mwm` y escribe `data/parts/parts_<auto>.json`.
  `make_mwm_json.py` ganó `--assets <Assets>` (pruebas de tamaño). `make_car_parts.py --medir [auto ...|--all]` da la tabla de piezas
  y tamaño estimado sin escribir nada. `make_test_parts.py copy <auto>` copia el auto de su proyecto a la base para probarlo en Play
  (con `clean` se borra); `tools/sbox/test_parts_real.cs` recorre las piezas reales de varios autos.
- **Qué piezas propias** (los 32 autos que las tienen; los 6 de bonificación solo `KIT00`: sin ranura, nada cambia):
  - `Body` (23): `KITxx_BODY_A` (3–6 kits; 3 en CarreraGT/FordGT/Murciélago/SLR). Cada kit es la carrocería entera (~4–7 mil vértices) con
    sus escapes; `WheelOffset` = `ecar KitWheelOffsetFront/Rear[xx]` × 0,001. KIT00 se separa de `body` (pieza de serie, mismos vértices).
  - `Hood` (63): `KIT00_HOOD_A` de serie + 17 `STYLExx_HOOD_A` (18 piezas). `APROXIMACIÓN:` el nombre es el del sólido; en `DBCarParts` la
    numeración difiere en dos (DB "12" y "22" = sólidos `STYLE13` y `STYLE23`) y no se leyó la tabla de modelos para unirlos; tampoco
    van las 11 variantes de carbono (`CARBONFIBRE`, mismo modelo con otra textura) ni los niveles de mejora (en Sandbox todo se puede elegir).
  - `Spoiler` (44): **resuelta la duda de la tarea 10: el alerón propio (`KIT00_SPOILER_A`) ES de serie.** `RideInfo::SetStockParts`
    llama `SetUpgradePart(slot, 0)` (`FindPartWithLevel`) y en `DBCarParts` cada tipo de auto tiene una pieza `SPOILER` de nivel 0 (los
    universales son de nivel ≥ 1). Los autos con ese sólido (911 Turbo, 997S, CarreraGT, Caymans, CLK500, CobaltSS, EclipseGT, FordGT,
    Gallardo, GTI, GTO, Impreza, Evo 8, Monaro, Mustang, RX-7, Supra, TT) ahora salen con él en la carrocería (`body_extra`). Mientras no haya
    alerones universales que elegir no hay ranura `Spoiler`.
  - Textura nueva: `BRAKELIGHT_CENTRE` (luz de freno central del alerón de serie) = la apagada del auto, `APROXIMACIÓN:` siempre apagada.
  - Sin textura de pieza que falte en ninguno de los 38 autos (la herramienta avisa si faltara).
- **Tamaño** (lo que viaja en el paquete: datos `.csx` + materiales + texturas + sonido; medido en 3 autos): 911 Turbo 3,8 → 6,1 MB
  (+2,3), 997S 3,5 → 6,6 (+3,1), A3 3,8 → 7,3 (+3,5). Estimación para los 32 autos con piezas (vértices × 81 B/vértice de JSON, medido en
  el 911): **≈ 86 MB entre todos** (1,3–3,9 MB cada uno); casi todo es `mwmesh.csx`. El `.mwm` binario y `mw_addon/<auto>.mwm.json` del
  proyecto crecen igual, pero no se publican.
- **Probado en Play** (editor 26.12.01, host; 911 Turbo, 997S y A3 copiados a la base): cada kit cambia carrocería, escapes (911: 2 → 4 → 2),
  corrimiento de ruedas y aerodinámica; cada capó cambia; vuelta a serie correcta; sin errores en consola. Capturas del 911: alerón de serie
  con la luz central, kit 3 (paragolpes y alas anchas), capó con toma. Falta ver los otros kits y el menú de C real (pendiente 24).
- **Piezas compartidas — hechas (2026-12-08, decisión del usuario: cada auto lleva su propia copia, aunque se repita entre addons).**
  `make_car_parts.shared_plan` las saca de `DBCarParts` (ranuras 44, 62 y 67, nivel ≥ 1) y las une a sus sólidos con el mismo cálculo que el
  juego (`CarPart::GetModelNameHash`: hash de cadena del medio + nombre + `_A`, base 0xFFFFFFFF / tipo de auto / marca):
  - `Spoiler`: el propio de serie + los universales de la familia del auto (60 por familia, 58 la HATCH, con las variantes de carbono; la
    familia sale de `SlotTypes`: PORSCHES, CARRERA, HATCH o la general). Van en el marcador `SPOILER`/`SPOILER2` (`USEMARKER2`) y, si el auto
    tiene `KIT00_UNIVERSAL_SPOILER_BASE`, con esa base. Un auto sin marcador `SPOILER` no los lleva (los 6 de bonificación).
  - `Roof`: 66 tomas + "NO ROOF SCOOP", en `ROOF_SCOOP` (solo autos con ese marcador).
  - `Wheels`: 41 diseños de marca en **un solo tamaño (18", `WHEEL_SIZES`)** + la de serie. Cada tamaño más suma ≈ 5,7 MB por auto (las 164 de MW
    serían ≈ 23 MB por auto). Valen en todos los autos (CarTypeInfo 17–20 en los 84 tipos). Los 5 autos de bonificación fuera de la base solo
    llevan `Wheels`. **El BMW de la base no lleva ninguna** (`BASE_CARS` en `make_car_parts.py`): la base no crece.
  - **Cambio en la base** (`MWCarModel.MeshModel`): la malla `<nombre>~L` se arma reflejada en Y (vértices, normales y orden de triángulos)
    desde `<nombre>`: la llanta izquierda no se guarda aparte (mitad de peso). Y un arreglo de la 05: `Model.Bounds` de un `Model.Builder` vale
    ±`float.MaxValue` en .csx y `BBox.AddPoint` no cambiaba nada, así que el escalado de llantas daba 0/NaN; ahora la caja de cada malla se
    calcula a mano (`_meshBounds`, también `Mesh.Bounds`).
  - `make_car_model.py`: el plan de piezas corre antes de leer las texturas (las compartidas traen las de su carpeta); salta los triángulos con
    índice = nº de vértices o vértice basura (911 `KIT02_DECAL_LEFT_QUARTER_*`); `--sin-compartidas` las omite. `APROXIMACIÓN:` la textura
    `0xDDA11455` (grupo grande de las tomas de techo que no son de carbono; sin nombre ni archivo, en las `_CF` esa ranura es `CARBONFIBRE`) =
    pintura del auto. Polarizado y color de llanta siguen sin hacer.
- **Regenerados los 37 autos fuera de la base** (`make_car_project.py --all --regen`, sin errores ni texturas faltantes): 32 con Body/Hood/Spoiler/
  Roof/Wheels (Body 3–6 kits) y 5 de bonificación solo con `Wheels`. Tamaño: `mwmesh.csx` ≈ 16–17 MB por auto (antes ≈ 3,4 MB), **≈ 531 MB entre los 37**; el
  911 Turbo pasó de ≈ 6 a ≈ 18 MB publicados.
- **Probado en Play** (911 Turbo, editor 26.12.01, host): cada ranura cambia y vuelve a serie sin errores; llantas con escala ≈ 0,99–1,02;
  capturas: llanta derecha, izquierda reflejada (BBS RX, sin caras al revés), alerón universal, toma de techo con pintura y de carbono. **No
  probados en Play** los otros 36 regenerados (el editor se cerró durante la comprobación). Falta el menú de C real y 2 jugadores.

## Tuneo 07: vinilos y calcomanías (2026-12-08)
**Vinilos** (`MWCarVinyl.csx`, ranura `Vinyls`, `tools/make_vinyls.py`):
- Cómo los compone MW (`CompositeSkin32` PC 0073b010, `RemapColour` 0073afa0, `GetBlendColour` 0073ae60): `DUMMY_SKIN` se llena
  con la pintura y encima va **una** capa (ranura 77 `VINYL_LAYER0`, piezas partid 79). Textura `<MODELO>_<TEXTURE_NAME>` y máscara
  `..._MASK` (P8 512², la máscara usa el canal G de su paleta). Con `REMAP`, los pesos son R, G, B /255 del píxel sobre los colores de
  las ranuras 79–81 (las 80 muestras `VINYL_L1_COLORxx`); mezcla por alfa máximo con truncado entero. Ranura de color vacía:
  `0xFF << (j·8)` (rojo, verde, azul). Máscara ≥ 0x80 reemplaza la pintura, 0 < m < 0x80 mezcla con peso m/128, 0 deja la pintura.
- Grupos (`p.group`): 0 Flame, 1 Tribal, 2 Stripe, 3 RaceFlag, 4 NationalFlag, 5 Body, 6 Unique, 7 Contest, 8 especiales (presets).
  BMW: 137 vinilos (1,7 MB empaquetado); 911 135; A3 135.
- Datos: PNG RGB (R = índice de color, G = máscara 0..128) en base64 dentro del JSON (una PNG gris con índice combinado no alcanza:
  `PSRTEST` tiene más de 255 combinaciones). En ejecución: base64 → `Bitmap.CreateFromBytes` → `GetPixels32` → tabla colores × 129
  → 128 filas por cuadro (≈ 1,3 M instrucciones) → `Texture.Create( 512, 512 ).WithDynamicUsage().WithMips()` + `Update( Bitmap )` →
  `g_tColor` de la copia local del material de carrocería. `MWCarPaint.SetColorInTexture` deja el tinte solo con el difuso del
  material de luz (la textura ya trae la pintura).
- El BMW aparece con el vinilo de la historia (`M3GTRCAREERSTART`: `PSRTEST`, colores `VINYL_L1_COLOR01`, `COLOR03`, ranura 81 vacía).
- Verificado en Play (host): cambiar de vinilo tarda 1–2 cuadros de ~18 ms; `FLAME01` con colores sobre pintura (20,20,20) sale
  **idéntico** a la fórmula del juego en Python (0 diferencias de 786 432 canales); la pintura gris con y sin vinilo coincide a 0,3/255
  (la textura se lee como sRGB, igual que el tinte); una copia del auto conserva vinilo y colores.
- APROXIMACIÓN: los colores del vinilo son un selector libre (en MW, las 80 muestras); el menú muestra grupo y número, no el nombre;
  no hay `[ShowIf]` en `.csx`; el brillo del vinilo no se usa.

**Calcomanías** (`MWCarDecals.csx`, ranura `Decals`, dato común `decals`, `tools/make_decals.py`):
- Cómo las pone MW (`CarRenderInfo::UpdateDecalTextures`, decomp `World/CarRender.cpp` ~2029): ranuras 70–75 = ubicaciones
  (parabrisas, luneta, puertas, paneles traseros). La pieza de cada una es un **modelo** de calcomanía del auto
  (`<AUTO>_[KITxx_]DECAL_<UBICACIÓN>_<SHAPE>_<SIZE>_A`; puertas y paneles cambian con el kit) con hasta 8 huecos: grupos con las
  texturas `DUMMY_DECAL1..6`, `DUMMY_NUMBER_LEFT/RIGHT`. Hueco j de la ubicación i = ranura 83 + 8i + j, textura `<NAME>_<SHAPE>`
  (continuación del hash); vacío = `DEFAULTALPHA`. Sin pieza de capó, ninguna calcomanía. Ventanas y paneles: 1 hueco; puertas: 6 + 2
  dígitos. El BMW solo tiene sólidos de calcomanía de KIT00 (DBCarParts lista KIT01–06 para todos).
- `make_car_model.py` saca esos sólidos como partes `decal_*` del `.mwm`; los grupos de cada hueco usan `mat/dummy_*.vmat`
  (translúcido y vacío). En ejecución hay un objeto local por hueco con `MaterialOverride` = copia del dummy con la textura de la
  calcomanía (RGBA, el alfa va en `g_tColor`). El kit se toma de la malla `kitNN_*` de la pieza Body.
- Valores: número 1..204 del catálogo (0 = nada) por hueco + `RaceNumber` (-1..99). Catálogo: 46 ms la primera vez; cada textura 1–2 ms
  (4 por cuadro como mucho).
- Verificado en Play (host): 6 ubicaciones y 20 huecos con capturas (parabrisas y luneta con 5ZIGEN, puertas con 6 marcas y el 47),
  fuera de rango se corrige en el host, número de 1 y 2 dígitos, copia del auto. Prueba: `tools/sbox/test_decals.cs`
  (`test_vinyl.cs` para vinilos).
- **Hallazgo:** `ModelRenderer.SetMaterial( mat, índice )` **no usa el índice**: solo pone `MaterialOverride` (IL leído en el editor).
  Por eso las calcomanías van con un `ModelRenderer` por hueco (`MWCarModel.PartGroupCount/PartGroupMaterial/PartGroupModel`).
  `MWCarPaint.FindTarget` (autos Prefab) usa esa llamada: en un modelo con varios materiales pintaría todo (ver dudas).
- APROXIMACIÓN: se elige por número, no por nombre (`Summary` dice qué hay); un solo número de carrera para las dos puertas; de 0 a 9
  solo el dígito derecho.
- Los demás autos llevan vinilos y calcomanías al regenerarlos (`make_all.py` corre las dos herramientas; `make_car_project.py` ya se
  lleva `data/**/*_<auto>.json`): queda para la 08.

## Peso de los datos en multijugador (tarea 15, 2026-12-09)

**Síntoma:** con la base + 35 autos aparte, un amigo que entra se queda en 68 % de la carga.

**Causa (código del motor en `sbox-public` + log del cliente):** el host manda el texto de **todos** los `.csx` montados (menos
`*.server.csx`) en el snapshot de la tabla de red "Scripts", como **un solo** mensaje confiable, comprimido con LZ4 y partido en
trozos de 128 KiB. El cliente rechaza un mensaje de más de 1024 trozos ("Chunk total N exceeds 1024 limit", ≈ 128 MiB comprimidos)
y la carga queda esperando ese snapshot para siempre. Con los 38 autos eran ≈ 609 MB de `.csx` → 1899 trozos (≈ 237 MiB). Casi
todo eran datos metidos en `.csx` (regla de la tarea 02): `mwmesh.csx` 536 MB (mallas en JSON) y `vinyls.csx` 63 MB (PNG en
base64). Lo que no es `.csx` (texturas, sonidos, modelos) **no** pasa por esa tabla: viaja con la descarga del paquete.

**Formato elegido (malla y vinilos en PNG sueltos):**
- **Malla (`mwmesh`, formato 2):** el índice `mw_addon/<auto>.mwm.json` (piezas, grupos, material, cuántos vértices/índices,
  dónde empiezan y los rangos de cuantización) sigue en `mw_addon/cars/<auto>/mwmesh.csx` (~130 KB); los vértices e índices van en
  `mw_addon/cars/<auto>/mwmesh.png` (RGBA, 2048 de ancho). Vértice = 4 píxeles (5 con color de vértice) de pares uint16: posición
  cuantizada con la caja de **la pieza** (sin grietas entre grupos), UV con la del grupo, normal `n·32767+32768`. Índices: 2 por
  píxel. Error máximo medido: 0,0014 in en posición. `MWCarModel.DecodeGroup` lo decodifica al pedir el grupo
  (`Texture.Load( ruta ).GetPixels( 0 )`, bytes exactos, probado también el alfa) y sigue leyendo el formato viejo
  (`V`/`C`/`I` en el JSON) para autos publicados antes.
- **Vinilos:** cada PNG suelto en `mw_addon/cars/<auto>/vinyls/<nnn>_<nombre>.png`, el JSON con `File` en vez de `Png`
  (`MWCarVinyl` acepta los dos). 137/137 vinilos del BMW comparados byte a byte con los de base64.
- Los PNG se listan en `MWAddonFiles.Textures` del prefab (`make_addon_data.py`, `make_car_project.py`) para que se publiquen.
- **Descartado:** `.vmdl` (habría que compilar un modelo por pieza y grupo, ~2000 por auto, y perder el armado por código de
  kits/espejado/calcomanías; tampoco arregla solo las sombras de la tarea 20: queda igual que antes) y JSON más compacto (aun a
  la mitad seguirían siendo ≈ 300 MB por la tabla "Scripts", y el límite lo pone la suma de **todos** los addons montados).

**Tamaños (38 autos):**

| | Antes | Después |
|---|---|---|
| Todos los `.csx` (lo que pasa por "Scripts") | ≈ 609 MB | **16,6 MB** |
| — índices `mwmesh.csx` | 536 MB (malla entera) | 5,0 MB |
| — `vinyls.csx` | 63 MB | 1,4 MB |
| `mwmesh.png` (descarga del paquete) | — | 76 MB |
| PNG de vinilos (descarga del paquete) | — | 47 MB |

Un auto aparte típico (911 Turbo) pasó de 50 a 25 MB en disco. Carga del host antes (log): `game.load ... 39294ms [...
resources=20455, scripts=4401, scene=12940]`; después no se puede medir sin publicar.

**De paso:** (a) `MWCarModel` había perdido en d2762ec4 el espejado de piezas `~L` (tuneo 06) y las cajas de las mallas: vuelto a
poner; (b) `tools/sbox/publish_sent_with_scripts.cs` estaba guardado con `Publicar = true` (commit 049d2290): vuelto a `false`.

**Verificado:** BMW aparece con modelo, vinilos y calcomanías (captura); `test_parts_real` con todas las ranuras en 911turbo, a3 y
bmwm3gtr (ruedas espejadas bien); `test_spawn_drive.cs` 40 s manejando sin errores; los 37 autos aparte y el BMW regenerados sin
errores (`tools/logs/t15_regen_all.log`). `smoke_test.py` no se corrió tal cual (abre su propio editor y había uno abierto): se
corrió su script de prueba en el editor abierto. Publicación de la base en seco: 579 archivos, 12 MB, con `mwmesh.png` y los 137
PNG de vinilos.

**Ojo al publicar:** la base y los autos aparte hay que **republicarlos juntos**. Un auto nuevo con la base vieja no carga la
malla (la base vieja no sabe leer el PNG); la base nueva sí lee los autos viejos, pero mientras quede un auto viejo montado sus
`.csx` gordos siguen pasando por "Scripts".

## Caídas de FPS con nitro y choques (tarea 16, 2026-12-09)

**Causa: Breen 1.0.12 (s&box 26.12.08) deja interpretado para siempre todo método que lee una `const` de OTRA clase.**
Pasa con `MathF.PI`, `Math.PI`, `float.MaxValue`, `int.MaxValue`, una `const` nuestra de otra clase (`MWSpace.MetersToInches`,
`MWU.PI`), una `const string` de otra clase y **cualquier valor de enum** (nuestro o del motor: `MWShiftStage.X`,
`FindMode.InSelf`). Ese método no pasa nunca a DirectIL y corre ~20-50 veces más lento (bucle bilineal de 1058 vueltas:
9,5 ms interpretado contra 0,2-0,5 ms en DirectIL). Sí pasan a DirectIL (tras ~20 llamadas): literales, `const` de la misma
clase, `static readonly` (también de otra clase) y propiedades estáticas (`Vector3.Zero`). Medido con un componente de prueba
temporal (borrado) variando una sola cosa por vez; la regla quedó en `tareas/00_COMUN.md`.

**Medición** (`tools/sbox/test_fps_events.cs`, también `smoke_test.py --fps`): BMW con el jugador sentado (cámara, HUD y
sonido locales), 5 nitros de 1,5 s y 5 choques contra una pared a 90 km/h; tiempo real de cada cuadro. Aislar: lista de
componentes a apagar en `%TEMP%/mw_fps_off.txt`. Editor con la ventana del juego a media pantalla (8:9).

| | antes | después |
|---|---|---|
| sin eventos (mediana / peor) | 7,2 / 29,6 ms | 6,6 / 14-16 ms |
| nitro activo (mediana) | **28 ms** (las 5 veces) | 6,7-7,1 ms |
| choque (cuadros > 2× mediana en 3 s) | 18-38 | 1-4 (peor 13-15 ms) |

Reparto con nitro antes del arreglo (apagando uno por uno): HUD ~9 ms (la barra de nitro `MWHudMulti.Update` se recompone en CPU
cada cuadro mientras baja, con `MathF.PI` → 9-15 ms por llamada), llamas ~7 ms (`MWParticleRenderer` con `MWSpace.*`), sonido
~5 ms (`MWGinsuLoopBank.Update` y el intérprete AEMS `MWAems` con `MathF.PI`), luces ~1 ms. Los choques: sonido (módulos AEMS) y
partículas por lo mismo.

**Arreglo** (sin cambiar valores): `MWSpace.MetersToInches/InchesToMeters` y `MWU.Epsilon/PI/TWOPI` pasan de `const` a `static
readonly`; `MathF.PI` → `MWU.PI` (mismo float) en MWHud, MWCollisionFx, MWCarSfx, MWAems, MWSndUtil, MWCarLights, MWChaseCamera y
MWBodyMotion; `MWParticleRenderer.Curve` ya no crea un arreglo por llamada y `Apply` calcula las 4 bases de la curva una vez por
partícula (mismas operaciones en float). Descartado: máscara de CSS (`mask-image` + `mask-angle`) para la barra: el arco no
coincide y el color sale oscurecido (gamma doble en la capa de máscara); y `Bitmap` no tiene un modo de mezcla "destino × alfa".

**Queda:** (a) el resto del addon sigue con enums y `const` de otras clases en métodos calientes (física, mezclador, AEMS):
anda, pero interpretado; barrerlo es un trabajo aparte (pendiente 28). (b) Cada 1-2 min sale un pico de ~130 ms con una
recolección de basura completa (gen2), con o sin nitro/choques: no es de esta tarea (memoria: JSON grandes, tarea 15).

## Tarea 19: frenos metidos en la llanta (2026-12-09)

- Causa: MW no deja el freno en el origen de la llanta: lo corre hacia adentro el Y del marcador `FRONT_BRAKE`/`REAR_BRAKE` que lleva el **modelo de la llanta** (`CarRenderInfo` ~1475 `WheelBrakeMarkerY`; en `Render` ~3374 `brake_trans_pivot.y = marcador × escala de ancho`; sin marcador trasero, el delantero). El port no lo aplicaba: el freno quedaba en la cara de afuera de la llanta y sobresalía 3-8 cm (BMW 4,6 cm, Gallardo 7,6 cm).
- Arreglo: `make_car_model.py` hornea el marcador del tire de serie en las mallas `brake_*` (`dy` antes de reflejar) y guarda `BrakeMarkerY` en `<auto>.json`; `make_car_parts.py` pone `BrakeMarkerY` [delante, detrás] en cada llanta de tuneo; `MWCarModel.ApplyMwWheels`/`MoveBrake` corre el freno `marcador × escala de ancho − marcador de serie` (+Y a la derecha, −Y a la izquierda). Probado con `tools/sbox/test_brakes.cs` en bmwm3gtr: simétrico, hacia adentro, con 3 llantas de tuneo.
- Fuera de alcance, pendiente: en el port el freno cuelga del pivote que gira con la rueda (pitch); en MW el freno solo sigue la dirección. Se nota en la pinza.
- Autos aparte a regenerar para recibir el arreglo: todos (`make_all.py <auto>` o `make_car_project.py --all`); solo se regeneró bmwm3gtr.

## Calidad de vida 01: brillo y reflejo de los materiales (2026-12-19)
- **Antes:** todo `.vmat` del auto salvo `paint.vmat` iba sin `TextureRoughness` y con metalicidad 0. Con el motor 26.12.18
  `complex.vfx` corre sobre `core/shaders/standard.shader` (fuente legible en la instalación): sin textura usa
  `default_rough.tga` (gris 128) y `g_flRoughnessScaleFactor` 1 → rugosidad ≈ 0,5 en todo (brillo ancho y débil, sin reflejo
  nítido). Comprobado en Play: `TextureRoughness` 0,05 / 0,95 con metal 1 sobre todo el auto da espejo / mate (el valor del
  `.vmat` es la rugosidad que usa el shader con factor 1).
- **MW en PC** (efecto fx_2_0 de `speed.exe` en 0x5412F8, técnica sin sombras vs_1_1 @ 0x54B120 + ps_2_0 @ 0x54AD1C,
  desensamblados con `D3DDisassemble`; constantes de `FUN_006c76e0`): el color especular va de `SpecularMin` (rasante) a
  `SpecularMax` (de frente) con (N·V)^`SpecularPower`, y el ps hace un Phong de **exponente fijo 16** × 2 con ese color; el
  envmap es un cubo **aditivo**, sin desenfoque, × 0,5 × (`EnvmapMin` → `EnvmapMax` con (N·V)^`EnvmapPower`, solo el canal R),
  y especular y envmap van × el alfa del difuso. `SpecularPower`/`EnvmapPower` × 1,0 (`[0x9018E0]`, `[0x9018DC]`); el
  especular además × `TimeOfDay[+0x60]` (no se siguió: se toma 1). `MetallicScale` y `SpecularHotSpot` no se usan en PC.
- **Regla** (`make_car_model.light_pbr`, todo sale de los datos; detalle y `APROXIMACIÓN:` en el código): con N·V = 0,5 (como el
  alfa), s = 2·especular·alfa, r = 0,5·envmap·alfa; metal = (r − 0,07)/0,93 (0,07 = lo que ya refleja un dieléctrico, Schlick con
  F0 0,04); rugosidad = √0,1·s^(−1/4) (mismo pico especular/difuso con GGX; 1 sin especular) × (1 − r/0,07) (el envmap de MW es
  un espejo). Resultados: `CHROME`/`MAGCHROME` 0 / 1; `MAGSILVER` 0 / 0,43; `HEADLIGHTGLASS` 0 / 0,65; `WINDSHIELD` 0 / 0,29;
  `CARBONFIBER` 0 / 0,08; `ALUMINUM` 0,30 / 0; `DULLPLASTIC` 0,43; `INTERIOR` 0,51; `RUBBER` 0,61; `BOTTOM`, `BRAKEDISC`,
  `DRIVER` 1 (mate).
- **Nombres:** un `.vmat` por textura y material de luz (`<textura>__<material de luz>`; si dos materiales de luz dan lo mismo
  con una textura, uno solo). La luz de freno encendida va con el material de luz de la apagada. Al exportar se borran los `.vmat`
  de `mat/` que el modelo ya no usa (si no, se publicarían). BMW: 38 materiales; corvette: 192 (antes 74, casi todo
  llantas de tuneo × 4 materiales de luz). `paint.vmat` no cambió.
- **Probado:** BMW regenerado; capturas antes/después en flatgrass (`map workshop://3819030036` en Play, script
  `tools/sbox/test_materials.cs`): el parabrisas pasa de blanco lechoso a vidrio con reflejo nítido; llantas, parrilla y
  cromados con reflejo metálico. En la escena del addon (sin cielo ni sondas) el metal refleja gris oscuro: probar siempre en un
  mapa. Corvette generada solo en una carpeta temporal (no se puede ver en el editor de la base). **Sin regenerar** los autos
  aparte ni comparar con MW.

## Dudas abiertas / pendientes

- **Tarea 18 (turbo por nivel de inducción):** hecho en código y datos (`TurboLevels` en `sound_<auto>.json`, `MWCarSound.CheckTurboLevel`), falta probarlo en Play con el Mustang GT (supercargador) tras `make_car_project.py mustanggt --regen`; los autos aparte con turbo necesitan `--all --regen` para recibir `TurboLevels`.

(Las tareas citadas abajo son las viejas, borradas el 2026-12-06; están en el historial de git.)

1. **Marcas** (tarea 01, addon 2026-11-20): portadas 1:1 contra el código de PC (ver "Marcas en el addon"). Queda: confirmar con capturas del juego si el ×2 del alfa es correcto (`SkidOpacity` 1 = ×2, 0,5 = sin ×2: depende del shader de PC, no visto); la visibilidad para el orden de borrado es aproximada; las marcas se calculan por paso de física (60 Hz) y no por cuadro; el `.cs` viejo (`Code/MW`) no se actualizó.
2. Convención PS2 (0x80 = 1.0) aplicada a colores/alfa de partículas: verificar contra el juego.
3. Validación (fase 4): telemetría leyendo memoria de speed.exe; confirmar pLatForceMultipliers y 60 Hz.
4. Pintura/vinilo (VINYLS.BIN), shader de pintura. (Vinilos y calcomanías: hechos en la tuneo 07; ver el punto 25.)
5. Sonido: hechos cambios, turbo, nitro, viento y rodadura (ver tarea 02). Capa AEMS del motor: **hecha en el addon** (2026-11-25, ver la sección de sonido). Pendiente: módulo FX_SKID (las entradas del chirrido ya están portadas), mezclador dinámico: **portado y validado contra el juego** (MWMixer), con estas aproximaciones: sin túneles/oclusión/zonas de reverb (`SFXCTL_Tunnel` 0..4 = 0; seco/húmedo AEMS de `g_REVERBFXMODULES[RVRB_CITYOPEN]`, sin zonas de reverb del circuito ni sus rampas), opciones de audio = `AudioSettings::Default` (propiedades en MWMixer), `g_ActiveSFXStates` = 0 (`SFXCTL_GameState`), radar = 0, POV (ahora lo escribe `MWChaseCamera`), autos remotos como autos de IA con eMM_AIRACECAR (multijugador 07, segundo mezclador), `m_fSphereRadius` del viento = 0 (en PC nadie lo escribe: vale lo que tenga la memoria; `mw_live.py` lo lee),  mapa solo de circuito (`mixmap_mapoutput.json`; drag/pantalla dividida exportados pero no se eligen solos), transiciones de superficie y piso mojado en rodadura (necesita nombre de superficie en `SimSurface`), `SFXCTL_AccelTrans`. **Módulos AEMS:** ya se pueden portar 1:1 con `aems_sim.py` + `MWAems.csx` (hechos: CAR_TRANNY, la capa AEMS del motor y, desde 2026-11-30, FX_SKID, FX_WIND, FX_NITROUS, FX_PURGE, FX_SHIFTING_01, CAR_SWTN, CAR_WHINE y FX_ROADNOISE). Falta FX_TURBO_01 (el M3 no tiene turbo); cada uno puede usar primitivas que aún no están portadas (el emulador avisa). **Addon (.csx):** GINSU por bucles fundidos (sin `SoundStream`; falta escucharlo contra el juego); el sonido de autos de otros clientes recibe RPM, marcha, acelerador y deslizamiento por `MWNetState` (2026-11-30, suavizado; superficie fija asfalto);
6. Speedbreaker: física portada, falta tecla y cámara lenta.
7. Superficies: todo asfalto; falta mapear materiales de s&box a `simsurface`.
8. Cámara (tarea 07): choques conectados (2026-11-22) y sacudón `MaybeCameraShake`/`ApplyCameraShake` portado (2026-11-23); falta compararlos con el juego. Desde 2026-11-30 el conductor es dueño del auto y lo simula (tarea 15), así que la cámara corre en su cliente. Superficie real para CAMERA_NOISE (tarea 04), confirmar en el juego la altura del ancla (capó/paragolpes) y los ejes del ruido. Speedbreaker/momento cinemático: el zoom (LAG/(1−0,4·x)) está en 1.
9. Sonido: si aún suena áspero, comparar con `previews/gin_tvr_cerbera_accel_raw.wav` (grabación GINSU decodificada sin síntesis). Si ese WAV también suena así, es propio del códec EA-XA.
10. Suspensión (tarea 14): con el paso de 1/60 (2026-11-20) el rebote bajó (1,5 m → 9 cm), pero en aterrizajes fuertes la caja de s&box sigue tocando el suelo en el punto más bajo. En el juego el choque cuerpo-suelo usa las **cajas de `CollisionGeometry` del auto** (primitivas `VSGROUND`, `RigidBody::DoInstanceCollision2d` → `ResolveGroundCollision` con `GROUND_ELASTICITY`/`GROUND_FRICTION` de rigidbodyspecs y empuje por la penetración más profunda), no la caja de la física: portarlo es de la tarea 05. Antes (50 Hz): Causa medida: la caja de colisión de s&box (fondo = brazo de las ruedas, 12 cm sobre el suelo en reposo) toca el suelo antes del tope de recorrido (17 cm libres), s&box anula la velocidad de bajada y los muelles, comprimidos 14–15 cm, la lanzan a +4 m/s en un paso. El juego no frena así (el tope es `ModifyYPos`; el choque del cuerpo con el mundo es de la tarea 05). Falta decidir: caja de colisión más alta/achaflanada abajo o portar la respuesta de choque del juego. También falta probar bordes/cordones/rampas en el mapa del usuario. **2026-11-22 (tarea 05):** el contacto de la caja con el suelo ya no usa la respuesta de s&box sino `ResolveGroundCollision` del juego: en la caída de 3 m ya no sale despedido (golpe 2,6 m/s, sin rebote). Siguen faltando las cajas `CollisionGeometry`. **2026-12-07 (tarea 14): resuelto en lo que es del port.** El choque cuerpo-suelo es `DoInstanceCollision2d` con la geometría del juego (los autos de MW no tienen cajas VSGROUND: son los 16 puntos de la malla `MeshVsGround`) y la caja de s&box ya no toca el suelo (fondo sobre esos puntos, 0 contactos de red de seguridad en las pruebas). Queda comparar con el juego: el aterrizaje fuerte da rolido de hasta 11° (reacciona un punto por cuadro, como el juego) y la caída de 3 m rebota ~29 cm; probar cordones y rampas en un mapa real.
11. HUD (tarea 08): falta probarlo con un conductor que no sea el host (valores por `[Sync]`), portar la fuente TAC_NUMBERS (`tac_numbers.bin` en `GlobalMemoryFile.bin`, formato de fuente FEng sin leer) y confirmar en el juego el tamaño de los dígitos y la posición en pantalla ancha. Aviso inofensivo al aparecer: "Error opening stylesheet: code/mwhud.csx.scss".
12. Efectos del auto (tarea 11): falta comparar con el juego el brillo de los flares (¿el shader de PC duplica el color del vértice como la convención 0x80 = 1,0? solo se duplica el alfa en el código), el tamaño de las llamas y el largo de la estela (depende de los FPS); probar con un cliente que no sea el host. El `.cs` viejo (`Code/MW`) no tiene nada de esto. El "Cannot assign Nullable`1 to Single" en `MWCarModel.Update` era `EngineRacer.GetMaxHorsePower` (`float? ??=`), que `MWBodyMotion` pide solo en reversa/neutro: salía cada cuadro en reversa (corregido en la tarea 16).
13. Choques (tarea 05): sonido hecho (2026-11-22) salvo el stream "sweetener" de choques entre autos y el azimut; falta escucharlo contra el juego. Sacudón de cámara hecho (tarea 07, 2026-11-22). Faltan superficies reales (tarea 04) y React de dos cuerpos (desde la tarea 14 el giro en choques con objetos es el del juego para el impulso de s&box; las cajas `CollisionGeometry` ya se usan). Probar en el juego: choques de frente y de costado contra paredes y cordones, roce largo, saltos, volcar el auto, chispas de noche.
14. Modelo (tarea 16): conductor de MW fuera (`MWCarModel.ShowDriver`, apagado); en su lugar va el personaje de Sandbox: asiento `Seat` (−2, 15, −33) y `Eye` (−6, 15, 14) en el prefab, medidos con los huesos del personaje (cadera y cabeza donde las tiene el conductor de MW) y `MWSandboxCar` fuerza **tercera persona** mientras se maneja (en primera persona Sandbox oculta la cabeza propia). El personaje sentado mide ~55 in y el interior ~40 in: se priorizó la cabeza (coronilla ≈ 19 in, techo 20,8 in); los pies quedan ~6 in por debajo del piso del auto y un sombrero alto asoma por el techo. La textura de freno sigue el estado de luz (`MWCarLights.BrakeOn`, como `UpdateLightStateTextures`), así también la ven los demás jugadores. APROXIMACIONES: posición del asiento (medida, no hay dato del juego) y alfa de ventanas con N·V fijo. Falta que el usuario lo vea en el juego (ventanas contra el original), con otros jugadores mirando y en las cuatro cámaras de MW.
15. Auto vacío (multijugador 04): es un objeto de s&box y desliza como una caja al empujarlo (sin rodar ni freno de mano). Si molesta: más fricción del `BoxCollider` o amortiguación propia en modo vacío. Falta probar con 2 clientes subirse/bajarse, la physgun y el traspaso de velocidad al bajarse andando.
16. Sonido de autos ajenos: desde la multijugador 07 suenan como autos de IA de MW (EAXAITunerCar, eMM_AIRACECAR). Falta escucharlo con 2 jugadores y compararlo con un rival de IA del juego (volumen a distancia, RPM inventada, cambios). Encontrado de paso: en PC `SFXCTL_Engine::UpdateRedlining` (004bc6a0) solo entra en corte si la marcha no es la última (`CurGear != mTopGear`); el port del auto propio (`SfxEngine.UpdateRedlining`) no tiene esa condición.
17. Ajustes (controles 01): falta ver la página en el juego real con el addon publicado y con 2 jugadores. Los
    `.csx` nuevos los sube `publish_sent_with_scripts.cs` (carpeta `code`); `make_addon_data.py` no se pudo correr
    (Python 3.15 de esta PC roto: `C:\Python315` sin `Lib`, `Programs\Python\Python315` sin `python.exe`), así que la
    lista `MWAddonFiles.Scripts` del prefab todavía no tiene los tres archivos nuevos.
    Controles 02: si el jugador cambia "Exit Car" a otra tecla, puede que la tecla de usar de Sandbox también lo baje
    (`SitMoveMode` → `FailPressing` → `AskToLeave`, ver tarea 15); no es nuestra y no se puede quitar sin apagar
    `EnablePressing`. Probar en el juego. Al recargar `MWSettingsPage.csx` con el editor abierto, el hotload del menú
    tira "GetUninitializedObject … MWSettingsPage" (sin efecto visible; la página nueva se arma bien).
    Controles 03: falta manejar en manual en el juego real (teclas, limitador, reversa) y actualizar a mano la
    descripción del Workshop (no está en el repo). Con la rueda del ratón en manual es fácil saltarse marchas.
18. Distribución (tarea 02): falta (a) probar qué pasa con dos `.csx` de rutas distintas que declaran la misma clase
    (en el editor compartido quedó bloqueado por permisos; hacerlo con permiso del usuario, con `LoadFile`/`RemoveFile`
    de nombres de prueba y sin `LoadFiles`), y (b) con `mwtest_rx8` (base activada y desactivada: **probado, funciona**): falta
    un segundo jugador entrando (que reciba los dos addons sin suscribirse) y el BMW y el RX-8 a la vez.
20. Definición de auto (tarea 04): falta probar en el juego real un auto con un componente creado por
    `MWCarDefinition.EnsureComponents` en red (`[Sync]`, `[Rpc]`, con dos jugadores) y regenerar/publicar `mwtest_rx8`
    con el formato nuevo (es la prueba del pendiente 19). El 0–100 y la vmáx se midieron en tiempo real del editor (ruido
    ±0,5 s): comparar a ojo en el juego. Los comentarios de `MWControls`/`MWSettingsPage` y el nombre del archivo de
    controles siguen diciendo "BMW M3 GTR" (tarea 08).
19. Diseño de la base (tarea 03): sin probar en el juego real (a) leer los datos por ruta (`FileSystem.Mounted`) desde
    un addon montado del Workshop (en el editor anda y el paquete publicado los tiene como archivos sueltos) y (b) un
    componente creado por `MWCarDefinition` en `OnAwake` en red. Si (a) falla: el auto de tercero referencia los
    recursos de la base (anduvo con `mwtest_rx8`) y su publicador excluye los archivos de la base. Cámara de un auto
    `Prefab` con los datos de `BaseCar`: las alturas de capó/paragolpes serán las del otro auto (el auto puede traer su
    `Camera`).
22. Estadísticas (tarea 07): `new_car.py --model prefab` deja el prefab con `ModelType = Prefab` pero **sin** `Body`/`Wheel_*` (hay que agregarlos a mano en el editor; no probado un auto completo hecho con la herramienta y un modelo propio). Sin probar en el juego real el auto de tercero en otro addon (usa `FileSystem.Mounted` por ruta, pendiente 19). El texto de `car_stats.md` sobre `TorqueConverter`, `ClutchSlip` y `YawControl` es descriptivo (no se verificó cada uno contra el decomp). Las reglas de validación están duplicadas en C# y Python.
21. Modelo propio (tarea 06): falta probar un auto `Prefab` con 2 jugadores de verdad (ruedas y carrocería en el otro
    cliente, alguien que entra con el auto andando) y ver a ojo flares y llamas del escape (las capturas no alcanzaron a
    tomar las llamas). Falta probar un modelo con ruedas de origen fuera del eje y ruedas izquierdas giradas 180°, y un
    `Body` con varios `ModelRenderer`/`SkinnedModelRenderer`. El buggy de prueba trae sus ruedas en la malla: el generador
    las esconde achicando sus huesos `wheel_*` (`ProceduralBone`, escala 0,01; la copia local los conserva). `Seat`/`Eye` no se corren con `PrefabShift` (el autor tiene que centrar el prefab).
23. Choques de s&box contra los de MW (2026-12-07, el usuario): al manejar el auto recibía dos respuestas. **Hecho en la tarea 14** (ver "Choques: una sola respuesta"). Falta: (a) que el usuario lo compare con MW (pared de frente: el salto de +1,6 m/s y 7° de cabeceo sale del punto de contacto aproximado; roce; saltos) y lo pruebe con 2 jugadores (auto contra auto con los dos manejando, auto manejado contra vacío, physgun); (b) los autos aparte (`nfsmw_<auto>/`) usan la caja por defecto hasta regenerarlos con `make_car_project.py --all --regen` (lento: corre toda la cadena) y republicarlos; (c) portar `Geometry::FindIntersection` (punto de contacto real) y `WWorldPos` (superficies) si hace falta; (d) paredes más bajas que 5 cm sobre los puntos de suelo (cordones) no las ve el barrido de paredes.
24. Tuneo (tuneo 01, 03): sin probar (a) que el `Refresh()` completo que hace Sandbox al editar con C no le dé un tirón al conductor que no es host; (b) `[InspectorEditor]` en `.csx` (el análisis del editor no lo resolvió); (c) cómo se ve cada familia de pintura en `complex` contra MW (perlada: `APROXIMACIÓN:`); (d) ~~si se muestran los ajustes finos que MW bloquea~~ (04: se muestran y el host los vuelve a 0, sin `ShowIf` en `.csx`); (f) mejoras con 2 jugadores (cada cliente recalcula la mezcla al recibir los niveles) y comparar con MW; los autos aparte sin regenerar no tienen `MWCarTuning`; (e) piezas compartidas: decidido (cada auto su copia); (g) piezas (05): menú de C real, 2 jugadores y quien entra después (solo probada la copia del auto), llantas con mallas reales (no hay datos hasta la 06), polarizado y color de llanta sin hacer; ~~¿el 911 de serie lleva su alerón propio?~~ (sí, tuneo 06; los autos de serie con `KIT00_SPOILER_A` salen con él al regenerarlos); (h) piezas por auto (06): los 37 autos están regenerados (≈ 531 MB de mallas); falta probar en Play los que no son el 911, ver kits, alerones, techos y llantas a ojo, y republicar (el usuario decide).
25. Tuneo 07 (vinilos y calcomanías): sin probar el menú de C real, 2 jugadores, otros autos ni otros kits (911: KIT00–04);
    comparar con MW colores de vinilo y posición de calcomanías. `MWCarPaint.FindTarget` (auto Prefab con varios materiales) usa
    `SetMaterial( mat, i )`, que en s&box no respeta el índice: revisar. Regenerar los 37 autos (08).
26. **Crash con s&box 26.12.08 (Breen 1.0.9 → 1.0.12), resuelto 2026-12-08:** aparecer cualquier auto cerraba el juego (`AccessViolationException` en `Breen.Value.ThrowWrongType` dentro de `MWNetState.PlaceWheels` compilado a DirectIL; visto en el Visor de eventos). Causa: `var p = t.LocalArm; p.y += ...` (cambiar un componente de un `Vector3`). Confirmado en un editor aparte: con la línea vieja se cae, con `new Vector3( ... )` no. Se reescribieron los 29 sitios con ese patrón (`MWNetState`, `MWSuspensionRacer`, `MWBodyMotion`, `MWChaseCamera`, `MWBody`, `MWCollision`) y la regla quedó en `00_COMUN.md`. Probado: aparece, 8 s quieto y 40 s manejando sin errores. Solo hay que republicar la base (los autos aparte usan su código). Es un bug de Breen: avisar a Facepunch sería útil.
27. **Peso en multijugador (tarea 15):** hecho el cambio de formato (mallas y vinilos en PNG). Falta: (a) republicar la base y los
    37 autos juntos y probar con un amigo que entra con todo montado (que pase del 68 %) y medir la carga; (b) `common/decals.csx`
    sigue con PNG en base64 (1,3 MB: no molesta, se puede pasar a PNG sueltos como los vinilos); (c) la carga sigue sumando los
    `.csx` de **todos** los addons montados: con muchos más autos o addons ajenos gordos el límite (~128 MiB comprimidos) puede
    volver.
28. **Breen y constantes de otras clases (tarea 16):** arreglados el nitro y los choques. Falta barrer los métodos calientes del
    resto (enums y `const` de otras clases en `MWVehicle`, `MWSuspensionRacer`, `MWEngineRacer`, `MWMixer`, `MWAems`,
    `MWCarSfx`…: cambiar `const` por `static readonly` o comparar enums por `int` cacheado) y medir el paso de física. Pico de
    ~130 ms por GC gen2 cada 1-2 min (ver la sección de la tarea 16). Probar en el juego real nitro y choques con varios autos.
29. **Brillo de materiales (calidad de vida 01):** falta (a) regenerar los autos aparte (`make_car_project.py --all --regen`) y
    republicar (el usuario decide); (b) comparar con MW (cromo y vidrios pueden quedar oscuros si el mapa refleja poco: el metal
    PBR apaga el difuso, en MW el reflejo se suma); (c) **duda sobre `MWCarPaint`:** el fuente de `standard.shader` (motor
    26.12.18) dice `rugosidad = textura ^ g_flRoughnessScaleFactor`, no `1 − textura × factor` como midió la tarea 17; con la
    potencia, el cromo de pintura (0,02) saldría ≈ 0,26. Una prueba rápida (pintura con factor 2 contra un material de rugosidad
    0,25) se vio más lisa que 0,25, o sea que no cuadra con la potencia: no concluyente, sin tocar.

## Herramientas por auto (tarea 05, 2026-12-06)

- `make_addon_data.py` por auto + `--addon/--folder` + manifiesto de la base; `make_engine_loops.py` escribe los GINSU en `mw_addon/engine/<engineaudio>/` y ya no borra la biblioteca de sonido compartida ni los `.meta` (conservan el GUID); `make_all.py`.
- **Regresión del BMW** (`make_all.py bmwm3gtre46` desde cero, 51 s, sin errores): datos idénticos salvo (a) `aems_fx_scrape.json`/`common/aems_fx_scrape.csx` ahora llevan `Class` y `DestructorAddr` (el archivo del repositorio era de antes de que `aems_sim.py` los agregara; `MWAems` ya los lee: solo cambia el borrado del módulo de roce) y (b) las rutas `Ginsu/*/File` del sonido (`mw_addon/engine/tvr_cerb/...`; los 107 WAV se movieron y el contenido es el mismo). En la primera corrida los `.meta` de choques perdieron su GUID (la herramienta los borraba); ya no pasa, y una segunda corrida deja los Assets byte a byte iguales.
- **Tamaño de un auto** (WAV a 48 kHz, sin los `.vsnd_c`): bucles GINSU ~0,64 MB (107 WAV), banco AEMS del motor ~0,8 MB (`sound/engine_aems/`), datos empaquetados `mw_addon/cars/<auto>/` ~1,6 MB (casi todo `mwmesh` y `sound`), modelo+texturas+materiales ~0,7 MB. Biblioteca compartida `mw_addon/sound/`: ~6,5 MB entre todo (choques 1,6; rodadura 1,2; viento 0,8; chirridos 0,75; nitro 0,4...). Un auto nuevo suma ≈ 3,5–4 MB si comparte bancos de sonido con los que ya hay (menos de 2 MB si solo cambia el modelo). Convertir los 39 autos sin avisar no: ≈ 150 MB.
- **Pendiente (usuario):** decidir si la base trae presets de solo sonido (`--solo-sonido`, tareas 10/12). `publish_sent_with_scripts.cs` y `publish_workshop.cs` están con `Publicar = true` en el repositorio (no lo cambié): ponlos en `false` si no quieres publicar al correrlos.

## Segundo auto de MW: 911 Turbo (tarea 10, 2026-12-06)

- **Auto elegido con el usuario:** `911turbo` (difiere del BMW en turbo 12 psi, tracción integral `TorqueSplit` 0,5, banco de sonido `por_996`/`CAR_46`, sin nitro, otra carrocería). Prefab `entity/nfsmw_911turbo.prefab` y `entity/911turbo.sent` ya los había hecho la 09; `make_all.py 911turbo` corre completo y sin errores.
- **Arreglo en la herramienta (no a mano):** `make_car_model.py` exportaba una lista fija de piezas del BMW y el 911 salía **sin capó ni espejos** (en el 911 son piezas aparte: `KIT00_HOOD_A`, `KIT00_LEFT/RIGHT_SIDE_MIRROR_A`; en el BMW van en `KIT00_BODY`). Ahora la lista las incluye (un prefijo que el auto no tiene se ignora). `KIT00_SPOILER_A`/`KIT00_UNIVERSAL_SPOILER_BASE_A` son piezas instalables y no se exportan: **falta confirmar con el usuario** que el 911 de serie no lleva alerón en MW. Otras piezas del 911 que no se exportan: `KIT01..04_*` (kits de carrocería), `STYLE*_HOOD` (capós opcionales), `*_DAMAGE0_*`.
- **Seat/Eye por auto:** el prefab clonado del BMW dejaba el asiento y los ojos en los mismos puntos. `make_addon_data.py` ahora los corre (`fit_seat`) lo que el centro del conductor de MW (`KIT00_DRIVER_A`) está corrido respecto al del BMW, relativo al centro de la caja del modelo (911: x −6,2 in, y +0,2, z +0,3). `--reseat` lo vuelve a calcular en un prefab que ya existe (parte de los del BMW). APROXIMACIÓN: no hay dato del juego para el asiento del personaje de Sandbox; no se escala el techo ni el ancho. Falta que el usuario vea al personaje sentado en el 911.
- **Nombre:** `DISPLAY_NAMES` suma `911turbo` → "Porsche 911 Turbo" (prefab y `MWCarDefinition.DisplayName`).
- **Prueba en Play (script con `OverrideControls`, gas a fondo en recta, piso grande):** BMW y 911 a la vez en la misma escena, cada uno con su manejo, sin errores ni avisos en la consola (salvo el aviso de siempre "No SpawnPoint"). BMW: 100 km/h a ≈2,5 s, 200 a ≈6,5 s, 310 km/h a los 16 s (aún subiendo). 911: 100 km/h a ≈3 s, 200 km/h a ≈10,6 s, 240 a los 16 s (aún subiendo). Sin dirección el 911 (AWD) va derecho y el BMW (RWD) se desvía ≈24 m en 900 m. No comparado con el juego (eso lo hace el usuario). Turbo del 911: `PSI` sube a 12 con el gas y baja en cada cambio (y es −5,5 psi de vacío en el ralentí); `MWCarSfxTurbo` activo (`IsEnabledForCar`), en el BMW apagado. Sonido: cada auto carga su banco (`tvr_cerb` / `por_996`).
- **Primer Play tras convertir:** los WAV nuevos (`por_996`, turbo, AEMS del 46) se compilan al vuelo la primera vez y esa primera corrida avisa "Error loading resource file … vsnd_c" (97 avisos); ya compilados no vuelve a pasar. Con un editor que ya los tenga compilados no sale.
- **Camino de `SoundCar` (paso 6):** un BMW con `SoundCar = "911turbo"` **y** sin recurso propio `Sound`/`SoundModules` (los pone en null) suena como el 911: `EngineAudio por_996`, GINSU del 996 y turbo activo; la física sigue siendo la del BMW (PSI 0). Ojo: el BMW del repositorio trae su `Sound`/`SoundModules` en el prefab, y entonces `SoundCar` **no** tiene efecto (es lo documentado: solo cubre ranuras vacías). El sonido del turbo (`MWCarSfxTurbo`) lo mueve el par motor del sonido (`EngTorque`), como en el juego, no el `PSI` de la física: un auto propio que "suena como el 911" pero no tiene `Induction` va a sonar con turbo. Pendiente de decidir con el usuario si hay que atarlo a `Induction` o dejarlo así.
- **Tamaño que suma el 911** (WAV a 48 kHz, sin los compilados): modelo+texturas+materiales 1,14 MB; datos `mw_addon/cars/911turbo/` 1,23 MB (1,08 MB es `mwmesh`); GINSU `por_996` 0,54 MB; banco AEMS `CAR_46` ≈ 0,69 MB; turbo exótico 0,42 MB (compartible con otros autos). **≈ 4 MB.** Un preset de **solo sonido** de un auto (GINSU + AEMS + `sound.csx`/`soundmodules.csx`) pesa ≈ 1,3 MB (≈ 1,7 con turbo); 39 autos de solo sonido ≈ 50 MB si no comparten bancos (mucho menos compartiendo). Decisión pendiente del usuario.
