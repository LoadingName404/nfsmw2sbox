using System;

/// <summary>
/// Estado de red del auto (tarea 15, multijugador). No es del juego: MW no tiene multijugador con este manejo.
///
/// Simula solo el dueño del objeto: quien va sentado al volante (el host le pasa la propiedad al sentarse, ver
/// <see cref="MWSandboxCar"/>) o el host si no maneja nadie. El dueño copia aquí, en cada paso, lo que los demás
/// necesitan para dibujar y hacer sonar el auto (motor, controles, ruedas, velocidad). La pose la manda s&box.
/// En los demás clientes <see cref="MWVehicle"/> no simula: <see cref="ApplyTo"/> carga estos valores en sus objetos de
/// simulación (MWEngineRacer, MWSuspensionRacer, MWBody, MWVehicleContext), así el modelo, la carrocería, las marcas, el humo,
/// el sonido y los efectos los leen igual que en el auto que se simula.
/// APROXIMACIÓN: los valores llegan al ritmo de la red y se suavizan; la superficie de cada rueda no se manda (asfalto).
/// Multijugador 03: la suspensión no se manda ni se simula en los demás. Cada cliente apoya las ruedas con su propia
/// consulta al suelo (<see cref="PlaceWheels"/>).
/// Multijugador 04: sin conductor nadie simula ni captura: cada cliente carga un estado de reposo
/// (<see cref="ApplyParked"/>) y el dueño escribe ese reposo aquí una sola vez (<see cref="WriteParked"/>).
/// </summary>
[Title( "MW Net State" )]
[Category( "NFSMW" )]
[Icon( "wifi" )]
public sealed class MWNetState : Component
{
	// motor
	[Sync] public float Rpm { get; set; }
	[Sync] public int Gear { get; set; } = 1; // Gear.Neutral (los valores iniciales deben ser literales)
	[Sync] public float Throttle { get; set; }
	[Sync] public bool Shifting { get; set; }
	[Sync] public bool NosOn { get; set; }
	[Sync] public float NosCapacity { get; set; } = 1f;
	[Sync] public float Psi { get; set; }
	// controles
	[Sync] public float Gas { get; set; }
	[Sync] public float Brake { get; set; }
	[Sync] public float HandBrake { get; set; }
	[Sync] public float Steering { get; set; }
	// cuerpo (ejes MW, m/s y rad/s)
	[Sync] public Vector3 LinVel { get; set; }
	[Sync] public Vector3 AngVel { get; set; }
	// ruedas: velocidad angular visible (rad/s), deslizamiento, velocidad lateral, tolerancia (humo, marcas, sonido).
	// La compresión no viaja (multijugador 03): la calcula cada cliente (PlaceWheels).
	[Sync] public float Av0 { get; set; }
	[Sync] public float Av1 { get; set; }
	[Sync] public float Av2 { get; set; }
	[Sync] public float Av3 { get; set; }
	[Sync] public float Slip0 { get; set; }
	[Sync] public float Slip1 { get; set; }
	[Sync] public float Slip2 { get; set; }
	[Sync] public float Slip3 { get; set; }
	[Sync] public float Lat0 { get; set; }
	[Sync] public float Lat1 { get; set; }
	[Sync] public float Lat2 { get; set; }
	[Sync] public float Lat3 { get; set; }
	[Sync] public float MaxSlip0 { get; set; }
	[Sync] public float MaxSlip1 { get; set; }
	[Sync] public float MaxSlip2 { get; set; }
	[Sync] public float MaxSlip3 { get; set; }
	// tracción por rueda (Tire.Traction: 1 agarra, <1 desliza, 0 en el aire). Solo la usa el sonido de rodadura
	// (multijugador 05): en el auto ajeno Tire.Traction se deja en 0 para que el giro recibido se use tal cual.
	[Sync] public float Trac0 { get; set; }
	[Sync] public float Trac1 { get; set; }
	[Sync] public float Trac2 { get; set; }
	[Sync] public float Trac3 { get; set; }
	// dirección de las ruedas delanteras (rad)
	[Sync] public float Steer0 { get; set; }
	[Sync] public float Steer1 { get; set; }

	MWInputControls _controls;
	float _simTime;
	bool _hasApplied;

	/// <summary>Dueño: copia el estado de la simulación (al final de cada paso fijo).</summary>
	public void Capture( MWVehicle v )
	{
		var e = v.Engine;
		var s = v.Suspension;
		if ( e == null || s == null || v.Body == null ) return;
		Rpm = e.RPM;
		Gear = e.CurrentGear;
		Throttle = e.Throttle;
		Shifting = e.IsGearChanging;
		NosOn = e.IsNOSEngaged;
		NosCapacity = e.NOSCapacity;
		Psi = e.PSI;
		if ( e.Controls != null )
		{
			Gas = e.Controls.Gas;
			Brake = e.Controls.Brake;
			HandBrake = e.Controls.HandBrake;
			Steering = e.Controls.Steering;
		}
		LinVel = v.Body.LinearVel;
		AngVel = v.Body.AngularVel;
		for ( int i = 0; i < 4; i++ )
		{
			var t = s.Tires[i];
			SetWheel( i, s.GetWheelAngularVelocity( i ), t.Slip, t.LateralSpeed, t.MaxSlip, t.Traction );
		}
		Steer0 = s.SteerWheels[0];
		Steer1 = s.SteerWheels[1];
	}

	/// <summary>Los demás: carga el estado recibido en los objetos de simulación (sin simular), suavizado.</summary>
	public void ApplyTo( MWVehicle v, float dt )
	{
		var e = v.Engine;
		var s = v.Suspension;
		var body = v.Body;
		if ( e == null || s == null || body == null ) return;
		// suavizado exponencial (~65 ms): los valores llegan a saltos al ritmo de la red
		float k = _hasApplied ? 1f - MathF.Exp( -dt * 15f ) : 1f;
		_hasApplied = true;

		e.SetNetState( Lerp( e.RPM, Rpm, k ), Gear, Lerp( e.Throttle, Throttle, k ), Shifting, NosOn, NosCapacity, Psi );
		if ( _controls == null ) _controls = new MWInputControls();
		_controls.Gas = Gas;
		_controls.Brake = Brake;
		_controls.HandBrake = HandBrake;
		_controls.Steering = Steering;
		_controls.Nos = NosOn;
		e.Controls = _controls;
		s.Controls = _controls;

		body.Matrix = MWSpace.ToBasis( v.WorldRotation, v.WorldPosition );
		body.LinearVel = Vector3.Lerp( body.LinearVel, LinVel, k );
		body.AngularVel = Vector3.Lerp( body.AngularVel, AngVel, k );

		var ctx = v.Context;
		_simTime += dt;
		ctx.SimTime = _simTime;
		ctx.Speed = MWV3.Dot( body.LinearVel, body.Matrix.Forward );
		ctx.AbsoluteSpeed = body.LinearVel.Length;

		PlaceWheels( v, dt );
		for ( int i = 0; i < 4; i++ )
		{
			var t = s.Tires[i];
			t.AV = WheelAv( i );
			t.BrakeLocked = false;
			t.Traction = 0f; // no "patina": GetWheelAngularVelocity devuelve AV tal cual (ya viene la visible)
			t.Slip = WheelSlip( i );
			t.LateralSpeed = WheelLat( i );
			t.MaxSlip = WheelMaxSlip( i );
		}
		s.SteerWheels[0] = Lerp( s.SteerWheels[0], Steer0, k );
		s.SteerWheels[1] = Lerp( s.SteerWheels[1], Steer1, k );
	}

	/// <summary>
	/// Multijugador 04, auto sin conductor (todos los clientes, sin red): motor en ralentí, freno de mano, cuerpo con la
	/// pose de s&amp;box y la velocidad que le da s&amp;box (vel/ang en ejes MW: la del Rigidbody en el dueño, la estimada
	/// de la pose en los demás), ruedas apoyadas como en un auto ajeno y rodando sin deslizar (sin humo, marcas ni
	/// chirridos). APROXIMACIÓN: no es del juego; las ruedas en el suelo giran a velocidad del auto / radio.
	/// </summary>
	public void ApplyParked( MWVehicle v, Vector3 linVel, Vector3 angVel, float dt )
	{
		var e = v.Engine;
		var s = v.Suspension;
		var body = v.Body;
		if ( e == null || s == null || body == null ) return;
		_hasApplied = false; // al volver a ApplyTo arranca sin suavizar

		e.SetNetState( e.GetMinRPM(), e.CurrentGear, 0f, false, false, e.NOSCapacity, 0f );
		if ( _controls == null ) _controls = new MWInputControls();
		_controls.Gas = 0f;
		_controls.Brake = 0f;
		_controls.HandBrake = 1f;
		_controls.Steering = 0f;
		_controls.Nos = false;
		e.Controls = _controls;
		s.Controls = _controls;

		body.Matrix = MWSpace.ToBasis( v.WorldRotation, v.WorldPosition );
		body.LinearVel = linVel;
		body.AngularVel = angVel;

		var ctx = v.Context;
		_simTime += dt;
		ctx.SimTime = _simTime;
		ctx.Speed = MWV3.Dot( linVel, body.Matrix.Forward );
		ctx.AbsoluteSpeed = linVel.Length;

		PlaceWheels( v, dt );
		for ( int i = 0; i < 4; i++ )
		{
			var t = s.Tires[i];
			if ( t.Compression > 0f && t.Radius > 0f ) t.AV = ctx.Speed / t.Radius;
			t.BrakeLocked = false;
			t.Traction = 0f;
			t.Slip = 0f;
			t.LateralSpeed = 0f;
		}
	}

	/// <summary>Multijugador 04: el dueño de un auto vacío deja aquí el estado de reposo (una vez, al quedar vacío), para
	/// que un cliente que lo vea antes de recibir la propiedad no aplique lo último que mandó el conductor.</summary>
	public void WriteParked( MWVehicle v )
	{
		var e = v.Engine;
		if ( e == null ) return;
		Rpm = e.GetMinRPM();
		Gear = e.CurrentGear;
		Throttle = 0f;
		Shifting = false;
		NosOn = false;
		NosCapacity = e.NOSCapacity;
		Psi = 0f;
		Gas = 0f;
		Brake = 0f;
		HandBrake = 1f;
		Steering = 0f;
		LinVel = Vector3.Zero;
		AngVel = Vector3.Zero;
		for ( int i = 0; i < 4; i++ ) SetWheel( i, 0f, 0f, 0f, 0.5f, 0f );
	}

	/// <summary>
	/// Multijugador 03: apoyo mínimo de las ruedas de un auto ajeno, sin simular la suspensión.
	/// Usa la consulta al suelo del juego (Wheel::UpdatePosition → MWVehicle.Probe, desde el brazo de cada rueda) y la
	/// compresión de MWSuspensionRacer::DoSprings sin fuerzas: altura de manejo · inclinación + penetración, entre 0
	/// (extensión máxima: sin suelo la rueda cuelga dentro del auto) y TRAVEL (compresión máxima). Con eso
	/// Tire.IsOnGround (humo, marcas, sonido, cámara) sale del suelo que ve este cliente.
	/// APROXIMACIÓN: el juego no tiene este caso. Sin resortes ni amortiguadores la rueda sigue el suelo al instante,
	/// y la carga (Tire.Load, la usa el sonido de rodadura) es solo la fuerza del resorte a esa compresión.
	/// </summary>
	void PlaceWheels( MWVehicle v, float dt )
	{
		var s = v.Suspension;
		var body = v.Body;
		var c = v.Spec.Chassis;
		var vUp = body.Matrix.Up;
		var cog = body.Matrix.Rotate( body.COG );
		int onGround = 0;
		for ( int i = 0; i < 4; i++ )
		{
			int axle = i / 2;
			var t = s.Tires[i];
			t.UpdatePosition( body.AngularVel, body.LinearVel, body.Matrix, cog, dt, t.Radius, v, body.Dimension.y * 2f );
			float upness = MWU.Clamp( MWV3.Dot( t.Normal, vUp ), 0f, 1f );
			float rideHeight = s.GetRideHeight( i );
			float travel = MWU.INCH2METERS( c.Travel[axle] );
			float comp = MWU.Clamp( rideHeight * upness + t.NormalW, 0f, travel );
			t.SetCompression( comp );
			// resorte de DoSprings, sin amortiguador ni barra
			float spring = comp * MWU.LBIN2NM( c.SpringStiffness[axle] ) * (comp * c.SpringProgression[axle] + 1f);
			t.Load = comp > 0f ? spring : 0f;
			if ( comp > 0f ) onGround++;
			// punto de contacto como al final de DoSprings: brazo + (compresión − altura de manejo) hacia arriba
			// Breen 1.0.12 (s&box 26.12.08): `var p = t.LocalArm; p.y += ...` crasheaba el juego en el nivel DirectIL
			// (lee un Vector3 que no es: AccessViolation). Se arma el vector nuevo sin tocar un campo de la copia local.
			var arm = t.LocalArm;
			var p = new Vector3( arm.x, arm.y + comp - rideHeight, arm.z );
			t.Position = body.Matrix.RotateTranslate( p );
		}
		s.NumWheelsOnGround = onGround;
	}

	/// <summary>Al dejar de simular otro cliente: el próximo ApplyTo arranca sin suavizar.</summary>
	public void ResetSmoothing() { _hasApplied = false; }

	static float Lerp( float a, float b, float k ) => a + (b - a) * k;

	void SetWheel( int i, float av, float slip, float lat, float maxSlip, float trac )
	{
		switch ( i )
		{
			case 0: Av0 = av; Slip0 = slip; Lat0 = lat; MaxSlip0 = maxSlip; Trac0 = trac; break;
			case 1: Av1 = av; Slip1 = slip; Lat1 = lat; MaxSlip1 = maxSlip; Trac1 = trac; break;
			case 2: Av2 = av; Slip2 = slip; Lat2 = lat; MaxSlip2 = maxSlip; Trac2 = trac; break;
			default: Av3 = av; Slip3 = slip; Lat3 = lat; MaxSlip3 = maxSlip; Trac3 = trac; break;
		}
	}

	/// <summary>Tracción recibida de la rueda física i (la lee MWCarSound para la rodadura en autos ajenos).</summary>
	public float WheelTraction( int i ) { switch ( i ) { case 0: return Trac0; case 1: return Trac1; case 2: return Trac2; default: return Trac3; } }

	float WheelAv( int i ) { switch ( i ) { case 0: return Av0; case 1: return Av1; case 2: return Av2; default: return Av3; } }
	float WheelSlip( int i ) { switch ( i ) { case 0: return Slip0; case 1: return Slip1; case 2: return Slip2; default: return Slip3; } }
	float WheelLat( int i ) { switch ( i ) { case 0: return Lat0; case 1: return Lat1; case 2: return Lat2; default: return Lat3; } }
	float WheelMaxSlip( int i ) { switch ( i ) { case 0: return MaxSlip0; case 1: return MaxSlip1; case 2: return MaxSlip2; default: return MaxSlip3; } }
}
