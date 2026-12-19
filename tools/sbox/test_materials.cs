// Calidad de vida 01: capturas de los materiales del auto (brillo y reflejo) antes/después de regenerar (run_csharp, en Play).
//   sbox-cli --call run_csharp '{"path":".../tools/sbox/test_materials.cs"}'
// Mejor con un mapa cargado (en Play, consola "map workshop://3819030036"). Aparece el BMW de la base (o el prefab de la primera línea de %TEMP%/mw_mat_spec.txt) sobre un piso propio y deja cuatro
// cámaras: delante 3/4, detrás 3/4, rueda delantera y frente (faros/parrilla). Devuelve sus ids:
//   camera_screenshot '{"camera":"<id>","includeUi":false}'
var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
var specFile = System.IO.Path.Combine( System.IO.Path.GetTempPath(), "mw_mat_spec.txt" );
var prefab = System.IO.File.Exists( specFile ) ? System.IO.File.ReadAllText( specFile ).Trim() : "entity/nfsmw_bmw_m3_gtr.prefab";

Component Comp( GameObject go, string type ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == type );
foreach ( var g in scene.GetAllObjects( true ).Where( g => g.IsValid() && g.Name.StartsWith( "MWTest_" ) ).ToList() ) g.Destroy();
await Task.Delay( 100 );

// Con un mapa cargado (lo normal: en Play, consola "map workshop://3819030036", flatgrass) el auto va sobre su suelo cerca del
// origen y se usan su cielo y sus sondas. Sin sondas (la escena del addon): piso propio lejos, cielo de día y una sonda dinámica.
Vector3 A;
if ( scene.GetAllComponents<EnvmapProbe>().Any() )
{
	var tr = scene.Trace.Ray( new Vector3( 400, 300, 2000 ), new Vector3( 400, 300, -2000 ) ).Run();
	A = tr.Hit ? tr.HitPosition : new Vector3( 400, 300, 0 );
}
else
{
	A = new Vector3( 0f, 60000f, 0f );
	var floor = new GameObject( true, "MWTest_floor" );
	floor.WorldPosition = A + new Vector3( 0, 0, -50 );
	var fbc = floor.Components.Create<BoxCollider>();
	fbc.Scale = new Vector3( 20000f, 20000f, 100f );
	fbc.Static = true;
	floor.Tags.Add( "world" );
	var sky = new GameObject( true, "MWTest_sky" );
	var sb = sky.Components.Create<SkyBox2D>();
	sb.SkyMaterial = Material.Load( "materials/skybox/skybox_day_01.vmat" );
	var probeGo = new GameObject( true, "MWTest_probe" );
	probeGo.WorldPosition = A + new Vector3( 0, 0, 60 );
	var probe = probeGo.Components.Create<EnvmapProbe>();
	probe.Bounds = BBox.FromPositionAndSize( Vector3.Zero, 4000f );
	probe.RenderDynamically = true;
}

var car = GameObject.GetPrefab( prefab ).Clone( new Transform( A + new Vector3( 0, 0, 40 ), Rotation.Identity ) );
car.Name = "MWTest_car";
car.NetworkSpawn();
var sc = Comp( car, "MWSandboxCar" );
if ( sc != null ) sc.Enabled = false;
await Task.Delay( 2500 );

var R = new System.Collections.Generic.List<string>();
var c0 = car.WorldPosition;
void Cam( string name, Vector3 eye, Vector3 look, float fov )
{
	var go = new GameObject( true, "MWTest_cam_" + name );
	var cc = go.Components.Create<CameraComponent>();
	cc.IsMainCamera = false;
	cc.FieldOfView = fov;
	go.WorldPosition = c0 + eye;
	go.WorldRotation = Rotation.LookAt( look - eye, Vector3.Up );
	R.Add( name + "=" + go.Id );
}
// s&box: X adelante, Y izquierda, Z arriba (pulgadas)
Cam( "front34", new Vector3( 230, 170, 70 ), new Vector3( 0, 0, 15 ), 45f );
Cam( "rear34", new Vector3( -230, -170, 70 ), new Vector3( 0, 0, 15 ), 45f );
Cam( "wheel", new Vector3( 100, 115, 18 ), new Vector3( 52, 32, 8 ), 45f );
Cam( "nose", new Vector3( 160, 0, 30 ), new Vector3( 60, 0, 5 ), 50f );
await Task.Delay( 300 );
return string.Join( "\n", R );
