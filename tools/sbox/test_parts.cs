// Tuneo 05: piezas visuales (run_csharp, en Play). Antes: python -I tools/make_test_parts.py mw 911turbo y ... buggy.
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_parts.cs"}'
// Aparece el 911 de prueba, el BMW y el buggy con piezas; cambia piezas con GameManager.ChangeProperty (el camino del menú
// de C de Sandbox) y devuelve lo que se ve: piezas puestas, objetos locales, marcadores, escapes, flares, ruedas, aerodinámica.
// MODE = "data" (pruebas) o "shot:<auto>:<Body>,<Spoiler>,<Hood>,<Roof>:<vista>" (deja la cámara de prueba mirando ese auto).
var MODE = "data";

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
void Set( object o, string name, object v )
{
	var t = o.GetType();
	var p = t.GetProperty( name, BF );
	if ( p != null && p.CanWrite ) { p.SetValue( o, v ); return; }
	var f = t.GetField( name, BF );
	if ( f != null ) { f.SetValue( o, v ); return; }
	var bf = t.GetField( "<" + name + ">k__BackingField", BF );
	if ( bf != null ) bf.SetValue( o, v );
}
Component Comp( GameObject go, string type ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == type );
var gmType = TypeLibrary.GetTypes().First( t => t.Name == "GameManager" ).TargetType;
var changeProperty = gmType.GetMethod( "ChangeProperty", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic );
void Change( Component c, string prop, object value ) => changeProperty.Invoke( null, new object[] { c, prop, value } );
string F3( Vector3 v ) => $"({v.x:0.##},{v.y:0.##},{v.z:0.##})";

GameObject Find( string name ) => scene.GetAllObjects( true ).FirstOrDefault( g => g.IsValid() && g.Name == name );

async Task<GameObject> Spawn( string prefab, string name, Vector3 pos )
{
	var car = GameObject.GetPrefab( prefab ).Clone( new Transform( pos, Rotation.Identity ) );
	car.Name = name;
	car.NetworkSpawn();
	var sc = Comp( car, "MWSandboxCar" );
	if ( sc != null ) sc.Enabled = false;
	await Task.Delay( 400 );
	return car;
}

string Markers( Component model, string filter )
{
	var list = (System.Collections.IList)Get( model, "Markers" );
	var outl = new System.Collections.Generic.List<string>();
	foreach ( var m in list )
	{
		var n = (string)Get( m, "Name" );
		if ( !n.Contains( filter ) ) continue;
		var mx = (float[])Get( m, "Matrix" );
		outl.Add( $"{n}({mx[12]:0.###},{mx[13]:0.###},{mx[14]:0.###})" );
	}
	return list.Count + " [" + string.Join( " ", outl ) + "]";
}

string Local( Component model )
{
	var body = (GameObject)Get( model, "BodyPivot" );
	if ( body == null ) return "-";
	var outl = new System.Collections.Generic.List<string>();
	void Walk( GameObject g, int depth )
	{
		foreach ( var c in g.Children )
		{
			if ( depth == 0 || c.Name.StartsWith( "Kit" ) || c.Name == "Wing" || c.Name == "AtMarker" || c.Name.StartsWith( "Part_" ) )
				outl.Add( c.Name + ( c.Enabled ? "" : "(off)" ) + ( c.Name == "AtMarker" ? F3( c.LocalPosition ) : "" ) );
			if ( depth < 2 ) Walk( c, depth + 1 );
		}
	}
	Walk( body, 0 );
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
	string s = parts != null ? $"piezas[{Get( parts, "Summary" )}] props B{Get( parts, "Body" )} S{Get( parts, "Spoiler" )} H{Get( parts, "Hood" )} R{Get( parts, "Roof" )} W{Get( parts, "Wheels" )} aero {Get( parts, "HasAeroParts" )}" : "sin MWCarParts";
	s += tun != null ? $" tuning.HasAero {Get( tun, "HasAeroParts" )} aeroDisp {Get( tun, "AerodynamicsAvailable" )}" : "";
	s += $"\n    escapes {Get( fx, "PipeCount" )} flares {Get( lights, "FlareCount" )} marcadores {Markers( model, "EXHAUST" )} v{Get( model, "MarkersVersion" )}";
	s += $"\n    ruedas y: {wp[0].y:0.###} {wp[1].y:0.###} {wp[2].y:0.###} {wp[3].y:0.###}";
	s += $"\n    local: {Local( model )}";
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
int errs0 = 0;

var p911 = await Spawn( "entity/nfsmw_911turbo.prefab", "MWTest_911", A + new Vector3( 0, 0, 40 ) );
var bmw = await Spawn( "entity/nfsmw_bmw_m3_gtr.prefab", "MWTest_bmw", A + new Vector3( 0, 500, 40 ) );
var bug = await Spawn( "test/mwtest_prefab_buggy_parts.prefab", "MWTest_buggy", A + new Vector3( 0, -500, 40 ) );
await Task.Delay( 600 );

if ( MODE.StartsWith( "shot:" ) )
{
	var a = MODE.Split( ':' );
	var car = a[1] == "911" ? p911 : a[1] == "bmw" ? bmw : bug;
	var v = a[2].Split( ',' ).Select( int.Parse ).ToArray();
	var pc = Comp( car, "MWCarParts" );
	if ( pc != null ) { Change( pc, "Body", v[0] ); Change( pc, "Spoiler", v[1] ); Change( pc, "Hood", v[2] ); Change( pc, "Roof", v[3] ); }
	await Task.Delay( 500 );
	// cámara propia: camera_screenshot '{"camera":"MWTest_cam"}' la captura por nombre (la del jugador sigue siendo la principal)
	var c = car.WorldPosition;
	var view = a[3];
	Vector3 eye = view == "rear" ? new Vector3( -230, 110, 90 ) : view == "front" ? new Vector3( 230, 110, 100 ) : view == "top" ? new Vector3( -120, 1, 260 ) : new Vector3( 10, 260, 50 );
	var camGo = new GameObject( true, "MWTest_cam" );
	var cc = camGo.Components.Create<CameraComponent>();
	cc.FieldOfView = 55f;
	cc.IsMainCamera = false;
	camGo.WorldPosition = c + eye;
	camGo.WorldRotation = Rotation.LookAt( c + new Vector3( 0, 0, 15 ) - camGo.WorldPosition, Vector3.Up );
	await Task.Delay( 300 );
	return "CAMID=" + camGo.Id + " cámara lista: " + State( car );
}

R.Add( "BMW (sin piezas): " + State( bmw ) );
R.Add( "911 de serie: " + State( p911 ) );
R.Add( "buggy de serie: " + State( bug ) );

var pc911 = Comp( p911, "MWCarParts" );
foreach ( var step in new (string, int)[] { ("Body", 2), ("Hood", 2), ("Spoiler", 2), ("Roof", 1), ("Body", 4), ("Spoiler", 1), ("Body", 9), ("Wheels", 5), ("Spoiler", 0), ("Body", 0) } )
{
	Change( pc911, step.Item1, step.Item2 );
	await Task.Delay( 250 );
	R.Add( $"911 {step.Item1}={step.Item2}: " + State( p911 ) );
}

var pcb = Comp( bug, "MWCarParts" );
foreach ( var step in new (string, int)[] { ("Body", 1), ("Spoiler", 1), ("Body", 0), ("Spoiler", 0) } )
{
	Change( pcb, step.Item1, step.Item2 );
	await Task.Delay( 250 );
	R.Add( $"buggy {step.Item1}={step.Item2}: " + State( bug ) );
}

// copia del 911 editado (lo que hace el duplicador / quien entra después con el snapshot): mismas piezas
Change( pc911, "Body", 3 ); Change( pc911, "Hood", 1 );
await Task.Delay( 250 );
var copy = p911.Clone( new Transform( A + new Vector3( 600, 0, 40 ), Rotation.Identity ) );
copy.Name = "MWTest_911copy";
copy.NetworkSpawn();
await Task.Delay( 600 );
R.Add( "copia del 911 (Body 3, Hood 1): " + State( copy ) );
return string.Join( "\n", R );
