using System;
using MWHandling;

/// <summary>
/// Auto con el manejo de NFS: Most Wanted. Une la simulación portada (EngineRacer + SuspensionRacer,
/// en espacio MW) con el Rigidbody de s&box:
///
///  1. lee posición, rotación y velocidades del Rigidbody,
///  2. corre motor y suspensión del juego, que acumulan fuerzas y torques,
///  3. integra las velocidades igual que RigidBody::DoIntegration,
///  4. devuelve las velocidades al Rigidbody; s&box mueve el cuerpo y resuelve los choques.
///
/// El Rigidbody va sin gravedad ni amortiguación: la gravedad (rigidbodyspecs.GRAVITY) la aplica la simulación.
/// </summary>
[Title( "MW Vehicle" )]
[Category( "NFSMW" )]
[Icon( "directions_car" )]
public sealed class MWVehicle : Component, Component.ICollisionListener, IGroundProbe
{
	/// <summary>Auto a cargar (generado con tools/make_carspec.py).</summary>
	[Property] public string CarFile { get; set; } = "data/cars/bmwm3gtre46.json";

	/// <summary>
	/// Medias dimensiones de la caja del auto en metros (X ancho, Y alto, Z largo), como RigidBody::mDimension.
	/// TODO: sacarlas de la geometría del auto en CARS/ en vez de estimarlas.
	/// </summary>
	[Property] public Vector3 HalfExtentsMeters { get; set; } = new( 0.95f, 0.62f, 2.25f );

	[Property] public bool AutomaticShift { get; set; } = true;
	[Property] public bool StabilityControl { get; set; } = true;
	[Property] public bool ShowDebug { get; set; } = true;
	[Property] public bool ShowForces { get; set; } = false;

	public CarSpec Spec { get; private set; }
	public EngineRacer Engine { get; private set; }
	public SuspensionRacer Suspension { get; private set; }
	public MWBody Body { get; private set; }
	public VehicleContext Context { get; private set; }

	/// <summary>
	/// Si tiene valor, reemplaza el teclado/mando (gas/freno/dirección ya en "espacio de jugador",
	/// antes de auto-reversa y auto-freno). Pensado para maniobras de prueba repetibles.
	/// </summary>
	public InputControls? OverrideControls { get; set; }

	/// <summary>
	/// Lee teclado/mando de este cliente. En el addon de Sandbox (tarea 15) va apagado: los controles llegan del
	/// asiento por <see cref="OverrideControls"/> y, sin conductor, el auto queda con freno de mano.
	/// </summary>
	[Property] public bool ReadLocalInput { get; set; } = true;

	/// <summary>Velocidad en km/h (para HUD).</summary>
	public float SpeedKph => Context is null ? 0f : U.MPS2KPH( Context.Speed );

	Rigidbody _rb;
	BoxCollider _collider;
	float _simTime;
	bool _hadCollision;

	protected override void OnStart()
	{
		Spec = CarSpec.Load( CarFile );

		Context = new VehicleContext { AutomaticShift = AutomaticShift, StabilityControl = StabilityControl };
		Body = new MWBody { Gravity = Spec.Gravity };
		var dim = new V3( HalfExtentsMeters.x, HalfExtentsMeters.y, HalfExtentsMeters.z );
		var ts = Spec.TensorScale;
		Body.SetupInertia( Spec.Mass, dim, new V3( ts[0], ts[1], ts[2] ) );
		ReadBodyFromSbox();

		Engine = new EngineRacer( Spec, Context );
		Suspension = new SuspensionRacer( Spec, Body, Context, this );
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
		_rb.Gravity = false;
		_rb.LinearDamping = 0f;
		_rb.AngularDamping = 0f;
		_rb.MassOverride = Spec.Mass;
		_rb.CollisionEventsEnabled = true;
		_rb.StartAsleep = false;

		// tensor MW (local x derecha, y arriba, z adelante; kg·m²) -> s&box (x adelante, y izquierda, z arriba; kg·in²)
		const float in2 = MWSpace.MetersToInches * MWSpace.MetersToInches;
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
		// en red simula solo quien tiene la autoridad del objeto (en Sandbox, el host); los demás reciben la pose
		if ( IsProxy ) return;

		float dT = Time.Delta;
		_simTime += dT;

		// s&box duerme el cuerpo al quedar quieto y congela la pose (la suspensión no llega al equilibrio y el auto
		// queda inclinado como frenó). La simulación de MW corre siempre: se mantiene despierto (tarea 14).
		if ( _rb.Sleeping ) _rb.Sleeping = false;

		ReadBodyFromSbox();
		Body.HasHadCollision = _hadCollision;
		_hadCollision = false;
		UpdateBodyGroundNormal();

		Context.SimTime = _simTime;
		Context.Speed = V3.Dot( Body.LinearVel, Body.Matrix.Forward );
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

		// centro de masa calculado por Chassis::SetCOG
		_rb.MassCenterOverride = MWSpace.ToSbox( Body.COG );
		_rb.Velocity = MWSpace.ToSbox( Body.LinearVel );
		_rb.AngularVelocity = MWSpace.AngularToSbox( Body.AngularVel );
		if ( Body.PendingYOffset > 0f )
			WorldPosition += Vector3.Up * (Body.PendingYOffset * MWSpace.MetersToInches);
	}

	// ------------------------------------------------------------------ entrada (InputPlayer)
	InputControls ReadInput()
	{
		var c = new InputControls();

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

		if ( OverrideControls is InputControls o )
		{
			gas = o.Gas;
			brake = o.Brake;
			steer = o.Steering;
			c.HandBrake = o.HandBrake;
			c.Nos = o.Nos;
		}

		if ( ReadLocalInput )
		{
			if ( Input.Pressed( "Reload" ) ) ResetVehicle();
			if ( Input.Pressed( "SlotNext" ) ) Shift( +1 );
			if ( Input.Pressed( "SlotPrev" ) ) Shift( -1 );
		}

		// InputPlayer::DoAutoReverse
		if ( Engine.CurrentGear != Gear.Reverse )
		{
			if ( Context.Speed < 2.5f && brake > 0f && gas == 0f ) Engine.DoGearChange( Gear.Reverse );
		}
		else if ( Context.Speed > -5f && (brake == 0f || gas > 0f) )
		{
			Engine.DoGearChange( Gear.First );
		}

		c.Gas = gas;
		c.Brake = brake;
		if ( Engine.CurrentGear == Gear.Reverse )
		{
			c.Gas = brake;
			c.Brake = gas;
		}

		// InputPlayer::DoAutoBraking
		if ( gas <= 0f && brake <= 0f )
		{
			float speed = Context.Speed;
			if ( Engine.CurrentGear > Gear.Reverse )
			{
				if ( speed < 8f ) c.Brake = 1f - U.Ramp( speed, 0f, 8f ) * 0.75f;
			}
			else
			{
				c.Brake = 1f - U.Ramp( -speed, 0f, 10f ) * 0.75f;
			}
		}

		if ( c.HandBrake != 0f ) c.Brake = 0f;
		c.Steering = steer;
		return c;
	}

	public void Shift( int dir )
	{
		int desired = Math.Clamp( Engine.CurrentGear + dir, Gear.Neutral, Engine.TopGear );
		if ( Engine.CurrentGear == Gear.Reverse || desired == Engine.CurrentGear ) return;
		if ( AutomaticShift ) Engine.SportShift( desired );
		else Engine.DoGearChange( desired );
	}

	public void ResetVehicle()
	{
		var fwd = WorldRotation.Forward.WithZ( 0 ).Normal;
		WorldRotation = Rotation.LookAt( fwd, Vector3.Up );
		Engine.Reset();
		SetVehicleOnGround();
	}

	/// <summary>
	/// PVehicle::SetVehicleOnGround (PC @ 00685810): posa el auto sobre el suelo con cada rueda a su compresión
	/// estática (altura de manejo − Chassis::GuessCompression(peso)), sin velocidad, y reinicia la suspensión.
	/// Importa porque SuspensionRacer::DoSleep anula la velocidad a menos de 0,5 m/s con freno: si el auto cae, queda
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
		ReadBodyFromSbox();
		Body.LinearVel = V3.Zero;
		Body.AngularVel = V3.Zero;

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
	}

	// ------------------------------------------------------------------ suelo (WWorldPos)
	public bool Probe( V3 point, float tolerance, out V3 normal, out float w, out SimSurface surface )
	{
		surface = SimSurface.Asphalt;
		var p = MWSpace.ToSbox( point );
		float up = MathF.Max( tolerance, 0.5f ) * MWSpace.MetersToInches;
		float down = 2f * MWSpace.MetersToInches;

		var tr = Scene.Trace.Ray( p + Vector3.Up * up, p - Vector3.Up * down )
			.IgnoreGameObjectHierarchy( GameObject )
			.Run();

		if ( !tr.Hit )
		{
			normal = new V3( 0, 1, 0 );
			w = -1000f;
			return false;
		}

		normal = MWSpace.Dir( tr.Normal );
		// WWorldPos::Update: w = (FacePoint(0) − pos)·normal = distancia al plano del triángulo, no la vertical
		// (tarea 14). Como el punto golpeado está en el plano y difiere de p solo en z: w = Δz · normal.z.
		w = (tr.HitPosition.z - p.z) * tr.Normal.z * MWSpace.InchesToMeters;
		return true;
	}

	void UpdateBodyGroundNormal()
	{
		var p = WorldPosition;
		var tr = Scene.Trace.Ray( p, p - Vector3.Up * 2000f ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( tr.Hit )
		{
			Body.GroundNormal = MWSpace.Dir( tr.Normal );
			Body.GroundNormalW = -(p.z - tr.HitPosition.z) * MWSpace.InchesToMeters;
		}
		else
		{
			Body.GroundNormal = new V3( 0, 1, 0 );
			Body.GroundNormalW = -1000f;
		}
		Body.InGroundContact = false;
	}

	// ------------------------------------------------------------------ choques
	public void OnCollisionStart( Collision collision ) => HandleCollision( collision );
	public void OnCollisionUpdate( Collision collision ) => HandleCollision( collision );
	public void OnCollisionStop( CollisionStop collision ) { }

	void HandleCollision( Collision collision )
	{
		if ( Suspension is null ) return;
		_hadCollision = true;

		var contact = collision.Contact;
		var normal = MWSpace.Dir( contact.Normal );
		if ( normal.y > 0.7f || normal.y < -0.7f ) Body.InGroundContact = true;

		float impulse = contact.Impulse * MWSpace.InchesToMeters;
		var closing = MWSpace.ToMW( contact.Speed );
		Suspension.OnCollision( impulse / Spec.Mass, true, normal, MWSpace.ToMW( contact.Point ), closing, Body.LinearVel );
	}

	// ------------------------------------------------------------------ depuración
	protected override void OnUpdate()
	{
		if ( !ShowDebug || Spec is null ) return;

		var e = Engine;
		var s = Suspension;
		string gear = e.CurrentGear switch { Gear.Reverse => "R", Gear.Neutral => "N", _ => (e.CurrentGear - 1).ToString() };
		var text = $"{Spec.Name}\n" +
			$"{SpeedKph,6:0} km/h   marcha {gear}   {e.RPM,5:0} rpm\n" +
			$"gas {Engine.Controls.Gas:0.0}  freno {Engine.Controls.Brake:0.0}  mano {Engine.Controls.HandBrake:0.0}  dir {Engine.Controls.Steering:0.00}\n" +
			$"NOS {e.NOSCapacity * 100f,3:0}%   derrape {s.Drift} {s.DriftValue:0.00}   ruedas en suelo {s.NumWheelsOnGround}\n";
		for ( int i = 0; i < 4; i++ )
		{
			var t = s.Tires[i];
			text += $"r{i} carga {t.Load,6:0} N  slip {t.Slip,6:0.00}  tracc {t.Traction:0.00}  ang {U.ANGLE2DEG( t.SlipAngle ),6:0.0}°  comp {t.Compression * 100f,4:0.0} cm\n";
		}
		DebugOverlay.ScreenText( new Vector2( 20, 20 ), text, 14f, TextFlag.LeftTop, Color.White, 0f );

		if ( !ShowForces ) return;
		foreach ( var t in s.Tires )
		{
			var p = MWSpace.ToSbox( t.Position );
			DebugOverlay.Line( p, p + MWSpace.Dir( t.Force ) * 0.01f, t.Traction < 1f ? Color.Red : Color.Green, 0f );
		}
	}
}
