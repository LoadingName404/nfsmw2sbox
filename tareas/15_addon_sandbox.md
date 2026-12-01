# Tarea 15: el BMW como entidad del modo Sandbox

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx" y "Publicar") y `BITACORA.md`.

## Objetivo
Que en el modo Sandbox de Facepunch (`facepunch.sandbox`) el jugador abra el menú de aparición → **Entities** →
**Vehicle**, haga clic en "BMW M3 GTR", se descargue, aparezca, se suba con la tecla de usar y lo maneje con el
manejo de MW. Multijugador: cada auto lo maneja solo quien va sentado.

**Estado (2026-11-20): funciona en el juego real.** Publicado como `azx.bmw_m3_gtr`, oculto (solo la organización
del usuario; queda así).

## Cómo está armado
Proyecto: `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (plantilla "Sandbox Game Addon": `Type: addon`,
`ParentPackage: facepunch.sandbox`; Play en el editor corre dentro de Sandbox).

- **Entidad:** `Assets/entity/bmw_m3_gtr.sent` (recurso `ScriptedEntity` de Sandbox: Prefab, Title, Description,
  `Category: Vehicle`, `IncludeCode: true`; su `.meta` guarda la configuración de publicación org `azx`, ident
  `bmw_m3_gtr`). Apunta a `Assets/entity/nfsmw_bmw_m3_gtr.prefab`. El prefab se llama distinto porque el paquete
  publicado instalado en la caché de s&box tapaba un `bmw_m3_gtr.prefab` local con la misma ruta.
- **Prefab:** raíz con `BoxCollider`, `Rigidbody`, `MWVehicle`, `MWTireEffects`, `MWCarModel`, `MWBodyMotion`,
  `BaseChair`, `MWSandboxCar`, `MWSimpleSound`, `MWAddonFiles`; hijos `Seat` (-14,15,-30), `Eye` (-14,15,2) y
  `ChaseCamera` (con `MWChaseCamera`). Al aparecer, Sandbox hace `Clone` + `Ownable` + `NetworkSpawn`.
- **Código:** `Assets/code/*.csx`, copia portada a mano de `nfsmw_handling/Code/MW` (los addons no admiten C#
  compilado; ver "Por qué .csx"). Es una bifurcación: los cambios de `Code/MW` no llegan solos.
  - Física: `MWMath`, `MWSpace`, `CarSpec`, `MWBody`, `PhysicsInfo`, `Controls`, `Tire`, `SuspensionRacer`,
    `EngineRacer`, `MWVehicle`. Cámara: `MWChaseCamera`, `MWCubic`, `MWCameraData`. Modelo: `MWCarModel`,
    `MWBodyMotion`. Efectos: `TireFxData`, `MWParticles`, `MWTireEffects`.
  - Propios del addon: `MWSandboxCar` (asiento, entrada, cámara), `MWSimpleSound`, `MWData` (lee datos
    empaquetados), `MWAddonFiles` (lista de archivos para que el prefab dependa de ellos).
- **Entrada:** en el cliente del conductor, `MWSandboxCar` lee sus `ClientInput` (Forward, Backward, Left, Right, Jump =
  freno de mano, Run = nitro, SlotNext/SlotPrev = cambios, Reload = reiniciar) con `LocalDown`/`LocalPressed` →
  `MWVehicle.OverrideControls`. Bajarse (Use) también, en el cliente del conductor (`TryLeave`, multijugador 02); `OnControl` no se usa.
  `MWVehicle.ReadLocalInput = false`; sin conductor queda con freno de mano.
- **Red:** simula el dueño del objeto: el conductor (el host se lo asigna al sentarse) o el host sin conductor. Los demás
  reciben la pose de s&box y el estado de `MWNetState`.
- **Cámara:** no existe `ICameraModifier` en `.csx`, pero `MWChaseCamera` implementa `Local.IPlayerEvents` de Sandbox:
  `OnCameraPostSetup` corre al final de la cámara del jugador local y ahí pisa posición, rotación y FOV con los de MW
  (tarea 07). `MWSandboxCar` la enciende solo para quien maneja, apaga la mirada del jugador (`UseLookControls`,
  `EyeAngles` = 0) y fija la primera persona (oculta su cuerpo; la tecla C de Sandbox queda para la cámara de MW); al
  bajarse se restaura todo.
- **Sonido:** `MWSimpleSound` (no hay `SoundStream`; ver tarea 02): bucles de motor de la grabación GINSU
  (`make_engine_loops.py`), derrape y viento; 2D para el conductor, 3D para los demás.
- **Choques:** `MWVehicle.DetectCollision`, deducidos del cambio de velocidad de s&box (no hay `Collision`).
- **Marcas:** malla plana por tramo (`Model.Builder`) con `mw_addon/skid_road.vmat` (no hay `SceneLineObject`).
- **Modelo:** `mw_addon/bmwm3gtre46.mwm.json` (`make_mwm_json.py`; los `.csx` no leen binarios). Los vértices llevan
  una tangente válida: con tangente (0,0,0) el auto salía negro dentro de Sandbox.
- **Datos:** `make_addon_data.py` mete cada JSON en `mw_addon/data/*.csx` (solo comentario) y rellena en el prefab las
  propiedades `ScriptResource` (`CarData`, `FxData`, `ModelData`, `MeshData`, `CameraData`, `DataRes`, `LoopsData`) y
  `MWAddonFiles` (scripts, materiales, texturas, sonidos).

## Por qué .csx (lo investigado)
- En la versión actual del motor (EngineVersion 33), publicar un asset suelto no incluye el código de `Code/`: la
  compilación dice *"This project publishes assets and .csx scripts only"*. `Project.CanPublishCode` solo es cierto
  para proyectos `game` y `library`. La doc oficial (página "Addon project") lo confirma: los addons solo llevan
  `.csx` y ActionGraph. Los `.sent` de la comunidad con código (skateboard, Togg) son de motores anteriores.
- El menú de Sandbox solo lista paquetes de tipo `sent` (`EntityListCloud.PackageType`).
- Breen (`.csx`): reglas y límites en `00_COMUN.md`. Medido: ~4-5× más lento que compilado y tope de 10 M de
  instrucciones por llamada (una medición anterior de "900×" estaba mal: `RealTime.Now` no avanza dentro de un cuadro).

## Publicar
La publicación normal del `.sent` (botón del inspector o lote) **no sube los `.csx`**: `ProjectPublisher.BuildFrom`
solo sube el grafo de dependencias compiladas del asset; las reglas `Resources` del `.sent` no se usan, y el
compilador del prefab no registra como referencias ni los `ScriptResource` ni las `.png`. Por eso
`tools/sbox/publish_sent_with_scripts.cs` arma la publicación como el editor (`ProjectPublisher.FromAsset`) y le
agrega con `AddFile` todos los `.csx` (`code/`, `mw_addon/data/`) y **todo lo que lista `MWAddonFiles` en el prefab**
(scripts, materiales, texturas de partículas y del HUD, sonidos), compilado si tiene versión compilada o tal cual
(`.png`, `.csx`). Para que algo nuevo que el código carga por ruta llegue al juego basta con agregarlo a las listas
de `make_addon_data.py` y correrlo; la herramienta no se toca. Por defecto es prueba en seco (2026-11-20: 249
archivos, 7 MB; avisa si falta un archivo listado); `Publicar = true` sube. **Solo el usuario publica.** Probado el
2026-11-20: el juego carga los `.csx` que vienen en el paquete del `.sent`. (Antes solo agregaba `mw/textures/fx`, por
eso el HUD no salía en el juego.)

Antes de publicar: `sync_addon.py` → `make_mwm_json.py` → `make_engine_loops.py` → `make_addon_data.py`, abrir el
addon en el editor, prueba en seco, y recién ahí `Publicar = true`.

## Estado
- [x] Proyecto addon, entidad (`.sent` + prefab), categoría Vehicle
- [x] Port a `.csx` de física, cámara, modelo, carrocería, marcas y humo
- [x] Asiento, entrada del conductor, cámara de MW con la mirada bloqueada
- [x] Sonido simple (motor por bucles, derrape, viento)
- [x] Publicación con scripts; probado en el juego real (2026-11-20)
- [~] **Red** (2026-11-30): el conductor es dueño del auto y lo simula en su cliente (sin demora); el host le pasa la
      propiedad al sentarse y la recupera al bajarse o si se desconecta. `MWNetState` (`[Sync]`) manda motor, controles,
      velocidades y ruedas; los demás lo cargan en sus objetos de simulación sin simular (modelo, carrocería, marcas,
      humo, sonido y efectos funcionan igual). Probado en el editor solo como host; **falta probar con 2 clientes**.
- [x] FOV de la cámara de MW y no dibujar el auto en paragolpes (tarea 07, 2026-11-20).
- [ ] Asiento/ojos estimados a ojo; las manos del conductor no van al volante.
- [x] Frecuencia del paso fijo: Sandbox va a 50 Hz; `MWVehicle` subdivide a 1/60 s como el juego (tarea 14, 2026-11-20).
- [ ] Marcas: verificar si el shader usa el alfa del color de vértice (hoy también va como `Tint` por tramo).
- [ ] Más autos (tarea 12): generalizar `make_addon_data.py` y ver qué pasa con dos paquetes que declaran las mismas
      clases `.csx`.
- [~] Physgun: mientras la sostiene (`IPhysgunEvent` en `MWSandboxCar` → `MWVehicle.PhysgunHeld`) se pausa la simulación
      de MW y la detección de choques; al soltar se resincroniza. Sin probar (2026-11-25).
