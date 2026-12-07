// Publica el addon completo en Steam Workshop (motor con "Workshop addons", commit b777f9f de sbox-public):
// igual que el botón Publicar del editor para proyectos addon (WorkshopPublisher), pero agregando los .csx y todo lo
// que lista MWAddonFiles en el prefab, por si el armado normal no los incluye.
// Se corre en el editor con el addon abierto:
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/publish_workshop.cs"}'
// Por defecto es PRUEBA EN SECO. Publicar = true sube. Solo el usuario decide publicar.
// WorkshopItemId = 0 crea un ítem nuevo; después anotar aquí el id que devuelve para actualizar el mismo.
bool Publicar = true;
ulong WorkshopItemId = 3843708092;
string Visibilidad = "Public"; // Private / FriendsOnly / Unlisted / Public (Sandbox.Storage.Visibility)
string Cambios = @"Now a vehicle base
- This addon is now the base for NFS Most Wanted cars, like simfphys in Garry's Mod. The BMW M3 GTR is still included
- More MW cars are coming as separate addons that need this one: subscribe to both (the host needs both)
- Car data, model, sound and effects are now read per car, so every car uses the same handling, sound and camera code

Settings
- The settings page moved to Sandbox menu > MW Vehicle Base > Settings and works for every car of the base
- Your key bindings and manual transmission setting are kept (moved to the new settings file automatically)

For modders
- New cars can use their own s&box model: wheels, lights and exhausts are child objects of the prefab
- Car stats are checked when the car loads: a broken or missing value shows a clear message in the console

Other
- Internal clean-up (all classes now use the MW prefix to avoid clashes with other addons)";
// Imagen del ítem (PNG/JPG, se recorta a cuadrado). Ruta relativa a la carpeta del addon; vacía = la que ya tenga.
string Miniatura = "thumb.png";
string[] Prefabs = { "entity/nfsmw_bmw_m3_gtr.prefab", "entity/mw_base_files.prefab" }; // el del auto + el manifiesto de la base
string[] Carpetas = { "code", "mw_addon/cars", "mw_addon/common" };

var project = Project.Current;
if ( !Editor.ProjectPublisher.PublishesOnlyToWorkshop( project ) ) return "el proyecto abierto no es un addon";
var pub = await Editor.ProjectPublisher.FromProject( project );
var assets = System.IO.Path.Combine( project.RootDirectory.FullName, "Assets" );
string Rel( string f ) => System.IO.Path.GetRelativePath( assets, f ).Replace( (char)92, '/' ).ToLowerInvariant();
int antes = pub.Files.Count(), extra = 0;
var faltan = new System.Collections.Generic.List<string>();

async Task Agregar( string rel )
{
	rel = rel.Replace( (char)92, '/' ).ToLowerInvariant();
	var full = System.IO.Path.Combine( assets, rel );
	if ( !System.IO.File.Exists( full ) ) { faltan.Add( rel ); return; }
	var a = Editor.AssetSystem.FindByPath( rel );
	var comp = a?.GetCompiledFile( true );
	bool hasComp = !string.IsNullOrEmpty( comp ) && System.IO.File.Exists( comp );
	string name = hasComp ? a.GetCompiledFile( false ) : rel;
	if ( pub.Files.Any( x => x.Name.Replace( (char)92, '/' ).TrimStart( '/' ).ToLowerInvariant() == name.ToLowerInvariant() ) ) return;
	await pub.AddFile( System.IO.File.ReadAllBytes( hasComp ? comp : full ), name );
	extra++;
}

foreach ( var c in Carpetas )
	foreach ( var f in System.IO.Directory.GetFiles( System.IO.Path.Combine( assets, c ), "*.csx" ) )
		await Agregar( Rel( f ) );
foreach ( var prefab in Prefabs )
{
	var prefabJson = System.Text.Json.Nodes.JsonNode.Parse( System.IO.File.ReadAllText( System.IO.Path.Combine( assets, prefab ) ) );
	foreach ( var comp in prefabJson["RootObject"]["Components"].AsArray() )
		if ( (string)comp["__type"] == "MWAddonFiles" )
			foreach ( var campo in new[] { "Scripts", "Materials", "Textures", "Sounds" } )
				foreach ( var p in comp[campo]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray() )
					await Agregar( (string)p );
}

var files = pub.Files.ToList();
var r = $"Workshop ({project.Config.Title}): {files.Count} archivos ({antes} del proyecto + {extra} agregados), {files.Sum( x => (long)x.Size ) / 1024} KB\n";
r += "por carpeta: " + string.Join( ", ", files.GroupBy( x => { var n = x.Name.Replace( (char)92, '/' ).TrimStart( '/' ); int i = n.LastIndexOf( '/' ); return i < 0 ? "." : n.Substring( 0, i ); } )
	.OrderBy( g => g.Key ).Select( g => $"{g.Key} {g.Count()}" ) ) + "\n";
if ( faltan.Count > 0 ) r += "FALTAN: " + string.Join( ", ", faltan ) + "\n";
r += System.IO.File.Exists( System.IO.Path.Combine( project.RootDirectory.FullName, Miniatura ) ) ? "miniatura: " + Miniatura + "\n" : "sin miniatura (" + Miniatura + " no existe)\n";
if ( !Publicar ) return r + "PRUEBA EN SECO: no se subió nada.";
if ( faltan.Count > 0 ) return r + "No se publicó: faltan archivos.";

pub.SetWorkshopItem( WorkshopItemId );
var thumbPath = System.IO.Path.Combine( project.RootDirectory.FullName, Miniatura );
if ( Miniatura != "" && System.IO.File.Exists( thumbPath ) ) await pub.SetThumbnail( System.IO.File.ReadAllBytes( thumbPath ) );
await pub.PrePublish();
pub.SetChangeDetails( $"Cambios {DateTime.UtcNow:yyyy-MM-dd}", Cambios );
pub.SetWorkshopVisibility( Enum.Parse<Sandbox.Storage.Visibility>( Visibilidad ) );
await pub.Publish();
return r + "PUBLICADO en Workshop. Buscar el id del ítem en Steam (Workshop > Tus archivos) y anotarlo en WorkshopItemId.";
