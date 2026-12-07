using System;
using System.Collections.Generic;

/// <summary>
/// Auto con el manejo de NFS: Most Wanted. Une la simulación portada (MWEngineRacer + MWSuspensionRacer,
/// en espacio MW) con el Rigidbody de s&box:
///
///  1. la simulación de MW corre en pasos fijos de 1/60 s, como el juego (Scheduler::Init(0x3c888889) en
///     InitializeEverything): motor, suspensión y RigidBody::DoIntegration (velocidades y pose) con su propio estado;
///  2. Sandbox corre el paso fijo a 50 Hz, así que en cada paso de s&box se corren los pasos de 1/60 que tocan y se
///     le da al Rigidbody la velocidad que lo lleva a la pose de MW interpolada en ese instante;
///  3. s&box mueve el cuerpo y resuelve los choques: si cambia la velocidad pedida, hubo contacto y el estado de MW
///     se resincroniza con la pose y velocidad de s&box (tarea 14).
///
/// El Rigidbody va sin gravedad ni amortiguación: la gravedad (rigidbodyspecs.GRAVITY) la aplica la simulación.
/// </summary>
[Title( "MW Vehicle" )]
[Category( "NFSMW" )]
[Icon( "directions_car" )]
public sealed class MWVehicle : Component
{
	/// <summary>Definición del auto (ranura Handling = estadísticas; las generan tools/make_carspec.py y make_addon_data.py).</summary>
	public MWCarDefinition Definition { get; private set; }

	/// <summary>
	/// Medias dimensiones de la caja del auto en metros (X ancho, Y alto, Z largo), como RigidBody::mDimension.
	/// TODO: sacarlas de la geometría del auto en CARS/ en vez de estimarlas. Las pone MWCarModel desde la definición
	/// (MWCarDefinition.FitPhysicsBox / HalfExtents).
	/// </summary>
	public Vector3 HalfExtentsMeters { get; set; } = new Vector3( 0.95f, 0.62f, 2.25f );

	public bool AutomaticShift { get; set; } = true;
	public bool StabilityControl { get; set; } = true;
	public bool ShowDebug { get; set; } = false;
	public bool ShowForces { get; set; } = false;

	public MWCarSpec Spec { get; private set; }
	public MWEngineRacer Engine { get; private set; }
	public MWSuspensionRacer Suspension { get; private set; }
	public MWBody Body { get; private set; }
	public MWVehicleContext Context { get; private set; }

	/// <summary>
	/// Si tiene valor, reemplaza el teclado/mando (gas/freno/dirección ya en "espacio de jugador",
	/// antes de auto-reversa y auto-freno). Pensado para maniobras de prueba repetibles.
	/// </summary>
	public MWInputControls OverrideControls { get; set; }

	/// <summary>
	/// Lee teclado/mando de este cliente. En el addon de Sandbox (tarea 15) va apagado: los controles llegan del
	/// asiento por <see cref="OverrideControls"/> y, sin conductor, el auto queda con freno de mano.
	/// </summary>
	public bool ReadLocalInput { get; set; } = true;

	/// <summary>
	/// Lo sostiene la physgun de Sandbox (lo pone MWSandboxCar). Mientras tanto la simulación de MW se pausa y el
	/// Rigidbody queda en manos de s&amp;box: sacudirlo no dispara la detección de choques en cada paso. Al soltarlo se
	/// resincroniza desde la pose de s&amp;box. No es del juego (en MW no hay physgun).
	/// </summary>
	public bool PhysgunHeld { get; set; }
	/// <summary>Depuración (multijugador 03): el dueño hace como un cliente que mira el auto de otro (no simula y
	/// aplica MWNetState). Sirve para ver desde el editor, que es el host, el camino de los proxies.</summary>
	public bool DebugAsProxy { get; set; }

	/// <summary>
	/// Hay alguien al volante (multijugador 04). Lo pone MWSandboxCar en todos los clientes según el asiento; sin
	/// MWSandboxCar (juego de pruebas) queda en true. Sin conductor el auto es un objeto físico normal de s&amp;box
	/// (<see cref="Parked"/>): no corre la simulación de MW, ni la detección de choques, ni MWNetState.Capture.
	/// No es del juego (en MW no hay autos vacíos que se puedan empujar).
	/// </summary>
	public bool HasDriver { get; set; } = true;
	/// <summary>Sin conductor: el Rigidbody está en modo s&amp;box (gravedad y amortiguación del prefab).</summary>
	public bool IsParked => _parked;
	/// <summary>
	/// Al bajarse con el auto casi quieto (&lt; 1 m/s), segundos que queda inmóvil (Rigidbody.MotionEnabled apagado). El
	/// jugador de Sandbox sale desde dentro de la caja del auto (el asiento queda bajo el piso, ver MWSandboxCar) y lo
	/// empujaba al separarse: el auto se mecía hasta ~15°. APROXIMACIÓN: no es del juego.
	/// </summary>
	public float ExitHoldSeconds { get; set; } = 0.5f;

	/// <summary>Velocidad en km/h (para HUD).</summary>
	public float SpeedKph => Context is null ? 0f : MWU.MPS2KPH( Context.Speed );

	Rigidbody _rb;
	BoxCollider _collider;
	float _simTime;
	bool _hadCollision;
	Vector3 _lastSetVel; // velocidad (s&box) que se le dio al Rigidbody en el paso anterior
	Vector3 _lastSetAng; // velocidad angular (s&box) que se le dio al Rigidbody en el paso anterior
	bool _hasLastSetVel;

	/// <summary>Paso de la simulación del juego: Sim::GetTimeStep = 1/60 s (PC: Scheduler::Init(0x3c888889)).</summary>
	public const float SimTimeStep = 0.016666668f;
	float _simDebt;            // tiempo real de s&box todavía no simulado (<= 0: la simulación va adelantada)
	bool _synced;              // el estado de MW está alineado con el Rigidbody
	MWBasis _prevMatrix;         // estado de MW un paso antes (para interpolar)
	Vector3 _prevLinearVel;
	Vector3 _prevAngularVel;
	float _interp = 1f;        // posición del instante real entre el paso anterior y el actual (0..1)

	/// <summary>Pasos de 1/60 s corridos en el último paso fijo de s&box (depuración).</summary>
	public int LastSimSteps { get; private set; }
	/// <summary>Contactos detectados (resincronizaciones con s&box) desde que apareció el auto (depuración).</summary>
	public int ContactCount { get; private set; }
	/// <summary>Distancia (pulgadas) entre la pose pedida al Rigidbody y la que quedó, en el último paso (depuración).</summary>
	public float PoseError { get; private set; }
	Vector3 _expectedPos;
	MWNetState _net;
	bool _wasProxy;
	bool _takeNetVelocity;
	Rotation _expectedRot;

	// multijugador 04: auto sin conductor
	bool _parked;
	bool _parkedOwner;         // en el último paso estacionado este cliente era el dueño
	bool _rbParkedMode;        // el Rigidbody está en modo s&box
	bool _sboxGravity;         // valores del Rigidbody en el prefab (los de s&box)
	float _sboxLinearDamping;
	float _sboxAngularDamping;
	bool _wasDriven;           // tuvo conductor desde la última vez que se estacionó (para la espera al bajarse)
	float _exitHold;           // segundos que el auto vacío queda inmóvil mientras sale el jugador
	bool _resumeFromSbox;      // al volver a simular: reiniciar motor y suspensión desde la pose y velocidad estimada
	// velocidad estimada mientras no se simula aquí (ejes MW): del Rigidbody si es dueño, si no de la pose recibida
	Vector3 _estLinVel;
	Vector3 _estAngVel;
	bool _hasEstPose;
	Vector3 _estPos;
	Rotation _estRot;

	protected override void OnStart()
	{
		Definition = MWCarDefinition.Find( this );
		string handling = MWCarDefinition.SlotOf( this, "Handling" );
		if ( handling == null ) { Enabled = false; return; }
		Spec = MWCarSpec.Load( handling, Definition.Label );
		if ( Spec == null ) { Enabled = false; return; } // estadísticas inválidas: el error ya está en la consola (tarea 07)
		_net = Components.Get<MWNetState>();

		Context = new MWVehicleContext { AutomaticShift = AutomaticShift, StabilityControl = StabilityControl };
		Body = new MWBody { Gravity = Spec.Gravity };
		var dim = new Vector3( HalfExtentsMeters.x, HalfExtentsMeters.y, HalfExtentsMeters.z );
		var ts = Spec.TensorScale;
		Body.SetupInertia( Spec.Mass, dim, new Vector3( ts[0], ts[1], ts[2] ) );
		ReadBodyFromSbox();

		Engine = new MWEngineRacer( Spec, Context );
		Suspension = new MWSuspensionRacer( Spec, Body, Context, this );
		Engine.Suspension = Suspension;
		Suspension.Transmission = Engine;

		SetupRigidbody();
		if ( !IsProxy ) SetVehicleOnGround();
	}

	void SetupRigidbody()
	{
		_collider = Components.GetOrCreate<BoxCollider>();
		_collider.Scale = new Vector3( HalfExtentsMeters.z * 2f, HalfExtentsMeters.x * 2f, HalfExtentsMeters.y * 2f ) * MWSpace.MetersToInches;
		_collider.Center = Vector3.Zero;

		_rb = Components.GetOrCreate<Rigidbody>();
		_sboxGravity = _rb.Gravity;
		_sboxLinearDamping = _rb.LinearDamping;
		_sboxAngularDamping = _rb.AngularDamping;
		_rb.Gravity = false;
		_rb.LinearDamping = 0f;
		_rb.AngularDamping = 0f;
		_rb.MassOverride = Spec.Mass;
		_rb.CollisionEventsEnabled = true;
		_rb.StartAsleep = false;

		// tensor MW (local x derecha, y arriba, z adelante; kg·m²) -> s&box (x adelante, y izquierda, z arriba; kg·in²)
		float in2 = MWSpace.MetersToInches * MWSpace.MetersToInches;
		var I = Body.InertiaTensor;
		_rb.InertiaTensor = new Vector3( I.z, I.x, I.y ) * in2;
		_rb.OverrideMassCenter = true;
	}

	void ReadBodyFromSbox()
	{
		Body.Matrix = MWSpace.ToBasis( WorldRotation, WorldPosition );
		if ( _rb.IsValid() )
		{
			Body.LinearVel = MWSpace.ToMW( _rb.Velocity );
			Body.AngularVel = MWSpace.AngularToMW( _rb.AngularVelocity );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( Spec is null || !_rb.IsValid() ) return;
		// Multijugador 04: sin conductor no hay simulación de MW (ni choques, ni reinicio, ni estado de red)
		if ( !HasDriver ) { Parked( Time.Delta ); return; }
		if ( _parked ) LeaveParked();
		_wasDriven = true;
		// Red (tarea 15): simula solo el dueño del objeto (quien maneja; sin conductor, el host). Los demás reciben la
		// pose de s&box y el estado de MWNetState, que se carga en los objetos de simulación sin simular.
		if ( IsProxy || DebugAsProxy )
		{
			_wasProxy = true;
			TrackPoseVelocity( Time.Delta );
			if ( _net.IsValid() ) _net.ApplyTo( this, Time.Delta );
			return;
		}
		_hasEstPose = false;
		if ( _wasProxy )
		{
			// recién recibió la propiedad (alguien se subió): arranca desde la pose de s&box y la velocidad estimada de la
			// pose recibida mientras era proxy (el Rigidbody de un proxy no la tiene, y MWNetState trae la del auto vacío)
			_wasProxy = false;
			_synced = false;
			_takeNetVelocity = true;
			if ( _net.IsValid() ) _net.ResetSmoothing();
		}
		if ( PhysgunHeld ) { _synced = false; _hasLastSetVel = false; return; }

		float dT = Time.Delta;

		// s&box duerme el cuerpo al quedar quieto y congela la pose (la suspensión no llega al equilibrio y el auto
		// queda inclinado como frenó). La simulación de MW corre siempre: se mantiene despierto (tarea 14).
		if ( _rb.Sleeping ) _rb.Sleeping = false;

		if ( !_synced )
		{
			SyncFromSbox();
			if ( _takeNetVelocity )
			{
				Body.LinearVel = _prevLinearVel = _estLinVel;
				Body.AngularVel = _prevAngularVel = _estAngVel;
			}
			_takeNetVelocity = false;
			if ( _resumeFromSbox ) ResumeSimulation();
		}
		else if ( !DetectCollision() ) DetectTeleport();

		HandlePressedInput();

		// pasos de 1/60 s hasta alcanzar (o pasar apenas) el instante real del fin de este paso de s&box
		_simDebt += dT;
		int steps = 0;
		while ( _simDebt > 0f && steps < 4 )
		{
			_prevMatrix = Body.Matrix.Copy();
			_prevLinearVel = Body.LinearVel;
			_prevAngularVel = Body.AngularVel;
			SimulateStep( SimTimeStep );
			_simDebt -= SimTimeStep;
			steps++;
		}
		if ( _simDebt > 0f ) _simDebt = 0f; // muy atrasado: se descarta el tiempo que no se simuló
		LastSimSteps = steps;
		_interp = steps > 0 ? (SimTimeStep + _simDebt) / SimTimeStep : 1f;

		DriveRigidbody( dT );
		if ( _net.IsValid() ) _net.Capture( this );
	}

	/// <summary>
	/// Un paso de la simulación del juego (orden de Sim: RigidBody::OnBeginFrame -> behaviors engine, suspension ->
	/// DoIntegration del paso siguiente; aquí la integración va al final del mismo paso, que es lo mismo).
	/// </summary>
	void SimulateStep( float dT )
	{
		_simTime += dT;
		Body.HasHadCollision = _hadCollision;
		_hadCollision = false;
		UpdateBodyGroundNormal();

		Context.SimTime = _simTime;
		Context.Speed = MWV3.Dot( Body.LinearVel, Body.Matrix.Forward );
		Context.AbsoluteSpeed = Body.LinearVel.Length;
		Context.AutomaticShift = AutomaticShift;
		Context.StabilityControl = StabilityControl;

		var controls = ReadInput();
		Engine.Controls = controls;
		Suspension.Controls = controls;

		// RigidBody::OnBeginFrame (gravedad) y luego los behaviors en el orden de BEHAVIOR_ORDER: engine, suspension
		Body.BeginFrame();
		Engine.Simulate( dT );
		Suspension.Simulate( dT );
		Body.IntegrateVelocities( dT );
		Body.IntegratePose( dT );
		// el contacto de carrocería con el suelo de DetectCollision vale para el primer paso después del choque
		// (antes se borraba en UpdateBodyGroundNormal antes de que la suspensión lo leyera)
		Body.InGroundContact = false;
	}

	// ------------------------------------------------------------------ sin conductor (multijugador 04)
	/// <summary>
	/// Auto vacío: objeto físico normal de s&amp;box. El Rigidbody vuelve a la gravedad y la amortiguación del prefab y
	/// s&amp;box lo mueve (empujones, otros autos, physgun, autos apilados). Aquí solo se carga un estado de reposo en los
	/// objetos de simulación para que el modelo, las ruedas y los efectos lo lean (MWNetState.ApplyParked, igual en todos
	/// los clientes, sin red). Al pasar a ser dueño (el host, cuando se baja el conductor) se le da al Rigidbody la
	/// última velocidad que mandó el conductor y se escribe una vez el estado de reposo en MWNetState.
	/// APROXIMACIÓN: no es del juego (en MW un auto sin conductor no existe como objeto físico).
	/// </summary>
	void Parked( float dT )
	{
		bool owner = !IsProxy;
		if ( !_parked )
		{
			_parked = true;
			_parkedOwner = false;
			_synced = false;
			_hasLastSetVel = false;
			_simDebt = 0f;
			OverrideControls = null;
		}
		SetRigidbodyParked( true );
		if ( owner && !_parkedOwner )
		{
			// recién es dueño del auto vacío: si lo simulaba otro, el Rigidbody de aquí no tiene su velocidad
			if ( _wasProxy && _net.IsValid() )
			{
				_rb.Velocity = MWSpace.ToSbox( _net.LinVel );
				_rb.AngularVelocity = MWSpace.AngularToSbox( _net.AngVel );
			}
			_wasProxy = false;
			if ( _net.IsValid() ) _net.WriteParked( this );
			if ( _wasDriven && _rb.Velocity.Length * MWSpace.InchesToMeters < 1f ) _exitHold = ExitHoldSeconds;
			_wasDriven = false;
		}
		if ( owner && _exitHold > 0f )
		{
			_exitHold -= dT;
			bool hold = _exitHold > 0f;
			if ( hold ) { _rb.Velocity = Vector3.Zero; _rb.AngularVelocity = Vector3.Zero; }
			_rb.MotionEnabled = !hold;
		}
		_parkedOwner = owner;
		if ( !owner ) _wasProxy = true;

		if ( owner )
		{
			_estLinVel = MWSpace.ToMW( _rb.Velocity );
			_estAngVel = MWSpace.AngularToMW( _rb.AngularVelocity );
			_hasEstPose = false;
		}
		else TrackPoseVelocity( dT );

		if ( _net.IsValid() ) _net.ApplyParked( this, _estLinVel, _estAngVel, dT );
	}

	/// <summary>Se subió alguien: el Rigidbody vuelve al modo de MW y la simulación arranca desde s&amp;box.</summary>
	void LeaveParked()
	{
		_parked = false;
		_parkedOwner = false;
		SetRigidbodyParked( false );
		if ( _exitHold > 0f ) { _exitHold = 0f; _rb.MotionEnabled = true; }
		_synced = false;
		_takeNetVelocity = true;
		_resumeFromSbox = true;
		if ( _net.IsValid() ) _net.ResetSmoothing();
	}

	void SetRigidbodyParked( bool parked )
	{
		if ( _rbParkedMode == parked ) return;
		_rbParkedMode = parked;
		_rb.Gravity = parked ? _sboxGravity : false;
		_rb.LinearDamping = parked ? _sboxLinearDamping : 0f;
		_rb.AngularDamping = parked ? _sboxAngularDamping : 0f;
		if ( !parked && _rb.Sleeping ) _rb.Sleeping = false;
	}

	/// <summary>
	/// Primer paso simulado tras el auto vacío: la suspensión toma la compresión del suelo (MWSuspensionRacer::Reset) y
	/// motor y ruedas la velocidad actual (MatchSpeed, como PVehicle::SetSpeed), no lo que quedó de antes.
	/// </summary>
	void ResumeSimulation()
	{
		_resumeFromSbox = false;
		Suspension.Reset();
		float speed = MWV3.Dot( Body.LinearVel, Body.Matrix.Forward );
		Context.Speed = speed;
		Context.AbsoluteSpeed = Body.LinearVel.Length;
		Engine.MatchSpeed( speed );
		Suspension.MatchSpeed( speed );
	}

	/// <summary>
	/// Velocidad (MW) de la pose recibida, para cuando este cliente pase a simular el auto (el Rigidbody de un proxy no
	/// la tiene). APROXIMACIÓN: diferencia de poses entre pasos fijos, suavizada (~100 ms).
	/// </summary>
	void TrackPoseVelocity( float dT )
	{
		var pos = WorldPosition;
		var rot = WorldRotation;
		if ( _hasEstPose && dT > 0f )
		{
			var lin = MWSpace.ToMW( (pos - _estPos) / dT );
			var ang = MWSpace.AngularToMW( AngularVelocityBetween( _estRot, rot, dT ) );
			float k = 1f - MathF.Exp( -dT * 10f );
			_estLinVel = Vector3.Lerp( _estLinVel, lin, k );
			_estAngVel = Vector3.Lerp( _estAngVel, ang, k );
		}
		_estPos = pos;
		_estRot = rot;
		_hasEstPose = true;
	}

	/// <summary>Velocidad angular (s&amp;box, rad/s) que lleva de una rotación a otra en dT.</summary>
	static Vector3 AngularVelocityBetween( Rotation from, Rotation to, float dT )
	{
		var dq = to * from.Inverse;
		float qw = dq.w;
		float qx = dq.x;
		float qy = dq.y;
		float qz = dq.z;
		if ( qw < 0f ) { qw = -qw; qx = -qx; qy = -qy; qz = -qz; }
		float sinHalf = MathF.Sqrt( qx * qx + qy * qy + qz * qz );
		if ( sinHalf <= 1e-7f ) return Vector3.Zero;
		float angle = 2f * MathF.Atan2( sinHalf, qw );
		return new Vector3( qx, qy, qz ) * (angle / sinHalf / dT);
	}

	/// <summary>Toma pose y velocidades del Rigidbody como estado de MW (al aparecer, reiniciar o tras un choque).</summary>
	void SyncFromSbox()
	{
		ReadBodyFromSbox();
		_prevMatrix = Body.Matrix.Copy();
		_prevLinearVel = Body.LinearVel;
		_prevAngularVel = Body.AngularVel;
		_simDebt = 0f;
		_interp = 1f;
		_synced = true;
		_hasLastSetVel = false;
	}

	/// <summary>Pose y velocidades de MW interpoladas en el instante real (entre el paso anterior y el actual).</summary>
	Vector3 InterpPosition() => Vector3.Lerp( _prevMatrix.Position, Body.Matrix.Position, _interp );
	Vector3 InterpLinearVel() => Vector3.Lerp( _prevLinearVel, Body.LinearVel, _interp );
	Vector3 InterpAngularVel() => Vector3.Lerp( _prevAngularVel, Body.AngularVel, _interp );

	/// <summary>
	/// Da al Rigidbody la velocidad que lleva su centro de masa y su rotación a la pose de MW interpolada al final de
	/// este paso de s&box (s&box integra Velocity/AngularVelocity alrededor del centro de masa).
	/// </summary>
	void DriveRigidbody( float dT )
	{
		var comLocal = MWSpace.ToSbox( Body.COG );
		_rb.MassCenterOverride = comLocal;

		var targetRot = Rotation.Slerp( MWSpace.ToRotation( _prevMatrix ), MWSpace.ToRotation( Body.Matrix ), _interp );
		var targetPos = MWSpace.ToSbox( InterpPosition() );
		var curRot = WorldRotation;
		var targetCom = targetPos + targetRot * comLocal;
		var curCom = WorldPosition + curRot * comLocal;

		var vel = (targetCom - curCom) / dT;

		// rotación que falta (mundo) -> eje·ángulo / dT
		var ang = AngularVelocityBetween( curRot, targetRot, dT );

		_rb.Velocity = vel;
		_rb.AngularVelocity = ang;
		_expectedPos = targetPos;
		_expectedRot = targetRot;
		_lastSetVel = vel;
		_lastSetAng = ang;
		_hasLastSetVel = true;
	}

	void HandlePressedInput()
	{
		if ( !ReadLocalInput ) return;
		if ( Input.Pressed( "Reload" ) ) ResetVehicle();
		if ( Input.Pressed( "SlotNext" ) ) Shift( +1 );
		if ( Input.Pressed( "SlotPrev" ) ) Shift( -1 );
	}

	// ------------------------------------------------------------------ entrada (InputPlayer)
	MWInputControls ReadInput()
	{
		var c = new MWInputControls();

		float gas = 0f, brake = 0f, steer = 0f;
		if ( ReadLocalInput )
		{
			gas = Input.Down( "Forward" ) ? 1f : 0f;
			brake = Input.Down( "Backward" ) ? 1f : 0f;
			steer = (Input.Down( "Right" ) ? 1f : 0f) - (Input.Down( "Left" ) ? 1f : 0f);

			// mando: stick izquierdo (AnalogMove.y es izquierda en s&box)
			var analog = Input.AnalogMove;
			if ( MathF.Abs( analog.y ) > MathF.Abs( steer ) ) steer = -analog.y;

			c.HandBrake = Input.Down( "Jump" ) ? 1f : 0f;
			c.Nos = Input.Down( "Run" );
		}
		else c.HandBrake = 1f; // sin conductor: estacionado

		var o = OverrideControls;
		if ( o != null )
		{
			gas = o.Gas;
			brake = o.Brake;
			steer = o.Steering;
			c.HandBrake = o.HandBrake;
			c.Nos = o.Nos;
		}

		// InputPlayer::DoAutoReverse
		if ( Engine.CurrentGear != MWGear.Reverse )
		{
			if ( Context.Speed < 2.5f && brake > 0f && gas == 0f ) Engine.DoGearChange( MWGear.Reverse );
		}
		else if ( Context.Speed > -5f && (brake == 0f || gas > 0f) )
		{
			Engine.DoGearChange( MWGear.First );
		}

		c.Gas = gas;
		c.Brake = brake;
		if ( Engine.CurrentGear == MWGear.Reverse )
		{
			c.Gas = brake;
			c.Brake = gas;
		}

		// InputPlayer::DoAutoBraking
		if ( gas <= 0f && brake <= 0f )
		{
			float speed = Context.Speed;
			if ( Engine.CurrentGear > MWGear.Reverse )
			{
				if ( speed < 8f ) c.Brake = 1f - MWU.Ramp( speed, 0f, 8f ) * 0.75f;
			}
			else
			{
				c.Brake = 1f - MWU.Ramp( -speed, 0f, 10f ) * 0.75f;
			}
		}

		if ( c.HandBrake != 0f ) c.Brake = 0f;
		c.Steering = steer;
		return c;
	}

	/// <summary>
	/// InputPlayer::DoShifting (PC @ 0069ce20, igual al decomp). La marcha deseada va de punto muerto a la última: en
	/// manual (ITransmission::Shift = MWEngineRacer::DoGearChange) se puede bajar de 1.ª a N; en automática
	/// (ITiptronic::SportShift) no. En reversa no hace nada (de R se sale con DoAutoReverse, igual en los dos modos), y
	/// en la largada (staging) no deja pasar de 1.ª. La caja la elige cada jugador (tarea 18, controles 03): la pone
	/// MWSandboxCar en AutomaticShift; MWEngineRacer.DoShifting solo llama a AutoShift con automática.
	/// </summary>
	public void Shift( int dir )
	{
		int desired = Math.Clamp( Engine.CurrentGear + dir, MWGear.Neutral, Engine.TopGear );
		if ( Engine.CurrentGear == MWGear.Reverse || desired == Engine.CurrentGear ) return;
		if ( Context != null && Context.IsStaging && desired > MWGear.First ) return;
		if ( AutomaticShift ) Engine.SportShift( desired );
		else Engine.DoGearChange( desired );
	}

	/// <summary>
	/// Reinicio a mano (tecla Reload). Si hay MWResetCar con migas, es ResetCar::ResetVehicle(true) (tarea 05: vuelve a
	/// la miga más vieja; no hace nada durante los 2 s de invulnerabilidad del reinicio anterior). Si no, endereza el
	/// auto donde está (comportamiento anterior del port).
	/// </summary>
	public void ResetVehicle()
	{
		var rc = Components.Get<MWResetCar>();
		if ( rc != null && rc.HasResetPosition )
		{
			rc.ResetVehicle( true );
			return;
		}
		var fwd = WorldRotation.Forward.WithZ( 0 ).Normal;
		WorldRotation = Rotation.LookAt( fwd, Vector3.Up );
		Engine.Reset();
		SetVehicleOnGround();
	}

	/// <summary>
	/// PVehicle::SetVehicleOnGround(position, direction) para ResetCar::ResetTo (tarea 05): lleva el auto a la posición
	/// (MW) mirando en la dirección (horizontal) y lo posa en el suelo.
	/// </summary>
	public void ResetTo( Vector3 positionMW, Vector3 directionMW )
	{
		var fwd = MWSpace.DirToSbox( directionMW ).WithZ( 0 );
		if ( fwd.LengthSquared < 1e-6f ) fwd = WorldRotation.Forward.WithZ( 0 );
		WorldPosition = MWSpace.ToSbox( positionMW );
		WorldRotation = Rotation.LookAt( fwd.Normal, Vector3.Up );
		SetVehicleOnGround();
	}

	/// <summary>
	/// PVehicle::SetVehicleOnGround (PC @ 00685810): posa el auto sobre el suelo con cada rueda a su compresión
	/// estática (altura de manejo − Chassis::GuessCompression(peso)), sin velocidad, y reinicia la suspensión.
	/// Importa porque MWSuspensionRacer::DoSleep anula la velocidad a menos de 0,5 m/s con freno: si el auto cae, queda
	/// congelado en el punto más bajo del primer rebote (tarea 14).
	/// APROXIMACIÓN: el juego busca la cara del mundo bajo cada rueda y orienta el auto con ellas; aquí se nivela
	/// (solo guiñada) y se usa la altura media de un rayo vertical por rueda.
	/// </summary>
	public void SetVehicleOnGround()
	{
		var fwd = WorldRotation.Forward.WithZ( 0 ).Normal;
		WorldRotation = Rotation.LookAt( fwd, Vector3.Up );
		_rb.Velocity = Vector3.Zero;
		_rb.AngularVelocity = Vector3.Zero;
		_hasLastSetVel = false;
		ReadBodyFromSbox();
		Body.LinearVel = MWV3.Zero;
		Body.AngularVel = MWV3.Zero;

		float sum = 0f;
		int hits = 0;
		for ( int i = 0; i < 4; i++ )
		{
			var p = MWSpace.ToSbox( Body.Matrix.RotateTranslate( Suspension.Tires[i].LocalArm ) );
			var tr = Scene.Trace.Ray( p + Vector3.Up * (2f * MWSpace.MetersToInches), p - Vector3.Up * (5f * MWSpace.MetersToInches) )
				.IgnoreGameObjectHierarchy( GameObject )
				.Run();
			if ( !tr.Hit ) continue;
			float c = Suspension.GuessCompression( i, Spec.Gravity * Spec.Mass );
			float bottom = tr.HitPosition.z + (Suspension.GetRideHeight( i ) - c) * MWSpace.MetersToInches;
			sum += bottom - p.z;
			hits++;
		}
		if ( hits > 0 ) WorldPosition += Vector3.Up * (sum / hits);

		ReadBodyFromSbox();
		Suspension.Reset();
		SyncFromSbox();
	}

	// ------------------------------------------------------------------ suelo (WWorldPos)
	/// <summary>Consulta de suelo bajo un punto MW (en Code/MW: IGroundProbe.Probe con parámetros out).</summary>
	public MWGroundHit Probe( Vector3 point, float tolerance )
	{
		var hit = new MWGroundHit { Surface = MWSimSurface.Asphalt };
		var p = MWSpace.ToSbox( point );
		float up = MathF.Max( tolerance, 0.5f ) * MWSpace.MetersToInches;
		float down = 2f * MWSpace.MetersToInches;

		var tr = Scene.Trace.Ray( p + Vector3.Up * up, p - Vector3.Up * down )
			.IgnoreGameObjectHierarchy( GameObject )
			.Run();

		if ( !tr.Hit )
		{
			hit.Normal = new Vector3( 0f, 1f, 0f );
			hit.W = -1000f;
			hit.Hit = false;
			return hit;
		}

		hit.Normal = MWSpace.DirToMW( tr.Normal );
		// WWorldPos::Update: w = (FacePoint(0) − pos)·normal = distancia al plano del triángulo, no la vertical
		// (tarea 14). Como el punto golpeado está en el plano y difiere de p solo en z: w = Δz · normal.z.
		hit.W = (tr.HitPosition.z - p.z) * tr.Normal.z * MWSpace.InchesToMeters;
		hit.Hit = true;
		return hit;
	}

	void UpdateBodyGroundNormal()
	{
		var p = MWSpace.ToSbox( Body.Matrix.Position );
		var tr = Scene.Trace.Ray( p, p - Vector3.Up * 2000f ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( tr.Hit )
		{
			Body.GroundNormal = MWSpace.DirToMW( tr.Normal );
			Body.GroundNormalW = -(p.z - tr.HitPosition.z) * MWSpace.InchesToMeters;
		}
		else
		{
			Body.GroundNormal = new Vector3( 0f, 1f, 0f );
			Body.GroundNormalW = -1000f;
		}
	}

	// ------------------------------------------------------------------ choques (tarea 05)
	/// <summary>
	/// Cuenta como auto del jugador para RBVehicle::ModifyCollision (amortiguación de choques de frente). En Sandbox todo
	/// auto manejado es "de jugador" (igual que en las luces, tarea 11).
	/// </summary>
	public bool IsPlayer { get; set; } = true;

	/// <summary>
	/// Normal mínima (componente hacia arriba) para tratar un contacto como suelo (DoInstanceCollision2d) y no como pared
	/// (barreras: ResolveWorldCollision). APROXIMACIÓN: el juego separa por tipo de geometría (caras de la ruta vs.
	/// barreras verticales), en s&box solo hay colisionadores.
	/// </summary>
	public float GroundNormalMinUp { get; set; } = 0.7f;

	/// <summary>Último choque detectado (depuración).</summary>
	public MWCollisionInfo LastCollision { get; private set; }

	/// <summary>
	/// Oyentes de choques (Sim::Collision::AddListener → ECollision): MWSuspensionRacer y los componentes que se registran
	/// (efectos, sonido). Se llaman en el cliente que simula (el del conductor), dentro del paso fijo; sin conductor no
	/// hay choques de MW (multijugador 04).
	/// </summary>
	public List<Action<MWCollisionInfo>> CollisionListeners { get; private set; } = new List<Action<MWCollisionInfo>>();

	/// <summary>
	/// APROXIMACIÓN (.csx): los scripts no tienen Collision / ICollisionListener. El contacto se detecta porque s&box
	/// cambió la velocidad que le dimos al Rigidbody (no hay gravedad de s&box: solo puede venir de un contacto).
	/// Con contacto, la pose de MW pasa a ser la de s&box (ya separada, como el empuje por penetración de OnWCollide /
	/// DoInstanceCollision2d) y se busca el punto y la normal del contacto barriendo la caja del auto hacia donde empujó
	/// s&box (<see cref="FindContact"/>). Después:
	/// - suelo o pared estática: la velocidad que puso s&box se descarta y se calcula la del juego a partir de la de MW
	///   (RigidBody::ResolveGroundCollision / ResolveWorldCollision + RBVehicle::ModifyCollision, MWCollision.csx);
	/// - objeto dinámico (otro auto, accesorios de Sandbox): se queda la respuesta de s&box (React de dos cuerpos no
	///   portado) y se informa como choque con objeto (impulso = |Δv|).
	/// En los tres casos se manda el COLLISION_INFO a los oyentes. Solo se resuelve un contacto por paso de s&box.
	/// </summary>
	bool DetectCollision()
	{
		if ( !_hasLastSetVel || Suspension is null ) return false;
		var dv = _rb.Velocity - _lastSetVel;           // pulgadas/s, s&box
		var dw = _rb.AngularVelocity - _lastSetAng;    // rad/s, s&box
		float dvm = dv.Length * MWSpace.InchesToMeters;
		if ( dvm < 0.05f && dw.Length < 0.05f ) return false;

		var beforeLin = InterpLinearVel();
		var beforeAng = InterpAngularVel();
		SyncFromSbox();
		ContactCount++;

		// respuesta de s&box (se usa si no se encuentra el contacto o es un objeto dinámico)
		Body.LinearVel = beforeLin + MWSpace.ToMW( dv );
		Body.AngularVel = beforeAng + MWSpace.AngularToMW( dw );

		if ( dvm >= 0.05f )
		{
			_hadCollision = true;
			var contact = FindContact( dv );
			var info = new MWCollisionInfo();
			bool report = false;

			if ( contact.Found && !contact.Dynamic )
			{
				Body.LinearVel = beforeLin;
				Body.AngularVel = beforeAng;
				if ( contact.Normal.y >= GroundNormalMinUp )
				{
					Body.InGroundContact = true;
					report = MWCollision.ResolveGroundCollision( Body, Spec.RigidBody, contact.Normal, contact.Point, 1f, info );
					info.OtherSurface = "asphalt";
				}
				else
				{
					report = MWCollision.ResolveWorldCollision( Body, Spec.RigidBody, IsPlayer, contact.Normal, contact.Point, 1f, info ) > 0f;
					info.OtherSurface = "concrete";
				}
			}
			else
			{
				// objeto dinámico o contacto no encontrado: impulso de s&box
				var n = contact.Found ? contact.Normal : MWV3.Normalize( MWSpace.DirToMW( dv ) );
				var p = contact.Found ? contact.Point : Body.WorldCOG;
				var vp = beforeLin + MWV3.Cross( beforeAng, p - Body.WorldCOG );
				info.Type = contact.Found ? MWCollisionInfo.OBJECT : (n.y >= GroundNormalMinUp ? MWCollisionInfo.GROUND : MWCollisionInfo.WORLD);
				info.Normal = n;
				info.Position = p;
				info.ObjAVel = beforeLin;
				info.ClosingVel = n * MWV3.Dot( n, vp );
				info.SlidingVel = vp - info.ClosingVel;
				info.ImpulseA = dvm;
				info.Force = dvm * Spec.Mass;
				info.ArmA = Body.Matrix.InvRotate( p - Body.Matrix.Position );
				info.OtherIsCar = contact.IsCar;
				info.OtherSurface = contact.IsCar ? "carbody" : (info.Type == MWCollisionInfo.GROUND ? "asphalt" : "concrete");
				if ( info.Type == MWCollisionInfo.GROUND ) Body.InGroundContact = true;
				report = true;
			}

			if ( report )
			{
				LastCollision = info;
				Suspension.OnCollision( info );
				foreach ( var l in CollisionListeners ) l( info );
			}
		}

		_prevLinearVel = Body.LinearVel;
		_prevAngularVel = Body.AngularVel;
		return true;
	}

	/// <summary>
	/// Punto y normal del contacto (MW): barre la caja del auto desde la pose actual hacia donde la empujó s&box (−Δv),
	/// un poco más de lo que pudo separarse en este paso. Si no toca nada o empieza dentro, normal = dirección de Δv y
	/// punto = el de la caja más metido en esa dirección (centro de la cara/arista si está alineada).
	/// </summary>
	MWContactResult FindContact( Vector3 dvSbox )
	{
		var res = new MWContactResult();
		var dir = dvSbox.Normal;
		float dist = 2f + (_rb.Velocity.Length + dvSbox.Length) * Time.Delta;
		var from = WorldTransform;
		var to = new Transform( from.Position - dir * dist, from.Rotation, from.Scale );
		var tr = Scene.Trace.Sweep( _rb, from, to ).IgnoreGameObjectHierarchy( GameObject ).Run();

		bool hasHit = tr.Hit && !tr.StartedSolid;
		var sn = hasHit ? tr.Normal : dir;
		var other = tr.Hit ? tr.GameObject : null;
		res.Found = tr.Hit;
		res.Normal = MWV3.Normalize( MWSpace.DirToMW( sn ) );
		res.Point = ContactPoint( -res.Normal, hasHit ? MWSpace.ToMW( tr.HitPosition ) : MWV3.Zero, hasHit );

		// con la caja ya tocando (o metida) el barrido da normales de arista o ninguna: un rayo corto desde dentro de la
		// caja, en el punto estimado, contra el obstáculo da la normal de la cara
		var ps = MWSpace.ToSbox( res.Point );
		var ray = Scene.Trace.Ray( ps + sn * 12f, ps - sn * 12f ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( ray.Hit && !ray.StartedSolid && Vector3.Dot( ray.Normal, sn ) > 0.5f )
		{
			res.Found = true;
			if ( other == null ) other = ray.GameObject;
			res.Normal = MWV3.Normalize( MWSpace.DirToMW( ray.Normal ) );
			res.Point = ContactPoint( -res.Normal, MWSpace.ToMW( ray.HitPosition ), true );
		}

		if ( other != null )
		{
			res.IsCar = other.Components.GetInAncestorsOrSelf<MWVehicle>() != null;
			// (.csx: PhysicsBodyType no está disponible; se mira el Rigidbody del objeto golpeado)
			var orb = other.Components.GetInAncestorsOrSelf<Rigidbody>();
			res.Dynamic = orb != null && orb.MotionEnabled;
		}
		return res;
	}

	/// <summary>
	/// APROXIMACIÓN: punto de contacto en la caja del auto (HalfExtentsMeters, centrada en el origen), en la dirección d
	/// (hacia el obstáculo, MW). En los ejes que apuntan hacia el obstáculo se toma la cara (±media dimensión); en los
	/// alineados con la superficie, el punto de s&box si está dentro de la cara, y si s&box dio un borde (con cara contra
	/// cara da una esquina cualquiera del parche) el centro del parche. El juego usa el punto de
	/// Geometry::FindIntersection entre sus cajas de CollisionGeometry y la barrera, que no tenemos.
	/// </summary>
	Vector3 ContactPoint( Vector3 d, Vector3 hitMW, bool hasHit )
	{
		var m = Body.Matrix;
		var h = HalfExtentsMeters;
		var hl = hasHit ? m.InvRotate( hitMW - m.Position ) : MWV3.Zero;
		float ox = Axis( MWV3.Dot( m.Right, d ), h.x, hl.x );
		float oy = Axis( MWV3.Dot( m.Up, d ), h.y, hl.y );
		float oz = Axis( MWV3.Dot( m.Forward, d ), h.z, hl.z );
		return m.RotateTranslate( new Vector3( ox, oy, oz ) );
	}

	static float Axis( float s, float half, float hit )
	{
		if ( MathF.Abs( s ) > 0.1f ) return MathF.Sign( s ) * half;
		return MathF.Abs( hit ) < 0.9f * half ? hit : 0f;
	}

	/// <summary>
	/// Si el Rigidbody no quedó donde se le pidió y no hubo cambio de velocidad, alguien lo movió por posición
	/// (reaparecer, herramientas de Sandbox, red): la pose de s&box pasa a ser la de MW, con las mismas velocidades.
	/// </summary>
	void DetectTeleport()
	{
		if ( !_hasLastSetVel ) return;
		PoseError = (WorldPosition - _expectedPos).Length;
		float angErr = Rotation.Difference( _expectedRot, WorldRotation ).Angle();
		if ( PoseError < 1f && angErr < 1f ) return;
		var linear = InterpLinearVel();
		var angular = InterpAngularVel();
		SyncFromSbox();
		Body.LinearVel = linear;
		Body.AngularVel = angular;
		_prevLinearVel = linear;
		_prevAngularVel = angular;
	}

	// ------------------------------------------------------------------ depuración
	protected override void OnUpdate()
	{
		if ( !ShowDebug || Spec is null ) return;

		var e = Engine;
		var s = Suspension;
		string gear = e.CurrentGear switch { MWGear.Reverse => "R", MWGear.Neutral => "N", _ => (e.CurrentGear - 1).ToString() };
		var text = $"{Spec.Name}\n" +
			$"{SpeedKph,6:0} km/h   marcha {gear}   {e.RPM,5:0} rpm\n" +
			$"gas {Engine.Controls.Gas:0.0}  freno {Engine.Controls.Brake:0.0}  mano {Engine.Controls.HandBrake:0.0}  dir {Engine.Controls.Steering:0.00}\n" +
			$"NOS {e.NOSCapacity * 100f,3:0}%   derrape {s.Drift} {s.DriftValue:0.00}   ruedas en suelo {s.NumWheelsOnGround}\n";
		for ( int i = 0; i < 4; i++ )
		{
			var t = s.Tires[i];
			text += $"r{i} carga {t.Load,6:0} N  slip {t.Slip,6:0.00}  tracc {t.Traction:0.00}  ang {MWU.ANGLE2DEG( t.SlipAngle ),6:0.0}°  comp {t.Compression * 100f,4:0.0} cm\n";
		}
		DebugOverlay.ScreenText( new Vector2( 20, 20 ), text, 14f, TextFlag.LeftTop, Color.White, 0f );

		if ( !ShowForces ) return;
		foreach ( var t in s.Tires )
		{
			var p = MWSpace.ToSbox( t.Position );
			DebugOverlay.Line( p, p + MWSpace.DirToSbox( t.Force ) * 0.01f, t.Traction < 1f ? Color.Red : Color.Green, 0f );
		}
	}
}

/// <summary>Contacto encontrado por MWVehicle.FindContact (ejes MW).</summary>
public sealed class MWContactResult
{
	public bool Found;
	public bool Dynamic;  // el otro es un cuerpo dinámico de s&box
	public bool IsCar;    // el otro es un auto (MWVehicle)
	public Vector3 Normal;
	public Vector3 Point;
}
