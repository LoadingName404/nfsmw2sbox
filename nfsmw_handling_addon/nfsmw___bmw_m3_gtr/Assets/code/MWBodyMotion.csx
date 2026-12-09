using System;

/// <summary>
/// Movimiento visual de la carrocería (World/CarRenderConn.cpp, verificado contra el código de PC):
/// balanceo y cabeceo por aceleración (UpdateBodyAnimation @ 00746440), cabeceo al cambiar de marcha, torque y
/// vibración del motor (UpdateEngineAnimation @ 00745f20), vibración de la carretera (UpdateRoadNoise @ 00745c70,
/// AddRoadNoise @ 007390b0), salto de las ruedas traseras al patinar (UpdateTires @ 00746750) y la suma de todo en la
/// matriz de render (UpdateRenderMatrix @ 00747050): rotación (roll, pitch) en ejes del auto, altura `ride` sobre el
/// eje arriba girado y el tope del pasarruedas (WheelWell).
///
/// Solo mueve el pivote de la carrocería del modelo (<see cref="MWCarModel.BodyPivot"/>), nunca el Rigidbody. Las ruedas
/// no se mueven con la carrocería (en el juego van en su propia matriz, que se recalcula para quedar quietas en el mundo).
/// Lo llama <see cref="MWCarModel"/> en su OnUpdate (BeginFrame antes de colocar las ruedas, EndFrame después), igual
/// que CarRenderConn::Update. Datos: tools/make_body_motion.py (ecar + simsurface.RenderNoise).
/// Ejes de render del juego (X adelante, Y izquierda, Z arriba) = ejes de s&box (local del modelo).
/// </summary>
[Title( "MW Body Motion" )]
[Category( "NFSMW" )]
[Icon( "airline_seat_recline_extra" )]
public sealed class MWBodyMotion : Component
{
	[Property] public MWVehicle Vehicle { get; set; }

	/// <summary>
	/// APROXIMACIÓN: el port todavía no tiene el nombre de la superficie de cada rueda (tarea 04), así que la vibración
	/// de carretera usa esta `simsurface` para todas las ruedas en el suelo. En asfalto RenderNoise es 0 (sin vibración);
	/// p. ej. "gravel", "dirt", "grass", "cobble" la tienen.
	/// </summary>
	public string SurfaceOverride { get; set; } = "asphalt";

	// ---- constantes del código (CarRenderConn.cpp; las que se ven en el código de PC están confirmadas)
	const float Tweak_MaxCarAnimTime = 10f;
	const float Tweak_BodyAnimNoiseReduction = 0.2f;   // PC: 0.2
	const float Tweak_EngineAnimNoiseReduction = 0.005f; // PC: _Tweak_EngineAnimNoiseReduction = 0.005
	const float Tweak_EngineAnimShiftMinAcc = 0.1f;     // PC: 0.1
	const float Tweak_EngineAnimShiftMaxAcc = 0.5f;     // PC: 0.5
	const float Tweak_EngineAnimShiftGearScale = 0.95f;
	const float Tweak_EngineAnimShiftDownScale = 0.25f; // PC: 0.25
	const float Tweak_EngineAnimShiftMinSpeed = 10f;    // PC: 10
	const float Tweak_WheelHopMinBurnout = 1f, Tweak_WheelHopMaxBurnout = 5f; // PC: 1, 5
	const float Tweak_WheelHopMinBrake = 5f, Tweak_WheelHopMaxBrake = 20f;    // PC: 5, 20
	const float Tweak_WheelHopFrequency = 24f;          // PC: 37.699112 = 24·π/2, 150.79645 = 24·2π
	const float Tweak_WheelHopAngle = 0.2f, Tweak_WheelHopTireAngle = 0.3f, Tweak_WheelHopRollAngle = 0.15f;
	const float Tweak_MinRenderTireRadius = 0.1f;
	const float GRAVITY = 9.8f;                         // PC: ×0.10204081



	public MWBodyMotionData Data { get; private set; }

	// ---- estado (nombres de CarRenderConn)
	Vector2 _extraBodyAngle;       // mExtraBodyAngle (x = roll, y = pitch), rad
	Vector3 _flatTireAngle;        // mFlatTireAngle (sin pinchazos en el port: siempre 0)
	Vector3 _wheelHop;             // mWheelHop
	Vector3 _roadNoise;            // mRoadNoise
	float _enginePower;            // mEnginePower
	float _animTime;               // mAnimTime
	float _shiftPitchAngle, _engineTorqueAngle, _engineVibrationAngle, _enginePitchAngle;
	float _shifting;               // mShifting: 1 = subida, −1 = bajada
	float[] _tireHop = new float[4]; // compresión extra por salto de rueda (índice físico), metros

	// paquete Pkt_Car_Service de este cuadro
	int _groundState;
	float _pktEnginePower, _pktEngineSpeed, _pktExtraBodyMotion;
	int _pktGear;
	float[] _pktSlip = new float[4];

	// aceleración (CarRenderInfo::mAcceleration de BuildRenderMatrix)
	Vector3 _lastVel;
	float _lastSimTime = -1f;
	Vector3 _accel;
	int _lastGear = MWGear.Neutral;

	// índice de render (FL, FR, RR, RL) -> rueda física (FL, FR, RL, RR)
	static readonly int[] PhysIndex = new int[] { 0, 1, 3, 2 };

	// ---- salidas de solo lectura (depuración / otras tareas)
	public float ExtraBodyRoll => _extraBodyAngle.x;
	public float ExtraBodyPitch => _extraBodyAngle.y;
	public float ShiftPitchAngle => _shiftPitchAngle;
	/// <summary>mShifting (1 → 0 al subir, −1 → 0 al bajar). Lo lee MWExhaustFx (tarea 11: llamas de CF_BLOWOFF).</summary>
	public float Shifting => _shifting;
	public float EngineTorqueAngle => _engineTorqueAngle;
	public float EngineVibrationAngle => _engineVibrationAngle;
	public Vector3 RoadNoise => _roadNoise;
	public Vector3 WheelHop => _wheelHop;
	/// <summary>Último roll / pitch (rad) y altura (m) aplicados al pivote de la carrocería.</summary>
	public float Roll { get; private set; }
	public float Pitch { get; private set; }
	public float Ride { get; private set; }
	/// <summary>Aceleración del auto en g (adelante, izquierda) usada este cuadro.</summary>
	public Vector2 AccelG { get; private set; }

	/// <summary>Compresión extra (m) por salto de rueda trasera (UpdateTires), por rueda física.</summary>
	public float GetTireHopCompression( int physWheel ) => _tireHop[physWheel];

	protected override void OnAwake()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		string json = MWCarDefinition.SlotOf( this, "BodyMotion" );
		if ( json == null ) { Enabled = false; return; }
		Data = Json.Deserialize<MWBodyMotionData>( json );
		if ( Data is null ) Log.Warning( "MWBodyMotion: no se pudo leer la ranura BodyMotion" );
	}

	bool Ready => Data is not null && Vehicle?.Suspension is not null && Vehicle.Body is not null;

	static float Ramp( float a, float min, float max ) => MWU.Ramp( a, min, max );
	static float D2R( float d ) => d * 0.017453f; // PC: ×0.017453

	/// <summary>
	/// Primera mitad de CarRenderConn::Update: mAnimTime, aceleración (BuildRenderMatrix), paquete del auto
	/// (DrawCar / DrawPerformanceCar::OnService) y el salto de ruedas de UpdateTires.
	/// </summary>
	public void BeginFrame( float dT )
	{
		if ( !Ready ) return;

		_animTime += dT;
		if ( Tweak_MaxCarAnimTime <= _animTime ) _animTime -= Tweak_MaxCarAnimTime;

		var body = Vehicle.Body;
		var susp = Vehicle.Suspension;
		var engine = Vehicle.Engine;

		// BuildRenderMatrix: aceleración = Δvelocidad / dT.
		// APROXIMACIÓN: el juego la mide por cuadro de render; aquí la física corre a 60 Hz fijos y el cuadro puede
		// ser más rápido, así que se mide por paso de simulación (si no, sale 0 o un pico según el cuadro).
		float simTime = Vehicle.Context != null ? Vehicle.Context.SimTime : 0f;
		if ( _lastSimTime < 0f || simTime < _lastSimTime ) { _lastVel = body.LinearVel; _accel = MWV3.Zero; _lastSimTime = simTime; }
		else if ( simTime > _lastSimTime )
		{
			_accel = (body.LinearVel - _lastVel) * (1f / (simTime - _lastSimTime));
			_lastVel = body.LinearVel;
			_lastSimTime = simTime;
		}

		// ---- DrawCar::OnService
		_pktExtraBodyMotion = Vehicle.Spec.Chassis.RenderMotion; // Chassis::GetRenderMotion (RENDER_MOTION)
		_groundState = 0;
		for ( int r = 0; r < 4; r++ )
		{
			var tire = susp.Tires[PhysIndex[r]];
			_pktSlip[r] = 0f;
			if ( tire.IsOnGround )
			{
				float slip = MathF.Abs( tire.Slip );
				float tolerance = tire.MaxSlip; // GetToleratedSlip
				_pktSlip[r] = slip > tolerance ? slip - tolerance : 0f;
				_groundState |= 1 << r;
			}
		}

		// ---- DrawPerformanceCar::OnService: potencia y régimen solo en reversa/neutro o en la largada
		_pktGear = engine.CurrentGear;
		_pktEnginePower = 0f;
		_pktEngineSpeed = 0f;
		if ( engine.CurrentGear < 2 || Vehicle.Context.IsStaging )
		{
			_pktEngineSpeed = Ramp( engine.RPM, engine.GetMinRPM(), engine.GetMaxRPM() );
			_pktEnginePower = Ramp( engine.GetHorsePower(), engine.GetMinHorsePower(), engine.GetMaxHorsePower() );
		}

		// CarRenderConn::OnEvent(E_UPSHIFT / E_DOWNSHIFT).
		// APROXIMACIÓN: no se encontró quién manda el evento al render; se dispara al cambiar la marcha de MWEngineRacer.
		if ( engine.CurrentGear != _lastGear )
		{
			_shifting = engine.CurrentGear > _lastGear ? 1f : -1f;
			_lastGear = engine.CurrentGear;
		}

		UpdateTireHop();
	}

	/// <summary>Parte de UpdateTires que mueve la carrocería: mWheelHop y la compresión extra de las ruedas traseras.</summary>
	void UpdateTireHop()
	{
		float wheelHopRoll = 0f, wheelHopPitch = 0f, tireHop = 0f;
		bool hopWheels = false;
		_flatTireAngle = Vector3.Zero;

		float hopScale = Data.WheelHopScale;
		if ( 0f < _pktExtraBodyMotion && 0f < hopScale )
		{
			float k = hopScale * hopScale * _pktExtraBodyMotion;
			wheelHopRoll = k * D2R( Tweak_WheelHopRollAngle ) * MathF.Abs( MathF.Sin( _animTime + Tweak_WheelHopFrequency * MathF.PI * 0.5f ) );
			wheelHopPitch = k * D2R( Tweak_WheelHopAngle ) * MathF.Abs( MathF.Sin( _animTime * (Tweak_WheelHopFrequency * MathF.Tau) ) );
			tireHop = k * D2R( Tweak_WheelHopTireAngle ) * MathF.Abs( MathF.Sin( (_animTime + 0.5f) * (Tweak_WheelHopFrequency * MathF.Tau) ) );
			hopWheels = true;
		}

		_wheelHop = Vector3.Zero;
		var off = Data.TireOffsets;
		for ( int r = 0; r < 4; r++ )
		{
			_tireHop[PhysIndex[r]] = 0f;
			bool onground = ((_groundState >> r) & 1) != 0;
			if ( r > 1 && onground && hopWheels )
			{
				float slip = _pktSlip[r];
				float hopSpeedScale = 0f < slip
					? Ramp( slip, Tweak_WheelHopMinBurnout, Tweak_WheelHopMaxBurnout )
					: Ramp( -slip, Tweak_WheelHopMinBrake, Tweak_WheelHopMaxBrake );

				_wheelHop = new Vector3( _wheelHop.x, (wheelHopPitch * hopSpeedScale), _wheelHop.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				_wheelHop = new Vector3( _wheelHop.x, _wheelHop.y, (MathF.Max( _wheelHop.z, off[0][0] * MathF.Sin( wheelHopPitch * hopSpeedScale ) )) ); // Breen 1.0.12: sin mutar un campo de Vector3
				_wheelHop = new Vector3( (wheelHopRoll * hopSpeedScale), _wheelHop.y, _wheelHop.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				_tireHop[PhysIndex[r]] = MathF.Sin( tireHop * hopSpeedScale ) * (off[0][0] - off[r][0]);
			}
		}
	}

	/// <summary>
	/// Segunda mitad de CarRenderConn::Update: UpdateRoadNoise, UpdateBodyAnimation, UpdateEngineAnimation y
	/// UpdateRenderMatrix. `wheelPos` = centro de cada rueda (índice físico) en ejes del modelo (metros), tal como
	/// quedó tras colocar las ruedas; `bodyPivot` es el GameObject de la carrocería, hijo del origen del modelo.
	/// </summary>
	public void EndFrame( float dT, GameObject bodyPivot, Func<int, Vector3> wheelPos, Func<int, float> wheelRadius )
	{
		if ( !Ready || bodyPivot is null ) return;

		float carspeed = Vehicle.Body.LinearVel.Length;
		UpdateRoadNoise( carspeed );
		if ( dT > 0f )
		{
			UpdateBodyAnimation( dT, carspeed );
			UpdateEngineAnimation( dT, carspeed );
		}
		UpdateRenderMatrix( bodyPivot, wheelPos, wheelRadius );
	}

	void AddRoadNoise( float speed, int tires, MWRoadNoiseRecord noise )
	{
		if ( noise is null || !(noise.Frequency * noise.Amplitude * noise.MaxSpeed > 0f) ) return;

		float intensity = Ramp( speed, noise.MinSpeed, noise.MaxSpeed );
		float frequency = noise.Frequency * intensity;
		float amplitude = Data.RoadNoise * D2R( noise.Amplitude ) * intensity;

		// máscaras del juego (índices de render FL, FR, RR, RL)
		int front = 3, rear = 12, right = 9, left = 6;
		int doFront = tires & front, doRear = tires & rear, doLeft = tires & left, doRight = tires & right;
		bool doRoll = (doFront | doRear) != 0;

		float noisePitch = 0f;
		if ( doRoll )
		{
			noisePitch = amplitude * (MathF.Sin( _animTime * (frequency * MathF.Tau) ) * 0.5f);
			if ( doFront == 0 ) noisePitch = MathF.Abs( noisePitch );
			if ( doRear == 0 ) noisePitch = -MathF.Abs( noisePitch );
		}

		float noiseRoll = 0f;
		if ( doRoll )
		{
			noiseRoll = amplitude * MathF.Sin( (_animTime + 0.33f) * (frequency * MathF.Tau) );
			if ( doRight == 0 ) noiseRoll = MathF.Abs( noiseRoll );
			if ( doLeft == 0 ) noiseRoll = -MathF.Abs( noiseRoll );
		}

		_roadNoise = new Vector3( _roadNoise.x, _roadNoise.y + (noisePitch), _roadNoise.z ); // Breen 1.0.12: sin mutar un campo de Vector3
		_roadNoise = new Vector3( _roadNoise.x + (noiseRoll), _roadNoise.y, _roadNoise.z ); // Breen 1.0.12: sin mutar un campo de Vector3
	}

	void UpdateRoadNoise( float carspeed )
	{
		_roadNoise = Vector3.Zero;

		MWRoadNoiseRecord roughness = null;
		MWRoadNoiseRecord tireNoise = null;
		string surfKey = SurfaceOverride ?? "asphalt";
		if ( Data.SurfaceRenderNoise != null && Data.SurfaceRenderNoise.ContainsKey( surfKey ) ) tireNoise = Data.SurfaceRenderNoise[surfKey];
		for ( int r = 0; r < 4; r++ )
		{
			if ( ((_groundState >> r) & 1) == 0 || tireNoise is null ) continue;
			float best = roughness is null ? 0f : roughness.Amplitude * roughness.Frequency;
			if ( tireNoise.Amplitude * tireNoise.Frequency > best ) roughness = tireNoise;
		}

		AddRoadNoise( carspeed, _groundState, roughness );
		// pinchazos: el port no tiene ruedas reventadas (mBlowOuts = 0)
		AddRoadNoise( carspeed, _groundState & 0, Data.BlowOutNoise );

		float siny = MathF.Sin( _roadNoise.y );
		float sinx = MathF.Sin( _roadNoise.x );
		var off = Data.TireOffsets;
		_roadNoise = new Vector3( _roadNoise.x, _roadNoise.y, (MathF.Max( off[0][0] * siny, 0f )) ); // Breen 1.0.12: sin mutar un campo de Vector3
		_roadNoise = new Vector3( _roadNoise.x, _roadNoise.y, (MathF.Max( off[3][0] * siny, _roadNoise.z )) ); // Breen 1.0.12: sin mutar un campo de Vector3
		_roadNoise = new Vector3( _roadNoise.x, _roadNoise.y, (MathF.Max( off[0][1] * sinx, _roadNoise.z )) ); // Breen 1.0.12: sin mutar un campo de Vector3
		_roadNoise = new Vector3( _roadNoise.x, _roadNoise.y, (MathF.Max( off[1][1] * sinx, _roadNoise.z )) ); // Breen 1.0.12: sin mutar un campo de Vector3
	}

	void UpdateBodyAnimation( float dT, float speed )
	{
		var m = Vehicle.Body.Matrix;
		// mRenderMatrix.v1 = izquierda (MW: −Right), v0 = adelante
		float leftAccel = -MWV3.Dot( _accel, m.Right ) / GRAVITY;
		float fwdAccel = MWV3.Dot( _accel, m.Forward ) / GRAVITY;
		AccelG = new Vector2( fwdAccel, leftAccel );

		var pitchControl = fwdAccel < 0f ? Data.BodyDive : Data.BodySquat;
		var rollControl = Data.BodyRoll;
		float maxPitch = _pktExtraBodyMotion * D2R( pitchControl.DegPerG );
		float ratePitch = dT * pitchControl.DegPerSec * 0.017453f;
		float maxRoll = _pktExtraBodyMotion * D2R( rollControl.DegPerG );
		float rateRoll = dT * rollControl.DegPerSec * 0.017453f;

		if ( MathF.Abs( leftAccel ) < Tweak_BodyAnimNoiseReduction ) leftAccel = 0f;
		if ( MathF.Abs( fwdAccel ) < Tweak_BodyAnimNoiseReduction ) fwdAccel = 0f;

		float destX = (maxRoll + maxRoll) * (Ramp( leftAccel, -rollControl.MaxGs, rollControl.MaxGs ) - 0.5f);
		// igual en PC: fwd_accel ya está en g y se vuelve a dividir por 9,8 (× −0.10204081)
		float destY = (maxPitch + maxPitch) * (Ramp( -fwdAccel / GRAVITY, -pitchControl.MaxGs, pitchControl.MaxGs ) - 0.5f);

		if ( speed < 1f ) { destX = 0f; destY = 0f; }

		if ( destX > _extraBodyAngle.x ) _extraBodyAngle.x = MathF.Min( _extraBodyAngle.x + rateRoll, destX );
		else if ( destX < _extraBodyAngle.x ) _extraBodyAngle.x = MathF.Max( _extraBodyAngle.x - rateRoll, destX );

		if ( destY > _extraBodyAngle.y ) _extraBodyAngle.y = MathF.Min( _extraBodyAngle.y + ratePitch, destY );
		else if ( destY < _extraBodyAngle.y ) _extraBodyAngle.y = MathF.Max( _extraBodyAngle.y - ratePitch, destY );
	}

	void UpdateEngineAnimation( float dT, float carSpeed )
	{
		if ( _shifting != 0f )
		{
			float shiftSpeed = D2R( Data.ShiftSpeed );
			float maxPitch = D2R( Data.ShiftAngle );
			int gear = _pktGear - MWGear.First;

			if ( 0f < shiftSpeed && 0f < maxPitch && gear >= 0 && Tweak_EngineAnimShiftMinSpeed < carSpeed )
			{
				float fwdAccel = MWV3.Dot( _accel, Vehicle.Body.Matrix.Forward ) / GRAVITY;
				float accelRatio = Ramp( MathF.Abs( fwdAccel ), Tweak_EngineAnimShiftMinAcc, Tweak_EngineAnimShiftMaxAcc );
				float gearRatio = MathF.Pow( Tweak_EngineAnimShiftGearScale, gear );

				// UMath::Sina(x) = sin(x·2π) (PC: fsin(|mShifting|·0.5·6.2831855))
				_shiftPitchAngle = MathF.Sin( MathF.Abs( _shifting ) * 0.5f * MathF.Tau ) * maxPitch * gearRatio * accelRatio;

				if ( _shifting > 0f )
					_shifting = MathF.Max( _shifting - dT * shiftSpeed / maxPitch, 0f );
				else if ( _shifting < 0f )
				{
					_shiftPitchAngle *= Tweak_EngineAnimShiftDownScale;
					_shifting = MathF.Min( _shifting + dT * shiftSpeed / maxPitch, 0f );
				}
			}
			else
			{
				_shifting = 0f;
				_shiftPitchAngle = 0f;
			}
		}
		else _shiftPitchAngle = 0f;

		float delta = _pktEnginePower - _enginePower;
		if ( MathF.Abs( delta ) < Tweak_EngineAnimNoiseReduction ) delta = 0f;
		float revAccel = delta / dT;
		_enginePower = Math.Clamp( _enginePower + delta, 0f, 1f );
		_enginePitchAngle = 0f; // mAnimatedCarPitch: solo en NIS

		// mAnimatedCarRoll = 0 (solo NIS)
		float maxRev = _pktEnginePower * _pktEngineSpeed * D2R( Data.EngineRevAngle );
		float revSpeed = D2R( Data.EngineRevSpeed );
		float desired = maxRev * Ramp( revAccel * Data.EngineRev, 0f, 0.2f );
		if ( _engineTorqueAngle < desired )
			_engineTorqueAngle = MathF.Min( revSpeed * dT + _engineTorqueAngle, desired );
		else
			_engineTorqueAngle = MathF.Max( _engineTorqueAngle - revSpeed * dT, desired );
		_engineTorqueAngle = Math.Clamp( _engineTorqueAngle, 0f, MathF.Max( maxRev, 0f ) );

		// mAnimatedCarShake = 0 (solo NIS)
		float maxVib = D2R( Data.EngineVibrationMax );
		float minVib = D2R( Data.EngineVibrationMin );
		_engineVibrationAngle = _pktEngineSpeed * MathF.Sin( _animTime * MathF.Tau * Data.EngineVibrationFreq ) * (minVib + maxVib * _pktEngineSpeed);
	}

	void UpdateRenderMatrix( GameObject bodyPivot, Func<int, Vector3> wheelPos, Func<int, float> wheelRadius )
	{
		// PC (disasm 00747135..007471a9): roll suma mRoadNoise.y (no .x), igual que el decomp
		float roll = _wheelHop.x + _extraBodyAngle.x + _flatTireAngle.x + _roadNoise.y + _engineTorqueAngle + _engineVibrationAngle;
		float pitch = _wheelHop.y + _extraBodyAngle.y + _flatTireAngle.y + _roadNoise.y + _enginePitchAngle + _shiftPitchAngle
			+ D2R( Data.ExtraPitch );
		float ride = _wheelHop.z + _roadNoise.z + _flatTireAngle.z + MWU.INCH2METERS( Data.RideHeight );

		// eRotateX / eRotateY (dextrógiros: +roll levanta el lado izquierdo, +pitch baja la trompa);
		// rotmat = xmat·ymat en vectores fila = primero roll y después pitch.
		var rot = Rotation.FromAxis( Vector3.Forward, roll.RadianToDegree() );
		rot = Rotation.FromAxis( Vector3.Left, pitch.RadianToDegree() ) * rot;
		var up = rot * Vector3.Up;
		var pos = up * ride;

		// WheelWell: si la parte de arriba de una rueda (en ejes de la carrocería girada) pasa el pasarruedas, se sube
		// la carrocería; las ruedas quedan donde estaban en el mundo.
		float wheelWell = MWU.INCH2METERS( Data.WheelWell );
		if ( 0f < wheelWell )
		{
			var inv = rot.Inverse;
			float tireTop = float.MinValue;
			for ( int i = 0; i < 4; i++ )
			{
				var local = inv * (wheelPos( i ) - pos);
				tireTop = MathF.Max( tireTop, local.z + wheelRadius( i ) );
			}
			if ( tireTop > wheelWell ) pos += up * (tireTop - wheelWell);
		}

		Roll = roll;
		Pitch = pitch;
		Ride = Vector3.Dot( pos, up );
		bodyPivot.LocalRotation = rot;
		bodyPivot.LocalPosition = pos * MWSpace.MetersToInches;
	}
}

public sealed class MWBodyMotionCurve { public float DegPerG { get; set; } public float MaxGs { get; set; } public float DegPerSec { get; set; } }

public sealed class MWRoadNoiseRecord { public float Frequency { get; set; } public float Amplitude { get; set; } public float MinSpeed { get; set; } public float MaxSpeed { get; set; } }

public sealed class MWBodyMotionData
{
	public MWBodyMotionCurve BodyRoll { get; set; }
	public MWBodyMotionCurve BodySquat { get; set; }
	public MWBodyMotionCurve BodyDive { get; set; }
	public float ShiftAngle { get; set; }
	public float ShiftSpeed { get; set; }
	public float EngineRev { get; set; }
	public float EngineRevAngle { get; set; }
	public float EngineRevSpeed { get; set; }
	public float EngineVibrationFreq { get; set; }
	public float EngineVibrationMax { get; set; }
	public float EngineVibrationMin { get; set; }
	public float ExtraPitch { get; set; }
	public float RideHeight { get; set; }
	public float RoadNoise { get; set; }
	public float WheelHopScale { get; set; }
	public float WheelWell { get; set; }
	public float[][] TireOffsets { get; set; }
	public System.Collections.Generic.Dictionary<string, MWRoadNoiseRecord> SurfaceRenderNoise { get; set; }
	public MWRoadNoiseRecord BlowOutNoise { get; set; }
}

