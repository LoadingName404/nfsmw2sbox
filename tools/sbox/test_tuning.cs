// Tuneo 04: mediciones de las mejoras de rendimiento y los ajustes finos (run_csharp, con el editor en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_tuning.cs"}'
// Arma un piso largo lejos del origen, aparece el BMW de la base y mide gas a fondo en recta: tiempo a 100 y 200 km/h y
// velocidad a los 10/20/30 s, en TIEMPO DE SIMULACIÓN (MWVehicleContext.SimTime, pasos de 1/60 s): no depende de los tirones
// del editor. Corridas: CORRIDAS (abajo). Las de "911_*" usan el BMW con las estadísticas del 911 Turbo: hace falta
// mw_addon/cars/911turbo/handling.csx en el addon de la base (copia temporal del proyecto nfsmw_911turbo; BaseCar = 911turbo
// y Handling propio en null, el resto de las ranuras siguen siendo las del BMW).
// Los niveles y ajustes se ponen en MWCarTuning por reflexión, como GameManager.ChangeProperty de Sandbox.

string[] CORRIDAS = new[] { "bmw_serie", "bmw_nos0_nitro", "bmw_nos3_nitro", "911_serie", "911_tope", "911_motor2" };
var onlyFile = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "mw_tuning_only.txt" );
if ( System.IO.File.Exists( onlyFile ) ) CORRIDAS = System.IO.File.ReadAllText( onlyFile ).Trim().Split( ',' );
float SECONDS = 30f;

var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";

const float M = 39.3701f;
var A = new Vector3( 0f, 40000f, 0f );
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

void Clean()
{
	foreach ( var go in scene.GetAllObjects( true ).ToList() )
		if ( go.IsValid() && go.Name.StartsWith( "MWTest" ) ) go.Destroy();
}

async Task<GameObject> SpawnCar( Vector3 pos, bool as911 )
{
	var prefab = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" );
	var car = prefab.Clone( new Transform( pos, Rotation.Identity ) );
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
	var ctlType = TypeLibrary.GetType( "MWInputControls" ).TargetType;
	Set( v, "OverrideControls", Activator.CreateInstance( ctlType ) );
	Set( v, "AutomaticShift", true );
	Set( v, "ReadLocalInput", false );
	var ctx = Get( v, "Context" );
	if ( ctx != null ) Set( ctx, "AutomaticShift", true );
	return car;
}

string Levels( Component t ) => string.Join( ",", new[] { "TiresLevel", "BrakesLevel", "ChassisLevel", "TransmissionLevel", "EngineLevel", "InductionLevel", "NosLevel" }.Select( n => Get( t, n ).ToString() ) );

async Task<object> Drive( string name, bool as911, System.Collections.Generic.Dictionary<string, object> tuning, bool nitro )
{
	var car = await SpawnCar( A + new Vector3( -15000f, 0, 40 ), as911 );
	var v = Comp( car, "MWVehicle" );
	var tun = Comp( car, "MWCarTuning" );
	if ( tun != null && tuning != null )
		foreach ( var kv in tuning ) Set( tun, kv.Key, kv.Value );
	await Task.Delay( 400 ); // MWCarTuning aplica en su OnUpdate
	var spec = Get( v, "Spec" );
	var eng = Get( spec, "Engine" );
	var nos = Get( spec, "Nos" );
	var ind = Get( spec, "Induction" );
	var tr = Get( spec, "Transmission" );
	var ctx = Get( v, "Context" );
	var ctl = Get( v, "OverrideControls" );
	Set( ctl, "Gas", 1f );
	Set( ctl, "Nos", nitro );
	float t0 = (float)Get( ctx, "SimTime" );
	float t100 = -1, t200 = -1, v10 = -1, v20 = -1, vmax = 0;
	float startX = car.WorldPosition.x;
	var engine = Get( v, "Engine" );
	var gears = new System.Collections.Generic.List<string>();
	int lastGear = -1;
	float tPrev = 0;
	while ( true )
	{
		await Task.Delay( 16 );
		if ( !car.IsValid() ) break;
		float t = (float)Get( ctx, "SimTime" ) - t0;
		float kmh = (float)Get( ctx, "Speed" ) * 3.6f;
		vmax = MathF.Max( vmax, kmh );
		if ( t100 < 0 && kmh >= 100f ) t100 = t;
		if ( t200 < 0 && kmh >= 200f ) t200 = t;
		if ( v10 < 0 && t >= 10f ) v10 = kmh;
		if ( v20 < 0 && t >= 20f ) v20 = kmh;
		int g = (int)Get( engine, "CurrentGear" );
		if ( g != lastGear ) { gears.Add( $"{g - 1}@{t:0.00}s/{kmh:0}" ); lastGear = g; }
		tPrev = t;
		if ( t >= SECONDS ) break;
	}
	var res = new System.Collections.Generic.Dictionary<string, object>
	{
		["corrida"] = name,
		["niveles"] = tun != null ? Levels( tun ) : "-",
		["t_0_100_s"] = t100,
		["t_0_200_s"] = t200,
		["v_10s_kmh"] = v10,
		["v_20s_kmh"] = v20,
		["v_max_kmh"] = vmax,
		["distancia_m"] = (car.WorldPosition.x - startX) / M,
		["marchas"] = string.Join( " ", gears ),
		["torque_ftlb"] = string.Join( ",", ((float[])Get( eng, "Torque" )).Select( x => x.ToString( "0.#" ) ) ),
		["relaciones"] = string.Join( ",", ((float[])Get( tr, "GearRatio" )).Select( x => x.ToString( "0.###" ) ) ),
		["nos_capacidad"] = Get( nos, "NosCapacity" ),
		["nos_boost"] = Get( nos, "TorqueBoost" ),
		["psi"] = Get( ind, "Psi" ),
		["high_boost"] = Get( ind, "HighBoost" ),
		["spec_version"] = Get( v, "SpecVersion" ),
	};
	car.Destroy();
	await Task.Delay( 200 );
	return res;
}

var results = new System.Collections.Generic.List<object>();
Clean();
await Task.Delay( 100 );
// piso: 5 km de largo en x, tapa en z = A.z
var floor = new GameObject( true, "MWTest_floor" );
floor.WorldPosition = A + new Vector3( 80000f, 0, -50 );
var bc = floor.Components.Create<BoxCollider>();
bc.Scale = new Vector3( 200000f, 8000f, 100f );
bc.Static = true;
floor.Tags.Add( "world" );

// precalentamiento (el primer auto carga sonidos y efectos)
{
	var warm = await SpawnCar( A + new Vector3( -15000f, 3000, 40 ), false );
	await Task.Delay( 2500 );
	warm.Destroy();
	await Task.Delay( 200 );
}

foreach ( var c in CORRIDAS )
{
	if ( c == "bmw_serie" ) results.Add( await Drive( c, false, null, false ) );
	else if ( c == "bmw_nos0_nitro" ) results.Add( await Drive( c, false, null, true ) );
	else if ( c == "bmw_nos3_nitro" ) results.Add( await Drive( c, false, new System.Collections.Generic.Dictionary<string, object> { ["NosLevel"] = 3 }, true ) );
	else if ( c == "911_serie" ) results.Add( await Drive( c, true, null, false ) );
	else if ( c == "911_tope" ) results.Add( await Drive( c, true, new System.Collections.Generic.Dictionary<string, object> { ["TiresLevel"] = 9, ["BrakesLevel"] = 9, ["ChassisLevel"] = 9, ["TransmissionLevel"] = 9, ["EngineLevel"] = 9, ["InductionLevel"] = 9, ["NosLevel"] = 9 }, false ) );
	else if ( c == "911_motor1" ) results.Add( await Drive( c, true, new System.Collections.Generic.Dictionary<string, object> { ["EngineLevel"] = 1 }, false ) );
	else if ( c == "911_motor2" ) results.Add( await Drive( c, true, new System.Collections.Generic.Dictionary<string, object> { ["EngineLevel"] = 2 }, false ) );
}
Clean();
return Json.Serialize( results );
