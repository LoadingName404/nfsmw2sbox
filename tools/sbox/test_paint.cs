// Tarea 17: calibración de la pintura (run_csharp, en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_paint.cs"}'
// Lee la lista de autos de %TEMP%/mw_paint_spec.txt (una línea, separada por ';'); cada entrada, un BMW de la base en fila (eje Y):
//   T:<tipo>          el tipo real de MWCarPaint (Gloss, Metallic, Pearl, Chrome, Matte) con el color de la prueba
//   M:<metal>:<esc>   g_flMetalness y g_flRoughnessScaleFactor puestos a mano en el material (sin pasar por MWCarPaint)
// Color de la prueba: opcional "color=r,g,b" (0..255) como primera entrada (por defecto rojo 180,20,30). Vinilo en None.
// Deja una cámara que mira la fila: camera_screenshot '{"camera":"<CAMID>","includeUi":false}'.
// Vista: "view=front|side|top|close" (por defecto front); 'close' = cámara en el primer auto.
var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
var specFile = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "mw_paint_spec.txt" );
var spec = System.IO.File.Exists( specFile ) ? System.IO.File.ReadAllText( specFile ).Trim() : "T:Gloss;T:Metallic;T:Pearl;T:Chrome;T:Matte";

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

var entries = spec.Split( ';' ).Select( s => s.Trim() ).Where( s => s.Length > 0 ).ToList();
var rgb = new[] { 180f, 20f, 30f };
string view = "front";
foreach ( var e in entries.ToList() )
{
	if ( e.StartsWith( "color=" ) ) { rgb = e.Substring( 6 ).Split( ',' ).Select( float.Parse ).ToArray(); entries.Remove( e ); }
	else if ( e.StartsWith( "view=" ) ) { view = e.Substring( 5 ); entries.Remove( e ); }
}
var color = new Color( rgb[0] / 255f, rgb[1] / 255f, rgb[2] / 255f, 1f );

const float SPACING = 120f;
var cars = new System.Collections.Generic.List<GameObject>();
for ( int i = 0; i < entries.Count; i++ )
{
	var pos = A + new Vector3( 0, ( i - ( entries.Count - 1 ) / 2f ) * SPACING, 40 );
	var car = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" ).Clone( new Transform( pos, Rotation.Identity ) );
	car.Name = "MWTest_car" + i;
	car.NetworkSpawn();
	var sc = Comp( car, "MWSandboxCar" );
	if ( sc != null ) sc.Enabled = false;
	cars.Add( car );
}
await Task.Delay( 1500 );

var R = new System.Collections.Generic.List<string>();
for ( int i = 0; i < entries.Count; i++ )
{
	var car = cars[i];
	var vin = Comp( car, "MWCarVinyl" );
	var paint = Comp( car, "MWCarPaint" );
	if ( vin != null ) Change( vin, "VinylGroup", Enum( "MWVinylGroup", "None" ) );
	var e = entries[i];
	if ( e.StartsWith( "T:" ) )
	{
		Change( paint, "PaintColor", color );
		Change( paint, "PaintType", Enum( "MWPaintType", e.Substring( 2 ) ) );
	}
	else Change( paint, "PaintColor", color );
}
await Task.Delay( 800 );
for ( int i = 0; i < entries.Count; i++ )
{
	var e = entries[i];
	var car = cars[i];
	var paint = Comp( car, "MWCarPaint" );
	var mat = (Material)Get( Comp( car, "MWCarModel" ), "PaintMaterial" );
	if ( e.StartsWith( "M:" ) && mat != null )
	{
		var a = e.Split( ':' );
		paint.Enabled = false;
		mat.Set( "g_flMetalness", float.Parse( a[1] ) );
		mat.Set( "g_flRoughnessScaleFactor", float.Parse( a[2] ) );
	}
	R.Add( $"{i}: {e}  matOk={mat != null}  tipo={Get( paint, "PaintType" )} color={Get( paint, "PaintColor" )}" );
}
await Task.Delay( 500 );

var mid = A + new Vector3( 0, 0, 15 );
var camGo = new GameObject( true, "MWTest_cam" );
var cc = camGo.Components.Create<CameraComponent>();
cc.IsMainCamera = false;
float width = entries.Count * SPACING;
Vector3 eye;
Vector3 look = mid;
if ( view == "side" ) { eye = mid + new Vector3( 0, 0, 0 ) + new Vector3( 10, -( width / 2f + 330f ), 40 ); cc.FieldOfView = 50f; }
else if ( view == "top" ) { eye = mid + new Vector3( -100, 0, 700 ); cc.FieldOfView = 45f; }
else if ( view == "close" ) { eye = cars[0].WorldPosition + new Vector3( 120, 140, 60 ); look = cars[0].WorldPosition + new Vector3( 20, 0, 25 ); cc.FieldOfView = 55f; }
else { eye = mid + new Vector3( 300f + width * 0.75f, 0, 70 ); cc.FieldOfView = 45f; }
camGo.WorldPosition = eye;
camGo.WorldRotation = Rotation.LookAt( look - eye, Vector3.Up );
await Task.Delay( 300 );
R.Add( "CAMID=" + camGo.Id );
return string.Join( "\n", R );
