using System;
using System.Collections.Generic;

/// <summary>
/// Cámara de manejo de NFS:MW: port de <c>CubicCameraMover</c> (PC 1.3, Ghidra; el decomp de nfsmw-main no la tiene)
/// con el ancla que llena <c>CDActionDrive::Update</c> / <c>CameraAnchor::Update</c>.
///
/// Funciones de PC traducidas: Update__16CubicCameraMoverf @ 0047d3c0, FUN_0047cf00 (posición deseada),
/// FUN_0046b1f0 (dirección de referencia suavizada), FUN_0046b410 (marco de referencia), FUN_0047ce80 (lag según
/// velocidad), CameraAccelCurve @ 0047cdd0, FUN_00478b70 (promedio de 5 cuadros), GetPov__12CameraAnchori @ 004713c0,
/// SetPovType @ 0046b050, OutsidePOV @ 0046afa0, RenderCarPOV @ 0046afd0, PlayerSettings::ScrollDriveCam @ 005a3850,
/// FUN_0047bec0 (TerrainVelocityNoise), FUN_00467420/00467350/00467290 (ruido de cámara), FUN_004673c0 (escala por FOV),
/// tCubic1D/3D (MWCubic.cs). Datos: data/camera/camera_&lt;auto&gt;.json (tools/make_camera.py).
///
/// Ejes: la cámara del juego trabaja en el espacio de render de MW (X adelante, Y izquierda, Z arriba, metros), que es
/// el de s&box salvo la unidad; acá todo va en metros y se convierte a pulgadas al final.
/// Multijugador: solo actúa para el auto local (no proxy); el cambio de cámara y la vibración son locales.
///
/// Sandbox (tarea 15): en .csx no existe ICameraModifier, pero la cámara del jugador de Sandbox (Player.ModifyCamera)
/// avisa a toda la escena con Local.IPlayerEvents.OnCameraPostSetup al terminar de armar la vista. Ahí se pisan
/// posición, rotación y FOV con los de esta cámara (lo último que corre antes de dibujar), y se oculta el auto propio
/// en paragolpes (RenderCarPOV), solo en este cliente.
/// </summary>
[Title( "MW Chase Camera" )]
[Category( "NFSMW" )]
[Icon( "videocam" )]
public sealed class MWChaseCamera : Component, Local.IPlayerEvents
{
	[Property] public MWVehicle Target { get; set; }

	/// <summary>POVTypes: 0 paragolpes, 1 capó, 2 cerca, 3 lejos, 4 súper lejos, 5 drift, 6 persecución.
	/// Por defecto PSC_DEFAULT = 2 (cerca), como el juego.</summary>
	public int PovType { get; set; } = 2;

	/// <summary>Teclas del jugador local (tarea 18, controles 02), elegidas en la página del menú (MWSettingsPage):
	/// <c>MWControls.ChangeCamera</c> (ScrollDriveCam +1: pasa a la siguiente cámara SELECTABLE; por defecto la acción
	/// View) y <c>MWControls.LookBack</c> (CubicCameraMover +0xA1: invierte X/Y del ojo y la mira; por defecto Duck).</summary>
	MWControls _controls;

	/// <summary>Superficie para CAMERA_NOISE (simsurface). APROXIMACIÓN: hasta que haya superficies (tarea 04) se usa
	/// siempre esta; en asfalto el juego no tiene CAMERA_NOISE (= 0), así que no hay ruido de terreno.</summary>
	public string Surface { get; set; } = "asphalt";

	/// <summary>El FOV del juego es horizontal para 4:3. Si está activo se conserva el FOV vertical de 4:3 en
	/// pantallas anchas (Hor+, como los parches de pantalla ancha); si no, se usa el FOV horizontal tal cual.</summary>
	public bool HorPlusFov { get; set; } = true;

	/// <summary>APROXIMACIÓN de FUN_00470fe0 / FUN_0047c6f0 (colisión de la cámara con el mundo): trazas de s&box.</summary>
	public bool WorldClearance { get; set; } = true;

	/// <summary>Ruido de cámara (FUN_0047bec0 + FUN_00467420).</summary>
	public bool CameraNoise { get; set; } = true;

	/// <summary>Apagada no calcula nada (en Sandbox solo corre para quien maneja el auto, tarea 15).</summary>
	public bool RunCamera { get; set; } = true;

	// ---- solo lectura para otros sistemas (HUD, sonido) ----
	public int CurrentPov => _povUsed;
	public bool IsOutsidePov => IsOutside( _povUsed );
	public bool IsLookingBack => _lookBack;
	/// <summary>RenderCarPOV falso: el auto propio no se dibuja (tarea 11: tampoco sus flares, VehicleRenderConn::RenderFlares).</summary>
	public bool HidingCar => _hidingCar;
	public float FovDegrees { get; private set; }

	MWCameraData _data;
	bool _dataFailed;
	Rigidbody _rb;

	// ---- CubicCameraMover ----
	MWCubic1D _fov;           // +0x84
	MWCubic3D _eye;           // +0x88
	MWCubic3D _look;          // +0x8C
	MWCubic3D _dir;           // +0x90 dirección de referencia (afuera)
	MWCubic3D _up;            // +0x94
	int _povUsed = -1;      // +0x9C
	bool _snap = true;      // +0xA2
	bool _lookBack;         // +0xA1
	float _lastGrounded;    // +0xA8 (WorldTimer cuando toca el suelo)
	float _insideCarTime;   // +0xAC (cámara dentro de otro auto: no portado)
	float _gearTime;        // +0xB0
	float _accelDisable;    // +0xB4
	float _impactH, _impactV, _impactHTime, _impactVTime; // +0xD0/+0xD4/+0xD8/+0xDC
	Vector3[] _accelRing = new Vector3[5];        // +0xE0 (FUN_0046f360(5))
	int _ringCount, _ringIdx;
	Vector3 _ringSum, _accelAvg;

	// ---- CameraAnchor ----
	Vector3 _vel;           // +0x00 (m/s)
	float _speed;           // +0x10
	float _topSpeed;        // +0x14
	Vector3 _pos;           // +0x20 (m)
	Vector3 _accel;         // +0x40
	Vector3 _carFwd, _carLeft, _carUp; // +0x50 (bMatrix4 filas)
	float _collision;       // +0xAC  choque con pared (lo único de los tres que lee CubicCameraMover)
	float _groundCollision; // +0xB4  choque con el suelo
	float _objectCollision; // +0xB8  choque con otro objeto

	// ---- CDActionDrive: temporizadores de choque (FUN_00472460, el IListener de Sim::Collision) ----
	float _tWorld;          // +0x58
	float _tGround;         // +0x5C
	float _tObject;         // +0x60
	bool _listening;
	float _drift;           // +0xB0
	bool _nos, _brake, _overRev, _onGround, _gearChanged; // +0xBC, BD, BF, C0, C2
	float _zoom = 1f;       // +0xC4
	int _lastGear = int.MinValue;
	bool _anchorInit;

	float _now;             // WorldTimer en segundos

	// vista calculada en OnUpdate, aplicada en OnCameraPostSetup
	bool _hasView;
	Vector3 _viewPos;       // pulgadas
	Rotation _viewRot;
	bool _hidingCar;

	static bool IsOutside( int pov ) => pov == 2 || pov == 3 || pov == 4 || pov == 6 || pov == 5;

	// bAngle (0..65535 = 0..360°)
	static int DegToBAngle( float deg ) => ((int)(deg * 65536f) / 360) & 0xFFFF;
	static float BAngleToRad( float b ) => b * (MathF.PI * 2f / 65536f);
	static float BSin( float b ) => MathF.Sin( BAngleToRad( b ) );
	static float BCos( float b ) => MathF.Cos( BAngleToRad( b ) );

	protected override void OnStart()
	{
		// Los choques se detectan solo donde se simula el auto (MWVehicle.CollisionListeners: su dueño, que cambia al
		// subirse alguien, tarea 15); se reenvían a todos con CameraCollision. Se escucha en todos los clientes: solo
		// dispara en el que simula.
		if ( Target.IsValid() && Target.CollisionListeners != null )
		{
			Target.CollisionListeners.Add( OnVehicleCollision );
			_listening = true;
		}
	}

	protected override void OnDestroy()
	{
		if ( _listening && Target.IsValid() && Target.CollisionListeners != null ) Target.CollisionListeners.Remove( OnVehicleCollision );
		_listening = false;
	}

	bool EnsureData()
	{
		if ( _data == null && !_dataFailed )
		{
			string json = MWCarDefinition.SlotOf( this, "Camera" );
			if ( json != null ) _data = MWCameraData.Load( json );
			if ( _data == null ) _dataFailed = true;
		}
		return _data != null;
	}

	/// <summary>Host: filtra con los umbrales del juego (para no mandar por red cada contacto) y reenvía.</summary>
	void OnVehicleCollision( MWCollisionInfo info )
	{
		if ( info == null || !EnsureData() || _data.CollisionTimers == null ) return;
		var ct = CollisionTimerFor( info.Type );
		if ( ct == null ) return;
		float closing = info.ClosingVel.Length;
		if ( closing > ct.Threshold ) CameraCollision( info.Type, closing );
	}

	MWCamCollisionTimer CollisionTimerFor( int type )
	{
		var c = _data.CollisionTimers;
		if ( type == MWCollisionInfo.OBJECT ) return c.Object;
		if ( type == MWCollisionInfo.WORLD ) return c.World;
		if ( type == MWCollisionInfo.GROUND ) return c.Ground;
		return null;
	}

	/// <summary>
	/// FUN_00472460 (CDActionDrive como Sim::Collision::IListener): según el tipo del COLLISION_INFO, con
	/// m = |ClosingVel| (+0x20): si m &gt; umbral, t = min((m − umbral)·escala, 1)·2 y el temporizador del tipo queda
	/// en max(t, actual). OBJECT (20 m/s, ×0,01) → +0x60, WORLD (5 m/s, ×0,025) → +0x58, GROUND (3 m/s, ×0,05) → +0x5C.
	/// Se manda a todos: lo procesa cada cliente (solo importa en el que maneja).
	/// </summary>
	[Rpc.Broadcast]
	public void CameraCollision( int type, float closing )
	{
		if ( !EnsureData() || _data.CollisionTimers == null ) return;
		var ct = CollisionTimerFor( type );
		if ( ct == null || !(ct.Threshold < closing) ) return;
		float f = (closing - ct.Threshold) * ct.Scale;
		if ( 1f <= f ) f = 1f;
		f *= _data.CollisionTimers.Duration;
		if ( type == MWCollisionInfo.OBJECT ) { if ( f <= _tObject ) f = _tObject; _tObject = f; }
		else if ( type == MWCollisionInfo.WORLD ) { if ( f <= _tWorld ) f = _tWorld; _tWorld = f; }
		else { if ( f <= _tGround ) f = _tGround; _tGround = f; }
	}

	/// <summary>Update__13CDActionDrivef: los temporizadores bajan con dT y no pasan de 0.</summary>
	void TickCollisionTimers( float dT )
	{
		_tWorld -= dT; if ( _tWorld < 0f ) _tWorld = 0f;
		_tGround -= dT; if ( _tGround < 0f ) _tGround = 0f;
		_tObject -= dT; if ( _tObject < 0f ) _tObject = 0f;
	}

	protected override void OnUpdate()
	{
		// CDActionDrive::Update baja los temporizadores antes de todo lo demás. APROXIMACIÓN: acá bajan también
		// cuando la cámara no corre (en el juego la acción de cámara existe solo mientras se maneja).
		if ( Time.Delta > 0f ) TickCollisionTimers( Time.Delta );
		if ( !RunCamera || !Target.IsValid() )
		{
			_hasView = false;
			if ( _hidingCar ) SetCarHidden( false );
			return;
		}
		if ( !EnsureData() ) return;
		if ( _rb == null ) _rb = Target.Components.Get<Rigidbody>();

		if ( _controls == null ) _controls = new MWControls();
		if ( _controls.Get( MWControls.ChangeCamera ).LocalPressed() ) ScrollDriveCam( +1 );
		_lookBack = _controls.Get( MWControls.LookBack ).LocalDown();

		float dT = Time.Delta;
		if ( dT <= 0f ) return;
		_now += dT;

		UpdateAnchor( dT );
		// CDActionDrive::Update: MaybeCameraShake( vista, &ancla.mAccel ) en cada cuadro (vista 1 = jugador 1)
		MaybeCameraShake( _accel );
		if ( _fov is null ) CreateCubics();
		SetPovType( PovType );
		UpdateMover( dT );
		// Camera::UpdateAll: UpdateCameraMovers y después UpdateCameraShakers
		UpdateCameraShakers( dT );
	}

	/// <summary>Local.IPlayerEvents (Sandbox): última etapa de la cámara del jugador local. Se llama en toda la escena,
	/// así que solo actúa la cámara que está corriendo (la del auto que maneja este cliente).</summary>
	public void OnCameraPostSetup( CameraComponent camera )
	{
		if ( !RunCamera || !_hasView || camera == null ) return;
		camera.WorldPosition = _viewPos;
		camera.WorldRotation = _viewRot;
		ApplyFov( camera, FovDegrees );
		ApplyCarVisibility( camera );
	}

	/// <summary>PlayerSettings::ScrollDriveCam: siguiente/anterior cámara con SELECTABLE, dando la vuelta.</summary>
	public void ScrollDriveCam( int dir )
	{
		int cam = PovType;
		for ( int n = 0; n < 7; n++ )
		{
			cam += dir;
			if ( cam >= 7 ) cam = 0;
			if ( cam < 0 ) cam = 6;
			if ( _data.POV[cam].Selectable ) break;
		}
		PovType = cam;
	}

	/// <summary>SetPovType__16CubicCameraMoveri: pedir snap si se pasa de/hacia una cámara de adentro.</summary>
	void SetPovType( int pov )
	{
		if ( pov == _povUsed ) return;
		bool wasOutside = IsOutside( _povUsed );
		if ( !(IsOutside( pov ) && wasOutside) ) _snap = true;
		_povUsed = pov;
	}

	void CreateCubics()
	{
		// __ct__16CubicCameraMover @ 00481bd0: flags 1 en todos; los tiempos se pisan en cada Update.
		_fov = new MWCubic1D( 1, 0f );
		_eye = new MWCubic3D( 1, 0f );
		_look = new MWCubic3D( 1, 0f );
		_dir = new MWCubic3D( 1, 0f );
		_up = new MWCubic3D( 1, 0f );
		_gearTime = _now - 2f;        // WorldTimer - 8000
		_insideCarTime = _now - 1.6f; // WorldTimer - 0x1900
		_lastGrounded = _now - 1.5f;  // WorldTimer - 6000
		_snap = true;
	}

	// ------------------------------------------------------------------ ancla

	/// <summary>CDActionDrive::Update (lo que aplica a un auto del jugador) + CameraAnchor::Update.</summary>
	void UpdateAnchor( float dT )
	{
		var tf = Target.WorldTransform;
		var rot = tf.Rotation;
		_carFwd = rot.Forward;
		_carLeft = rot.Left;
		_carUp = rot.Up;

		// Posición del ancla = matriz de render del auto (WorldConn). APROXIMACIÓN (deducida): el origen del modelo,
		// que MWCarModel pone en el fondo de la caja de la física. Con el centro de la caja, la cámara de capó
		// (HEIGHT 1,25 m) quedaría 60 cm por encima del techo.
		var pos = tf.Position * MWSpace.InchesToMeters - _carUp * Target.HalfExtentsMeters.y;

		var vel = _rb.IsValid() ? _rb.Velocity * MWSpace.InchesToMeters : Vector3.Zero;
		float prevSpeed = _speed;
		float dist = _anchorInit ? (pos - _pos).Length : 0f;
		_pos = pos;
		_vel = vel;
		_speed = vel.Length;
		if ( _anchorInit && dist * (1f / dT) < 300f )
			_accel = _carFwd * ((_speed - prevSpeed) * (1f / dT));
		else
			_accel = Vector3.Zero;
		_anchorInit = true;

		var eng = Target.Engine;
		var susp = Target.Suspension;
		_topSpeed = eng?.GetMaxSpeedometer() ?? 0f;  // ITransmission::GetMaxSpeedometer (AquireCar)
		_nos = eng?.IsNOSEngaged ?? false;           // IEngine +0x20
		_overRev = eng is not null && eng.RPM > eng.Redline - 500f;
		var c = eng != null && eng.Controls != null ? eng.Controls : new MWInputControls();
		_brake = c.Brake > 0f || c.HandBrake > 0f;   // IInput::GetControls fBrake / fHandBrake
		_onGround = susp is not null && susp.NumWheelsOnGround > 0;

		// deriva: Ramp(|slip|·360, 0, 90) · Ramp(velocidad, 10, 20), solo con ruedas en el suelo
		_drift = 0f;
		if ( _onGround )
		{
			float fwd = Vector3.Dot( vel, _carFwd );
			float lat = -Vector3.Dot( vel, _carLeft ); // MW: X derecha
			float slipDeg = MathF.Abs( MWU.Atan2a( lat, MathF.Abs( fwd ) ) ) * 360f;
			_drift = MWU.Ramp( slipDeg, 0f, 90f ) * MWU.Ramp( _speed, 10f, 20f );
		}

		int gear = eng?.CurrentGear ?? 0;
		_gearChanged = _lastGear != int.MinValue && gear != _lastGear;
		_lastGear = gear;

		// temporizadores de choque ÷ CDActionDrive+0x64 (2,0): 1 justo después del golpe más fuerte, baja a 0 en 2 s
		float dur = _data.CollisionTimers != null && _data.CollisionTimers.Duration > 0f ? _data.CollisionTimers.Duration : 2f;
		_collision = _tWorld / dur;
		_groundCollision = _tGround / dur;
		_objectCollision = _tObject / dur;
		_zoom = 1f; // 1 − max(momento cinemático, speedbreaker)·0,4
	}

	// ------------------------------------------------------------------ mover

	void UpdateMover( float dT )
	{
		var pov = _data.POV[_povUsed];
		bool outside = IsOutside( _povUsed );

		if ( _accelDisable > 0f ) _accelDisable -= dT;

		float ratio = MWU.Clamp( _speed * _data.TweakSpeedScale, 0f, 1f );
		var tw = _data.Tweak( _povUsed, ratio );

		// CameraAccelCurve: curva por componente ×30, promedio de los últimos 5 cuadros
		var accelC = Vector3.Zero;
		if ( _accelDisable <= 0f )
		{
			float s = _data.AccelCurveScale;
			accelC = new Vector3( _data.AccelCurve.Get( _accel.x ), _data.AccelCurve.Get( _accel.y ), _data.AccelCurve.Get( _accel.z ) ) * s;
		}
		PushAccel( accelC );

		// sacudón por impacto
		float maxH = MathF.Max( MathF.Abs( accelC.x ), MathF.Abs( accelC.y ) );
		if ( _data.ImpactThreshold <= maxH && _collision > 0f && _impactH < _collision )
		{
			_impactH = _collision;
			_impactHTime = 1f;
		}
		if ( _data.ImpactThreshold <= accelC.z )
		{
			float f = MWU.Clamp( (accelC.z - _data.ImpactThreshold) / (30f - _data.ImpactThreshold), 0f, 1f );
			if ( _impactV < f ) { _impactV = f; _impactVTime = 1f; }
		}

		var v9 = tw.Vectors[9];
		_up.SetDuration( tw.Durations[3], tw.Durations[3], tw.Durations[3] );
		_fov.Duration = tw.Durations[2];
		_look.SetDuration( tw.Durations[1], tw.Durations[1], tw.Durations[1] );
		_dir.SetDuration( v9[0] + _drift + _collision, v9[1] + _drift + _collision, v9[2] + _drift + _collision );
		_eye.SetDuration( tw.Durations[0], tw.Durations[0], tw.Durations[0] );

		_up.Update( dT );
		_fov.Update( dT );
		_eye.Update( dT );
		_look.Update( dT );
		_dir.Update( dT );

		var frame = ComputeDesired( pov, outside, tw, _snap );
		_snap = false;

		float sign = _lookBack ? -1f : 1f;
		var up = outside ? new Vector3( _up.X.Val, _up.Y.Val, 1f ) : _carUp;
		var eye = new Vector3( sign * _eye.X.Val, sign * _eye.Y.Val, _eye.Z.Val );
		var look = new Vector3( sign * _look.X.Val, sign * _look.Y.Val, _look.Z.Val );

		if ( _impactH > 0f && _impactHTime > 0f )
		{
			float f = _data.ImpactCurveH.Get( _impactHTime ) * _impactH * 0.25f;
			eye = new Vector3( eye.x * (1f - f), eye.y, eye.z ); // Breen 1.0.12: sin mutar un campo de Vector3
			look = new Vector3( look.x * (f + 1f), look.y, look.z ); // Breen 1.0.12: sin mutar un campo de Vector3
		}
		if ( _impactHTime > 0f ) _impactHTime -= dT;
		if ( _impactHTime <= 0f ) _impactH = 0f;
		if ( _impactV > 0f && _impactVTime > 0f )
			eye = new Vector3( eye.x, eye.y, eye.z * (1f - _data.ImpactCurveV.Get( _impactVTime ) * _impactV * 0.25f) ); // Breen 1.0.12: sin mutar un campo de Vector3
		if ( _impactVTime > 0f ) _impactVTime -= dT;
		if ( _impactVTime <= 0f ) _impactV = 0f;

		// cambio de marcha: la cámara se aleja/acerca un poco (CameraGearChangingCurve, 1,5 s)
		if ( outside )
		{
			float t = _now - _gearTime;
			if ( t < 1.5f )
			{
				float g = _data.GearCurve.Get( t );
				eye = new Vector3( eye.x + ((1f - MWU.Clamp( _speed * 0.01f, 0f, 1f )) * MathF.Abs( eye.x ) * 0.2f * g), eye.y, eye.z ); // Breen 1.0.12: sin mutar un campo de Vector3
			}
			else if ( _speed > 10f && _gearChanged )
				_gearTime = _now;
		}

		// cámara dentro de otro auto (FUN_004741f0): baja el ojo. No portado (_insideCarTime nunca se actualiza).
		bool dipping = false;
		if ( outside )
		{
			float f = MWU.Clamp( 1.2f - (_now - _insideCarTime) * 1.25f, 0f, 1.2f );
			if ( f > 1f ) f = 2f - f;
			eye = new Vector3( eye.x, eye.y, eye.z - (f * 0.9f) ); // Breen 1.0.12: sin mutar un campo de Vector3
			dipping = f > 0f;
		}

		var eyeW = frame.ToWorld( eye );
		var lookW = frame.ToWorld( look );

		// FOV: ftol, mitad, tan y atan (cuantiza a bAngle par)
		int fovB = (((int)_fov.Val & 0xFFFF) >> 1) << 1;
		FovDegrees = fovB * 360f / 65536f;

		if ( outside && WorldClearance && !dipping ) eyeW = Clearance( eyeW, frame );

		var rot = Rotation.LookAt( lookW - eyeW, up );
		var camPos = eyeW;
		// ApplyCameraShake( vista, &matriz ) va justo después de eCreateLookAtMatrix
		if ( CameraShake )
		{
			ApplyCameraShake( camPos, rot );
			camPos = _csPos;
			rot = _csRot;
		}
		if ( CameraNoise )
		{
			TerrainVelocityNoise( camPos, rot, outside, fovB );
			camPos = _noisePos;
			rot = _noiseRot;
		}

		_viewPos = camPos * MWSpace.MetersToInches;
		_viewRot = rot;
		_hasView = true;
		WorldPosition = _viewPos;
		WorldRotation = rot;
	}

	void PushAccel( Vector3 a )
	{
		// FUN_00478b70
		if ( _ringCount < _accelRing.Length ) _ringCount++;
		_ringSum -= _accelRing[_ringIdx];
		_ringSum += a;
		_accelRing[_ringIdx] = a;
		_accelAvg = _ringSum * (1f / _ringCount);
		if ( ++_ringIdx >= _accelRing.Length ) _ringIdx = 0;
	}

	/// <summary>FUN_0047cf00: destinos de ojo, mira, vector arriba y FOV en el marco del auto.</summary>
	MWCamFrame ComputeDesired( MWCamPovInfo pov, bool outside, MWCamTweakEntry tw, bool snap )
	{
		if ( _onGround ) _lastGrounded = _now;

		SetDirDesired( outside, snap );
		var frame = BuildFrame( outside );

		// aceleración promediada en el marco (la bandera +0xA0 del mover está activa para el auto del jugador)
		var accL = frame.InvDir( _accelAvg );

		float lag = pov.Lag / _zoom;   // GetPov: LAG / zoom
		float lat = pov.LatOffset;
		float height = pov.Height;
		if ( _topSpeed > 0f )
		{
			// FUN_0047ce80: tTable<bVector2>(5, 0, velocidad máxima)
			var k = _data.LagSpeedCurve.Get( _speed, _topSpeed );
			lag *= k[0];
			height *= k[1];
		}
		int angle = DegToBAngle( pov.Angle );
		float tan = BSin( angle ) / BCos( angle );

		float lookX, lookZ;
		if ( outside ) { lookX = 0f; lookZ = tan * lag + height; }
		else { lookZ = height - tan; lookX = lag + 1f; }

		var eyeDes = Clamp( Mul( accL, tw.Vectors[3] ), tw.Vectors[4], tw.Vectors[5] ) + new Vector3( lag, lat, height );
		_eye.SetValDesired( eyeDes );
		var lookDes = Clamp( Mul( accL, tw.Vectors[6] ), tw.Vectors[7], tw.Vectors[8] ) + new Vector3( lookX, 0f, lookZ );
		_look.SetValDesired( lookDes );

		var up = new Vector3( 0f, 0f, 1f );
		if ( pov.Tilting )
			up = Clamp( Mul( _accelAvg, tw.Vectors[0] ) + new Vector3( 0f, 0f, 1f ), tw.Vectors[1], tw.Vectors[2] );
		// APROXIMACIÓN: FUN_0047c440 (inclinarse lejos de autos cercanos a más de 5 m/s) no portado: no hay tráfico.
		up = up.Normal;
		_up.SetValDesired( up );

		int fov = DegToBAngle( pov.Fov );
		if ( outside && _nos && _speed > 0f ) fov += _data.NitroFovAdd;
		_fov.SetValDesired( fov & 0xFFFF );

		if ( snap || !outside )
		{
			_up.Snap();
			_fov.Snap();
			_eye.Snap();
			_look.Snap();
		}
		return frame;
	}

	/// <summary>FUN_0046b1f0: dirección de referencia de la cámara de afuera (suavizada con el cúbico +0x90).</summary>
	void SetDirDesired( bool outside, bool snap )
	{
		if ( !outside )
		{
			_dir.SetValDesired( _carFwd );
			_dir.Snap();
			return;
		}
		var v = _vel;
		float d = Vector3.Dot( v, _carFwd );
		if ( d < 0f ) v += _carFwd * (d * -2f);           // marcha atrás: se refleja hacia adelante
		float w = _data.DirectionWeight( _speed );          // 8 m/s → frente del auto, 13 m/s → velocidad
		v = (v.Length > 0f ? v.Normal : Vector3.Zero) * w + _carFwd * (1f - w);
		float air = MWU.Clamp( 1f - (_now - _lastGrounded) * 0.5f, 0f, 1f );
		v = new Vector3( v.x, v.y, ((1f - _carFwd.z * _carFwd.z) * air * v.z) ); // Breen 1.0.12: sin mutar un campo de Vector3
		_dir.SetValDesired( v );
		if ( snap ) _dir.Snap();
	}

	/// <summary>FUN_0046b410: marco de la cámara. Afuera: X = dirección suavizada, Y = Z0×X, Z = X×Y (sin
	/// normalizar Y/Z, como el juego). Adentro: la matriz del auto (dada vuelta si está boca abajo).</summary>
	MWCamFrame BuildFrame( bool outside )
	{
		var f = new MWCamFrame { P = _pos };
		if ( outside )
		{
			var x = _dir.Val;
			f.X = x.Length > 0f ? x.Normal : _carFwd;
			f.Y = Vector3.Cross( new Vector3( 0f, 0f, 1f ), f.X );
			f.Z = Vector3.Cross( f.X, f.Y );
		}
		else
		{
			f.X = _carFwd;
			f.Y = _carLeft;
			f.Z = _carUp;
			if ( _carUp.z < 0f ) { f.Y = -f.Y; f.Z = -f.Z; }
		}
		return f;
	}

	static Vector3 Mul( Vector3 a, float[] s ) => new Vector3( a.x * s[0], a.y * s[1], a.z * s[2] );

	/// <summary>FUN_0046ae40: clamp por componente (primero máx con mín, después mín con máx).</summary>
	static Vector3 Clamp( Vector3 v, float[] lo, float[] hi )
	{
		float x = MathF.Min( MathF.Max( v.x, lo[0] ), hi[0] );
		float y = MathF.Min( MathF.Max( v.y, lo[1] ), hi[1] );
		float z = MathF.Min( MathF.Max( v.z, lo[2] ), hi[2] );
		return new Vector3( x, y, z );
	}

	// ------------------------------------------------------------------ ruido

	/// <summary>FUN_0047bec0 (TerrainVelocityNoise) + FUN_00467420 (aplicación del ruido).</summary>
	// resultado de TerrainVelocityNoise (en .csx no hay ref)
	Vector3 _noisePos;
	Rotation _noiseRot;
	float[] _noise = new float[4];

	void TerrainVelocityNoise( Vector3 camPos, Rotation rot, bool outside, int fovB )
	{
		var tn = _data.TerrainNoiseCurve.Get( _speed );
		string surf = Surface ?? "";
		var sn = _data.SurfaceCameraNoise != null && _data.SurfaceCameraNoise.ContainsKey( surf ) ? _data.SurfaceCameraNoise[surf] : new float[] { 0f, 0f };

		float speedAmp = tn[0] * _data.TerrainScale[_povUsed];
		// +0xBE carrera de aceleración (drag): ×1,5 — no hay modo drag en el port
		float speedFreq = tn[2];
		if ( _speed > 5f )
		{
			float a = MWU.Clamp( Vector3.Dot( _carFwd, _accel ), 0f, 20f );
			speedAmp = a * 0.05f * 0.15f + speedAmp;
			speedFreq = (0.5f - tn[2]) * a * 0.05f + tn[2];
		}
		if ( _overRev ) { speedAmp += 0.15f; speedFreq *= 0.7f; }
		if ( _nos && _speed > 5f ) { speedAmp = 0.3f; speedFreq = 2f; }
		if ( _brake && _speed > 5f ) { speedAmp = 0.3f; speedFreq = 5f; }
		float terrAmp = tn[1] * sn[0] * _data.TerrainScale2[_povUsed];
		float terrFreq = tn[3] * sn[1];
		if ( !outside ) { speedAmp *= 0.25f; terrAmp *= 0.25f; }

		var p = _data.TerrainNoise;
		var n = _noise;
		for ( int k = 0; k < 4; k++ )
		{
			float f1 = p[k] * speedFreq, a1 = p[4 + k] * speedAmp;
			float f2 = p[8 + k] * terrFreq, a2 = p[12 + k] * terrAmp;
			n[k] = Fractal( f2 * _now ) * a2 + Fractal( f1 * _now ) * a1;
		}

		// FUN_00467420: matriz identidad con fila 3 = (x, y, 0), eRotateX( z ), eRotateY( w ) (grados → bAngle y
		// escalados por el FOV, FUN_004673c0) y W2C = W2C · ruido: lo mismo que ApplyCameraShake.
		ApplyCamSpace( camPos, rot, new Vector3( n[0], n[1], 0f ), NoiseAngle( n[2], fovB ), NoiseAngle( n[3], fovB ) );
		_noisePos = _csPos;
		_noiseRot = _csRot;
	}

	/// <summary>FUN_004673c0: ángulo (bAngle) escalado por el FOV actual respecto al de referencia (60°).</summary>
	float NoiseAngle( float deg, int fovB )
	{
		int b = ((int)(deg * 65536f) / 360) & 0xFFFF;
		float x = BSin( b ) * BSin( fovB >> 1 ) / BSin( _data.NoiseReferenceFov >> 1 );
		return MathF.Asin( MWU.Clamp( x, -1f, 1f ) ) * (65536f / (2f * MathF.PI));
	}

	// ------------------------------------------------------------------ sacudón (tShaker)

	/// <summary>Sacudón por aceleración (MaybeCameraShake + ApplyCameraShake). Apagarlo es solo para pruebas.</summary>
	public bool CameraShake { get; set; } = true;

	// tShaker CameraShakers[0] (0x925aa0): magnitud +0x0, envolvente +0x10, tiempo +0x14, duración +0x18, frecuencia +0x1C
	Vector3 _shakeMag;
	bool _shakeActive;
	float _shakeTime, _shakeDur, _shakeFreq;
	Vector3 _csPos;
	Rotation _csRot;

	/// <summary>MaybeCameraShake @ 0064c5f0: v = aceleración·(0,7; 0,7; 1); si |v| ≥ 100 (tope 600),
	/// f = (|v| − 100)·0,002 y amplitud = f·0,3 + 0,1; si la envolvente actual vale menos, arranca el tShaker
	/// (FUN_0064c1d0): magnitud = normalizar(v)·amplitud·(−1), duración f·0,4 + 0,3 s, frecuencia 11,74.</summary>
	void MaybeCameraShake( Vector3 accel )
	{
		var c = _data.CameraShake;
		if ( c == null ) return;
		var v = new Vector3( c.AccelScale[0] * accel.x, c.AccelScale[1] * accel.y, c.AccelScale[2] * accel.z );
		float m = v.Length;
		if ( !(c.Threshold <= m) ) return;
		if ( c.Max < m ) m = c.Max;
		float f = (m - c.Threshold) * c.RangeScale;
		float amp = f * c.AmpScale + c.AmpBase;
		float cur = _shakeActive ? c.EnvelopeValue( _shakeTime ) : 0f;
		if ( !(cur < amp) ) return;
		var dir = v.Length > 0f ? v.Normal * amp : Vector3.Zero; // bNormalize( out, v, amp )
		_shakeMag = dir * c.MagScale;
		_shakeActive = true;
		_shakeTime = 0f;
		_shakeDur = f * c.DurationScale + c.DurationBase;
		_shakeFreq = c.Frequency;
	}

	/// <summary>UpdateCameraShakers @ 0064c2d0: tiempo += dT / duración; fuera de la envolvente se apaga.</summary>
	void UpdateCameraShakers( float dT )
	{
		var c = _data.CameraShake;
		if ( !_shakeActive || c == null ) return;
		_shakeTime = dT / _shakeDur + _shakeTime;
		var e = c.Envelope;
		if ( _shakeTime < e[0][0] || e[e.Length - 1][0] <= _shakeTime ) _shakeActive = false;
	}

	/// <summary>tShaker::GetValue @ 0064c270: 0 cuando ftol(frecuencia·tiempo) es impar (parpadea); si no,
	/// magnitud·envolvente(tiempo).</summary>
	Vector3 ShakerValue()
	{
		var c = _data.CameraShake;
		float env = 0f;
		int b = (int)(_shakeFreq * _shakeTime);
		if ( (b & 1) == 0 && _shakeActive ) env = c.EnvelopeValue( _shakeTime );
		return _shakeMag * env;
	}

	/// <summary>ApplyCameraShake @ 0064c420: t = valor del tShaker pasado al espacio de la cámara (eMulVector con w = 0),
	/// matriz = T(t)·Rx( (t.y + t.z)·−1200 )·Ry( t.x·2000 )·Rz( (t.x + t.y)·0 ) en bAngle, y W2C = W2C · matriz.</summary>
	void ApplyCameraShake( Vector3 eye, Rotation rot )
	{
		_csPos = eye;
		_csRot = rot;
		var c = _data.CameraShake;
		if ( c == null || !_shakeActive ) return;
		var s = ShakerValue();
		var R = rot.Right;
		var D = -rot.Up;
		var F = rot.Forward;
		var t = new Vector3( Vector3.Dot( s, R ), Vector3.Dot( s, D ), Vector3.Dot( s, F ) );
		float a = (int)((t.y + t.z) * c.RotScale[0]);
		float b = (int)(t.x * c.RotScale[1]);
		// RotScale[2] (eRotateZ) vale 0 en el exe: el giro en Z es la identidad
		ApplyCamSpace( eye, rot, t, a, b );
	}

	/// <summary>
	/// W2C' = W2C · T(t)·Rx(a)·Ry(b) con la convención de EA (filas, v·M): espacio de cámara de eCreateLookAtMatrix
	/// = X derecha, Y abajo, Z adelante; eRotateX = [1,0,0; 0,c,s; 0,−s,c], eRotateY = [c,0,−s; 0,1,0; s,0,c]
	/// (D3DXMatrixMultiply(out, m, R)). Un punto queda en (p + t)·M, así que la cámara se corre −t y sus ejes nuevos
	/// son e'_k = Σ_j M[j][k]·e_j. a y b en bAngle. Resultado en _csPos/_csRot.
	/// </summary>
	void ApplyCamSpace( Vector3 eye, Rotation rot, Vector3 t, float a, float b )
	{
		var R = rot.Right;
		var D = -rot.Up;
		var F = rot.Forward;
		float ca = BCos( a ), sa = BSin( a ), cb = BCos( b ), sb = BSin( b );
		// M = Rx·Ry: fila 0 = (cb, 0, −sb), fila 1 = (sa·sb, ca, sa·cb), fila 2 = (ca·sb, −sa, ca·cb)
		var down = D * ca - F * sa;
		var fwd = R * -sb + D * (sa * cb) + F * (ca * cb);
		_csPos = eye - (R * t.x + D * t.y + F * t.z);
		_csRot = Rotation.LookAt( fwd, -down );
	}

	/// <summary>FUN_00467350: 6 octavas de ruido de valor (frecuencia ×2, amplitud ×0,5).</summary>
	static float Fractal( float x )
	{
		float sum = 0f, freq = 1f, amp = 1f;
		for ( int i = 0; i < 6; i++ )
		{
			sum = ValueNoise( freq * x ) * amp + sum;
			freq += freq;
			amp *= 0.5f;
		}
		return sum;
	}

	/// <summary>FUN_00467290: ruido de valor 1D con el hash entero clásico, interpolación lineal.</summary>
	static float ValueNoise( float x )
	{
		int i = (int)x;
		float frac = x - i;
		return Hash( i + 1 ) * frac + (1f - frac) * Hash( i );
	}

	static float Hash( int i )
	{
		uint n = (uint)i;
		n = (n << 13) ^ n;
		uint h = ((n * n * 0x3D73u + 0xC0AE5u) * n + 0xD208DD0Du) & 0x7FFFFFFFu;
		return 1f - h * 9.313226e-10f;
	}

	// ------------------------------------------------------------------ mundo y render

	/// <summary>APROXIMACIÓN de FUN_00470fe0: que el ojo no atraviese paredes ni quede bajo el suelo (≥ 0,25 m).
	/// El juego usa WCollider/WWorldPos del mundo de MW y re-apunta para mantener el auto en el mismo punto de la
	/// pantalla; acá se traza en s&box y se sigue mirando al mismo punto.</summary>
	Vector3 Clearance( Vector3 eyeW, MWCamFrame frame )
	{
		float m2i = MWSpace.MetersToInches;
		var from = (_pos + _carUp * Target.HalfExtentsMeters.y) * m2i;
		var to = eyeW * m2i;
		var tr = Scene.Trace.Ray( from, to ).IgnoreGameObjectHierarchy( Target.GameObject ).Run();
		if ( tr.Hit )
		{
			var dir = (to - from).Normal;
			eyeW = (tr.EndPosition - dir * (0.1f * m2i)) / m2i;
		}
		var down = Scene.Trace.Ray( eyeW * m2i + Vector3.Up * (2f * m2i), eyeW * m2i - Vector3.Up * (10f * m2i) )
			.IgnoreGameObjectHierarchy( Target.GameObject ).Run();
		if ( down.Hit )
		{
			float floor = down.EndPosition.z / m2i;
			if ( eyeW.z < floor + 0.25f ) eyeW.z = floor + 0.25f;
		}
		return eyeW;
	}

	void ApplyFov( CameraComponent cam, float hFovDeg )
	{
		if ( HorPlusFov )
		{
			// FOV vertical que tenía el juego en 4:3
			cam.FovAxis = CameraComponent.Axis.Vertical;
			cam.FieldOfView = 2f * MathF.Atan( MathF.Tan( hFovDeg * MathF.PI / 360f ) * 0.75f ) * 180f / MathF.PI;
		}
		else
		{
			cam.FovAxis = CameraComponent.Axis.Horizontal;
			cam.FieldOfView = hFovDeg;
		}
	}

	/// <summary>RenderCarPOV__16CubicCameraMover: con paragolpes (y capó mirando atrás) el juego no dibuja el auto
	/// propio. Una etiqueta propia de este cliente en el GameObject de cada ModelRenderer del auto (las piezas las crea
	/// MWCarModel en cada cliente) y la cámara la excluye; además RenderType = Off para que tampoco proyecte sombra.
	/// Se repite cada cuadro mientras dura y se restaura al salir.
	/// Ojo: RenderType = Off solo apaga la sombra (el modelo se sigue dibujando), y en .csx no se pueden tocar las
	/// etiquetas del SceneObject (SceneObjectTags no está habilitado para scripts, como hace CameraViewSystem).</summary>
	void ApplyCarVisibility( CameraComponent camera )
	{
		bool render = _povUsed >= 2 && _povUsed <= 6 ? true : (_povUsed == 1 ? !_lookBack : false);
		if ( render )
		{
			if ( _hidingCar ) SetCarHidden( false );
			return;
		}
		_hideCamera = camera;
		SetCarHidden( true );
	}

	string _hideTag;
	string HideTag()
	{
		// única por cliente: si las etiquetas viajaran por red, la cámara de otro no ocultaría este auto
		if ( _hideTag == null )
		{
			var id = Connection.Local != null ? Connection.Local.Id.ToString( "N" ).Substring( 0, 8 ) : "local";
			_hideTag = "mwhide" + id;
		}
		return _hideTag;
	}
	CameraComponent _hideCamera;

	// ModelRenderer ocultados y su RenderType original (para devolverlo)
	List<ModelRenderer> _hidden = new List<ModelRenderer>();
	List<ModelRenderer.ShadowRenderType> _hiddenType = new List<ModelRenderer.ShadowRenderType>();

	void SetCarHidden( bool hide )
	{
		if ( !hide )
		{
			for ( int i = 0; i < _hidden.Count; i++ )
			{
				var mr = _hidden[i];
				if ( !mr.IsValid() ) continue;
				mr.RenderType = _hiddenType[i];
				mr.GameObject.Tags.Remove( HideTag() );
			}
			_hidden.Clear();
			_hiddenType.Clear();
			if ( _hideCamera.IsValid() ) _hideCamera.RenderExcludeTags.Remove( HideTag() );
			_hideCamera = null;
			_hidingCar = false;
			return;
		}

		_hidingCar = true;
		if ( _hideCamera.IsValid() ) _hideCamera.RenderExcludeTags.Add( HideTag() );
		if ( !Target.IsValid() ) return;
		foreach ( var mr in Target.GameObject.Components.GetAll<ModelRenderer>( FindMode.EnabledInSelfAndDescendants ) )
		{
			// el jugador sentado cuelga del asiento: su cuerpo no es parte del auto (Sandbox lo maneja)
			if ( mr.Components.GetInAncestorsOrSelf<Player>().IsValid() ) continue;
			if ( !_hidden.Contains( mr ) )
			{
				_hidden.Add( mr );
				_hiddenType.Add( mr.RenderType );
			}
			mr.RenderType = ModelRenderer.ShadowRenderType.Off;
			if ( !mr.GameObject.Tags.Has( HideTag() ) ) mr.GameObject.Tags.Add( HideTag() );
		}
	}

	protected override void OnDisabled()
	{
		if ( _hidingCar ) SetCarHidden( false );
	}
}

/// <summary>Marco de la cámara (en Code/MW es el struct anidado MWChaseCamera.Frame).</summary>
public sealed class MWCamFrame
{
	public Vector3 X, Y, Z, P;
	public Vector3 ToWorld( Vector3 l ) => P + X * l.x + Y * l.y + Z * l.z;
	// eInvertTransformationMatrix: se usa la traspuesta (el marco de afuera no es exactamente ortonormal, ver
	// BuildFrame; la diferencia es mínima)
	public Vector3 InvDir( Vector3 w ) => new Vector3( Vector3.Dot( w, X ), Vector3.Dot( w, Y ), Vector3.Dot( w, Z ) );
}

