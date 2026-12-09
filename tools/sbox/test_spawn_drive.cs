// Prueba de humo (2026-12-08, crash de Breen 1.0.12): aparece el BMW frente al jugador, lo deja 8 s quieto
// (ApplyParked/PlaceWheels), sienta al jugador y lo maneja 40 s con gas a fondo. Lo corre tools/sbox/smoke_test.py.
var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
string log = "";
GameObject pc = null;
foreach ( var go in scene.GetAllObjects( true ) )
	foreach ( var c in go.Components.GetAll() )
		if ( c.GetType().Name == "PlayerController" ) pc = go;
var origin = pc != null ? pc.WorldPosition + pc.WorldRotation.Forward * 300f + Vector3.Up * 40f : new Vector3( 0, 0, 100 );
var car = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" ).Clone( new Transform( origin, Rotation.Identity ) );
car.NetworkSpawn();
log += "aparecido (jugador " + (pc != null) + "); ";
await Task.Delay( 8000 );
log += "8 s quieto OK; ";
// sentar al jugador y manejar
object chair = null;
foreach ( var c in car.Components.GetAll( FindMode.EverythingInSelfAndDescendants ) )
	if ( c.GetType().Name.Contains( "Chair" ) ) chair = c;
object player = null;
if ( pc != null ) foreach ( var c in pc.Components.GetAll() ) if ( c.GetType().Name == "PlayerController" ) player = c;
if ( chair != null && player != null )
{
	var sit = chair.GetType().GetMethods( BF ).FirstOrDefault( m => m.Name == "Sit" && m.GetParameters().Length == 1 );
	sit?.Invoke( chair, new[] { player } );
	log += "sentado; ";
}
else log += "sin silla/jugador " + (chair != null) + "/" + (player != null) + "; ";
object veh = null;
foreach ( var c in car.Components.GetAll( FindMode.EverythingInSelfAndDescendants ) )
	if ( c.GetType().Name == "MWVehicle" ) veh = c;
foreach ( var c in car.Components.GetAll( FindMode.EverythingInSelfAndDescendants ) )
	if ( c.GetType().Name == "MWSandboxCar" ) c.Enabled = false;
var ctlT = TypeLibrary.GetType( "MWInputControls" );
var ctl = ctlT.Create<object>();
void SetM( object o, string n, object v ) { var t = o.GetType(); var p = t.GetProperty( n, BF ); if ( p != null ) p.SetValue( o, v ); else t.GetField( n, BF )?.SetValue( o, v ); }
SetM( ctl, "Gas", 1f );
SetM( ctl, "Steering", 0.3f );
SetM( veh, "OverrideControls", ctl );
var ctx = veh.GetType().GetProperty( "Context", BF )?.GetValue( veh ) ?? veh.GetType().GetField( "Context", BF )?.GetValue( veh );
if ( ctx != null ) SetM( ctx, "AutomaticShift", true );
var p0 = car.WorldPosition;
for ( int k = 0; k < 8; k++ ) { await Task.Delay( 5000 ); log += "t" + (k+1)*5 + " pos " + car.WorldPosition + " vel " + (car.Components.Get<Rigidbody>()?.Velocity.Length ?? -1) + "; "; }
log += "recorrido " + (car.WorldPosition - p0).Length;
return log;
