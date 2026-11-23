# Tarea 05: colisiones

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx"), `BITACORA.md` y `PLAN.md`.

## Objetivo
Que el auto responda a los choques como en MW, con chispas y sonido de impacto y de roce.

## Contexto
- Hoy s&box resuelve los choques del `Rigidbody` y `MWVehicle` le devuelve las velocidades de la física de MW.
  El impulso de choque (`OnCollision`) está convertido de forma aproximada (PLAN.md, "Pendientes").
- Juego: `Physics/Behaviors/RigidBody.cpp` (respuesta, `OnCollision`), `SuspensionRacer.cpp` (`DoWallSteer`,
  ayuda al rozar paredes), `RBVehicle.cpp`, `Sim/Common/Simulation.cpp`, `Physics/Behaviors/Effects.cpp`
  (efectos de choque), `ResetCar.cpp` (reinicio si queda volcado).
- Sonido: `EAXSound/CARSFX/SFXObj_Collision.cpp`, `sfxctl/SFXCTL_Collision.cpp`, `CARSFX_SparkChatter.cpp`.
- Chispas: emisores en `attributes.bin` (exportables ampliando `tools/make_fx.py`; dibujar con `MWParticles.cs`).

## Pasos
1. Leer cómo integra el juego los impulsos de choque y compararlo con lo que hace hoy `MWVehicle`.
2. Portar `DoWallSteer` y la parte de la respuesta que no dependa del mundo de MW.
3. Chispas y sonido de impacto/roce (sonido por `SincResampler` + `MWAudio`, como indica la tarea 02).
4. Reinicio automático si queda volcado (`ResetCar.cpp`).

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- **`Collision` / `ICollisionListener` no existen en `.csx`.** Hoy `MWVehicle.DetectCollision`
  (`Assets/code/MWVehicle.csx`) deduce el choque del cambio de velocidad que hizo s&box entre pasos (no hay gravedad
  de s&box, así que el cambio solo viene de contactos): impulso = masa·|Δv|, normal = dirección de Δv, punto = centro
  de gravedad (APROXIMACIÓN). Mejorarlo (punto de contacto con trazas, separar suelo de pared) es parte de esta tarea.
- Chispas: `MWParticles.csx` sirve. Sonido: solo `Sound.PlayFile` (ver tarea 02).

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `RigidBody::*` (respuesta a choques), `SuspensionRacer::DoWallSteer` si existe con ese nombre (si no, buscar en el
  `.c` de `SuspensionRacer::OnTaskSimulate`/`DoWheelForces` las llamadas a funciones `FUN_`), `ResetCar::*`,
  `SFXObj_Collision::*`, `CARSFX_SparkChatter::*`, `CameraMover::OnWCollide`.

## Archivos
`MWVehicle.cs` (solo la parte de choques), nuevos `MWCollisionFx.cs` / `MWCollisionSound.cs`.

## Estado (2026-11-22)
- [x] **Respuesta a choques** (`MWCollision.csx`, `MWVehicle.DetectCollision`/`FindContact`/`ContactPoint`):
  `Dynamics::Collision::Moment` y `React(Plane)` portados del código de PC (no están en el decomp: FUN_00487160,
  FUN_00488830 y auxiliares), `RigidBody::ResolveWorldCollision` (PC @ 00699410), `ResolveGroundCollision` y
  `RBVehicle::ModifyCollision(SimSurface)` (PC @ 0068bd60: WORLD_MOMENT_SCALE, CG.y = 0, inercia de guiñada en
  choques de frente). Datos `rigidbodyspecs` en el JSON del auto (`make_carspec.py` → `CarSpec.RigidBody`).
  s&box solo detecta el contacto (Δv) y separa; la velocidad nueva la calcula el juego. Suelo/pared se separan por la
  normal (≥ 0,7 hacia arriba = suelo). Objetos dinámicos (otros autos, accesorios) siguen con la respuesta de s&box.
  `COLLISION_INFO` → `SuspensionRacer.OnCollision` (verificado contra PC @ 0069e530) y `MWVehicle.CollisionListeners`.
- [x] **DoWallSteer**: ya estaba portado; ahora recibe choques reales (probado: de frente contra la pared, gas +
  dirección hace pivotar el auto).
- [x] **Chispas** (`MWCollisionFx.csx`): `Effects`/`EffectsCar` (golpe, roce, panza), `EffectLookup`,
  `World_OneShotEffect`/`WorldEffectConn`, `EmitterControl::Update` (ciclos/one-shot). Datos
  `data/fx/collisionfx_<auto>.json` (`make_fx.py`: registros `pvehicle.On*`, colecciones `effects`, grupos, cadenas
  de superficies, cuadros de texturas animadas). Golpes por RPC, roce por `[Sync]`.
- [x] **Sonido** (2026-11-22): `MWCollisionSound.csx` + `tools/make_collision_sound.py`. Golpes con los stitches del juego
  (`audioimpact` por zona y nivel), roce con el módulo AEMS real `FX_Scrape`, volúmenes del mezclador (estado
  `eMM_COLLISION` en `MWMixer`, que además baja motor y viento al chocar). Probado por script; falta escucharlo.
  Sin: stream "sweetener" de choques entre autos, azimut/reverb. Detalles en BITACORA.
- [x] **Reinicio por vuelco** (`MWResetCar.csx`, comparado con PC): migas cada 1 s, volcado > 4 s o fuera del mundo →
  miga más vieja; la tecla de reinicio usa lo mismo (`MWVehicle.ResetVehicle`).

Aproximaciones (marcadas `APROXIMACIÓN:` en el código): contacto deducido de s&box (un contacto por paso; punto =
cara/arista/esquina de la caja de la física, no las cajas `CollisionGeometry` del juego), superficies fijas
(suelo asphalt, pared concrete, auto carbody; tarea 04), sin `FindNearestRoad` ni zonas de reinicio, texturas
animadas con un cuadro al azar por tanda, sin sacudón de cámara (falta conectar `CollisionListeners` a
`MWChaseCamera`, tarea 07).

Pendiente / a probar por el usuario: ver BITACORA ("Choques").

### Sonido de choques: investigación hecha (2026-11-22; ya implementado, queda como referencia)
- Flujo del juego: efecto de choque → `ChooseAudioAttributes` (normal vs. matriz del auto: FRONT si fwd·n < −0,707, REAR > 0,707,
  TOP si up·n < −0,707, BOTTOM > 0,707, si no SIDE; vacío → DEFAULT) → `CollisionEvent` con magnitud = `SolveEffectQuadratic(AudioQuadratic)`
  (ya está en `collisionfx_*.json`, con `AudioCullDist`). Intensidad = clamp(mag,0,1)·127.
- Golpe (`audioimpact`): nivel = round(mag·(niveles−1)), variante = contador global % n; volumen `Volumes` (4 × u16, p. ej.
  20000/20000/23000/26000). Stitch `STICH_COLLISION_TYPE` (enum en `SND_GEN/STITCH_COL.h`).
- Datos de stitches: chunk 0x8003B500 en `GLOBAL/InGameB.bun` (offset 856272): `SND_Stich` (20 bytes) + chunk 0x3B503 con
  `SND_SampleRef` de 16 bytes (SampleIndex, tipo, Volume, Pitch 0x1000=1, Offset ms, Az, RND_Vol, RND_Pitch, Priority, rolloff).
  Tipo 0 = colisión; `GetStich(0, id)` = id-ésimo stitch de tipo 0 en orden del archivo.
- Cada muestra suena con el módulo AEMS `Stich_Collision_MB.abk` (AEMS_StichCollision). Emulado con `tools/aems_sim.py`
  (agregué `updatemerge`): toca la muestra `iD` con pitch/vol de la clase tras `offset` ms (+40 ms del grafo). Falta portar
  `merge` a `MWAems.csx` (o reproducir directo: delay = offset).
- Roce (`audioscrape`): `CSIS_EFFECT` = `SND_WORLDScrape` → `Csis::FX_Scrape` (está en `IG_GLOBAL/FX_Misc_MB.abk`, banco con
  varios módulos: aems_sim hoy lee solo el primero). Volumen `eVOL_COLLISION_SCRAPE`, fundido de 0,25 s al terminar.
- Mezclador: estado `eMM_COLLISION` (7), 10 instancias (STATEMGR_Collision), SFXOBJ #0 y SFXCTL 3D #0 (choque) / #1 (roce);
  presets en `mixmap_mapoutput.json` (estado 7). Activarlo también baja motor y viento al chocar (Collision Sub de
  eMM_PLAYERCAR). Requiere en `MWMixer`: `GetStateRefCount(7)`, objetos con instancia (`sfxid` lleva la instancia en bits 11..15).
- Pendiente: herramienta que exporte stitches + muestras de Stich_Collision a WAV 48 kHz, `MWCollisionSound.csx`, integración con el mezclador.
