// Tuneo 06: piezas REALES de cada auto (run_csharp, en Play). Antes: python -I tools/make_test_parts.py copy <auto> (copia el auto
// de su proyecto a la base; "clean <auto>" lo borra después).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_parts_real.cs"}'
// Aparece cada auto de CARS (prefab entity/nfsmw_<auto>.prefab) separado del siguiente, recorre las piezas de cada ranura con
// GameManager.ChangeProperty (el camino del menú de C) y devuelve lo que se ve: piezas, objetos locales, marcadores, escapes,
// flares, ruedas y aerodinámica. Errores y avisos de la consola: leerlos aparte (read_console).
// MODE = "data" o "shot:<auto>:<Body>,<Spoiler>,<Hood>:<vista>" (deja la cámara MWTest_cam mirando ese auto; vistas: rear, front,
// top, side).
var MODE = "data";
var CARS = new string[] { "911turbo" };

var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
var A = new Vector3( 0f, 60000f, 0f );
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
object Get( object o, string name )
{
	var t = o.GetType();
	var p = t.GetProperty( name, BF );
	if ( p != null ) return p.GetValue( o );
	var f = t.GetField( name, BF );
	return f?.GetValue( o );
}
Component Comp( GameObject go, string type ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == type );
var gmType = TypeLibrary.GetTypes().First( t => t.Name == "GameManager" ).TargetType;
var changeProperty = gmType.GetMethod( "ChangeProperty", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic );
void Change( Component c, string prop, object value ) => changeProperty.Invoke( null, new object[] { c, prop, value } );

async Task<GameObject> Spawn( string prefab, string name, Vector3 pos )
{
	var car = GameObject.GetPrefab( prefab ).Clone( new Transform( pos, Rotation.Identity ) );
	car.Name = name;
	car.NetworkSpawn();
	var sc = Comp( car, "MWSandboxCar" );
	if ( sc != null ) sc.Enabled = false;
	await Task.Delay( 500 );
	return car;
}

string Count( Component model, string filter )
{
	var list = (System.Collections.IList)Get( model, "Markers" );
	int n = 0;
	foreach ( var m in list ) if ( ( (string)Get( m, "Name" ) ).Contains( filter ) ) n++;
	return $"{n}/{list.Count}";
}

string Local( Component model )
{
	var body = (GameObject)Get( model, "BodyPivot" );
	if ( body == null ) return "-";
	var outl = new System.Collections.Generic.List<string>();
	foreach ( var c in body.Children )
		if ( c.Name.StartsWith( "Part_" ) ) outl.Add( c.Name + ( c.Enabled ? "" : "(off)" ) + "/" + c.Children.Count() );
	return string.Join( " ", outl );
}

string State( GameObject car )
{
	var model = Comp( car, "MWCarModel" );
	var parts = Comp( car, "MWCarParts" );
	var tun = Comp( car, "MWCarTuning" );
	var fx = Comp( car, "MWExhaustFx" );
	var lights = Comp( car, "MWCarLights" );
	var wp = (Vector3[])Get( model, "_wheelPos" );
	string s = parts != null ? $"[{Get( parts, "Summary" )}] aero {Get( parts, "HasAeroParts" )}" : "sin MWCarParts";
	s += tun != null ? $" tuning.aero {Get( tun, "HasAeroParts" )}" : "";
	var tires = Get( model, "_tires" ) as System.Collections.IList;
	if ( tires != null && tires.Count > 0 )
	{
		var t0 = tires[0] as ModelRenderer; var t1 = tires[1] as ModelRenderer; var t2 = tires[2] as ModelRenderer;
		string D( ModelRenderer t ) => t == null || t.Model == null ? "-" : $"{t.Model.Name}[{t.GameObject.LocalScale.x:0.##},{t.GameObject.LocalScale.y:0.##}]";
		s += $" llantas FL={D( t0 )} FR={D( t1 )} RL={D( t2 )}";
	}
	s += $" | escapes {Get( fx, "PipeCount" )} flares {Get( lights, "FlareCount" )} marc.escape {Count( model, "EXHAUST" )} | ruedas y {wp[0].y:0.###} {wp[2].y:0.###} | {Local( model )}";
	return s;
}

foreach ( var go in scene.GetAllObjects( true ).ToList() ) if ( go.IsValid() && go.Name.StartsWith( "MWTest" ) ) go.Destroy();
await Task.Delay( 100 );
var floor = new GameObject( true, "MWTest_floor" );
floor.WorldPosition = A + new Vector3( 0, 0, -50 );
var fbc = floor.Components.Create<BoxCollider>();
fbc.Scale = new Vector3( 20000f, 20000f, 100f );
fbc.Static = true;
floor.Tags.Add( "world" );

var R = new System.Collections.Generic.List<string>();
var cars = new System.Collections.Generic.Dictionary<string, GameObject>();
for ( int i = 0; i < CARS.Length; i++ )
	cars[CARS[i]] = await Spawn( $"entity/nfsmw_{CARS[i]}.prefab", "MWTest_" + CARS[i], A + new Vector3( 0, 500 * i, 40 ) );
await Task.Delay( 600 );

if ( MODE.StartsWith( "shot:" ) )
{
	var a = MODE.Split( ':' );
	var car = cars[a[1]];
	var v = a[2].Split( ',' ).Select( int.Parse ).ToArray();
	var pc = Comp( car, "MWCarParts" );
	if ( pc != null )
	{
		Change( pc, "Body", v[0] ); Change( pc, "Spoiler", v[1] ); Change( pc, "Hood", v[2] );
		if ( v.Length > 3 ) Change( pc, "Roof", v[3] );
		if ( v.Length > 4 ) Change( pc, "Wheels", v[4] );
	}
	await Task.Delay( 500 );
	if ( a[3] == "wheelLrot" ) { car.WorldRotation = Rotation.FromYaw( 180f ); await Task.Delay( 600 ); } // gira el auto: el lado izquierdo queda del lado iluminado
	var c = car.WorldPosition;
	var view = a[3];
	Vector3 look = new Vector3( 0, 0, 15 );
	if ( view == "wheelL" ) look = new Vector3( 52, 30, 14 );
	if ( view == "wheelR" ) look = new Vector3( 52, -30, 14 );
	if ( view == "wheelLrot" ) look = new Vector3( -52, -30, 14 );
	Vector3 eye = view == "wheelL" ? new Vector3( 52, 130, 18 ) : view == "wheelR" ? new Vector3( 52, -130, 18 ) : view == "wheelLrot" ? new Vector3( -52, -130, 18 ) : view == "rear" ? new Vector3( -230, 110, 90 ) : view == "front" ? new Vector3( 230, 110, 100 ) : view == "top" ? new Vector3( -90, 1, 280 ) : new Vector3( 10, 260, 50 );
	var camGo = new GameObject( true, "MWTest_cam" );
	var cc = camGo.Components.Create<CameraComponent>();
	cc.FieldOfView = 55f;
	cc.IsMainCamera = false;
	camGo.WorldPosition = c + eye;
	camGo.WorldRotation = Rotation.LookAt( c + look - camGo.WorldPosition, Vector3.Up );
	await Task.Delay( 300 );
	return "CAMID=" + cc.Id + " cámara lista: " + State( car );
}

foreach ( var name in CARS )
{
	var car = cars[name];
	var model = Comp( car, "MWCarModel" );
	var pc = Comp( car, "MWCarParts" );
	var data = Get( model, "Parts" );
	if ( data == null || pc == null ) { R.Add( $"{name}: sin piezas (Parts={data != null}, MWCarParts={pc != null})" ); continue; }
	var slots = (System.Collections.IList)Get( data, "Slots" );
	var desc = new System.Collections.Generic.List<string>();
	foreach ( var s in slots ) desc.Add( $"{Get( s, "Name" )} {( (System.Collections.IList)Get( s, "Parts" ) ).Count} (serie {Get( s, "Stock" )})" );
	R.Add( $"== {name}: " + string.Join( ", ", desc ) );
	R.Add( "  de serie: " + State( car ) );
	foreach ( var s in slots )
	{
		string sname = (string)Get( s, "Name" );
		int n = ( (System.Collections.IList)Get( s, "Parts" ) ).Count;
		int step = sname == "Body" ? 1 : ( sname == "Hood" ? 5 : 8 ); // capós 0, 5, 10...; alerones, techos y llantas de 8 en 8 (y el último)
		var seen = new System.Collections.Generic.List<int>();
		for ( int k = 0; k < n; k += step ) seen.Add( k );
		if ( !seen.Contains( n - 1 ) ) seen.Add( n - 1 );
		foreach ( int k in seen )
		{
			Change( pc, sname, k );
			await Task.Delay( 250 );
			R.Add( $"  {sname}={k}: " + State( car ) );
		}
		Change( pc, sname, (int)Get( s, "Stock" ) );
		await Task.Delay( 200 );
	}
	R.Add( "  vuelta a serie: " + State( car ) );
}
return string.Join( "\n", R );
