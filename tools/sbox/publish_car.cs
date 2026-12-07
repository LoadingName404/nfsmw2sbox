// Publica en el Workshop el proyecto de UN auto (nfsmw_handling_addon/nfsmw_<auto>/, de tools/make_car_project.py).
// Lo corre tools/sbox/publish_cars.py en el editor que tiene abierto ese proyecto; la configuración la escribe el mismo
// script en tools/sbox/publish_cars_config.json (Publicar, Visibilidad, Cambios, ...). A mano:
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/publish_car.cs"}'   (desde la carpeta del proyecto del auto)
// Sin config, o con "Publicar": false, es PRUEBA EN SECO: solo lista lo que subiría.
// Igual que publish_workshop.cs: agrega los .csx y todo archivo que el prefab nombre por ruta.
// Ítem nuevo o existente: usa el WorkshopId que el editor guardó en el .sbproj (0 = crea uno nuevo).
// Ítem requerido: intenta marcar la base como "Required item" en Steam (Storage.Publisher.ChangeDependency, interno:
// por reflexión). Si falla, publica igual y lo dice en el resultado (agregarlo a mano en la página del ítem).

var project = Project.Current;
var ident = project.Config.Ident ?? "";
if ( !ident.StartsWith( "nfsmw_" ) || ident == "nfsmw___bmw_m3_gtr" ) return "ERROR: el editor tiene abierto " + ident + ", que no es el proyecto de un auto (nfsmw_<auto>).";
if ( !Editor.ProjectPublisher.PublishesOnlyToWorkshop( project ) ) return "ERROR: el proyecto abierto no es un addon.";
var car = ident.Substring( "nfsmw_".Length );
var repo = project.RootDirectory.Parent.Parent.FullName;
var cfgPath = System.IO.Path.Combine( repo, "tools", "sbox", "publish_cars_config.json" );
var cfg = System.IO.File.Exists( cfgPath ) ? System.Text.Json.Nodes.JsonNode.Parse( System.IO.File.ReadAllText( cfgPath ) ) : new System.Text.Json.Nodes.JsonObject();
bool Publicar = (bool?)cfg["Publicar"] ?? false;
string Visibilidad = (string)cfg["Visibilidad"] ?? "Unlisted";
string Cambios = (string)cfg["Cambios"] ?? "";
ulong BaseId = (ulong?)cfg["BaseWorkshopId"] ?? 3843708092UL;
bool MarcarRequerida = (bool?)cfg["MarcarBaseRequerida"] ?? true;
string DescripcionNueva = (string)cfg["DescripcionNueva"] ?? "";

var assets = System.IO.Path.Combine( project.RootDirectory.FullName, "Assets" );
var prefabPath = System.IO.Path.Combine( assets, "entity", "nfsmw_" + car + ".prefab" );
if ( !System.IO.File.Exists( prefabPath ) ) return "ERROR: no existe " + prefabPath;
ulong SavedId()
{
	try
	{
		var mi = typeof( Editor.ProjectPublisher ).GetMethod( "SavedWorkshopItemId", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static );
		var id = (ulong)mi.Invoke( null, new object[] { project, null } );
		if ( id != 0 ) return id;
	}
	catch { }
	try { var m = project.Config.Metadata; if ( m != null && m.ContainsKey( "WorkshopId" ) ) return Convert.ToUInt64( m["WorkshopId"].ToString() ); } catch { }
	return 0;
}
ulong itemId = SavedId();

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

foreach ( var f in System.IO.Directory.GetFiles( assets, "*.csx", System.IO.SearchOption.AllDirectories ) )
	await Agregar( Rel( f ), true );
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

var files = pub.Files.ToList();
var r = $"{ident} ({project.Config.Title}): {files.Count} archivos ({antes} del proyecto + {extra} agregados), {files.Sum( x => (long)x.Size ) / 1024} KB, ítem {( itemId == 0 ? "NUEVO" : itemId.ToString() )}, {Visibilidad}\n";
if ( faltan.Count > 0 ) r += "FALTAN: " + string.Join( ", ", faltan.Take( 20 ) ) + ( faltan.Count > 20 ? $" (+{faltan.Count - 20})" : "" ) + "\n";
var thumbPath = System.IO.Path.Combine( project.RootDirectory.FullName, "thumb.png" );
bool hayMiniatura = System.IO.File.Exists( thumbPath );
r += hayMiniatura ? "miniatura: thumb.png\n" : "sin miniatura\n";

// Envoltorio del envío al Workshop: después de la configuración del editor, marca la base como ítem requerido y, si el
// ítem es nuevo, pone la descripción. Se arma también en seco para comprobar que la reflexión anda.
var BF = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
var hookLog = new System.Collections.Generic.List<string>();
string PrepararEnvio()
{
	var prop = typeof( Editor.ProjectPublisher ).GetProperty( "WorkshopSubmit", BF );
	var orig = prop?.GetValue( pub ) as Delegate;
	if ( orig == null ) return "sin WorkshopSubmit";
	var dt = prop.PropertyType;
	var ps = dt.GetMethod( "Invoke" ).GetParameters().Select( p => System.Linq.Expressions.Expression.Parameter( p.ParameterType, p.Name ) ).ToArray();
	var cfgT = ps[3].Type;
	var pubT = cfgT.GetGenericArguments()[0];
	var changeDep = pubT.GetMethod( "ChangeDependency", BF );
	var setDesc = pubT.GetMethod( "SetDescription", BF );
	if ( MarcarRequerida && changeDep == null ) return "no existe Publisher.ChangeDependency";
	bool nuevo = itemId == 0;
	Action<object> hook = p =>
	{
		try { if ( MarcarRequerida ) { changeDep.Invoke( p, new object[] { BaseId, true } ); hookLog.Add( "base marcada como ítem requerido" ); } }
		catch ( Exception e ) { hookLog.Add( "ítem requerido FALLÓ: " + ( e.InnerException ?? e ).Message ); }
		try { if ( nuevo && DescripcionNueva != "" && setDesc != null ) { setDesc.Invoke( p, new object[] { DescripcionNueva } ); hookLog.Add( "descripción puesta" ); } }
		catch ( Exception e ) { hookLog.Add( "descripción FALLÓ: " + ( e.InnerException ?? e ).Message ); }
	};
	var pp = System.Linq.Expressions.Expression.Parameter( pubT, "p" );
	var body = System.Linq.Expressions.Expression.Block(
		System.Linq.Expressions.Expression.IfThen( System.Linq.Expressions.Expression.NotEqual( ps[3], System.Linq.Expressions.Expression.Constant( null, cfgT ) ),
			System.Linq.Expressions.Expression.Invoke( ps[3], pp ) ),
		System.Linq.Expressions.Expression.Invoke( System.Linq.Expressions.Expression.Constant( hook ), System.Linq.Expressions.Expression.Convert( pp, typeof( object ) ) ) );
	var newCfg = System.Linq.Expressions.Expression.Lambda( cfgT, body, pp );
	var args = new System.Linq.Expressions.Expression[ps.Length];
	for ( int i = 0; i < ps.Length; i++ ) args[i] = i == 3 ? (System.Linq.Expressions.Expression)newCfg : ps[i];
	var wrapper = System.Linq.Expressions.Expression.Lambda( dt, System.Linq.Expressions.Expression.Invoke( System.Linq.Expressions.Expression.Constant( orig ), args ), ps ).Compile();
	prop.SetValue( pub, wrapper );
	return "ok";
}

if ( !Publicar )
{
	string prep;
	try { prep = PrepararEnvio(); } catch ( Exception e ) { prep = "error: " + e.Message; }
	return r + "envoltorio del envío (ítem requerido/descripción): " + prep + "\nPRUEBA EN SECO: no se subió nada.";
}
if ( faltan.Count > 0 ) return r + "ERROR: no se publicó, faltan archivos.";

pub.SetWorkshopItem( itemId );
if ( hayMiniatura ) await pub.SetThumbnail( System.IO.File.ReadAllBytes( thumbPath ) );
await pub.PrePublish();
pub.SetChangeDetails( $"Update {DateTime.UtcNow:yyyy-MM-dd}", Cambios );
pub.SetWorkshopVisibility( Enum.Parse<Sandbox.Storage.Visibility>( Visibilidad ) );
string prep2;
try { prep2 = PrepararEnvio(); } catch ( Exception e ) { prep2 = "error: " + e.Message; }
await pub.Publish();
ulong publicado = 0;
try { publicado = (ulong)typeof( Editor.ProjectPublisher ).GetProperty( "WorkshopTargetItemId", BF ).GetValue( pub ); } catch { }
if ( publicado == 0 ) publicado = SavedId();
return r + "envoltorio: " + prep2 + ( hookLog.Count > 0 ? " (" + string.Join( "; ", hookLog ) + ")" : "" ) + "\nPUBLICADO WorkshopId=" + publicado;
