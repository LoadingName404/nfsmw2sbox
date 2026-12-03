# Guía común para todas las tareas

Léela entera antes de empezar tu tarea. Después lee `BITACORA.md` (estado técnico completo) y, si tu tarea
toca la física, `PLAN.md`.

## El proyecto

Port del manejo de **Need for Speed: Most Wanted (PC 1.3)** a **s&box**, traduciendo el decomp comunitario
C++ → C# con los mismos nombres y estructura, y usando los datos reales del juego. Proyecto personal.

El destino es el **modo Sandbox de Facepunch**: el BMW M3 GTR es una entidad (`.sent`, categoría Vehicle) que se
aparece desde el menú, se maneja con el manejo de MW y está publicada como `azx.bmw_m3_gtr` (oculta, solo para la
organización del usuario). Funciona en el juego real (2026-11-20).

| Ruta | Qué es |
|---|---|
| `nfsmw-main/` | Decomp (referencia). **No se modifica.** Código en `src/Speed/Indep/Src/`. |
| `nfsmw original compiled/` | Copia limpia del juego. Fuente de todos los datos. **No se modifica.** |
| `tools/` | Extractores en Python (ver tabla en BITACORA). |
| **`nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`** | **Proyecto principal**: addon de Sandbox. Código en `Assets/code/*.csx`, entidad en `Assets/entity/`. |
| `nfsmw_handling/nfsmw_handling/` | Versión anterior en C# compilado (juego de pruebas). Queda como **referencia** (tiene el sonido completo GINSU + mezclador, que no cabe en `.csx`) y como **origen de los datos** que generan las herramientas. Ya no es donde se desarrolla. |
| `tareas/` | Estas instrucciones. |

## Reglas

1. **Responde siempre en español.**
2. **Portar, no inventar.** Busca primero la función del juego en el decomp y tradúcela. Si algo no está en el
   decomp (código NonMatching, lógica AEMS compilada en x86, constantes protegidas), dilo claramente, marca la
   aproximación en el código con un comentario `APROXIMACIÓN:` y anótala en BITACORA. Lo mismo cuando una regla de
   `.csx` obliga a hacerlo distinto que el juego.
3. **Datos fuera del código.** Los valores del juego salen de `attributes.bin` u otros archivos mediante una
   herramienta en `tools/`, nunca escritos a mano en el código. Si haces una herramienta nueva, agrégala a la tabla
   de BITACORA y a la lista "Regenerar".
4. **Python:** ejecutar con `python -I`. No hay numpy ni PIL; usa la biblioteca estándar (hay `tpk.write_png`).
5. **Ejes:** la simulación corre en ejes MW (X derecha, Y arriba, Z adelante, metros). s&box: X adelante,
   Y izquierda, Z arriba, pulgadas. Conversión en `Assets/code/MWSpace.csx` (`ToSbox`, `ToMW`, `DirToSbox`,
   `DirToMW`, `MetersToInches`). Ojo: en `.csx` los vectores MW también son `Vector3`, así que el compilador no te
   avisa si mezclas un vector MW con uno de s&box; nombra bien las variables.
6. **Componentes:** cada sistema nuevo va en su propio componente/archivo en `Assets/code/` (prefijo `MW`,
   extensión `.csx`). Evita editar archivos de otras tareas; si necesitas un dato de otro sistema, agrega una
   propiedad pública de solo lectura y anótalo. Un componente nuevo hay que agregarlo al prefab
   (`Assets/entity/nfsmw_bmw_m3_gtr.prefab`) y correr `tools/make_addon_data.py` para que se publique.
7. **Multijugador:** Sandbox es multijugador. No hagas cosas que afecten a todos (cámara lenta global, pausar el
   tiempo). Lo visual y el sonido son locales a quien maneja salvo que se diga otra cosa. Simula solo quien tiene la
   autoridad del objeto (el host): `if ( IsProxy ) return;`.
8. **No crear repositorios, no publicar nada, no instalar paquetes** sin preguntar. Publicar lo hace el usuario.

## Escribir `.csx` (Breen)

Los addons de s&box **no pueden llevar C# compilado**: solo scripts `.csx`, un C# recortado que corre un intérprete
del motor (`Breen.dll`). Todo lo de abajo está probado (tarea 15). Si algo nuevo no compila o falla al ejecutarse,
anótalo aquí.

**No existe en `.csx`:** `namespace`; `struct` (usar clases; cuidado: una clase se comparte por referencia, copia con
un método `Copy()` si el original copiaba por valor); sobrecarga de operadores; `out`/`ref`/`in` (ni al llamar al
motor: nada de `TryGetValue`/`TryParse`; usar `ContainsKey` + indexador o devolver arreglos/objetos); tuplas;
métodos genéricos propios; `interface` propias; clases anidadas (sacarlas al nivel superior; los `enum` anidados sí
valen si son `public`); `const` local; campos `static` que no sean `readonly`; campos `readonly` de instancia;
`internal`; propiedades `{ get; }` o `static` (usar `{ get; private set; }` o métodos); parámetros opcionales (hacer
sobrecargas); `params`; `event`; `using (...)`; `lock`; `goto`; `switch` con patrones (`or`, `<`, `when`: solo
constantes); patrones de propiedad (`is { X: 1 }`); `^1` y `..`; indexadores; constructores `static`;
`this(...)`/`base(args)`; clases `abstract`; implementaciones explícitas de interfaz (`void IFoo.Bar()` → método
público); `unchecked`; `T[] x = { ... }` (usar `new T[] { ... }`); `typeof`.

**Falla al ejecutarse aunque el análisis pase:** `new( ... )` sin tipo (siempre `new Tipo( ... )`); dentro de un
Component, `new GameObject(...)` o un inicializador `new GameObject[4]` chocan con la propiedad `GameObject` (usar
`new Sandbox.GameObject(...)` y crear arreglos en `OnAwake`); comparar enums con `<`/`>` (castear a `int`); constantes
`int` a campos `short` (usar `int`); `new Color32( 255, ... )` con enteros (pasar `(byte)`); herencia entre clases de
script con tipos de script en las firmas (`Tire : Wheel` falló: se unieron); `Mesh.CreateVertexBuffer` /
`CreateIndexBuffer` solo aceptan `List`, no arreglos. Una propiedad con el mismo nombre que una clase del motor la
tapa (en `MWHudMulti`, `Texture.Create(...)` con una propiedad `Texture` resolvió a la propiedad: renombrarla). Valores
iniciales no literales en propiedades (`[Sync] int X { get; set; } = Gear.Neutral;` → "Script class metadata requires
literal arguments"). `static readonly string` en una clase estática tiró `TypeInitializationException` al recargar
(usar `const`). `switch` sobre `e.Name` con `var e` de un `foreach` falló ("statically known ... value"): declarar el
tipo (`MWHudElement e`) o pasar a una variable `string`. `float? x; ... => x ??= ...` (o `?.`/`??` que den `float?`) asignado o devuelto como `float` → "Cannot assign Nullable`1 to Single" al ejecutarse (tarea 16: `EngineRacer.GetMaxHorsePower`): usar un `float` y un `bool`. Multijugador 07: en una clase de script **nueva**, un arreglo `static readonly` tiró "Unexported static initializers must execute through a script" al recargar (usar un campo de instancia); `Array.IndexOf( arr, null )` no existe ("Call 'IndexOf' is unavailable": hacer el bucle).
Controles 01 (2026-12-03, motor 26.12.02): en una clase de prueba nueva **sí** analizaron y corrieron, también tras
recargar el archivo: `TryGetValue( k, out var v )`, `int.TryParse( s, out var n )`, propiedad `=> 7` y un
`public static readonly X Instance = new X()` + `static readonly Dictionary`. Al abrir el editor, en cambio, el hotload
del menú (`[hotload/GameMenu]`) avisa "The script type is not published" en el inicializador estático de toda clase de
script con campos static (las nuestras y las de Junior), sin efecto visible. Breen parece haber cambiado: puede que ya
valgan, pero el código del addon sigue con las alternativas de siempre hasta probarlo en el juego real. Menú de
Sandbox: una clase de script que hereda de `UtilityPage` (con constructor y `override Tick()`) aparece sola en el menú
de utilidades; `UISheet` + `UISheet.PropertiesAndButtons` + `[Property]`/`[Button]` andan; los controles del `UISheet`
no releen el valor si cambia por fuera (llamar `UISheet.Rebuild()`). `FileSystem.Data` (`FileExists`, `ReadAllText`,
`WriteAllText`, `DeleteFile`) anda.

**APIs del motor que no están:** `SoundStream` y `Span` (no se puede generar audio: solo `Sound.PlayFile`);
`Collision`/`ICollisionListener` (no hay datos de choque); `ICameraModifier` (en Sandbox se reemplaza con
`Local.IPlayerEvents.OnCameraPostSetup( CameraComponent )`, que sí se puede implementar: ver `MWChaseCamera`); `SceneWorld`/`SceneLineObject`;
`ResourceLibrary`; `System.IO.Path`, `BinaryReader`, `MemoryStream`, `BitConverter`, `Stream.Read` (no se leen
binarios: pasar los datos a JSON); `System.Text`; `System.Diagnostics` (sin `Stopwatch`); `LinkedList`. Los enums
anidados de tipos que no están (p. ej. `SceneLineObject.FaceMode` de `LineRenderer`) tampoco se pueden nombrar.
`SceneObject.Tags` (`SceneObjectTags`, interno: `Add`/`Remove` fallan al ejecutarse; para ocultar algo en una cámara, etiquetar el `GameObject` y usar `CameraComponent.RenderExcludeTags`). Ojo: `ModelRenderer.RenderType = Off` no oculta el modelo, solo apaga su sombra. `HudPainter` (`CameraComponent.Hud`): ni nombrar el tipo ni usarlo en línea. `PhysicsBodyType` (para saber si un cuerpo es dinámico, mirar el `Rigidbody` del objeto: `MotionEnabled`). `System.Globalization` (`CultureInfo`):
para pasar números a CSS usar `ToString( "0.###" ).Replace( ",", "." )` (Windows en español pone coma).

**Sí funciona:** clases, `enum`, herencia con `virtual`/`override` entre componentes, lambdas y `Func`/`Action`,
LINQ, `List`/`Dictionary`, `Vector3`/`Rotation`/`BBox`/`Color`, `Model.Builder`/`Mesh`, `ModelRenderer`,
`LineRenderer`, `ParticleEffect`, `Sound.PlayFile`/`SoundHandle`, `Scene.Trace`, `Rigidbody`, `BaseChair`,
`[Property]`, `[Sync]`, `[Rpc]`, `IsProxy`, `Input`, `DebugOverlay`, `FileSystem.Mounted.ReadJson<T>`/`ReadAllText`,
`Json.Deserialize<T>`, `ScriptResource.Source`, y los tipos del juego Sandbox (`IPlayerControllable`, `ClientInput`,
`Player`) porque el addon tiene `ParentPackage: facepunch.sandbox`. UI por código (tarea 08, `MWHud`): heredar de
`PanelComponent` (con un `ScreenPanel` en el mismo objeto), crear `Sandbox.UI.Image`/`Label` con `new`, `p.Parent =
Panel`, estilos con `Style.Set( "prop", "valor" )` (`transform: rotate(..deg)`, `background-tint`, `display: none`),
`Panel.Box.Rect` / `Panel.ScaleToScreen` para el tamaño de pantalla en unidades de estilo. `Texture.Load( ruta )` +
`Texture.GetPixels( 0 )` (Color32[]) para leer los píxeles de un PNG; materiales `complex` (tarea 16): `TextureTranslucency` toma un solo canal (el rojo) de la imagen, así que la máscara de alfa va en una PNG aparte en gris (ver `make_car_model.py`); textura dinámica con
`Texture.Create( w, h, ImageFormat.RGBA8888 ).WithDynamicUsage().Finish()` y `Update( Bitmap )` (`new Bitmap( w, h,
false )` + `SetPixels( Color[] )`), ver `MWHudMulti`.
**Objetos creados en ejecución y la red** (multijugador 01, leído en el código del motor `GameObject.Serialize.cs` /
`GameObject.Network.cs`): un `GameObject` nuevo es `NetworkMode.Snapshot` por defecto. Colgado de un objeto de red (el
auto), viaja en su snapshot a los demás (copias quietas; una malla hecha con `Model.Builder` no viaja), y una
actualización de red (`NetworkRefresh`) **borra** (`DestroyImmediate`) los hijos `Snapshot` del cliente que no vengan en
ella. En la raíz de la escena también entran en el snapshot de la escena para quien se une. Todo objeto visual creado
por código va con `go.Flags |= GameObjectFlags.NotNetworked; go.NetworkMode = NetworkMode.Never;` (ver
`MWCarModel.MakeLocal`): no se serializa y el refresco lo respeta. Un `GameObject` destruido no es `null`: mirar
`IsValid()`.
RPC del motor con chequeo de `Rpc.Caller` (multijugador 02): `BaseChair.AskToLeave`/`EnterChair` son `[Rpc.Host]` y no hacen nada si quien llama no es el dueño del jugador: llamarlos desde el cliente de ese jugador, no desde el host.
Tarea 05: `Scene.Trace.Sweep( rigidbody, desde, hasta )` (barre las formas del cuerpo), `[Rpc.Broadcast]` y listas de `Action<T>` como oyentes funcionan.
Flares / sprites sueltos (tarea 11, `MWCarLights`): un `ParticleEffect` + `ParticleSpriteRenderer` (`Additive = true`,
`Lighting = false`, `DepthFeather = 0`) con `Emit`/`Terminate` cada cuadro sirve como "quad que mira a la cámara"; el
modo aditivo del sprite es `SRC_ALPHA, ONE` (`core/shaders/sprite.shader`). `Sprite.FromTexture` respeta la proporción de
la textura (si el juego la estira a un cuadrado, guardarla cuadrada). También andan `CameraComponent.PointToScreenNormal`,
`Screen.Width/Height`, `Components.GetInDescendantsOrSelf<T>()` y `new Transform( pos, rot, scale )`. Una cámara extra con
`Priority` alta no le gana a la del jugador de Sandbox (para capturas: sentar al jugador y poner
`MWChaseCamera.RunCamera = true`, o mover al jugador y su `PlayerController.EyeAngles`).

**Rendimiento:** unas 4-5 veces más lento que C# compilado, y cada llamada (un `OnUpdate`, un `OnFixedUpdate`) tiene
un tope de **10 000 000 instrucciones** (`ScriptSystem.InstructionLimit`; al pasarlo lanza "Instruction limit
exceeded" y corta el método). Un bucle simple cuesta ~50 instrucciones por vuelta. Reparte el trabajo pesado.

**Datos:** al publicar solo viajan las dependencias del prefab, y los `.json` no son assets. Por eso
`tools/make_addon_data.py` guarda cada JSON dentro de un `.csx` que es solo un comentario (`mw_addon/data/`), y cada
componente tiene una propiedad `ScriptResource` (p. ej. `MWVehicle.CarData`) que lee con `MWData.Text( res, ruta )`
(si la propiedad está vacía lee la ruta: sirve para pruebas).

## Código de PC (Ghidra)

Cuando el decomp de `nfsmw-main` no tiene una función, está marcada NonMatching o sospechas que PC es distinto,
**no adivines: mira el código de PC.**
- `re/speed_decomp/`: todas las funciones de `speed.exe` decompiladas con Ghidra y con sus nombres reales, un `.c`
  por función. Busca en `re/speed_decomp/index.tsv` (dirección, tamaño, nombre, archivo) o con Grep en la carpeta.
- Una función puntual o con otro filtro: `python -I tools/ghidra/ghidra_decomp.py func "<regex del nombre>"`.
- Detalles y cómo regenerar: `tools/ghidra/README.md`. Si `re/speed_decomp/` no existe, pídele al usuario que lo
  regenere (`build`, tarda) en vez de hacerlo tú en medio de otra tarea.

## Datos del addon (regenerar)

Las herramientas de datos siguen escribiendo en `nfsmw_handling/nfsmw_handling/Assets/`. Para llevarlos al addon:
`python -I tools/sync_addon.py` (copia `data/`, `mw/`, `materials/`) → `tools/make_mwm_json.py` (modelo a JSON) →
`tools/make_engine_loops.py` (bucles de sonido) → `tools/make_addon_data.py` (empaqueta los JSON y rellena el
prefab). `make_addon_data.py` hay que correrlo también cuando agregas un `.csx`, un material, una textura o un sonido
que el código carga por ruta (si no, no se publica).

## Git

El proyecto tiene Git local (sin remoto). Revisa `git status`/`git diff` para ver lo que cambió. Haz commit solo
si el usuario lo pide, con un mensaje que diga la tarea (`tarea 02: ...`). Nunca `reset --hard`, `push` ni
reescribir historia.

## Operar el editor de s&box

- CLI: `"C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"`, ejecutar **desde
  `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`** (el editor debe tener abierto el addon; `--list` dice cuál está
  abierto). Instrucciones del motor: `sbox-cli --skill sbox-cli`.
- Llamadas útiles: `editor_status`, `play_start`, `play_stop`, `camera_screenshot`,
  `read_console '{"minimumLevel":"Warn"}'`, `run_csharp '{"path":"..."}'` (cuerpo de método async en C# normal;
  puede usar `await Task.Delay`). `run_csharp` corre en el contexto del juego cuando está en Play.
- **Los `.csx` se recargan solos** al guardar. Los errores aparecen en la consola como
  `Warn: code/archivo.csx: code/archivo.csx(línea,col): mensaje` (solo el primero de cada archivo). Para comprobar
  sintaxis sin recargar: `Game.Scripting.Analyze( texto, null ).Diagnostics`. **No uses `Game.Scripting.LoadFiles`**:
  publica copias con otro nombre que chocan con las del editor y deja tipos "fantasma" (hubo que recargar todo).
- Los componentes de script no se pueden llamar por reflexión (`Script methods must execute through Breen`), pero sí
  leer y escribir sus campos y propiedades.
- **Probar en Play** (la escena de prueba es Sandbox con un piso chico; para manejar lejos crea un piso:
  `BoxCollider` estático grande): aparecer el auto con
  `GameObject.GetPrefab("entity/nfsmw_bmw_m3_gtr.prefab").Clone(transform)` + `NetworkSpawn()`, sentar al jugador con
  `go.Components.Get<BaseChair>().Sit( jugador )`. Para manejar por script: desactivar el componente `MWSandboxCar`
  (si no, cada paso pone los controles reales del asiento) y poner `MWVehicle.OverrideControls` por reflexión con
  una instancia de `InputControls` (`TypeLibrary.GetType("InputControls")`). Buscar el auto por el componente
  `MWVehicle`, no por nombre.
- **Prefab en caché:** si cambias el `.prefab` y en Play sigue saliendo la versión vieja, vuelve a guardar el archivo
  (o recompílalo: `Editor.AssetSystem.FindByPath(...).Compile(true)`) fuera de Play. Ojo: el paquete publicado
  `azx.bmw_m3_gtr` instalado en la caché de s&box tapa los archivos locales que tengan la misma ruta (por eso el
  prefab local se llama `nfsmw_bmw_m3_gtr.prefab`).
- `camera_screenshot` captura la cámara principal de la escena (`Scene.Camera`).
- **Hay un solo editor abierto y lo comparten todos los chats.** Antes de `play_start`/`play_stop`, mira
  `editor_status`; si otro chat está jugando, no lo interrumpas: avisa al usuario.

## Publicar (solo el usuario)

Publicar el `.sent` desde el editor **no sube los `.csx`** (solo sube dependencias compiladas). Se publica con
`tools/sbox/publish_sent_with_scripts.cs` (`run_csharp` con el addon abierto): por defecto es prueba en seco y lista
los archivos; con `Publicar = true` sube el paquete con todos los `.csx` y todo lo que lista `MWAddonFiles` (lo rellena `make_addon_data.py`: si agregas algo que el código carga por ruta, ponlo en sus listas, no en la herramienta).
Nunca lo pongas en `true` sin que el usuario lo pida.

## Quién prueba qué

El usuario es quien maneja de verdad, en el juego (Sandbox, Entities → Vehicle) o en el editor. Tú pruebas lo que
puedas por script (capturas, valores en consola) y al final le dices **exactamente qué probar** y qué comparar con el
juego original.

## Al terminar

- Actualiza `BITACORA.md`: solo la sección de tu sistema y la lista "Dudas abiertas / pendientes". Ediciones
  pequeñas y puntuales (otros chats también la editan).
- Marca en el `.md` de tu tarea qué quedó hecho y qué no (sección "Estado" al final).
- Resume al usuario qué cambió, qué verificaste y qué tiene que probar él.
