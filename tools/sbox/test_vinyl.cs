// Tuneo 07: vinilos (run_csharp, en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_vinyl.cs"}'
// Aparece el BMW de la base (con el vinilo de la historia), cambia vinilo y colores con GameManager.ChangeProperty (el camino
// del menú de C de Sandbox) y deja una cámara de prueba mirándolo: camera_screenshot '{"camera":"<CAMID>","includeUi":false}'.
// MODE = "data" (pruebas y tiempos) o "shot:<grupo>:<número>:<vista>[:r,g,b]" (grupo None/Flame/...; vista side/front/rear/top/far;
// r,g,b = color de la pintura 0..255).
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
object Enum( string type, string name ) => System.Enum.Parse( TypeLibrary.GetType( type ).TargetType, name );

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
var vin = Comp( car, "MWCarVinyl" );
var paint = Comp( car, "MWCarPaint" );
if ( vin == null ) return "el BMW no tiene MWCarVinyl";

string State()
{
	var counts = (int[])Get( vin, "GroupCounts" );
	var tex = (Texture)Get( vin, "Output" );
	var model = Comp( car, "MWCarModel" );
	var mat = (Material)Get( model, "PaintMaterial" );
	return $"{Get( vin, "VinylGroup" )} {Get( vin, "VinylNumber" )} '{Get( vin, "Summary" )}' tex={( tex == null ? "-" : tex.Width + "x" + tex.Height + " mips " + tex.Mips )} "
		+ $"colorEnTextura={Get( paint, "ColorInTexture" )} grupos=[{( counts == null ? "" : string.Join( ",", counts ) )}] "
		+ $"c1={Get( vin, "VinylColor1" )} pintura={Get( paint, "PaintColor" )} matTex={mat?.GetTexture( "g_tColor" )?.Width}";
}

async Task<int> WaitDone( string want )
{
	int frames = 0;
	var t0 = RealTime.Now;
	while ( RealTime.Now - t0 < 5f )
	{
		await Task.Delay( 16 );
		frames++;
		if ( (bool)Get( vin, "_working" ) == false && (string)Get( vin, "Summary" ) == want ) break;
	}
	return frames;
}

if ( MODE.StartsWith( "shot:" ) )
{
	var a = MODE.Split( ':' );
	await Task.Delay( 500 );
	if ( a.Length > 4 )
	{
		var rgb = a[4].Split( ',' ).Select( float.Parse ).ToArray();
		Change( paint, "PaintColor", new Color( rgb[0] / 255f, rgb[1] / 255f, rgb[2] / 255f, 1f ) );
	}
	Change( vin, "VinylGroup", Enum( "MWVinylGroup", a[1] ) );
	Change( vin, "VinylNumber", int.Parse( a[2] ) );
	await Task.Delay( 600 );
	var c = car.WorldPosition;
	var view = a[3];
	Vector3 eye = view == "rear" ? new Vector3( -230, 110, 90 ) : view == "front" ? new Vector3( 230, 110, 100 ) : view == "top" ? new Vector3( -120, 1, 300 ) : view == "far" ? new Vector3( 300, 1500, 300 ) : new Vector3( 10, 260, 50 );
	var camGo = new GameObject( true, "MWTest_cam" );
	var cc = camGo.Components.Create<CameraComponent>();
	cc.FieldOfView = view == "far" ? 12f : 55f;
	cc.IsMainCamera = false;
	camGo.WorldPosition = c + eye;
	camGo.WorldRotation = Rotation.LookAt( c + new Vector3( 0, 0, 15 ) - camGo.WorldPosition, Vector3.Up );
	await Task.Delay( 300 );
	return "CAMID=" + camGo.Id + " " + State();
}

var R = new System.Collections.Generic.List<string>();
int f0 = await WaitDone( "PSRTEST" );
R.Add( $"al aparecer ({f0} cuadros): " + State() );
foreach ( var step in new (string, int)[] { ("Flame", 1), ("Flame", 99), ("Tribal", 3), ("NationalFlag", 5), ("Special", 2), ("Contest", 1), ("None", 1), ("Special", 1) } )
{
	Change( vin, "VinylGroup", Enum( "MWVinylGroup", step.Item1 ) );
	Change( vin, "VinylNumber", step.Item2 );
	await Task.Delay( 50 );
	var t0 = RealTime.Now;
	string want = step.Item1 == "None" ? "" : null;
	int frames = 0;
	while ( RealTime.Now - t0 < 5f ) { await Task.Delay( 16 ); frames++; if ( (bool)Get( vin, "_working" ) == false ) break; }
	R.Add( $"{step.Item1} {step.Item2} ({frames} cuadros, {( RealTime.Now - t0 ) * 1000f:0} ms): " + State() );
}
Change( vin, "VinylColor1", new Color( 1f, 0.5f, 0f, 1f ) );
await Task.Delay( 300 );
R.Add( "color 1 naranja: " + State() );
Change( paint, "PaintColor", new Color( 0.1f, 0.1f, 0.6f, 1f ) );
await Task.Delay( 300 );
R.Add( "pintura azul: " + State() );

// copia (lo que hace el duplicador / guardar partida): mismas propiedades
var copy = car.Clone( new Transform( A + new Vector3( 0, 400, 40 ), Rotation.Identity ) );
copy.Name = "MWTest_copy";
copy.NetworkSpawn();
await Task.Delay( 800 );
var cv = Comp( copy, "MWCarVinyl" );
R.Add( $"copia: {Get( cv, "VinylGroup" )} {Get( cv, "VinylNumber" )} '{Get( cv, "Summary" )}' c1={Get( cv, "VinylColor1" )}" );
return string.Join( "\n", R );
