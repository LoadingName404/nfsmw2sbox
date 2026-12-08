// Tuneo 04: el camino del menú de C (GameManager.ChangeProperty de Sandbox: pone el valor en el host y hace
// GameObject.Network.Refresh()) con el auto andando, niveles intermedios y ajustes finos (run_csharp, en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_tuning_props.cs"}'
// Las pruebas del 911 usan el BMW con las estadísticas del 911 (ver test_tuning.cs).

var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
const float M = 39.3701f;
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

foreach ( var go in scene.GetAllObjects( true ).ToList() ) if ( go.IsValid() && go.Name.StartsWith( "MWTest" ) ) go.Destroy();
await Task.Delay( 100 );
var floor = new GameObject( true, "MWTest_floor" );
floor.WorldPosition = A + new Vector3( 80000f, 0, -50 );
var fbc = floor.Components.Create<BoxCollider>();
fbc.Scale = new Vector3( 200000f, 8000f, 100f );
fbc.Static = true;
floor.Tags.Add( "world" );

async Task<GameObject> SpawnCar( Vector3 pos, bool as911 )
{
	var car = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" ).Clone( new Transform( pos, Rotation.Identity ) );
	car.Name = "MWTest_car";
	if ( as911 )
	{
		var def = Comp( car, "MWCarDefinition" );
		Set( def, "Handling", null );
		Set( def, "BaseCar", "911turbo" );
	}
	car.NetworkSpawn();
	var sc = Comp( car, "MWSandboxCar" );
	if ( sc != null ) sc.Enabled = false;
	await Task.Delay( 300 );
	var v = Comp( car, "MWVehicle" );
	Set( v, "OverrideControls", Activator.CreateInstance( TypeLibrary.GetType( "MWInputControls" ).TargetType ) );
	Set( v, "ReadLocalInput", false );
	Set( Get( v, "Context" ), "AutomaticShift", true );
	return car;
}

var R = new System.Collections.Generic.Dictionary<string, object>();
string F( object o ) => o is float[] a ? string.Join( ",", a.Select( x => x.ToString( "0.###" ) ) ) : o?.ToString();
float SimTime( Component v ) => (float)Get( Get( v, "Context" ), "SimTime" );
float Kmh( Component v ) => (float)Get( Get( v, "Context" ), "Speed" ) * 3.6f;
async Task WaitSim( Component v, float secs ) { float t0 = SimTime( v ); while ( SimTime( v ) - t0 < secs ) await Task.Delay( 16 ); }

// 1) BMW andando: ChangeProperty del nitro a mitad de la aceleración (¿tirón?), ajuste de dirección no disponible
{
	var car = await SpawnCar( A + new Vector3( -15000f, 0, 40 ), false );
	var v = Comp( car, "MWVehicle" );
	var tun = Comp( car, "MWCarTuning" );
	var ctl = Get( v, "OverrideControls" );
	Set( ctl, "Gas", 1f );
	await WaitSim( v, 3f );
	var samples = new System.Collections.Generic.List<string>();
	float lastKmh = Kmh( v ), maxJump = 0f;
	for ( int i = 0; i < 90; i++ )
	{
		if ( i == 30 ) { Change( tun, "NosLevel", 1 ); Change( tun, "SteeringTuning", 0.5f ); }
		if ( i == 60 ) Change( tun, "NosTuning", 1f );
		await Task.Delay( 16 );
		float k = Kmh( v );
		maxJump = MathF.Max( maxJump, MathF.Abs( k - lastKmh ) );
		lastKmh = k;
		if ( i % 10 == 0 ) samples.Add( $"{i}: {k:0.0} km/h err={(float)Get( v, "PoseError" ):0.00}in" );
	}
	var nos = Get( Get( v, "Spec" ), "Nos" );
	var tunings = Get( Get( v, "Context" ), "Tunings" );
	R["bmw_change_nos1"] = new System.Collections.Generic.Dictionary<string, object>
	{
		["NosLevel"] = Get( tun, "NosLevel" ),
		["nos_capacidad (2,5→5 a 1/3: 3,333)"] = Get( nos, "NosCapacity" ),
		["nos_boost (0,75→1 a 1/3: 0,8333)"] = Get( nos, "TorqueBoost" ),
		["SteeringTuning (sin suspensión: vuelve a 0)"] = Get( tun, "SteeringTuning" ),
		["NosTuning"] = Get( tun, "NosTuning" ),
		["tunings_fisica"] = F( Get( tunings, "Value" ) ),
		["max_salto_kmh_por_cuadro"] = maxJump,
		["contactos"] = Get( v, "ContactCount" ),
		["muestras"] = samples,
	};
	car.Destroy();
	await Task.Delay( 200 );
}

// 2) 911: niveles intermedios (motor 1 de 2, caja 1 de 2, turbo 0 → 1 de 1)
{
	var car = await SpawnCar( A + new Vector3( -15000f, 3000, 40 ), true );
	var v = Comp( car, "MWVehicle" );
	var tun = Comp( car, "MWCarTuning" );
	Change( tun, "EngineLevel", 1 );
	Change( tun, "TransmissionLevel", 1 );
	await Task.Delay( 300 );
	var spec = Get( v, "Spec" );
	R["911_intermedio"] = new System.Collections.Generic.Dictionary<string, object>
	{
		["niveles"] = $"{Get( tun, "EngineLevel" )} {Get( tun, "TransmissionLevel" )}",
		["torque (105→212 a 0,5: 158,5 ...)"] = F( Get( Get( spec, "Engine" ), "Torque" ) ),
		["relaciones (reversa 3,2→3 a 0,5: 3,1)"] = F( Get( Get( spec, "Transmission" ), "GearRatio" ) ),
		["max_niveles"] = string.Join( ",", Enumerable.Range( 0, 7 ).Select( i => Get( tun, new[] { "CanUpgradeTires", "CanUpgradeBrakes", "CanUpgradeChassis", "CanUpgradeTransmission", "CanUpgradeEngine", "CanUpgradeInduction", "CanUpgradeNos" }[i] ).ToString() ) ),
	};

	// 3) altura: con suspensión 1 y altura +1 la caja sube ~1 in (INCH2METERS(RIDEHEIGHT)); en reposo
	await WaitSim( v, 2f );
	float z0 = car.WorldPosition.z;
	Change( tun, "ChassisLevel", 1 );
	await WaitSim( v, 2.5f );
	float z1 = car.WorldPosition.z;
	Change( tun, "RideHeightTuning", 1f );
	await WaitSim( v, 2.5f );
	float z2 = car.WorldPosition.z;
	Change( tun, "RideHeightTuning", -1f );
	await WaitSim( v, 2.5f );
	float z3 = car.WorldPosition.z;
	var ch = Get( Get( v, "Spec" ), "Chassis" );
	R["911_altura"] = new System.Collections.Generic.Dictionary<string, object>
	{
		["z_serie_in"] = z0 - A.z,
		["z_suspension1_in"] = z1 - A.z,
		["z_altura+1_in"] = z2 - A.z,
		["z_altura-1_in"] = z3 - A.z,
		["ride_height_spec_in"] = F( Get( ch, "RideHeight" ) ),
		["spring_stiffness"] = F( Get( ch, "SpringStiffness" ) ),
	};

	// 4) dirección: ángulo máximo de las ruedas a ~80 km/h con dirección −1 y +1 (×0,8 y ×1,2 si no topa)
	var ctl = Get( v, "OverrideControls" );
	var susp = Get( v, "Suspension" );
	var steer = new System.Collections.Generic.Dictionary<string, object>();
	foreach ( var st in new[] { -1f, 0f, 1f } )
	{
		Change( tun, "SteeringTuning", st );
		Set( ctl, "Steering", 0f );
		Set( ctl, "Gas", 1f );
		while ( Kmh( v ) < 80f ) await Task.Delay( 16 );
		Set( ctl, "Gas", 0.3f );
		Set( ctl, "Steering", 1f );
		float maxAng = 0f;
		float t0 = SimTime( v );
		while ( SimTime( v ) - t0 < 0.5f )
		{
			await Task.Delay( 16 );
			var sw = (float[])Get( susp, "SteerWheels" );
			maxAng = MathF.Max( maxAng, MathF.Abs( sw[0] ) );
		}
		steer[$"dir {st:+0;-0;0}"] = $"{maxAng * 57.2958f:0.00}° a {Kmh( v ):0} km/h";
		Set( ctl, "Steering", 0f );
		Set( ctl, "Gas", 0f );
		Set( ctl, "Brake", 1f );
		while ( Kmh( v ) > 5f ) await Task.Delay( 16 );
		Set( ctl, "Brake", 0f );
	}
	R["911_direccion"] = steer;
	car.Destroy();
}
foreach ( var go in scene.GetAllObjects( true ).ToList() ) if ( go.IsValid() && go.Name.StartsWith( "MWTest" ) ) go.Destroy();
return Json.Serialize( R );
