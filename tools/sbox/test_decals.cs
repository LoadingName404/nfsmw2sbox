// Tuneo 07: calcomanías (run_csharp, en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_decals.cs"}'
// Aparece el BMW de la base, pone calcomanías con GameManager.ChangeProperty (el camino del menú de C de Sandbox) y deja una
// cámara de prueba: camera_screenshot '{"camera":"<CAMID>","includeUi":false}'.
// MODE = "data" (pruebas) o "shot:<vista>" con vista left/right/front/rear (pone un juego fijo de calcomanías).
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
Component Comp( GameObject go, string type ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == type );
var gmType = TypeLibrary.GetTypes().First( t => t.Name == "GameManager" ).TargetType;
var changeProperty = gmType.GetMethod( "ChangeProperty", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic );
void Change( Component c, string prop, object value ) => changeProperty.Invoke( null, new object[] { c, prop, value } );

foreach ( var g in scene.GetAllObjects( true ).Where( g => g.IsValid() && g.Name.StartsWith( "MWTest_" ) ).ToList() ) g.Destroy();
await Task.Delay( 100 );
var floor = new GameObject( true, "MWTest_floor" );
floor.WorldPosition = A + new Vector3( 0, 0, -50 );
var fbc = floor.Components.Create<BoxCollider>();
fbc.Scale = new Vector3( 20000f, 20000f, 100f );
fbc.Static = true;
floor.Tags.Add( "world" );

var car = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" ).Clone( new Transform( A + new Vector3( 0, 0, 40 ), Rotation.Identity ) );
car.Name = "MWTest_bmw";
car.NetworkSpawn();
var sc = Comp( car, "MWSandboxCar" );
if ( sc != null ) sc.Enabled = false;
var dec = Comp( car, "MWCarDecals" );
if ( dec == null ) return "el BMW no tiene MWCarDecals";

string State()
{
	var model = Comp( car, "MWCarModel" );
	var pivot = (GameObject)Get( model, "BodyPivot" );
	var objs = pivot == null ? "" : string.Join( " ", pivot.Children.Where( c => c.Name.StartsWith( "Decal_" ) ).Select( c =>
	{
		var mr = c.Components.Get<ModelRenderer>();
		var mats = mr?.Model == null ? new System.Collections.Generic.List<Material>() : mr.Model.Materials.ToList();
		return c.Name + "[" + string.Join( ",", mats.Select( m => System.IO.Path.GetFileNameWithoutExtension( m?.Name ?? "?" ) ) ) + "]";
	} ) );
	return $"'{Get( dec, "Summary" )}' huecos={Get( dec, "SpotsShown" )} catálogo={Get( dec, "DecalCount" )} kit={Get( dec, "_builtKit" )} objs: {objs}";
}

async Task<string> Set( params (string, int)[] vals )
{
	foreach ( var v in vals ) Change( dec, v.Item1, v.Item2 );
	var t0 = RealTime.Now;
	int frames = 0;
	string want = null;
	while ( RealTime.Now - t0 < 5f )
	{
		await Task.Delay( 16 );
		frames++;
		if ( (string)Get( dec, "_builtKey" ) == (string)dec.GetType().GetMethod( "Key", BF ).Invoke( dec, null ) ) break;
	}
	return $"({frames} cuadros, {( RealTime.Now - t0 ) * 1000f:0} ms)";
}

if ( MODE.StartsWith( "shot:" ) )
{
	var view = MODE.Split( ':' )[1];
	await Task.Delay( 500 );
	await Set( ("FrontWindow", 1), ("RearWindow", 2), ("LeftDoor1", 3), ("LeftDoor2", 10), ("LeftDoor3", 21), ("LeftDoor4", 40), ("LeftDoor5", 61), ("LeftDoor6", 80),
		("RightDoor1", 4), ("RightDoor2", 11), ("RightDoor3", 22), ("RightDoor4", 41), ("RightDoor5", 62), ("RightDoor6", 81),
		("LeftQuarter", 5), ("RightQuarter", 6), ("RaceNumber", 47) );
	await Task.Delay( 300 );
	var c = car.WorldPosition;
	Vector3 eye = view == "right" ? new Vector3( 10, -260, 50 ) : view == "front" ? new Vector3( 260, 0, 130 ) : view == "rear" ? new Vector3( -260, 0, 120 ) : new Vector3( 10, 260, 50 );
	var camGo = new GameObject( true, "MWTest_cam" );
	var cc = camGo.Components.Create<CameraComponent>();
	cc.FieldOfView = 55f;
	cc.IsMainCamera = false;
	camGo.WorldPosition = c + eye;
	camGo.WorldRotation = Rotation.LookAt( c + new Vector3( 0, 0, 25 ) - camGo.WorldPosition, Vector3.Up );
	await Task.Delay( 300 );
	return "CAMID=" + camGo.Id + " " + State();
}

var R = new System.Collections.Generic.List<string>();
await Task.Delay( 500 );
R.Add( "al aparecer: " + State() );
R.Add( "puerta izq. 1 = 3 " + await Set( ("LeftDoor1", 3) ) + ": " + State() );
R.Add( "todo + número 47 " + await Set( ("FrontWindow", 1), ("RearWindow", 2), ("LeftDoor2", 10), ("LeftDoor3", 21), ("LeftDoor4", 40), ("LeftDoor5", 61), ("LeftDoor6", 80),
	("RightDoor1", 4), ("RightDoor2", 11), ("RightDoor3", 22), ("RightDoor4", 41), ("RightDoor5", 62), ("RightDoor6", 81),
	("LeftQuarter", 5), ("RightQuarter", 6), ("RaceNumber", 47) ) + ": " + State() );
R.Add( "fuera de rango (999, número 300) " + await Set( ("LeftDoor1", 999), ("RaceNumber", 300) ) + ": " + $"{Get( dec, "LeftDoor1" )} {Get( dec, "RaceNumber" )} " + State() );
R.Add( "número 7 " + await Set( ("RaceNumber", 7) ) + ": " + State() );
R.Add( "quitar puerta izq. 1 " + await Set( ("LeftDoor1", 0) ) + ": " + State() );

var copy = car.Clone( new Transform( A + new Vector3( 0, 400, 40 ), Rotation.Identity ) );
copy.Name = "MWTest_copy";
copy.NetworkSpawn();
await Task.Delay( 1000 );
var cd = Comp( copy, "MWCarDecals" );
R.Add( $"copia: '{Get( cd, "Summary" )}' huecos={Get( cd, "SpotsShown" )}" );
return string.Join( "\n", R );
