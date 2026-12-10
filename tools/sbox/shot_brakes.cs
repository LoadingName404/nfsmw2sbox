// Tarea 19: capturas de cerca de la rueda delantera izquierda del BMW (cámara MWTest_cam). Vista: side (de lado), angle (3/4 adelante).
var VIEW = "side";
var PREFAB = "entity/nfsmw_corvette.prefab";
var scene = Game.ActiveScene;
if ( scene == null || !Game.IsPlaying ) return "No está en Play";
Component Comp( GameObject go, string type ) => go.Components.GetAll().FirstOrDefault( c => c.GetType().Name == type );
var car = scene.GetAllObjects( true ).FirstOrDefault( g => g.IsValid() && g.Name == "MWTest_car" );
if ( scene.GetAllObjects( true ).FirstOrDefault( g => g.IsValid() && g.Name == "MWTest_light" ) == null )
{
	var lg = new GameObject( true, "MWTest_light" );
	lg.WorldRotation = Rotation.From( 50, 200, 0 );
	var dl = lg.Components.Create<DirectionalLight>();
	dl.LightColor = Color.White * 2f;
	dl.SkyColor = Color.White * 0.8f;
}
if ( car == null )
{
	car = GameObject.GetPrefab( PREFAB ).Clone( new Transform( new Vector3( 0f, 0f, 60f ), Rotation.Identity ) );
	car.Name = "MWTest_car";
	car.NetworkSpawn();
	var sc = Comp( car, "MWSandboxCar" );
	if ( sc != null ) sc.Enabled = false;
	await Task.Delay( 1500 );
}
GameObject W( string n ) => scene.GetAllObjects( true ).First( g => g.IsValid() && g.Name == n && g.Parent != null && g.Parent.Name == "Model" && g.Parent.Parent == car );
var wp = W( "WheelFL" ).WorldPosition;
var cam = scene.GetAllObjects( true ).FirstOrDefault( g => g.IsValid() && g.Name == "MWTest_cam" );
if ( cam == null )
{
	cam = new GameObject( true, "MWTest_cam" );
	var cc = cam.Components.Create<CameraComponent>();
	cc.FieldOfView = 40f; cc.IsMainCamera = false;
}
var eye = VIEW == "side" ? wp + new Vector3( 0, 90, 0 ) : wp + new Vector3( 70, 70, -5 );
cam.WorldPosition = eye;
cam.WorldRotation = Rotation.LookAt( wp - eye, Vector3.Up );
await Task.Delay( 400 );
return "CAMID=" + cam.Id + " wheel=" + wp;
