// (Tarea 02) Copia de publish_workshop_generic.cs configurada para el addon de prueba mwtest_rx8.
// Publica un addon de s&box en Steam Workshop incluyendo sus scripts .csx (el botón Publicar del editor
// puede dejarlos fuera) y todo archivo que el prefab nombre por ruta (sonidos, materiales, texturas...).
// Se corre con el editor de s&box abierto en el addon:
//   sbox-cli --call run_csharp '{"path":"<ruta a este archivo>"}'
// Por defecto es PRUEBA EN SECO: solo lista lo que subiría. Publicar = true sube de verdad.

// ---------- Configuración ----------
bool Publicar = false;
ulong WorkshopItemId = 3852091815; // 0 = crea un ítem nuevo. Después pon aquí su id (sale en la URL de Steam) para actualizar el mismo.
string Visibilidad = "Unlisted";   // Private / FriendsOnly / Unlisted / Public (Unlisted: para probar con otro jugador)
string Cambios = "";               // Notas de parche (se ven en la pestaña "Change Notes" de Steam)
string Miniatura = "thumb.png";    // Imagen del ítem (PNG/JPG), relativa a la carpeta del proyecto. "" = no cambiarla
string Prefab = "mwtest_rx8/entity/mwtest_rx8.prefab";   // Relativo a la carpeta Assets
string[] ArchivosExtra = { };      // Rutas relativas a Assets que el código carga por ruta y no salen del prefab
// -----------------------------------

var project = Project.Current;
if ( project.Config.Ident != "mwtest_rx8" ) return "El editor tiene abierto " + project.Config.Ident + ", no mwtest_rx8: abre nfsmw_handling_addon/mwtest_rx8/mwtest_rx8.sbproj.";
if ( !Editor.ProjectPublisher.PublishesOnlyToWorkshop( project ) ) return "El proyecto abierto en el editor no es un addon.";
var assets = System.IO.Path.Combine( project.RootDirectory.FullName, "Assets" );
var prefabPath = System.IO.Path.Combine( assets, Prefab );
if ( !System.IO.File.Exists( prefabPath ) ) return "No existe el prefab: " + prefabPath;

var pub = await Editor.ProjectPublisher.FromProject( project );
string Rel( string f ) => System.IO.Path.GetRelativePath( assets, f ).Replace( (char)92, '/' ).ToLowerInvariant();
int antes = pub.Files.Count(), extra = 0;
var faltan = new System.Collections.Generic.List<string>();

async Task Agregar( string rel, bool avisarSiFalta )
{
	rel = rel.Replace( (char)92, '/' ).TrimStart( '/' ).ToLowerInvariant();
	var full = System.IO.Path.Combine( assets, rel );
	if ( !System.IO.File.Exists( full ) ) { if ( avisarSiFalta ) faltan.Add( rel ); return; }
	var a = Editor.AssetSystem.FindByPath( rel );
	var comp = a?.GetCompiledFile( true );
	bool hasComp = !string.IsNullOrEmpty( comp ) && System.IO.File.Exists( comp );
	string name = hasComp ? a.GetCompiledFile( false ) : rel;
	if ( pub.Files.Any( x => x.Name.Replace( (char)92, '/' ).TrimStart( '/' ).ToLowerInvariant() == name.ToLowerInvariant() ) ) return;
	await pub.AddFile( System.IO.File.ReadAllBytes( hasComp ? comp : full ), name );
	extra++;
}

// 1) Todos los scripts .csx de Assets (en cualquier subcarpeta)
foreach ( var f in System.IO.Directory.GetFiles( assets, "*.csx", System.IO.SearchOption.AllDirectories ) )
	await Agregar( Rel( f ), true );

// 2) Todo texto del prefab que sea la ruta de un archivo existente en Assets
var pendientes = new System.Collections.Generic.Stack<System.Text.Json.Nodes.JsonNode>();
pendientes.Push( System.Text.Json.Nodes.JsonNode.Parse( System.IO.File.ReadAllText( prefabPath ) ) );
while ( pendientes.Count > 0 )
{
	var n = pendientes.Pop();
	if ( n is System.Text.Json.Nodes.JsonObject o ) { foreach ( var kv in o ) if ( kv.Value != null ) pendientes.Push( kv.Value ); }
	else if ( n is System.Text.Json.Nodes.JsonArray arr ) { foreach ( var v in arr ) if ( v != null ) pendientes.Push( v ); }
	else if ( n is System.Text.Json.Nodes.JsonValue val && val.TryGetValue<string>( out var s ) && s.Contains( '.' ) && s.Length < 260 && s.IndexOfAny( System.IO.Path.GetInvalidPathChars() ) < 0 )
		await Agregar( s, false );
}

// 3) Archivos extra puestos a mano
foreach ( var p in ArchivosExtra ) await Agregar( p, true );

var files = pub.Files.ToList();
var r = $"Workshop ({project.Config.Title}): {files.Count} archivos ({antes} del proyecto + {extra} agregados), {files.Sum( x => (long)x.Size ) / 1024} KB\n";
r += "por carpeta: " + string.Join( ", ", files.GroupBy( x => { var n = x.Name.Replace( (char)92, '/' ).TrimStart( '/' ); int i = n.LastIndexOf( '/' ); return i < 0 ? "." : n.Substring( 0, i ); } )
	.OrderBy( g => g.Key ).Select( g => $"{g.Key} {g.Count()}" ) ) + "\n";
if ( faltan.Count > 0 ) r += "FALTAN: " + string.Join( ", ", faltan ) + "\n";
var thumbPath = System.IO.Path.Combine( project.RootDirectory.FullName, Miniatura );
bool hayMiniatura = Miniatura != "" && System.IO.File.Exists( thumbPath );
r += hayMiniatura ? "miniatura: " + Miniatura + "\n" : "sin miniatura nueva\n";
if ( !Publicar ) return r + "PRUEBA EN SECO: no se subió nada. Pon Publicar = true para subir.";
if ( faltan.Count > 0 ) return r + "No se publicó: faltan archivos.";

pub.SetWorkshopItem( WorkshopItemId );
if ( hayMiniatura ) await pub.SetThumbnail( System.IO.File.ReadAllBytes( thumbPath ) );
await pub.PrePublish();
pub.SetChangeDetails( $"Update {DateTime.UtcNow:yyyy-MM-dd}", Cambios );
pub.SetWorkshopVisibility( Enum.Parse<Sandbox.Storage.Visibility>( Visibilidad ) );
await pub.Publish();
return r + "PUBLICADO. Si era un ítem nuevo, busca su id en Steam (Workshop > Tus archivos, número de la URL) y ponlo en WorkshopItemId.";
