// Publica el .sent del addon de Sandbox (tarea 15) incluyendo lo que la publicación normal de un asset suelto no sube
// (solo sube dependencias compiladas; ver tareas/15_addon_sandbox.md):
//   - todos los .csx de Carpetas (código y datos empaquetados);
//   - todo lo que lista MWAddonFiles en el prefab (scripts, materiales, texturas, sonidos: lo rellena
//     tools/make_addon_data.py), en su versión compilada si existe (.vmat_c, .vsnd_c) o tal cual (.png, .csx).
// Así, para que algo nuevo que el código carga por ruta llegue al juego (HUD, sonidos...), basta con que
// make_addon_data.py lo meta en MWAddonFiles; esta herramienta no hay que tocarla.
// Se corre en el editor con el addon abierto:
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/publish_sent_with_scripts.cs"}'
// Por defecto es una PRUEBA EN SECO (lista lo que subiría y avisa si falta algo). Para publicar de verdad cambiar
// Publicar a true. Publicar sube al paquete del .sent (org/ident de su configuración): solo el usuario decide hacerlo.
bool Publicar = false; // true SOLO si el usuario lo pide (tarea 15 lo volvió a false: había quedado en true)
string Sent = "entity/bmw_m3_gtr.sent";
string[] Prefabs = { "entity/nfsmw_bmw_m3_gtr.prefab", "entity/mw_base_files.prefab" }; // el del auto (lo suyo) + el manifiesto de la base (lo común)
string[] Carpetas = { "code", "mw_addon/cars", "mw_addon/common" }; // .csx a incluir (relativas a Assets)

var asset = Editor.AssetSystem.FindByPath( Sent );
if ( asset == null ) return "no se encontró " + Sent;
var pub = await Editor.ProjectPublisher.FromAsset( asset );
var assets = System.IO.Path.Combine( Project.Current.RootDirectory.FullName, "Assets" );
string Rel( string f ) => System.IO.Path.GetRelativePath( assets, f ).Replace( (char)92, '/' ).ToLowerInvariant();

int extra = 0;
var faltan = new System.Collections.Generic.List<string>();
var porTipo = new System.Collections.Generic.Dictionary<string, int>();

// Agrega un archivo de Assets (ruta relativa): la versión compilada si el asset la tiene, si no el archivo tal cual.
async Task Agregar( string rel )
{
	rel = rel.Replace( (char)92, '/' ).ToLowerInvariant();
	var full = System.IO.Path.Combine( assets, rel );
	if ( !System.IO.File.Exists( full ) ) { faltan.Add( rel ); return; }
	var a = Editor.AssetSystem.FindByPath( rel );
	var comp = a?.GetCompiledFile( true );
	bool hasComp = !string.IsNullOrEmpty( comp ) && System.IO.File.Exists( comp );
	string name = hasComp ? a.GetCompiledFile( false ) : rel;
	var ext = System.IO.Path.GetExtension( name );
	if ( pub.Files.Any( x => x.Name == name ) ) return;
	await pub.AddFile( System.IO.File.ReadAllBytes( hasComp ? comp : full ), name );
	extra++;
	porTipo[ext] = ( porTipo.ContainsKey( ext ) ? porTipo[ext] : 0 ) + 1;
}

foreach ( var c in Carpetas )
	foreach ( var f in System.IO.Directory.GetFiles( System.IO.Path.Combine( assets, c ), "*.csx" ) )
		await Agregar( Rel( f ) );

// Listas de MWAddonFiles de cada prefab, leídas de su JSON (rutas relativas a Assets)
foreach ( var prefab in Prefabs )
{
	var prefabJson = System.Text.Json.Nodes.JsonNode.Parse( System.IO.File.ReadAllText( System.IO.Path.Combine( assets, prefab ) ) );
	System.Text.Json.Nodes.JsonNode lista = null;
	foreach ( var comp in prefabJson["RootObject"]["Components"].AsArray() )
		if ( (string)comp["__type"] == "MWAddonFiles" ) lista = comp;
	if ( lista == null ) return prefab + " no tiene MWAddonFiles: correr tools/make_addon_data.py";
	foreach ( var campo in new[] { "Scripts", "Materials", "Textures", "Sounds" } )
		foreach ( var p in lista[campo]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray() )
			await Agregar( (string)p );
}

var files = pub.Files.ToList();
var r = $"paquete {pub.TargetPackageIdent}: {files.Count} archivos, {files.Sum( x => (long)x.Size ) / 1024} KB\n";
r += $"agregados a mano: {extra} (" + string.Join( ", ", porTipo.OrderBy( x => x.Key ).Select( x => $"{x.Key} {x.Value}" ) ) + ")\n";
r += "por carpeta: " + string.Join( ", ", files.GroupBy( x => { var n = x.Name.Replace( (char)92, '/' ); int i = n.LastIndexOf( '/' ); return i < 0 ? "." : n.Substring( 0, i ); } )
	.OrderBy( g => g.Key ).Select( g => $"{g.Key} {g.Count()}" ) ) + "\n";
if ( faltan.Count > 0 ) r += "FALTAN (listados en MWAddonFiles pero no existen): " + string.Join( ", ", faltan ) + "\n";
if ( !Publicar ) return r + "PRUEBA EN SECO: no se subió nada.";
if ( faltan.Count > 0 ) return r + "No se publicó: faltan archivos.";

pub.SetChangeDetails( "Scripts .csx, HUD y sonidos incluidos (tarea 15)", "" );
await pub.PrePublish();
await pub.UploadFiles();
await pub.Publish( null );
return r + "PUBLICADO.";
