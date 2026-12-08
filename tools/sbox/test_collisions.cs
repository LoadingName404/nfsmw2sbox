// Tarea 14: mediciones de choques del auto (run_csharp, con el editor en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_collisions.cs"}'
// Arma una zona de prueba lejos del origen (piso y paredes estáticas de BoxCollider), aparece el BMW, le da velocidad y
// mide cada escenario: velocidad antes/después, rebote, cabeceo/rolido, contactos de MWVehicle (ContactLog) y, para la
// detección propia (desde la tarea 14), los contadores de MWVehicle. Devuelve un JSON con todo.
// Escenarios: ESCENARIOS (abajo) = frente, roce20, caida3m, aterrizaje, prop, auto, vacio_physgun (sin conductor: cae y queda quieto).


string[] ESCENARIOS = new[] { "frente", "roce20", "caida3m", "aterrizaje", "prop", "auto", "vacio" };
// para correr solo algunos: un archivo mw_test_only.txt en la carpeta temporal con "frente,roce20"
var onlyFile = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "mw_test_only.txt" );
if ( System.IO.File.Exists( onlyFile ) ) ESCENARIOS = System.IO.File.ReadAllText( onlyFile ).Trim().Split( ',' );

var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";

const float M = 39.3701f; // pulgadas por metro
var A = new Vector3( 0f, 40000f, 0f ); // centro de la zona de prueba (lejos del jugador y del Block)
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

void Clean()
{
	foreach ( var go in scene.GetAllObjects( true ).ToList() )
		if ( go.IsValid() && (go.Name.StartsWith( "MWTest" )) ) go.Destroy();
}

GameObject Box( string name, Vector3 center, Vector3 size, Rotation rot, bool dynamic, float mass )
{
	var go = new GameObject( true, "MWTest_" + name );
	go.WorldPosition = center;
	go.WorldRotation = rot;
	var bc = go.Components.Create<BoxCollider>();
	bc.Scale = size;
	if ( dynamic )
	{
		var rb = go.Components.Create<Rigidbody>();
		rb.MassOverride = mass;
		var mr = go.Components.Create<ModelRenderer>();
		mr.Model = Model.Load( "models/dev/box.vmdl" );
		go.WorldScale = 1f;
		mr.Tint = Color.Orange;
	}
	else bc.Static = true;
	go.Tags.Add( "world" );
	if ( dynamic ) { go.Tags.Remove( "world" ); go.Tags.Add( "prop" ); }
	return go;
}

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

Component VehOf( GameObject go ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == "MWVehicle" );

async Task<GameObject> SpawnCar( Vector3 pos, Rotation rot, bool driven )
{
	var prefab = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" );
	var car = prefab.Clone( new Transform( pos, rot ) );
	car.Name = "MWTest_car";
	car.NetworkSpawn();
	if ( driven )
	{
		var sc = car.Components.GetAll().FirstOrDefault( c => c.GetType().Name == "MWSandboxCar" );
		if ( sc != null ) sc.Enabled = false;
	}
	await Task.Delay( 300 );
	var v = VehOf( car );
	if ( driven )
	{
		Set( v, "RecordContacts", true );
		var ctlType = TypeLibrary.GetType( "MWInputControls" ).TargetType;
		var ctl = Activator.CreateInstance( ctlType );
		Set( v, "OverrideControls", ctl );
		Set( v, "AutomaticShift", true );
		Set( v, "ReadLocalInput", false );
	}
	return car;
}

void Controls( Component v, float gas, float brake, float steer, float hand = 0f )
{
	var ctl = Get( v, "OverrideControls" );
	Set( ctl, "Gas", gas );
	Set( ctl, "Brake", brake );
	Set( ctl, "Steering", steer );
	Set( ctl, "HandBrake", hand );
}

// Velocidad inicial (ejes s&box, pulgadas/s): MWVehicle arranca desde la pose de s&box con esta velocidad y ajusta motor
// y ruedas (los mismos campos que usa al subirse alguien).
void Launch( Component v, Vector3 velSbox )
{
	var mw = new Vector3( -velSbox.y, velSbox.z, velSbox.x ) / M; // MWSpace.ToMW
	Set( v, "_synced", false );
	Set( v, "_takeNetVelocity", true );
	Set( v, "_resumeFromSbox", true );
	Set( v, "_estLinVel", mw );
	Set( v, "_estAngVel", Vector3.Zero );
}

float Pitch( GameObject g ) => g.WorldRotation.Angles().pitch;
float Roll( GameObject g ) => g.WorldRotation.Angles().roll;

async Task<object> Run( string name, GameObject car, float seconds, Func<object> extra = null )
{
	var v = VehOf( car );
	var rb = car.Components.Get<Rigidbody>();
	var samples = new System.Collections.Generic.List<string>();
	float maxPitch = 0, maxRoll = 0, maxUp = 0, minZ = 1e9f, maxZ = -1e9f;
	float t0 = Time.Now;
	float startSpeed = rb.Velocity.Length / M * 3.6f;
	int c0 = (int)Get( v, "ContactCount" );
	while ( Time.Now - t0 < seconds )
	{
		await Task.Delay( 16 );
		if ( !car.IsValid() ) break;
		var vel = rb.Velocity;
		maxPitch = MathF.Max( maxPitch, MathF.Abs( Pitch( car ) ) );
		maxRoll = MathF.Max( maxRoll, MathF.Abs( Roll( car ) ) );
		maxUp = MathF.Max( maxUp, vel.z / M );
		minZ = MathF.Min( minZ, car.WorldPosition.z );
		maxZ = MathF.Max( maxZ, car.WorldPosition.z );
		if ( samples.Count < 400 )
			samples.Add( $"{Time.Now - t0:0.00}s x={(car.WorldPosition.x - A.x) / M:0.00}m v={vel.Length / M * 3.6f:0.0}km/h vz={vel.z / M:0.00} z={(car.WorldPosition.z - A.z) / M:0.00}m p={Pitch( car ):0.0} r={Roll( car ):0.0} y={car.WorldRotation.Angles().yaw:0.0}" );
	}
	var log = (System.Collections.Generic.List<string>)Get( v, "ContactLog" );
	var res = new System.Collections.Generic.Dictionary<string, object>
	{
		["escenario"] = name,
		["v_inicial_kmh"] = startSpeed,
		["v_final_kmh"] = rb.Velocity.Length / M * 3.6f,
		["max_cabeceo"] = maxPitch,
		["max_rolido"] = maxRoll,
		["max_vz_arriba"] = maxUp,
		["z_min_m"] = (minZ - A.z) / M,
		["contactos_sbox"] = (int)Get( v, "ContactCount" ) - c0,
		["contactos"] = log?.Take( 60 ).ToList(),
		["muestras"] = samples.Where( ( s, i ) => i % 3 == 0 ).ToList(),
	};
	foreach ( var k in new[] { "OwnGroundContacts", "OwnWallContacts", "SafetyNetContacts", "StuckSweeps" } )
	{
		var p = v.GetType().GetProperty( k, BF );
		if ( p != null ) res[k] = p.GetValue( v );
	}
	if ( extra != null ) res["extra"] = extra();
	return res;
}

var results = new System.Collections.Generic.List<object>();
Clean();
await Task.Delay( 100 );
// piso: tapa en z = A.z
Box( "floor", A + new Vector3( 0, 0, -50 ), new Vector3( 60000, 20000, 100 ), Rotation.Identity, false, 0 );

// precalentamiento: el primer auto carga sonidos y efectos (tirón de ~2 s que arruinaba el primer escenario)
{
	var warm = await SpawnCar( A + new Vector3( 0, -50 * M, 40 ), Rotation.Identity, true );
	await Task.Delay( 2500 );
	warm.Destroy();
}

foreach ( var esc in ESCENARIOS )
{
	foreach ( var go in scene.GetAllObjects( true ).ToList() )
		if ( go.IsValid() && go.Name.StartsWith( "MWTest" ) && go.Name != "MWTest_floor" ) go.Destroy();
	await Task.Delay( 200 );

	if ( esc == "frente" )
	{
		// pared perpendicular a +x a 40 m; el auto llega a ~137 km/h
		Box( "wall", A + new Vector3( 40 * M, 0, 100 ), new Vector3( 100, 4000, 400 ), Rotation.Identity, false, 0 );
		var car = await SpawnCar( A + new Vector3( 0, 0, 40 ), Rotation.Identity, true );
		var v = VehOf( car );
		Controls( v, 1f, 0f, 0f );
		Launch( v, new Vector3( 38f * M, 0, 0 ) );
		results.Add( await Run( esc, car, 2.5f ) );
	}
	else if ( esc == "roce20" )
	{
		// pared girada 20° respecto de la marcha (el auto va por +x); a 133 km/h
		var rot = Rotation.FromYaw( 20f );
		Box( "wall", A + new Vector3( 40 * M, -3 * M, 100 ) + rot * new Vector3( 0, 0, 0 ), new Vector3( 8000, 100, 400 ), rot, false, 0 );
		var car = await SpawnCar( A + new Vector3( 0, -8 * M, 40 ), Rotation.Identity, true );
		var v = VehOf( car );
		Controls( v, 1f, 0f, 0f );
		Launch( v, new Vector3( 37f * M, 0, 0 ) );
		results.Add( await Run( esc, car, 3f ) );
	}
	else if ( esc == "caida3m" )
	{
		var car = await SpawnCar( A + new Vector3( 0, 0, 40 ), Rotation.Identity, true );
		var v = VehOf( car );
		Controls( v, 0f, 0f, 0f );
		car.WorldPosition += Vector3.Up * 3f * M;
		Launch( v, Vector3.Zero );
		results.Add( await Run( esc, car, 3f ) );
	}
	else if ( esc == "aterrizaje" )
	{
		// desde 6 m a 25 m/s hacia adelante, morro un poco abajo
		var car = await SpawnCar( A + new Vector3( 0, 0, 40 ), Rotation.Identity, true );
		var v = VehOf( car );
		Controls( v, 0.5f, 0f, 0f );
		car.WorldPosition += Vector3.Up * 6f * M;
		car.WorldRotation = Rotation.From( 8f, 0f, 0f );
		Launch( v, new Vector3( 25f * M, 0, 0 ) );
		results.Add( await Run( esc, car, 3.5f ) );
	}
	else if ( esc == "prop" )
	{
		// caja dinámica de 1 m y 100 kg a 25 m; el auto a 60 km/h
		var prop = Box( "prop", A + new Vector3( 25 * M, 0, 0.5f * M + 1 ), new Vector3( M, M, M ), Rotation.Identity, true, 100f );
		var car = await SpawnCar( A + new Vector3( 0, 0, 40 ), Rotation.Identity, true );
		var v = VehOf( car );
		Controls( v, 0.6f, 0f, 0f );
		Launch( v, new Vector3( 16.7f * M, 0, 0 ) );
		var prb = prop.Components.Get<Rigidbody>();
		results.Add( await Run( esc, car, 3f, () => new { prop_v_kmh = prb.Velocity.Length / M * 3.6f, prop_pos_m = (prop.WorldPosition - A) / M } ) );
	}
	else if ( esc == "auto" )
	{
		// otro BMW (manejado, quieto, con freno) a 25 m; el auto a 60 km/h
		var other = await SpawnCar( A + new Vector3( 25 * M, 0, 40 ), Rotation.FromYaw( 90f ), true );
		Controls( VehOf( other ), 0f, 0f, 0f, 1f );
		var car = await SpawnCar( A + new Vector3( 0, 0, 40 ), Rotation.Identity, true );
		var v = VehOf( car );
		Controls( v, 0.6f, 0f, 0f );
		Launch( v, new Vector3( 16.7f * M, 0, 0 ) );
		var orb = other.Components.Get<Rigidbody>();
		var ov = VehOf( other );
		results.Add( await Run( esc, car, 3f, () => new { otro_v_kmh = orb.Velocity.Length / M * 3.6f, otro_pos_m = (other.WorldPosition - A) / M, otro_contactos = (System.Collections.Generic.List<string>)Get( ov, "ContactLog" ) } ) );
	}
	else if ( esc == "rendimiento" )
	{
		// costo: 6 autos manejando (sin paredes) con y sin la detección propia; milisegundos reales por cuadro
		foreach ( var on in new[] { true, false, true } )
		{
			var cars = new System.Collections.Generic.List<GameObject>();
			for ( int i = 0; i < 6; i++ )
			{
				var c = await SpawnCar( A + new Vector3( -100 * M, (i - 3) * 5 * M, 40 ), Rotation.Identity, true );
				var cv = VehOf( c );
				Set( cv, "RecordContacts", false );
				Set( cv, "WorldCollisions", on );
				Controls( cv, 1f, 0f, 0.1f );
				Launch( cv, new Vector3( 20f * M, 0, 0 ) );
				cars.Add( c );
			}
			await Task.Delay( 500 );
			var sw = System.Diagnostics.Stopwatch.StartNew();
			int frames = 0;
			float t0 = Time.Now;
			float last = Time.Now;
			while ( sw.ElapsedMilliseconds < 3000 )
			{
				await Task.Yield();
				if ( Time.Now != last ) { frames++; last = Time.Now; }
			}
			float steps = 0f;
			foreach ( var c in cars ) steps += (int)Get( VehOf( c ), "LastSimSteps" );
			results.Add( new { escenario = "rendimiento", colisiones_propias = on, ms_por_cuadro = sw.ElapsedMilliseconds / (float)Math.Max( frames, 1 ), tiempo_juego_s = Time.Now - t0, pasos_ultimo = steps / cars.Count, muestras = new string[0] } );
			foreach ( var c in cars ) c.Destroy();
			await Task.Delay( 300 );
		}
	}
	else if ( esc == "vacio" )
	{
		// sin conductor (MWSandboxCar prendido, asiento vacío): cae 1 m y tiene que quedar quieto
		var car = await SpawnCar( A + new Vector3( 0, 0, 40 ), Rotation.Identity, false );
		car.WorldPosition += Vector3.Up * M;
		results.Add( await Run( esc, car, 3f, () => new { dormido = car.Components.Get<Rigidbody>().Sleeping } ) );
	}
}

Clean();
var file = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "mw_test_collisions.json" );
System.IO.File.WriteAllText( file, Json.Serialize( results ) );
return file;
