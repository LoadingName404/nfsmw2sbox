// Tarea 19: posición de los frenos respecto de la llanta (run_csharp, en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_brakes.cs"}'
// Aparece el BMW, lee WheelFL/FR/RL/RR (Tire y Brake: posición local y escala) de serie y con cada llanta de la ranura Wheels
// (GameManager.ChangeProperty, el camino del menú de C). Y negativa = hacia la derecha del auto; el freno tiene que quedar
// metido (hacia el centro del auto) respecto del origen de la llanta, igual en los dos lados.
var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
object Get( object o, string name )
{
	if ( o == null ) return null;
	var t = o.GetType();
	var p = t.GetProperty( name, BF );
	if ( p != null ) return p.GetValue( o );
	var f = t.GetField( name, BF );
	return f?.GetValue( o );
}
Component Comp( GameObject go, string type ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == type );
var gmType = TypeLibrary.GetTypes().First( t => t.Name == "GameManager" ).TargetType;
var changeProperty = gmType.GetMethod( "ChangeProperty", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic );

var car = GameObject.GetPrefab( "entity/nfsmw_bmwm3gtr.prefab" ).Clone( new Transform( new Vector3( 0f, 60000f, 0f ), Rotation.Identity ) );
car.NetworkSpawn();
var sc = Comp( car, "MWSandboxCar" );
if ( sc != null ) sc.Enabled = false;
await Task.Delay( 800 );

var model = Comp( car, "MWCarModel" );
if ( model == null ) return "sin MWCarModel: " + string.Join( ",", car.Components.GetAll().Select( c => c.GetType().Name ) );
var parts = Get( model, "Parts" );
if ( parts == null ) return "Parts null";
var slots = (System.Collections.IList)Get( parts, "Slots" );
int wi = -1;
for ( int i = 0; i < slots.Count; i++ ) if ( (string)Get( slots[i], "Name" ) == "Wheels" ) wi = i;
if ( wi < 0 ) return "sin ranura Wheels";
var opts = (System.Collections.IList)Get( slots[wi], "Parts" );

string Dump()
{
	var sb = new System.Text.StringBuilder();
	var root = (GameObject)Get( model, "_root" );
	foreach ( var n in new string[] { "WheelFL", "WheelFR", "WheelRL", "WheelRR" } )
	{
		var w = root.Children.First( c => c.Name == n );
		var t = w.Children.First( c => c.Name == "Tire" );
		var b = w.Children.First( c => c.Name == "Brake" );
		sb.Append( $"  {n}: tire y={t.LocalPosition.y:0.00} sy={t.LocalScale.y:0.00} | brake y={b.LocalPosition.y:0.000}\n" );
	}
	return sb.ToString();
}

var res = new System.Text.StringBuilder();
res.Append( "serie\n" + Dump() );
int[] pick = new int[] { 1, opts.Count / 2, opts.Count - 1 };
foreach ( var k in pick )
{
	if ( k < 1 || k >= opts.Count ) continue;
	changeProperty.Invoke( null, new object[] { Comp( car, "MWCarParts" ), "Wheels", k } );
	await Task.Delay( 400 );
	res.Append( $"llanta {k} ({Get( opts[k], "Name" )}) marker={string.Join( ",", (float[])Get( opts[k], "BrakeMarkerY" ) )}\n" + Dump() );
}
car.Destroy();
return res.ToString();
