# Guía común para todas las tareas

**Primero, la regla de modelo:** cada tarea dice en su encabezado `modelo:` (opus | sonnet | qwen) y `esfuerzo:`.
Si tu modelo no es el de la tarea, **no la ejecutes**: díselo al usuario y espera a que confirme en el chat. En
tareas `qwen` el chat que coincide con `supervisa:` lanza a Qwen y revisa; no escribe el código él. Detalle en
[README.md](README.md).

Léela entera antes de empezar tu tarea. Después lee `BITACORA.md` (estado técnico completo) y, si tu tarea
toca la física, `PLAN.md`.

## El proyecto

Port del manejo de **Need for Speed: Most Wanted (PC 1.3)** a **s&box**, traduciendo el decomp comunitario
C++ → C# con los mismos nombres y estructura, y usando los datos reales del juego. Proyecto personal.

El destino es el **modo Sandbox de Facepunch**: el BMW M3 GTR es una entidad (`.sent`, categoría Vehicle) que se
aparece desde el menú, se maneja con el manejo de MW y está publicada como `azx.bmw_m3_gtr` (oculta, solo para la
organización del usuario). Funciona en el juego real (2026-11-20).

**Enfoque desde el 2026-12-06:** el addon se convierte en una **base de vehículos con la física de MW** (como
simfphys o WAC en Garry's Mod). El BMW M3 GTR queda como auto incluido de ejemplo; un auto nuevo = componentes de la
base + estadísticas (+ modelo). Al cambiar algo, piensa si es de la base (vale para todos los autos) o de un auto, y
no escribas nada nuevo fijo al BMW. Diseño y decisiones: `BITACORA.md`, "Base de vehículos" (tareas 02 y 03).

| Ruta | Qué es |
|---|---|
| `nfsmw-main/` | Decomp (referencia). **No se modifica.** Código en `src/Speed/Indep/Src/`. |
| `nfsmw original compiled/` | Copia limpia del juego. Fuente de todos los datos. **No se modifica.** |
| `tools/` | Extractores en Python (ver tabla en BITACORA). |
| **`nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`** | **Proyecto principal**: addon de Sandbox. Código en `Assets/code/*.csx`, entidad en `Assets/entity/`. |
| ~~`nfsmw_handling/nfsmw_handling/`~~ | Versión anterior en C# compilado. **Borrada el 2026-12-03** (queda en el historial de git, commit `f123bbe` y anteriores). |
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

**Crashea el juego entero (Breen 1.0.12, s&box 26.12.08):** cambiar un componente de un `Vector3` (`v.y += k;`, `p.x = 0f;`), sea local o campo. El nivel DirectIL de Breen (métodos muy llamados) lee mal el vector, y al lanzar el error de tipo da `AccessViolationException`: se cae el proceso, no sale en la consola, solo en el Visor de eventos de Windows (Aplicación, ".NET Runtime"). Usar `v = new Vector3( v.x, v.y + k, v.z );`. Tras cada update de s&box: `python -I tools/sbox/smoke_test.py` (abre su propio editor, aparece y maneja el BMW).

**Lento para siempre (Breen 1.0.12, tarea 16):** un método que lee una **`const` de otra clase** no pasa nunca al nivel
DirectIL y queda interpretado (~20-50 veces más lento; un bucle de 1000 vueltas: 9,5 ms en vez de 0,3). Cuenta `MathF.PI`,
`Math.PI`, `float.MaxValue`, `int.MaxValue`, una `const` nuestra de otra clase, una `const string` de otra clase y **cualquier
valor de enum** (`MWShiftStage.X`, `FindMode.InSelf`). Valen: literales, `const` de la misma clase, `static readonly` (también
de otra clase) y propiedades estáticas. En código que corre cada cuadro o en bucles: `MWU.PI` (no `MathF.PI`), constantes
compartidas como `static readonly` (así están `MWSpace` y `MWU`) y nada de enums dentro de bucles calientes (comparar con un
`int` guardado). Medir: `tools/sbox/test_fps_events.cs` (`smoke_test.py --fps`).

**Falla al ejecutarse aunque el análisis pase:** `new( ... )` sin tipo (siempre `new Tipo( ... )`); dentro de un
Component, `new GameObject(...)` o un inicializador `new GameObject[4]` chocan con la propiedad `GameObject` (usar
`new Sandbox.GameObject(...)` y crear arreglos y listas `List<Sandbox.GameObject>` en `OnAwake`: un inicializador de campo da "A field initializer cannot reference this", tuneo 05); comparar enums con `<`/`>` (castear a `int`); constantes
`int` a campos `short` (usar `int`); `new Color32( 255, ... )` con enteros (pasar `(byte)`); herencia entre clases de
script con tipos de script en las firmas (`Tire : Wheel` falló: se unieron); `Mesh.CreateVertexBuffer` /
`CreateIndexBuffer` solo aceptan `List`, no arreglos. Una propiedad con el mismo nombre que una clase del motor la
tapa (en `MWHudMulti`, `Texture.Create(...)` con una propiedad `Texture` resolvió a la propiedad: renombrarla). Valores
iniciales no literales en propiedades (`[Sync] int X { get; set; } = Gear.Neutral;` → "Script class metadata requires
literal arguments"). `static readonly string` en una clase estática tiró `TypeInitializationException` al recargar
(usar `const`). `switch` sobre `e.Name` con `var e` de un `foreach` falló ("statically known ... value"): declarar el
tipo (`MWHudElement e`) o pasar a una variable `string`. `float? x; ... => x ??= ...` (o `?.`/`??` que den `float?`) asignado o devuelto como `float` → "Cannot assign Nullable`1 to Single" al ejecutarse (tarea 16: `MWEngineRacer.GetMaxHorsePower`): usar un `float` y un `bool`. Multijugador 07: en una clase de script **nueva**, un arreglo `static readonly` tiró "Unexported static initializers must execute through a script" al recargar (usar un campo de instancia); `Array.IndexOf( arr, null )` no existe ("Call 'IndexOf' is unavailable": hacer el bucle).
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
`ModelRenderer.Materials` (`MaterialAccessor`: `Count` "is unavailable" al ejecutar; usar `new List<Material>( modelo.Materials )` y `renderer.SetMaterial( mat, índice )`; tuneo 03). `SceneObject.Tags` (`SceneObjectTags`, interno: `Add`/`Remove` fallan al ejecutarse; para ocultar algo en una cámara, etiquetar el `GameObject` y usar `CameraComponent.RenderExcludeTags`). Ojo: `ModelRenderer.RenderType = Off` no oculta el modelo, solo apaga su sombra. `HudPainter` (`CameraComponent.Hud`): ni nombrar el tipo ni usarlo en línea. `PhysicsBodyType` (para saber si un cuerpo es dinámico, mirar el `Rigidbody` del objeto: `MotionEnabled`). El atributo `[ShowIf]` ("Attribute type 'ShowIf' is unavailable", tuneo 04: mostrar todo y validar en el host). `System.Globalization` (`CultureInfo`):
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
Tuneo 07: `System.Convert` no existe ("Name 'Convert' is unavailable": base64 a mano, `MWBase64`); `Bitmap.CreateFromBytes( byte[] )` (PNG), `Bitmap.GetPixels32`, `Texture.GetPixels( mip )`, `Texture.Create( ... ).WithDynamicUsage().WithMips().Finish()` + `Update( Bitmap )` (las mips se generan solas) y `Material.Set( "g_tColor", textura )` (con alfa: el shader complex lee la translucidez del alfa de `g_tColor`) andan. **`ModelRenderer.SetMaterial( mat, índice )` no usa el índice**: solo pone `MaterialOverride` (todo el modelo); para cambiar un material de un modelo con varios, un `ModelRenderer` por grupo (`MWCarModel.PartGroupModel`). Recarga: si un archivo deja de tener un método que usa la versión vieja de otro y el otro pasa a usar uno nuevo, se traban los dos ("Call 'X' is unavailable"): dejar el método viejo hasta que recarguen. `Game.Scripting.Analyze` solo mira sintaxis y atributos, no el cuerpo de los métodos.
Tarea 05: `Scene.Trace.Sweep( rigidbody, desde, hasta )` (barre las formas del cuerpo), `[Rpc.Broadcast]` y listas de `Action<T>` como oyentes funcionan.
Tarea 14: `Scene.Trace.Box( BBox, desde, hasta ).Rotated( rot )`, `Scene.Trace.Sphere( radio, desde, hasta )`, `IgnoreDynamic()`/`IgnoreKeyframed()`, `SceneTraceResult.StartedSolid/Fraction/HitPosition`, `List<T>.IndexOf`, `new Sandbox.GameObject( padre, true, "nombre" )` + `Components.Create<BoxCollider>()` en hijos locales y prender/apagar colisionadores (`Enabled`) en ejecución andan.
Tarea 06: en un Component, `src.Clone()` (copia un hijo del prefab con todo su árbol) + `SetParent( padre, false )`, `Model.Bounds`,
`WorldTransform.PointToLocal`/`PointToWorld`, `Rotation.Inverse`, `GameObject.Children`/`Parent` y `Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants )` andan.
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
`tools/make_addon_data.py` guarda cada JSON dentro de un `.csx` que es solo un comentario: los de cada auto en
`mw_addon/cars/<auto>/<ranura>.csx` y los comunes en `mw_addon/common/<nombre>.csx`. Los componentes no tienen rutas:
piden su ranura a `MWCarDefinition.SlotOf( this, "CarFx" )` (recurso propio del auto o, si no, el archivo de `BaseCar`) y
lo común a `MWData.Common( "hud" )`; `MWData.Strip` quita el comentario.
**Ojo con el tamaño (tarea 15):** el host manda el texto de **todos** los `.csx` montados (de todos los addons) al que se une,
en un solo mensaje de la tabla de red "Scripts"; pasado ~128 MiB comprimidos (1024 trozos de 128 KiB) el cliente lo descarta y
queda trabado en la carga. Datos grandes (mallas, imágenes) **no** van en `.csx`: van en PNG sueltos (viajan con el paquete) y se
leen con `Texture.Load( ruta ).GetPixels( 0 )` (bytes exactos, también el alfa; ver `make_mwm_json.py`/`MWCarModel.DecodeGroup`).
El PNG hay que listarlo en `MWAddonFiles.Textures` del prefab para que se publique.

**Paquetes y scripts (tarea 02, detalle en BITACORA "Base de vehículos: distribución"):** todos los `.csx` de todo lo
montado (nuestro addon, Sandbox, otros addons) van a **un solo** `Game.Scripting` y un solo ensamblado, con clave = ruta
relativa sin paquete (`code/mwvehicle.csx`) y tipos en el espacio global: dos paquetes con la misma ruta → queda uno sin
aviso; nombres de clase y rutas tienen que ser únicos entre addons (prefijo `MW`, carpeta propia por auto). Un prefab de
otro addon usa nuestras clases por nombre si la base está montada. El sistema de archivos (`FileSystem.Mounted`) también
es la unión de todo. Los addons del Workshop se montan solo si el host está suscrito y no los desactivó; el motor **no**
instala sus ítems requeridos. Al publicar, lo que un asset usa de otro paquete se **copia** dentro
(`EditorReferences`), no queda como dependencia. Leer el código de Sandbox: `.bin/package.facepunch.sandbox.cll` del ítem
3832911306 es gzip con los fuentes en JSON. IL del motor: reflexión en `run_csharp` (`GetMethodBody().GetILAsByteArray()`
+ `Module.ResolveMember`), solo lectura.

## Código de PC (Ghidra)

Cuando el decomp de `nfsmw-main` no tiene una función, está marcada NonMatching o sospechas que PC es distinto,
**no adivines: mira el código de PC.**
- `re/speed_decomp/`: todas las funciones de `speed.exe` decompiladas con Ghidra y con sus nombres reales, un `.c`
  por función. Busca en `re/speed_decomp/index.tsv` (dirección, tamaño, nombre, archivo) o con Grep en la carpeta.
- Una función puntual o con otro filtro: `python -I tools/ghidra/ghidra_decomp.py func "<regex del nombre>"`.
- Detalles y cómo regenerar: `tools/ghidra/README.md`. Si `re/speed_decomp/` no existe, pídele al usuario que lo
  regenere (`build`, tarda) en vez de hacerlo tú en medio de otra tarea.

## Datos del addon (regenerar)

Las herramientas escriben **directo en el addon** (`nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets/`; desde 2026-12-03,
ya no existe `nfsmw_handling/` ni `sync_addon.py`). **Un auto completo, con un comando:**
`python -I tools/make_all.py <auto>` (lista de autos: `--list`; corre toda la cadena en orden y para en el primer error).
Por partes: `tools/make_mwm_json.py` (modelo a JSON) → `tools/make_engine_loops.py <auto>` (bucles de sonido, en
`mw_addon/engine/<engineaudio>/`) → `tools/make_addon_data.py <auto>` (empaqueta los JSON, rellena el prefab del auto con
solo lo suyo y el manifiesto común `entity/mw_base_files.prefab`; `--addon <Assets> --folder mwcar_<org>_<auto>` para un
auto en el proyecto de otro addon). **Autos de MW fuera de la base** (cada uno su addon no listado): `python -I tools/make_car_project.py <auto>|--all`
los convierte y los mueve a `nfsmw_handling_addon/nfsmw_<auto>/`; se publican en lote con
`python -I tools/sbox/publish_cars.py <auto>|--all [--publicar]` (en seco por defecto; publicar lo decide el usuario).
En la base queda solo el BMW (`BASE_CARS`).
`make_addon_data.py` hay que correrlo también cuando agregas un `.csx`, un material, una textura o un sonido
que el código carga por ruta (si no, no se publica).

## Git

El repositorio es **público** en GitHub (`origin` = github.com/LoadingName404/nfsmw2sbox, rama `main`). Revisa
`git status`/`git diff` para ver lo que cambió. Haz commit solo si el usuario lo pide, con un mensaje que diga la tarea
(`tarea 02: ...`) y **sin la línea `Co-Authored-By`**. Nunca `reset --hard` ni reescribir historia; `push` solo si el
usuario lo pide y solo `main` (la rama local `respaldo-historia-original` tiene los datos del juego: **nunca se sube**,
ni con `--all`).

**Nada del juego se versiona:** `Assets/mw/`, `Assets/mw_addon/`, `Assets/data/` de cada addon, `data/*.json` y los WAV
de `previews/` están en `.gitignore` y se regeneran con las herramientas. Si una herramienta nueva escribe datos del
juego en otra carpeta, agrégala al `.gitignore` antes de hacer commit, y revisa `git status` buscando PNG, WAV o JSON
del juego.

## Operar el editor de s&box

- CLI: `"C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"`, ejecutar **desde
  `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`** (el editor debe tener abierto el addon; `--list` dice cuál está
  abierto). Instrucciones del motor: `sbox-cli --skill sbox-cli`.
- Llamadas útiles: `editor_status`, `play_start`, `play_stop`, `camera_screenshot`,
  `read_console '{"minimumLevel":"Warn"}'`, `run_csharp '{"path":"..."}'` (cuerpo de método async en C# normal;
  puede usar `await Task.Delay`). `run_csharp` corre en el contexto del juego cuando está en Play.
- **Cambios grandes (renombrar clases o archivos, cambiar firmas en muchos archivos a la vez):** el hot-reload queda atascado con scripts viejos ("declared in both", "requires unavailable type", "couldn't find Component type"). Hay que cerrar y reabrir el editor (tarea 04). Para comprobar que todo compila sin recargar, concatenar los `.csx` en un texto y pasarlo a `Game.Scripting.Analyze` (un archivo suelto no ve los tipos de los demás).
- `Components.Get<T>()` no encuentra los componentes **apagados**: para saber si existe uno usar `FindMode.EverythingInSelf`.
- Si la consola dice `The edit would invalidate the structural dependencies of 'X'` (al agregar campos/métodos que usa
  otro archivo), **el cambio no se aplicó** y sigue corriendo el código viejo sin más aviso (tarea 14). Solución que
  anduvo sin cerrar el editor: `play_stop`, volver a guardar (tocar) los `.csx` cambiados y comprobar con `run_csharp`
  que el tipo tiene lo nuevo (`TypeLibrary.GetType("MWVehicle").Properties`). Recién recargado, el editor da tirones
  unos segundos: las mediciones por tiempo del primer intento pueden salir cortadas.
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
  una instancia de `MWInputControls` (`TypeLibrary.GetType("MWInputControls")`). Buscar el auto por el componente
  `MWVehicle`, no por nombre.
  Sin `MWSandboxCar` puede quedar en caja manual (la opción del jugador): poner `Context.AutomaticShift = true`. En
  `run_csharp` no se pueden nombrar los tipos del juego Sandbox (`Player`): buscar componentes por `GetType().Name`;
  sentar al jugador con `BaseChair.Sit( PlayerController )` por reflexión (tarea 06).
- **Prefab en caché:** si cambias el `.prefab` y en Play sigue saliendo la versión vieja, vuelve a guardar el archivo
  (o recompílalo: `Editor.AssetSystem.FindByPath(...).Compile(true)`) fuera de Play. Ojo: el paquete publicado
  `azx.bmw_m3_gtr` instalado en la caché de s&box tapa los archivos locales que tengan la misma ruta (por eso el
  prefab local se llama `nfsmw_bmw_m3_gtr.prefab`).
- `camera_screenshot` captura la cámara principal de la escena (`Scene.Camera`). Para otra cámara: crear un `CameraComponent` (`IsMainCamera = false`) y pasar su id: `camera_screenshot '{"camera":"<id del GameObject>","includeUi":false}'` (tuneo 05; ver `tools/sbox/test_parts.cs`).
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
