// Tarea 16: tiempo de cada cuadro con nitro y choques repetidos (run_csharp, con el editor en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_fps_events.cs"}'   (o: python -I tools/sbox/smoke_test.py --fps)
// Arma una zona lejos del origen (piso y una pared estáticos), aparece el BMW, sienta al jugador (cámara, HUD y sonido
// locales como en el juego), maneja en línea recta y:
//   - base: 5 s a fondo sin eventos;
//   - nitro: 5 veces 1,5 s con nitro + 2,5 s sin;
//   - choques: 5 veces contra la pared a ~90 km/h (lo pone en la línea de salida y le da velocidad).
// Mide cada cuadro (tiempo real entre cuadros) y devuelve por evento el peor cuadro y el tiempo de más sobre la mediana
// de la base, más las recolecciones de basura (GC) de cada fase.
// Aislar: un archivo mw_fps_off.txt en la carpeta temporal con nombres de componentes del auto a apagar tras aparecer
// (p. ej. "MWCarSound,MWExhaustFx"); "Sit=0" en la lista = no sentar al jugador (sin cámara/HUD/sonido local).

var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
const float M = 39.3701f;
var A = new Vector3( 0f, -40000f, 0f );
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

var off = new System.Collections.Generic.List<string>();
var offFile = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "mw_fps_off.txt" );
if ( System.IO.File.Exists( offFile ) ) off = System.IO.File.ReadAllText( offFile ).Trim().Split( ',' ).Select( s => s.Trim() ).Where( s => s.Length > 0 ).ToList();
bool sit = !off.Contains( "Sit=0" );

object Get( object o, string name )
{
	var t = o.GetType();
	var p = t.GetProperty( name, BF );
	if ( p != null ) return p.GetValue( o );
	return t.GetField( name, BF )?.GetValue( o );
}
void Set( object o, string name, object v )
{
	var t = o.GetType();
	var p = t.GetProperty( name, BF );
	if ( p != null && p.CanWrite ) { p.SetValue( o, v ); return; }
	var f = t.GetField( name, BF );
	if ( f != null ) { f.SetValue( o, v ); return; }
	t.GetField( "<" + name + ">k__BackingField", BF )?.SetValue( o, v );
}
Component Comp( GameObject go, string type ) => go.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault( c => c.GetType().Name == type );

// si el jugador está sentado en otro auto (p. ej. tras test_spawn_drive), bajarlo
foreach ( var go in scene.GetAllObjects( true ).ToList() )
	foreach ( var c in go.Components.GetAll().ToList() )
	{
		if ( !c.GetType().Name.Contains( "Chair" ) ) continue;
		var occ = c.GetType().GetMethod( "GetOccupant", BF )?.Invoke( c, null );
		if ( occ != null ) c.GetType().GetMethods( BF ).FirstOrDefault( m => m.Name == "AskToLeave" )?.Invoke( c, new[] { occ } );
	}
foreach ( var go in scene.GetAllObjects( true ).ToList() )
	if ( go.IsValid() && go.Name.StartsWith( "MWFps" ) ) go.Destroy();
await Task.Delay( 300 );

GameObject Box( string name, Vector3 center, Vector3 size )
{
	var go = new GameObject( true, "MWFps_" + name );
	go.WorldPosition = center;
	var bc = go.Components.Create<BoxCollider>();
	bc.Scale = size;
	bc.Static = true;
	go.Tags.Add( "world" );
	return go;
}
// piso de 1500 x 500 m (tapa en z = A.z); pared en un carril aparte (y = +150 m), a lo ancho
Box( "floor", A + new Vector3( 0, 0, -50 ), new Vector3( 60000, 20000, 100 ) );
var laneY = 150f * M;
Box( "wall", A + new Vector3( 40 * M, laneY, 100 ), new Vector3( 100, 2000, 400 ) );

// ---- muestreo de cuadros (corre en paralelo hasta que termine la prueba)
var tms = new System.Collections.Generic.List<double>();  // instante (s, reloj real)
var dts = new System.Collections.Generic.List<double>();  // tiempo real desde el cuadro anterior (ms)
var marks = new System.Collections.Generic.List<(string name, double t)>();
var sw = System.Diagnostics.Stopwatch.StartNew();
bool sampling = true;
async Task Sampler()
{
	double last = sw.Elapsed.TotalSeconds;
	while ( sampling )
	{
		await Task.Yield();
		await Task.Delay( 1 );
		double now = sw.Elapsed.TotalSeconds;
		tms.Add( now );
		dts.Add( (now - last) * 1000.0 );
		last = now;
	}
}
void Mark( string n ) => marks.Add( (n, sw.Elapsed.TotalSeconds) );
var gc0 = new System.Collections.Generic.Dictionary<string, int[]>();
int[] Gc() => new[] { GC.CollectionCount( 0 ), GC.CollectionCount( 1 ), GC.CollectionCount( 2 ) };

// ---- auto
GameObject pc = null;
foreach ( var go in scene.GetAllObjects( true ) )
	foreach ( var c in go.Components.GetAll() )
		if ( c.GetType().Name == "PlayerController" ) pc = go;
var start = A + new Vector3( -700 * M, 0, 40 );
var car = GameObject.GetPrefab( "entity/nfsmw_bmw_m3_gtr.prefab" ).Clone( new Transform( start, Rotation.Identity ) );
car.Name = "MWFps_car";
var tuning = Comp( car, "MWCarTuning" );
if ( tuning != null ) Set( tuning, "NosLevel", 3 );
car.NetworkSpawn();
await Task.Delay( 500 );
if ( sit && pc != null )
{
	object chair = car.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault( c => c.GetType().Name.Contains( "Chair" ) );
	object player = pc.Components.GetAll().FirstOrDefault( c => c.GetType().Name == "PlayerController" );
	var sitM = chair?.GetType().GetMethods( BF ).FirstOrDefault( m => m.Name == "Sit" && m.GetParameters().Length == 1 );
	sitM?.Invoke( chair, new[] { player } );
}
var veh = Comp( car, "MWVehicle" );
var sbc = Comp( car, "MWSandboxCar" );
if ( sbc != null ) sbc.Enabled = false;
Set( veh, "HasDriver", true );
foreach ( var n in off )
{
	var c = Comp( car, n );
	if ( c != null ) c.Enabled = false;
}
var ctl = TypeLibrary.GetType( "MWInputControls" ).Create<object>();
Set( veh, "OverrideControls", ctl );
Set( veh, "ReadLocalInput", false );
var ctx = Get( veh, "Context" );
if ( ctx != null ) Set( ctx, "AutomaticShift", true );
void Controls( float gas, float brake, bool nos ) { Set( ctl, "Gas", gas ); Set( ctl, "Brake", brake ); Set( ctl, "Steering", 0f ); Set( ctl, "Nos", nos ); }
void Launch( Vector3 posSbox, float speedMps )
{
	car.WorldPosition = posSbox;
	car.WorldRotation = Rotation.Identity;
	var rb = car.Components.Get<Rigidbody>();
	if ( rb != null ) { rb.Velocity = new Vector3( speedMps * M, 0, 0 ); rb.AngularVelocity = Vector3.Zero; }
	Set( veh, "_synced", false );
	Set( veh, "_takeNetVelocity", true );
	Set( veh, "_resumeFromSbox", true );
	Set( veh, "_estLinVel", new Vector3( 0, 0, speedMps ) ); // MW: Z adelante
	Set( veh, "_estAngVel", Vector3.Zero );
}

var sampler = Sampler();
// calentamiento: arranca, carga sonidos y la primera vez de cada método
Controls( 1f, 0f, false );
Launch( start, 25f );
Mark( "calentamiento" );
await Task.Delay( 4000 );
// precalentar también nitro y choque una vez (lo que cuesta solo la primera vez no es el problema del usuario)
Controls( 1f, 0f, true ); await Task.Delay( 1000 ); Controls( 1f, 0f, false ); await Task.Delay( 1000 );
Launch( A + new Vector3( 10 * M, laneY, 40 ), 25f ); Controls( 1f, 0f, false ); await Task.Delay( 2500 );

var eng = Get( veh, "Engine" );
string nosInfo = eng != null ? "HasNOS=" + Get( eng, "HasNOS" ) + " cap=" + Get( eng, "NOSCapacity" ) : "sin motor";

Launch( start, 30f );
Controls( 1f, 0f, false );
await Task.Delay( 500 );
Mark( "base" ); gc0["base"] = Gc();
await Task.Delay( 5000 );
gc0["base_fin"] = Gc();

gc0["nitro"] = Gc();
var nosEngaged = new System.Collections.Generic.List<object>();
for ( int i = 0; i < 5; i++ )
{
	Mark( "nitro" + (i + 1) );
	Controls( 1f, 0f, true );
	await Task.Delay( 700 );
	nosEngaged.Add( eng != null ? Get( eng, "IsNOSEngaged" ) : null );
	await Task.Delay( 800 );
	Mark( "nitro" + (i + 1) + "_off" );
	Controls( 1f, 0f, false );
	await Task.Delay( 2500 );
}
gc0["nitro_fin"] = Gc();

gc0["choque"] = Gc();
var hits = new System.Collections.Generic.List<object>();
var cfx = Comp( car, "MWCollisionFx" );
for ( int i = 0; i < 5; i++ )
{
	Launch( A + new Vector3( 10 * M, laneY, 40 ), 25f );
	Controls( 1f, 0f, false );
	Mark( "choque" + (i + 1) + "_salida" );
	await Task.Delay( 3000 );
	hits.Add( cfx != null ? Get( cfx, "HitCount" ) : null );
}
gc0["choque_fin"] = Gc();
Mark( "fin" );
sampling = false;
await sampler;

// ---- análisis
double Median( System.Collections.Generic.List<double> l ) { if ( l.Count == 0 ) return 0; var s = l.OrderBy( x => x ).ToList(); return s[s.Count / 2]; }
double TAt( string n ) => marks.First( m => m.name == n ).t;
System.Collections.Generic.List<double> Range( double a, double b ) { var r = new System.Collections.Generic.List<double>(); for ( int i = 0; i < tms.Count; i++ ) if ( tms[i] >= a && tms[i] < b ) r.Add( dts[i] ); return r; }
var baseList = Range( TAt( "base" ), TAt( "base" ) + 5.0 );
double med = Median( baseList );
string Win( string label, double a, double b )
{
	var l = Range( a, b );
	if ( l.Count == 0 ) return label + ": sin cuadros";
	double extra = l.Sum( x => Math.Max( 0, x - med ) );
	int over = l.Count( x => x > med * 2 );
	return $"{label}: cuadros={l.Count} mediana={Median( l ):0.0}ms peor={l.Max():0.0}ms extra={extra:0}ms (>2x mediana: {over})";
}
var res = new System.Collections.Generic.List<string>();
res.Add( "apagados: " + (off.Count > 0 ? string.Join( ",", off ) : "-") + "; sentado=" + sit + "; " + nosInfo );
res.Add( $"base: cuadros={baseList.Count} mediana={med:0.0}ms p95={baseList.OrderBy( x => x ).ElementAt( (int)(baseList.Count * 0.95) ):0.0}ms peor={baseList.Max():0.0}ms" );
for ( int i = 1; i <= 5; i++ )
{
	res.Add( Win( "nitro" + i + " on ", TAt( "nitro" + i ), TAt( "nitro" + i + "_off" ) ) );
	res.Add( Win( "nitro" + i + " off", TAt( "nitro" + i + "_off" ), TAt( "nitro" + i + "_off" ) + 2.5 ) );
}
for ( int i = 1; i <= 5; i++ )
	res.Add( Win( "choque" + i, TAt( "choque" + i + "_salida" ), TAt( "choque" + i + "_salida" ) + 3.0 ) );
res.Add( "nitro activo a los 0,7 s: " + string.Join( ",", nosEngaged ) + "; golpes acumulados: " + string.Join( ",", hits ) );
string G( string a, string b ) => string.Join( "/", Enumerable.Range( 0, 3 ).Select( k => gc0[b][k] - gc0[a][k] ) );
res.Add( "GC gen0/1/2 base " + G( "base", "base_fin" ) + " | nitro " + G( "nitro", "nitro_fin" ) + " | choques " + G( "choque", "choque_fin" ) );
// los 12 peores cuadros con su fase
var worst = Enumerable.Range( 0, dts.Count ).Where( i => tms[i] >= TAt( "base" ) ).OrderByDescending( i => dts[i] ).Take( 12 )
	.Select( i => $"{dts[i]:0}ms@{marks.Where( m => m.t <= tms[i] ).Last().name}+{tms[i] - marks.Where( m => m.t <= tms[i] ).Last().t:0.00}s" );
res.Add( "peores: " + string.Join( " ", worst ) );

// bajar al jugador antes de borrar el auto (AskToLeave: [Rpc.Host], aquí somos host y dueño)
object seat = car.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault( c => c.GetType().Name.Contains( "Chair" ) );
if ( seat != null )
{
	var occ = seat.GetType().GetMethod( "GetOccupant", BF )?.Invoke( seat, null );
	if ( occ != null ) seat.GetType().GetMethods( BF ).FirstOrDefault( m => m.Name == "AskToLeave" )?.Invoke( seat, new[] { occ } );
	await Task.Delay( 300 );
}
car.Destroy();
foreach ( var go in scene.GetAllObjects( true ).ToList() )
	if ( go.IsValid() && go.Name.StartsWith( "MWFps" ) ) go.Destroy();
return string.Join( "\n", res );
