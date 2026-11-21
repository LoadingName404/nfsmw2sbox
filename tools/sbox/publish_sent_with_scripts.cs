// Publica el .sent del addon de Sandbox (tarea 15) incluyendo los scripts .csx, que la publicación normal de un
// asset suelto no sube (solo sube dependencias compiladas; ver tareas/15_addon_sandbox.md).
// Se corre en el editor con el addon abierto:
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/publish_sent_with_scripts.cs"}'
// Por defecto es una PRUEBA EN SECO (lista lo que subiría). Para publicar de verdad cambiar Publicar a true.
// Publicar sube al paquete del .sent (org/ident de su configuración de publicación): solo el usuario decide hacerlo.
bool Publicar = true;
string Sent = "entity/bmw_m3_gtr.sent";
string[] Carpetas = { "code", "mw_addon/data" }; // .csx a incluir (relativas a Assets)

var asset = Editor.AssetSystem.FindByPath( Sent );
if ( asset == null ) return "no se encontró " + Sent;
var pub = await Editor.ProjectPublisher.FromAsset( asset );
var assets = System.IO.Path.Combine( Project.Current.RootDirectory.FullName, "Assets" );
int extra = 0;
foreach ( var c in Carpetas )
{
	foreach ( var f in System.IO.Directory.GetFiles( System.IO.Path.Combine( assets, c ), "*.csx" ) )
	{
		var rel = System.IO.Path.GetRelativePath( assets, f ).Replace( (char)92, '/' ).ToLowerInvariant();
		await pub.AddFile( System.IO.File.ReadAllBytes( f ), rel );
		extra++;
	}
}
// texturas que el código carga por ruta (sprites de partículas): se sube su versión compilada
foreach ( var f in System.IO.Directory.GetFiles( System.IO.Path.Combine( assets, "mw/textures}fx" ), "*.png" ) )
{
	var rel = System.IO.Path.GetRelativePath( assets, f ).Replace( (char)92, '/' ).ToLowerInvariant();
	var a2 = Editor.AssetSystem.FindByPath( rel );
	var comp = a2?.GetCompiledFile( true );
	var compRel = a2?.GetCompiledFile( false );
	// las imágenes .png no tienen versión compilada (Texture.Load lee el .png): se sube el archivo tal cual
	bool hasComp = !string.IsNullOrEmpty( comp ) && System.IO.File.Exists( comp );
	string name = hasComp ? compRel : rel;
	if ( pub.Files.Any( x => x.Name == name ) ) continue;
	await pub.AddFile( System.IO.File.ReadAllBytes( hasComp ? comp : f ), name );
	extra++;
}
var files = pub.Files.ToList();
var r = $"paquete {pub.TargetPackageIdent}: {files.Count} archivos ({extra} agregados a mano: .csx y texturas de partículas), {files.Sum( x => (long)x.Size ) / 1024} KB\n";
r += "csx: " + string.Join( ", ", files.Where( x => x.Name.EndsWith( ".csx" ) ).Select( x => x.Name ).Take( 40 ) ) + "\n";
if ( !Publicar ) return r + "PRUEBA EN SECO: no se subió nada.";

pub.SetChangeDetails( "Scripts .csx incluidos (tarea 15)", "" );
await pub.PrePublish();
await pub.UploadFiles();
await pub.Publish( null );
return r + "PUBLICADO.";
