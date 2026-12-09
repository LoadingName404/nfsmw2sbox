
/// <summary>
/// Chassis + MWSuspensionRacer (Physics/Behaviors/Chassis.cpp y MWSuspensionRacer.cpp).
/// Suspensión, neumáticos, dirección, aerodinámica, derrape y ayudas de manejo del jugador.
/// Las ramas de IA, drag race y daños quedan con sus valores "de serie". Los ajustes finos (Physics::Tunings, tuneo 04)
/// se leen de MWVehicleContext.Tunings (PVehicle::GetTunings).
/// </summary>
public sealed class MWSuspensionRacer
{
	// ------------------------------------------------------------------ constantes (Chassis.cpp)
	const float Tweak_TireHeatTime = 3f;
	const float Tweak_TireUnHeatTime = 6f;
	const float Tweak_MaxStaticSlip = 1.5f;
	const float Tweak_MinStaticSlip = 0.5f;
	const float Tweak_MaxStaticSlipSpeed = 71f;
	const float Tweak_MinStaticSlipSpeed = 10f;
	const float Tweak_DragGripBoost = 3f;
	const float Tweak_DragTractionBoost = 1.1f;
	const float Traction_RangeMaxSpeedMPH = 85f;
	const float Tweak_GlobalGripScale = 1.2f;
	const float Tweak_GlobalTractionScale = 1.1f;
	const float Tweak_ReverseTractionScale = 2f;
	const float AeroDropOff = 0.5f;
	const float AeroDropOffMin = 0.4f;
	const float OffThrottleDragFactor = 2f;
	const float OffThrottleDragCenterHeight = -0.1f;

	static readonly MWTable TractionRangeTable = new MWTable( new float[] { 0.909f, 1.045f, 1.09f, 1.09f, 1.09f, 1.09f, 1.09f, 1.045f, 1f, 1f }, 0f, 1f );
	static readonly MWTable GripRangeTable = new MWTable( new float[] { 0.833f, 0.958f, 1.008f, 1.0167f, 1.033f, 1.033f, 1.033f, 1.0167f, 1f, 1f }, 0f, 1f );

	// salto / estabilizador (Chassis::DoJumpStabilizer)
	static readonly MWGraph JumpStabilization = new MWGraph( new float[] { 0f, 0f, 0.4f, 0.15f, 2f, 5f } );
	const float fPitchStabilizerAction = 40f;
	const float fRollStabilizerAction = 20f;
	const float fStablizationAltitude = 15f;
	const float fStabilizerUp = 0.8f;
	const float fStabilizerSpeed = 5f;
	const float fExtraLandingGravity = 3f;
	const float fLandingGravitySpeed = 20f;
	const float fLandingGravityUpThreshold = 0.96f;
	const float fLandingGravityMinTime = 1f;
	const float fLandingGravityMinAltitude = 2f;
	const float fLandingGravityMaxAltitude = 6f;

	// ------------------------------------------------------------------ constantes (MWSuspensionRacer.cpp)
	const float EPSILON = 0.000001f;
	const float ABSOLUTE_MAX_STEERING = 45f;
	const float ENABLE_ROLL_STOPS_THRESHOLD = 0.2f; // VehicleSystem.cpp
	const float STEERING_INPUT_WINDOW = 0.55f;
	const float STEERING_INPUT_SPEED_WINDOW = 0.15f;
	const float Tweak_SteerDragReduction = 0.15f;
	const float Tweak_GameBreakerExtraGs = -2f;
	const float TweakGameBreakerRampOutPhysicsTime = 1f / 3f;
	const float Tweak_DragAeroMult = 1.5f;
	const float PostCollisionSteerReductionDuration = 1f;
	const float MAX_SPEED = 160f;
	const float BrakeSteeringRangeMultiplier = 1.45f;
	const float SteeringSpeed = 180f;
	const float HardTurnSteeringThreshold = 0.5f;
	const float HardTurnTightenSpeed = 0f;
	const float Tweak_GameBreakerMaxSteer = 60f;
	const float Tweak_DragYawSpeed = 1.6f;
	const float Tweak_TractionControlMaxAngle = 16f;
	const float Tweak_TractionFowardSlip = 20f;

	static readonly MWGraph PostCollisionSteerReductionTable = new MWGraph( new float[] { 0f, 0.2f, 0.2f, 0.5f, 0.5f, 0.7f, 0.7f, 1f } );
	static readonly MWTable SteeringRangeTable = new MWTable( new float[] { 40f, 20f, 10f, 5.5f, 4.5f, 3.25f, 2.9f, 2.9f, 2.9f, 2.9f }, 0f, MAX_SPEED );
	static readonly MWTable SteeringRangeCoeffTable = new MWTable( new float[] { 1f, 1.05f, 1.1f, 1.2f, 1.3f, 1.4f }, 0f, 1f );
	static readonly MWTable SteeringSpeedTable = new MWTable( new float[] { 1f, 1f, 1f, 0.56f, 0.5f, 0.35f, 0.3f, 0.3f, 0.3f, 0.3f }, 0f, MAX_SPEED );
	static readonly MWTable SteeringInputSpeedCoeffTable = new MWTable( new float[] { 1f, 1.05f, 1.1f, 1.5f, 2.2f, 3.1f }, 0f, 10f );
	static readonly MWTable SteeringInputCoeffTable = new MWTable( new float[] { 1f, 1.05f, 1.1f, 1.2f, 1.3f, 1.4f }, 0f, 1f );
	static readonly MWTable SteerInputRemap = new MWTable( new float[] {
		-1f, -0.712f, -0.453f, -0.303f, -0.216f, -0.148f, -0.116f, -0.08f, -0.061f, -0.034f, 0f,
		0.034f, 0.061f, 0.08f, 0.116f, 0.148f, 0.216f, 0.303f, 0.453f, 0.712f, 1f }, -1f, 1f );

	// burnout
	static readonly MWGraph BurnoutFrictionTable = new MWGraph( new float[] { 0f, 1f, 5f, 0.8f, 9f, 0.9f, 12.6f, 0.833f, 17.1f, 0.72f, 25f, 0.65f } );
	const float BurnOutCancelSlipValue = 0.5f;
	const float BurnOutYawCancel = 0.5f;
	const float BurnOutAllowTime = 1f;
	const float BurnOutMaxSpeed = 20f;
	const float BurnOutFishTailTime = 2f;
	const int BurnOutFishTails = 6;

	// yaw control / freno de mano
	const float EBrakeYawControlMin = 0.5f;
	const float EBrakeYawControlOnSpeed = 1f;
	const float EBrakeYawControlOffSpeed = 20f;
	const float EBrake180Yaw = 0.3f;
	const float EBrake180Speed = 80f;
	const float LowSpeedSpeed = 0f;
	const float HighSpeedSpeed = 30f;
	const float MaxYawBonus = 0.35f;
	const float LowSpeedYawBoost = 0f;
	const float HighSpeedYawBoost = 1f;
	const float YawEBrakeThreshold = 0.5f;
	const float YawAngleThreshold = 20f;

	// derrape
	static readonly MWGraph DriftStabilizerTable = new MWGraph( new float[] { 0f, 0f, 0.2617994f, 0.1f, 0.52359879f, 0.45f, 0.78539819f, 0.85f, 1.0471976f, 0.95f, 1.5533431f, 1.15f, 1.5707964f, 0f } );
	static readonly MWTable DriftRearFrictionTable = new MWTable( new float[] { 1.1f, 0.95f, 0.87f, 0.77f, 0.67f, 0.6f, 0.51f, 0.43f, 0.37f, 0.34f }, 0f, 1f );
	const float DriftRotationalStabalizer = 4f;
	const float DriftYawAngularVelCoeff = 0.5f;
	const float Tweak_MinDriftSpeedMPH = 30f;
	const float Tweak_DriftSlipAngle = 12f;
	const float Tweak_DriftEnterSpeed = 30f;
	const float Tweak_DriftCounterSteer = 4f;

	// ------------------------------------------------------------------ estado
	MWCarSpec _spec;
	MWBody _rb;
	MWVehicleContext _vehicle;
	MWVehicle _ground;
	public MWEngineRacer Transmission;

	public MWTire[] Tires = new MWTire[4];
	public int NumWheelsOnGround;
	public float GameBreaker;
	float _jumpTime;
	float _jumpAltitude;
	public float TireHeat;

	// Drift
	public enum DriftState { Out, Enter, In, Exit }
	public DriftState Drift;
	public float DriftValue;

	// Burnout
	int _burnState;
	float _burnTime;
	float _burnTraction = 1f;
	float _burnAllow;

	// Steering
	float _steerPrevious;
	public float[] SteerWheels = new float[2];
	float _steerLastMaximum = ABSOLUTE_MAX_STEERING;
	float _steerLastInput;
	MWAverageWindow _inputAverage = new MWAverageWindow( STEERING_INPUT_WINDOW, 60f );
	MWAverageWindow _inputSpeedCoeffAverage = new MWAverageWindow( STEERING_INPUT_SPEED_WINDOW, 60f );
	public float CollisionTimer;
	public float WallNoseTurn;
	public float WallSideTurn;
	float _yawControl = 1f;

	public MWInputControls Controls;

	public MWSuspensionRacer( MWCarSpec spec, MWBody rb, MWVehicleContext vehicle, MWVehicle ground )
	{
		_spec = spec;
		_rb = rb;
		_vehicle = vehicle;
		_ground = ground;
		ResetSteering();
		CreateTires();
	}

	MWChassisSpec Chassis => _spec.Chassis;
	MWTiresSpec TireInfo => _spec.Tires;

	// ------------------------------------------------------------------ helpers de rueda
	static bool IsFront( int i ) => i < 2;
	static bool IsRear( int i ) => i >= 2;
	bool RearWheelDrive => _spec.Transmission.TorqueSplit < 1f;
	bool FrontWheelDrive => _spec.Transmission.TorqueSplit > 0f;
	bool IsDriveWheel( int i ) => (IsRear( i ) && RearWheelDrive) || (IsFront( i ) && FrontWheelDrive);

	public float GetWheelAngularVelocity( int index )
	{
		var tire = Tires[index];
		if ( tire.BrakeLocked ) return 0f;
		if ( !tire.IsOnGround || !tire.IsSlipping ) return tire.AV;
		return tire.RoadSpeed / tire.Radius;
	}

	public void SetWheelAngularVelocity( int wheel, float w ) => Tires[wheel].AV = w;
	public bool IsWheelOnGround( int i ) => Tires[i].IsOnGround;
	public float GetWheelSlip( int i ) => Tires[i].Slip;

	/// <summary>Ángulo de dirección de una rueda en grados (para dibujar).</summary>
	public float GetWheelSteerDegrees( int wheel ) => wheel < 2 ? MWU.RAD2DEG( SteerWheels[wheel] ) : 0f;

	/// <summary>
	/// SuspensionRacer::GetRideHeight (PC @ 0068e530) = RIDE_HEIGHT + Tunings RIDEHEIGHT (pulgadas → m).
	/// </summary>
	public float GetRideHeight( int idx )
	{
		float ride = MWU.INCH2METERS( Chassis.RideHeight[idx / 2] );
		var tunings = _vehicle.Tunings;
		if ( tunings != null ) ride += MWU.INCH2METERS( tunings.Get( MWTuningPath.RideHeight ) );
		return ride;
	}

	/// <summary>Tunings RIDEHEIGHT en pulgadas (0 sin ajustes): SuspensionRacer::OnTaskSimulate y DoWheelForces.</summary>
	float RideExtra()
	{
		var tunings = _vehicle.Tunings;
		return tunings != null ? tunings.Get( MWTuningPath.RideHeight ) : 0f;
	}

	/// <summary>
	/// Chassis::GuessCompression (PC @ 0068d2c0): compresión estática de una rueda para una fuerza vertical
	/// (negativa = hacia abajo): −downforce·0.25 / SPRING_STIFFNESS (lb/in → N/m). La usa PVehicle::SetVehicleOnGround.
	/// </summary>
	public float GuessCompression( int idx, float downforce )
		=> downforce < 0f ? downforce * 0.25f * (-1f / MWU.LBIN2NM( Chassis.SpringStiffness[idx / 2] )) : 0f;

	void CreateTires()
	{
		for ( int i = 0; i < 4; ++i )
		{
			float diameter = MWPhysicsInfo.WheelDiameter( TireInfo, IsFront( i ) );
			Tires[i] = new MWTire( diameter * 0.5f, i, TireInfo, _spec.Brakes );
		}
		PlaceTires();
	}

	/// <summary>Brazos de las ruedas (SuspensionRacer::Create): dependen de TRACK_WIDTH, SECTION_WIDTH, WHEEL_BASE y FRONT_AXLE.</summary>
	void PlaceTires()
	{
		var dimension = _rb.Dimension;
		float wheelbase = Chassis.WheelBase;
		float axleWidthF = Chassis.TrackWidth[0] - TireInfo.SectionWidth[0] * 0.001f;
		float axleWidthR = Chassis.TrackWidth[1] - TireInfo.SectionWidth[1] * 0.001f;
		float frontAxle = Chassis.FrontAxle;

		Tires[0].LocalArm = new Vector3( -axleWidthF * 0.5f, -dimension.y, frontAxle );
		Tires[1].LocalArm = new Vector3( axleWidthF * 0.5f, -dimension.y, frontAxle );
		Tires[2].LocalArm = new Vector3( -axleWidthR * 0.5f, -dimension.y, frontAxle - wheelbase );
		Tires[3].LocalArm = new Vector3( axleWidthR * 0.5f, -dimension.y, frontAxle - wheelbase );
	}

	/// <summary>
	/// Tuneo 04: cambia las estadísticas (mejoras de rendimiento) sin reiniciar el estado. En MW el auto se crea de nuevo
	/// tras el garaje; lo que SuspensionRacer calcula al crear (radio de cada rueda con su llanta y neumático, brazos de las
	/// ruedas) se recalcula aquí; el resto lo leen los comportamientos en vivo. APROXIMACIÓN: el cambio en marcha.
	/// </summary>
	public void SetSpec( MWCarSpec spec )
	{
		_spec = spec;
		for ( int i = 0; i < 4; ++i )
		{
			float diameter = MWPhysicsInfo.WheelDiameter( TireInfo, IsFront( i ) );
			Tires[i].SetSpecs( diameter * 0.5f, TireInfo, _spec.Brakes );
		}
		PlaceTires();
	}

	void ResetSteering()
	{
		_steerPrevious = 0f;
		SteerWheels[0] = SteerWheels[1] = 0f;
		_steerLastMaximum = ABSOLUTE_MAX_STEERING;
		_steerLastInput = 0f;
		_inputAverage.Reset( 0f );
		_inputSpeedCoeffAverage.Reset( 0f );
		CollisionTimer = 0f;
		WallNoseTurn = 0f;
		WallSideTurn = 0f;
		_yawControl = 1f;
	}

	void ResetBurnout()
	{
		_burnState = 0;
		_burnTime = 0f;
		_burnTraction = 1f;
		_burnAllow = 0f;
	}

	/// <summary>MWSuspensionRacer::Reset: coloca las ruedas en el suelo y limpia estados.</summary>
	public void Reset()
	{
		var vUp = _rb.Matrix.Up;
		int onGround = 0;
		GameBreaker = 0f;
		for ( int i = 0; i < 4; ++i )
		{
			var wheel = Tires[i];
			wheel.Reset();
			if ( wheel.UpdatePosition( MWV3.Zero, MWV3.Zero, _rb.Matrix, _rb.Matrix.Rotate( _rb.COG ), 0f, wheel.Radius, _ground, _rb.Dimension.y * 2f ) )
			{
				float upness = MWU.Clamp( MWV3.Dot( wheel.Normal, vUp ), 0f, 1f );
				float c = wheel.NormalW + GetRideHeight( i ) * upness;
				if ( c < 0f ) c = 0f;
				wheel.SetCompression( c );
				if ( c > 0f ) onGround++;
			}
		}
		NumWheelsOnGround = onGround;
		ResetSteering();
		ResetBurnout();
		Drift = DriftState.Out;
		DriftValue = 0f;
	}

	public void MatchSpeed( float speed )
	{
		foreach ( var t in Tires ) t.MatchSpeed( speed );
		ResetBurnout();
		Drift = DriftState.Out;
		DriftValue = 0f;
	}

	// ================================================================== Chassis
	void SetCOG( float extraBias, float extraRide )
	{
		float frontZ = Chassis.FrontAxle;
		float rearZ = frontZ - Chassis.WheelBase;
		float dimY = _rb.Dimension.y;

		float fwbias = (Chassis.FrontWeightBias + extraBias) * 0.01f;
		if ( NumWheelsOnGround == 0 ) fwbias = 0.5f;

		float cgZ = (frontZ - rearZ) * fwbias + rearZ;
		float cgY = MWU.INCH2METERS( Chassis.RollCenter ) - (dimY + MWU.Max(
			MWU.INCH2METERS( Chassis.RideHeight[0] + extraRide ),
			MWU.INCH2METERS( Chassis.RideHeight[1] + extraRide ) ));
		_rb.SetCenterOfGravity( new Vector3( 0f, cgY, cgZ ) );
	}

	float ComputeMaxSlip( MWChassisState state )
	{
		float ramp = MWU.Ramp( state.speed, Tweak_MinStaticSlipSpeed, Tweak_MaxStaticSlipSpeed );
		float result = ramp + Tweak_MinStaticSlip;
		if ( state.gear == MWGear.Reverse ) result = Tweak_MaxStaticSlipSpeed;
		return result;
	}

	void DoTireHeat( MWChassisState state )
	{
		if ( (state.flags & 1) != 0 )
		{
			for ( int i = 0; i < 4; ++i )
			{
				if ( GetWheelSlip( i ) > Tweak_MinStaticSlip )
				{
					TireHeat = MWU.Min( TireHeat + state.time / Tweak_TireHeatTime, 1f );
					return;
				}
			}
		}
		else if ( TireHeat > 0f )
		{
			TireHeat = MWU.Max( TireHeat - state.time / Tweak_TireUnHeatTime, 0f );
		}
	}

	float ComputeLateralGripScale( MWChassisState state )
	{
		if ( state.drag_style ) return Tweak_DragGripBoost;
		float ratio = MWU.Ramp( state.speed, 0f, MWU.MPH2MPS( Traction_RangeMaxSpeedMPH ) );
		return GripRangeTable.GetValue( ratio ) * Tweak_GlobalGripScale;
	}

	float ComputeTractionScale( MWChassisState state )
	{
		float result;
		if ( state.drag_style )
		{
			result = Tweak_DragTractionBoost;
		}
		else
		{
			float ratio = MWU.Ramp( state.speed, 0f, MWU.MPH2MPS( Traction_RangeMaxSpeedMPH ) );
			result = TractionRangeTable.GetValue( ratio ) * Tweak_GlobalTractionScale;
		}
		if ( state.gear == MWGear.Reverse ) result = Tweak_ReverseTractionScale;
		return result;
	}

	public enum SleepState { None = 0, All = 1, Lateral = 2 }

	SleepState DoSleep( MWChassisState state )
	{
		if ( (state.flags & 1) != 0 ) return SleepState.None;

		if ( state.speed < 0.5f )
		{
			if ( NumWheelsOnGround == 4 && (state.brake_input + state.ebrake_input) > 0f && state.gas_input == 0f )
			{
				if ( state.angular_vel.Length < 0.25f && !_rb.HasHadCollision )
				{
					_rb.Damp( state.speed < MWU.Epsilon ? 1f : 1f - state.speed );
					for ( int i = 0; i < 4; ++i ) SetWheelAngularVelocity( i, 0f );
					return SleepState.All;
				}
			}
		}

		if ( state.speed < 1f )
		{
			if ( state.angular_vel.Length < 0.25f && state.gas_input <= 0f )
			{
				var v = state.local_vel;
				var w = state.local_angular_vel;
				var f = _rb.ConvertWorldToLocal( _rb.Force );
				var t = _rb.ConvertWorldToLocal( _rb.Torque );

				v = new Vector3( v.x * (state.speed), v.y, v.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				w = new Vector3( w.x, w.y * (state.speed), w.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				f = new Vector3( (-f.x * (1f - state.speed)), f.y, f.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				t = new Vector3( t.x, (-t.y * (1f - state.speed)), t.z ); // Breen 1.0.12: sin mutar un campo de Vector3

				v = state.matrix.Rotate( v );
				w = state.matrix.Rotate( w );
				t = state.matrix.Rotate( t );
				f = state.matrix.Rotate( f );

				_rb.Resolve( f, t );
				_rb.LinearVel = v;
				_rb.AngularVel = w;
				return SleepState.Lateral;
			}
		}
		return SleepState.None;
	}

	// resultados de ComputeAckerman / DoSteering (en .csx no hay out)
	Vector3 _ackLeft, _ackRight;
	float _ackLeftAngle, _ackRightAngle;

	void ComputeAckerman( float steering, MWChassisState state )
	{
		bool goingRight = true;
		float wheelbase = Chassis.WheelBase;
		float wheeltrack = Chassis.TrackWidth[0];
		float steerInside = MWU.ANGLE2RAD( steering );

		if ( steerInside > MWU.PI ) steerInside -= MWU.TWOPI;
		if ( steerInside < 0f )
		{
			goingRight = false;
			steerInside = -steerInside;
		}

		float steerOutside = (wheelbase * steerInside) / (wheeltrack * steerInside + wheelbase);
		float steer0, steer1; // 0 = derecha, 1 = izquierda
		if ( goingRight )
		{
			steer0 = steerInside;
			steer1 = steerOutside;
		}
		else
		{
			steer1 = -steerInside;
			steer0 = -steerOutside;
		}

		_ackRight = state.matrix.Rotate( new Vector3( System.MathF.Sin( steer0 ), 0f, System.MathF.Cos( steer0 ) ) );
		_ackRightAngle = steer0;
		_ackLeft = state.matrix.Rotate( new Vector3( System.MathF.Sin( steer1 ), 0f, System.MathF.Cos( steer1 ) ) );
		_ackLeftAngle = steer1;
	}

	MWChassisState ComputeState( float dT )
	{
		var state = new MWChassisState();
		state.time = dT;
		state.flags = 0;
		state.inertia = _rb.InertiaTensor;
		state.dimension = _rb.Dimension;
		state.matrix = _rb.Matrix;

		state.linear_vel = _rb.LinearVel;
		state.local_vel = _rb.ConvertWorldToLocal( state.linear_vel );
		state.angular_vel = _rb.AngularVel;
		state.local_angular_vel = _rb.ConvertWorldToLocal( state.angular_vel );

		state.speed = state.linear_vel.Length;
		state.slipangle = state.local_vel.z < 1f ? 0f : MWU.Atan2a( state.local_vel.x, state.local_vel.z );

		state.gas_input = MWU.Clamp( Controls.Gas, 0f, 1f );
		state.brake_input = MWU.Clamp( Controls.Brake, 0f, 1f );
		state.ebrake_input = Controls.HandBrake;
		state.steer_input = MWU.Clamp( Controls.Steering, -1f, 1f );

		state.cog = _rb.COG;
		state.ground_effect = NumWheelsOnGround * 0.25f;
		state.mass = _rb.Mass;
		state.drag_style = _vehicle.IsDragRace;

		if ( _vehicle.IsStaging ) state.flags |= 1;

		state.nos_boost = Transmission?.NOSBoost ?? 1f;
		state.gear = Transmission?.CurrentGear ?? MWGear.Neutral;
		state.shift_boost = 1f;

		if ( (Transmission?.IsBlown ?? false) || _vehicle.IsDestroyed )
		{
			state.brake_input = 1f;
			state.gas_input = 0f;
			state.ebrake_input = 1f;
		}

		state.world_cog = state.matrix.Rotate( state.cog );
		state.blown_tires = 0;
		if ( _vehicle.IsDestroyed ) state.flags |= 2;
		return state;
	}

	/// <summary>Chassis.cpp: el ajuste AERODYNAMICS escala arrastre y carga aerodinámica (PC Chassis::DoAerodynamics @ 0068d8e0).</summary>
	const float Tweak_TuningAero_Drag = 0.25f;
	const float Tweak_TuningAero_DownForce = 0.25f;

	void DoAerodynamics( MWChassisState state, float dragPct, float aeroPct, float aeroFrontZ, float aeroRearZ, MWTunings tunings )
	{
		if ( dragPct > 0f )
		{
			float drag = state.speed * dragPct * Chassis.DragCoefficient;
			drag += drag * (OffThrottleDragFactor - 1f) * (1f - state.gas_input);
			if ( tunings != null ) drag += drag * Tweak_TuningAero_Drag * tunings.Get( MWTuningPath.Aerodynamics );

			var dragVector = state.linear_vel * -drag;
			var dragCenter = state.cog;
			if ( state.ground_effect >= 0.5f )
				dragCenter = new Vector3( dragCenter.x, dragCenter.y + (OffThrottleDragCenterHeight * (1f - state.gas_input)), dragCenter.z ); // Breen 1.0.12: sin mutar un campo de Vector3

			_rb.ResolveForce( dragVector, state.matrix.RotateTranslate( dragCenter ) );
		}

		if ( aeroPct > 0f )
		{
			float upness = MWU.Max( state.matrix.Up.y, 0f );
			if ( state.ground_effect >= 0.5f ) upness = 1f;

			var movementDir = state.matrix.Forward;
			if ( state.speed > 0.0001f ) movementDir = state.linear_vel * (1f / state.speed);

			float forwardness = MWU.Max( MWV3.Dot( movementDir, state.matrix.Forward ), 0f );
			forwardness = MWU.Max( AeroDropOffMin, MWU.Pow( forwardness, AeroDropOff ) );
			float downforce = aeroPct * upness * forwardness * MWPhysicsInfo.AerodynamicDownforce( Chassis, state.speed );
			if ( state.ground_effect == 0f ) downforce *= 0.8f;
			if ( tunings != null ) downforce += downforce * Tweak_TuningAero_DownForce * tunings.Get( MWTuningPath.Aerodynamics );

			if ( downforce > 0f )
			{
				var aeroCenter = state.cog;
				if ( state.ground_effect != 0f )
					aeroCenter = new Vector3( aeroCenter.x, aeroCenter.y, ((aeroFrontZ - aeroRearZ) * (Chassis.AeroCG * 0.01f) + aeroRearZ) ); // Breen 1.0.12: sin mutar un campo de Vector3

				var force = state.matrix.Rotate( new Vector3( 0f, -downforce, 0f ) );
				_rb.ResolveForce( force, state.matrix.RotateTranslate( aeroCenter ) );
			}
		}
	}

	void DoJumpStabilizer( MWChassisState state )
	{
		int nTouching = NumWheelsOnGround;
		bool resolve = false;
		var groundNormal = _rb.GroundNormal;
		float altitude = -_rb.GroundNormalW;
		float groundDot = MWV3.Dot( state.matrix.Up, groundNormal );

		var dampingTorque = MWV3.Zero;
		var dampingForce = MWV3.Zero;

		if ( nTouching == 0 )
		{
			_jumpTime += state.time;
			_jumpAltitude = MWU.Max( _jumpAltitude, altitude );

			float accel = fExtraLandingGravity;
			if ( _jumpTime > fLandingGravityMinTime && groundDot > fLandingGravityUpThreshold && _jumpAltitude > fLandingGravityMinAltitude &&
				state.linear_vel.y < 0f && altitude < fLandingGravityMaxAltitude )
			{
				float altRatio = 1f - MWU.Ramp( altitude, 0f, fLandingGravityMaxAltitude );
				float speedRatio = MWU.Ramp( state.speed, 0f, fLandingGravitySpeed );
				accel += altRatio * 10f * speedRatio;
			}
			dampingForce += new Vector3( 0f, -state.mass * accel, 0f );
			resolve = true;
		}
		else
		{
			_jumpTime = 0f;
			_jumpAltitude = 0f;
		}

		if ( nTouching < 2 && state.matrix.Up.y > fStabilizerUp && !_rb.InGroundContact )
		{
			float speedRamp = MWU.Ramp( state.speed, 0f, fStabilizerSpeed );
			float avelmag = state.local_angular_vel.Length;
			float damping = speedRamp * JumpStabilization.GetValue( avelmag );

			var moment = MWV3.Scale( state.local_angular_vel, state.inertia ) * -damping;
			moment = new Vector3( moment.x, 0f, moment.z ); // Breen 1.0.12: sin mutar un campo de Vector3
			dampingTorque += state.matrix.Rotate( moment );
			resolve = true;
		}

		if ( nTouching == 0 && groundNormal.y > 0.9f && state.matrix.Up.y > 0.1f && groundDot > 0.8f && altitude > MWU.Epsilon )
		{
			float altitudeRamp = 1f - MWU.Ramp( altitude, 0f, fStablizationAltitude );
			float speedRamp = MWU.Ramp( state.speed, 0f, fStabilizerSpeed );

			var flatFwd = MWV3.UnitCross( state.matrix.Right, groundNormal );
			float dot = MWV3.Dot( flatFwd, state.matrix.Forward );
			if ( dot < 0.99f )
			{
				var vMoment = MWV3.UnitCross( flatFwd, state.matrix.Forward );
				float mag = state.mass * speedRamp * altitudeRamp * fPitchStabilizerAction * (dot - 1f);
				dampingTorque += vMoment * mag;
				resolve = true;
			}

			var flatRight = MWV3.UnitCross( groundNormal, state.matrix.Forward );
			dot = MWV3.Dot( flatRight, state.matrix.Right );
			if ( dot < 0.99f )
			{
				var vMoment = MWV3.UnitCross( flatRight, state.matrix.Right );
				float mag = state.mass * speedRamp * fRollStabilizerAction * altitudeRamp * (dot - 1f);
				dampingTorque += vMoment * mag;
				resolve = true;
			}
		}

		if ( resolve ) _rb.Resolve( dampingForce, dampingTorque );
	}

	// ================================================================== MWSuspensionRacer
	/// <summary>MWSuspensionRacer::OnTaskSimulate. Ejecutar después de MWEngineRacer.Simulate.</summary>
	public void Simulate( float dT )
	{
		SetCOG( 0f, RideExtra() );
		var state = ComputeState( dT );

		CollisionTimer = MWU.Max( CollisionTimer - state.time, 0f );

		if ( _vehicle.InGameBreaker )
		{
			GameBreaker = 1f;
		}
		else if ( GameBreaker > 0f )
		{
			GameBreaker = MWU.Max( GameBreaker - state.time * TweakGameBreakerRampOutPhysicsTime, 0f );
		}
		if ( GameBreaker > 0f )
		{
			var extraDf = state.matrix.Up * (Tweak_GameBreakerExtraGs * GameBreaker * state.mass * 9.81f);
			_rb.ResolveForce( extraDf );
		}

		float maxSlip = ComputeMaxSlip( state );
		float gripScale = ComputeLateralGripScale( state );
		float tractionScale = ComputeTractionScale( state );
		float steerDragReduction = MWU.Lerp( Tweak_SteerDragReduction, 1f, GameBreaker );
		if ( (state.flags & 1) == 0 && _vehicle.PerfectLaunch > 0f )
			tractionScale += _vehicle.PerfectLaunch * 0.25f;

		for ( int i = 0; i < 4; ++i )
			Tires[i].BeginFrame( maxSlip, gripScale, tractionScale, steerDragReduction );

		float dragPct = 1f - GameBreaker * 0.75f;
		float aeroPct = state.drag_style ? Tweak_DragAeroMult : 1f;
		DoAerodynamics( state, dragPct, aeroPct, Tires[0].LocalArm.z, Tires[2].LocalArm.z, _vehicle.Tunings );
		DoDriveForces( state );
		DoWheelForces( state );

		WallNoseTurn = 0f;
		WallSideTurn = 0f;

		DoTireHeat( state );
		DoJumpStabilizer( state );
		DoSleep( state );
	}

	// ------------------------------------------------------------------ dirección
	float DoHumanSteering( MWChassisState state )
	{
		float steerInput = state.steer_input;
		float steer = _steerPrevious;
		if ( steer >= SteeringSpeed ) steer -= 360f;

		float steeringCoeff = TireInfo.Steering;

		// Solo mando / teclado (kGamePad). Los volantes usan otras tablas.
		float newsteer = steerInput * CalculateMaxSteering( state ) * steeringCoeff;
		newsteer = MWU.Clamp( newsteer, -ABSOLUTE_MAX_STEERING, ABSOLUTE_MAX_STEERING );

		steerInput = SteerInputRemap.GetValue( steerInput );
		float steeringSpeed = CalculateSteeringSpeed( state ) * steeringCoeff * state.time;
		newsteer = MWU.Clamp( newsteer, steer - steeringSpeed, steer + steeringSpeed );

		_steerLastInput = steerInput;
		_steerPrevious = newsteer;

		if ( GameBreaker > 0f )
			newsteer = MWU.Lerp( newsteer, state.steer_input * Tweak_GameBreakerMaxSteer, GameBreaker );

		_inputAverage.Record( _steerLastInput, _vehicle.SimTime );
		return MWU.DEG2ANGLE( newsteer );
	}

	/// <summary>SuspensionRacer.cpp (PC CalculateMaxSteering @ 0068e9e0: ×(v·0,2 + 1)).</summary>
	const float Tweak_TuningSteering_Ratio = 0.2f;

	float CalculateMaxSteering( MWChassisState state )
	{
		float steerInput = state.steer_input;
		float maxSteering = SteeringRangeTable.GetValue( state.local_vel.z );

		float tbcoeff = 1f - (state.gas_input + 1f - (state.brake_input + state.ebrake_input) * 0.5f) * 0.5f;
		maxSteering *= BrakeSteeringRangeMultiplier * tbcoeff * SteeringSpeedTable.GetValue( state.local_vel.z ) + 1f;
		maxSteering *= SteeringRangeCoeffTable.GetValue( MWU.Abs( _inputAverage.GetValue() ) );

		var tunings = _vehicle.Tunings;
		if ( tunings != null )
			maxSteering *= tunings.Get( MWTuningPath.Steering ) * Tweak_TuningSteering_Ratio + 1f;

		if ( CollisionTimer > 0f )
		{
			float secs = PostCollisionSteerReductionDuration - CollisionTimer;
			if ( secs < PostCollisionSteerReductionDuration && secs > 0f )
			{
				float speedCoeff = MWU.Min( 1f, state.local_vel.z / (MWU.MPH2MPS( 170f ) * 0.7f) );
				speedCoeff = 1f - speedCoeff;
				float collisionCoeff = PostCollisionSteerReductionTable.GetValue( secs );
				maxSteering *= speedCoeff * (1f - collisionCoeff) + collisionCoeff;
			}
		}

		float yawLeft = MWU.ANGLE2DEG( Tires[2].SlipAngle );
		float yawRight = MWU.ANGLE2DEG( Tires[3].SlipAngle );
		if ( steerInput > 0f && yawRight > 0f )
		{
			maxSteering = MWU.Min( MWU.Max( maxSteering, yawRight ), ABSOLUTE_MAX_STEERING );
		}
		else if ( steerInput < 0f && yawLeft < 0f )
		{
			maxSteering = MWU.Min( MWU.Max( maxSteering, -yawLeft ), ABSOLUTE_MAX_STEERING );
		}
		else if ( MWU.Abs( _inputAverage.GetValue() ) >= HardTurnSteeringThreshold )
		{
			maxSteering = MWU.Max( maxSteering, _steerLastMaximum - state.time * HardTurnTightenSpeed );
		}

		maxSteering = MWU.Min( maxSteering, ABSOLUTE_MAX_STEERING );
		_steerLastMaximum = maxSteering;
		return maxSteering;
	}

	float CalculateSteeringSpeed( MWChassisState state )
	{
		float steerInputSpeed = (state.steer_input - _steerLastInput) / state.time;
		_inputSpeedCoeffAverage.Record( SteeringInputSpeedCoeffTable.GetValue( MWU.Abs( steerInputSpeed ) ), _vehicle.SimTime );

		float steerSpeed = SteeringSpeed;
		steerSpeed *= SteeringSpeedTable.GetValue( state.local_vel.z );
		steerSpeed *= _inputSpeedCoeffAverage.GetValue();

		float steerInput = MWU.Abs( _inputAverage.GetValue() );
		return steerSpeed * SteeringInputCoeffTable.GetValue( steerInput );
	}

	/// <summary>Deja las direcciones de las ruedas en _ackRight / _ackLeft.</summary>
	void DoSteering( MWChassisState state )
	{
		float truesteer = DoHumanSteering( state );
		ComputeAckerman( truesteer, state );
		SteerWheels[0] = _ackLeftAngle;
		SteerWheels[1] = _ackRightAngle;
		DoWallSteer( state );
	}

	void DoWallSteer( MWChassisState state )
	{
		float wall = WallNoseTurn;
		if ( wall != 0f && NumWheelsOnGround > 2 && state.gas_input > 0f )
		{
			float dW = state.steer_input * state.gas_input * 0.125f;
			if ( wall * dW < 0f ) return;

			dW *= MWU.Abs( wall );
			var chg = state.matrix.Rotate( new Vector3( 0f, dW, 0f ) );
			_rb.AngularVel = state.angular_vel + chg;
		}

		wall = WallSideTurn;
		if ( wall * state.steer_input * state.gas_input > 0f && NumWheelsOnGround > 2 && state.gear == MWGear.Reverse )
		{
			float dW = -state.steer_input * state.gas_input * 0.125f;
			dW *= MWU.Abs( wall );
			var chg = state.matrix.Rotate( new Vector3( 0f, dW, 0f ) );
			_rb.AngularVel = state.angular_vel + chg;
		}
	}

	/// <summary>Sim::GetTime del último choque con el suelo (mLastGroundCollision; el juego no lo lee en el racer).</summary>
	public float LastGroundCollision;

	/// <summary>
	/// MWSuspensionRacer::OnCollision (decomp, comparado con PC @ 0069e530: Tweak_CollisionImpulseSteerMin/Max = 10/40,
	/// Tweak_WallSteerClosingSpeed = 7,5² y Tweak_WallSteerBodySpeed = 2,5²). Choques con objetos o paredes reducen la
	/// dirección (CollisionTimer); los de paredes casi verticales arman la ayuda de DoWallSteer.
	/// </summary>
	public void OnCollision( MWCollisionInfo cinfo )
	{
		if ( cinfo.Type == MWCollisionInfo.OBJECT || cinfo.Type == MWCollisionInfo.WORLD )
		{
			float impulse = !cinfo.ObjAImmobile ? cinfo.ImpulseA : 0f;
			if ( impulse > 10f )
			{
				float damper = MWU.Ramp( impulse, 10f, 40f );
				CollisionTimer = MWU.Max( damper, CollisionTimer );
			}
		}
		if ( cinfo.Type == MWCollisionInfo.GROUND ) LastGroundCollision = _vehicle.SimTime;

		var normal = cinfo.Normal;
		var position = cinfo.Position;
		var bodyVel = cinfo.ObjAVel;
		if ( cinfo.Type == MWCollisionInfo.WORLD && MWU.Abs( normal.y ) < 0.1f && cinfo.ClosingVel.LengthSquared < 56.25f )
		{
			var fwd = _rb.Matrix.Forward;
			var right = _rb.Matrix.Right;
			if ( WallNoseTurn == 0f && bodyVel.LengthSquared < 6.25f && MWV3.Dot( normal, fwd ) <= 0f )
			{
				var rpos = position - _rb.Position;
				if ( MWV3.Dot( rpos, fwd ) > _rb.Dimension.z * 0.75f )
				{
					float dot = MWV3.Dot( normal, right );
					WallNoseTurn = (dot > 0f ? 1f : -1f) - dot;
				}
			}
			if ( WallSideTurn == 0f && _vehicle.Speed < 0f )
			{
				float dirdot = MWV3.Dot( normal, right );
				if ( MWU.Abs( dirdot ) > EPSILON )
				{
					var rpos = position - _rb.Position;
					if ( MWU.Abs( MWV3.Dot( rpos, fwd ) ) > _rb.Dimension.z * 0.75f )
						WallSideTurn = dirdot;
				}
			}
		}
	}

	// ------------------------------------------------------------------ burnout / yaw / drift
	void BurnoutUpdate( float dT, float speedmph, float maxSlip, int maxSlipWheel, float yaw )
	{
		if ( _burnState != 0 )
		{
			if ( speedmph > 5f && MWU.Abs( MWU.ANGLE2RAD( yaw ) ) > BurnOutYawCancel )
			{
				ResetBurnout();
			}
			else if ( maxSlip < BurnOutCancelSlipValue )
			{
				_burnAllow += dT;
				if ( _burnAllow > BurnOutAllowTime ) ResetBurnout();
			}
			else
			{
				_burnAllow = 0f;
				_burnTime -= dT;
				if ( _burnTime < 0f )
				{
					_burnState -= 1;
					_burnTime = BurnOutFishTailTime;
				}
			}
		}
		else if ( speedmph < BurnOutMaxSpeed )
		{
			float frictionMult = 1.4f;
			if ( maxSlip > 0.5f )
			{
				float coeff = BurnoutFrictionTable.GetValue( maxSlip );
				_burnTraction = coeff / frictionMult;
				float frictionCut = 1.5f - coeff;
				_burnState = (int)(BurnOutFishTails * frictionCut + (maxSlipWheel & 1));
				_burnTime = BurnOutFishTailTime;
				_burnAllow = 0f;
			}
		}
	}

	static float YawFrictionBoost( float yaw, float ebrake, float speed, float yawcontrol, float grade )
	{
		yaw = MWU.Abs( yaw );
		float retval = 1f + MWU.Abs( grade );
		if ( ebrake > YawEBrakeThreshold && yaw < MWU.DEG2RAD( YawAngleThreshold ) )
			return retval;

		float speedFactor = (speed - LowSpeedSpeed) / (HighSpeedSpeed - LowSpeedSpeed);
		float boost = LowSpeedYawBoost + (HighSpeedYawBoost - LowSpeedYawBoost) * speedFactor;
		float bonus = yaw * yawcontrol * boost;
		if ( bonus > MaxYawBonus ) bonus = MaxYawBonus;
		return retval + bonus;
	}

	float CalcYawControlLimit( float speed )
	{
		if ( Transmission != null )
		{
			float maxspeed = Transmission.GetMaxSpeedometer();
			if ( maxspeed <= 0f ) return 0f;
			float percent = MWU.Min( MWU.Abs( speed ) / maxspeed, 1f );
			int numunits = TireInfo.YawControl.Length;
			if ( numunits > 1 )
			{
				float ratio = (numunits - 1) * percent;
				int index1 = (int)ratio;
				ratio -= index1;
				int index2 = System.Math.Min( numunits - 1, index1 + 1 );
				float a = TireInfo.YawControl[index1];
				float b = TireInfo.YawControl[index2];
				return a + (b - a) * ratio;
			}
		}
		return TireInfo.YawControl[0];
	}

	void DoDrifting( MWChassisState state )
	{
		if ( Drift != DriftState.Out && ((state.flags & 1) != 0 || state.drag_style) )
		{
			Drift = DriftState.Out;
			DriftValue = 0f;
			return;
		}

		float driftChange = (Drift == DriftState.In || Drift == DriftState.Enter) ? 8f : -2f;

		DriftValue += driftChange * state.time;
		if ( DriftValue <= 0f )
		{
			Drift = DriftState.Out;
			DriftValue = 0f;
		}
		else if ( DriftValue >= 1f )
		{
			Drift = DriftState.In;
			DriftValue = 1f;
		}

		if ( (int)Drift > (int)DriftState.Enter )
		{
			float avgSteer = _inputAverage.GetValue();
			if ( (state.local_angular_vel.y * state.slipangle) < 0f && MWU.Abs( state.slipangle ) <= 0.25f &&
				state.speed > MWU.MPH2MPS( Tweak_MinDriftSpeedMPH ) && (avgSteer * state.slipangle) <= 0f &&
				MWU.Abs( state.slipangle ) > MWU.DEG2ANGLE( Tweak_DriftSlipAngle ) )
			{
				Drift = DriftState.In;
			}
			else if ( state.gas_input * state.steer_input * state.slipangle > MWU.DEG2ANGLE( Tweak_DriftSlipAngle ) &&
				state.speed > MWU.MPH2MPS( Tweak_MinDriftSpeedMPH ) )
			{
				Drift = DriftState.In;
			}
			else if ( state.gas_input * MWU.Abs( state.slipangle ) > MWU.DEG2ANGLE( Tweak_DriftSlipAngle ) )
			{
				Drift = DriftState.Enter;
			}
			else
			{
				Drift = DriftState.Exit;
			}
		}
		else if ( state.speed > MWU.MPH2MPS( Tweak_DriftEnterSpeed ) &&
			(state.ebrake_input > 0.5f || MWU.Abs( state.slipangle ) > MWU.DEG2ANGLE( Tweak_DriftSlipAngle )) )
		{
			Drift = DriftState.Enter;
		}

		if ( DriftValue <= 0f ) return;

		float yaw = MWU.ANGLE2RAD( state.slipangle );
		float angVel = state.local_angular_vel.y;

		// (recarga del speedbreaker por derrape: sin sistema de jugador todavía)

		if ( (yaw * angVel) < 0f && NumWheelsOnGround >= 2 )
		{
			float yawCoef = DriftStabilizerTable.GetValue( MWU.Abs( yaw ) ) * DriftRotationalStabalizer;
			var moment = state.matrix.Up * ((DriftValue * -angVel) * yawCoef * state.inertia.y);
			_rb.ResolveTorque( moment );
		}

		float countersteer = 0f;
		if ( state.steer_input * yaw > 0f ) countersteer = MWU.Abs( state.steer_input );

		float driftcoeff = MWU.Abs( yaw ) * DriftYawAngularVelCoeff + countersteer * Tweak_DriftCounterSteer + MWU.Abs( angVel ) * DriftYawAngularVelCoeff;
		float driftmultRear = DriftRearFrictionTable.GetValue( driftcoeff * DriftValue );
		Tires[2].SetDriftFriction( driftmultRear );
		Tires[3].SetDriftFriction( driftmultRear );
	}

	void TuneWheelParams( MWChassisState state )
	{
		float ebrake = state.ebrake_input;
		float t = state.time;
		float speedmph = MWU.MPS2MPH( state.local_vel.z );
		float carYaw = MWU.ANGLE2RAD( state.slipangle );
		float yawcontrol = _yawControl;

		if ( ebrake >= 0.5f )
		{
			yawcontrol -= EBrakeYawControlOffSpeed * t;
			if ( yawcontrol < EBrakeYawControlMin ) yawcontrol = EBrakeYawControlMin;
		}
		else
		{
			yawcontrol += EBrakeYawControlOnSpeed * t;
			if ( yawcontrol > 1f ) yawcontrol = 1f;
		}
		_yawControl = yawcontrol;

		float brakeF = state.brake_input, brakeR = state.brake_input;
		yawcontrol *= (1f - DriftValue);
		var tunings = _vehicle.Tunings;
		if ( tunings != null )
		{
			// el ajuste de frenos corre el reparto (PC TuneWheelParams @ 006a9b40)
			brakeF += brakeF * tunings.Get( MWTuningPath.Brakes ) * 0.5f;
			brakeR -= brakeR * tunings.Get( MWTuningPath.Brakes ) * 0.5f;
		}

		float yawLimit = CalcYawControlLimit( state.speed );
		if ( state.drag_style )
			yawLimit = 0.1f;
		else if ( !_vehicle.StabilityControl )
			yawLimit += 2.5f;

		float maxSlip = 0f;
		int maxSlipWheel = 0;
		for ( int i = 0; i < 4; ++i )
		{
			float lateralBoost = 1f;
			var tire = Tires[i];

			if ( state.gas_input > 0.8f && state.brake_input > 0.5f && MWU.Abs( speedmph ) < 10f && IsDriveWheel( i ) )
				tire.Brake = MWU.Abs( speedmph ) * 0.05f;
			else
				tire.Brake = (i >> 1) == 0 ? brakeF : brakeR;

			if ( IsRear( i ) )
			{
				float b = ebrake;
				if ( ebrake > 0.2f && carYaw > EBrake180Yaw && speedmph < EBrake180Speed ) b += 0.5f;
				tire.EBrake = b;
			}
			else
			{
				tire.EBrake = 0f;
			}

			float frictionBoost = 1f;
			if ( IsRear( i ) )
			{
				float grade = state.matrix.Forward.y;
				float boost = YawFrictionBoost( carYaw, tire.EBrake, state.speed, yawLimit, grade ) - 1f;
				frictionBoost = yawcontrol * boost + 1f;
			}

			if ( GameBreaker > 0f && IsFront( i ) )
			{
				float overBoost = GameBreaker * MWU.Abs( state.steer_input ) * 0.75f + 1f;
				lateralBoost = overBoost;
				frictionBoost *= overBoost;
			}
			tire.ScaleTractionBoost( frictionBoost );
			tire.LateralBoost = lateralBoost;

			if ( tunings != null )
			{
				// círculo de tracción: el ajuste de manejo cambia agarre lateral por longitudinal
				float h = tunings.Get( MWTuningPath.Handling ) * 0.2f;
				tire.SetTractionCircle( h + 1f, 1f - h );
			}
			tire.ScaleTractionBoost( state.nos_boost * state.shift_boost );

			if ( ((1 << i) & state.blown_tires) != 0 )
			{
				tire.EBrake = 0f;
				tire.Brake = 1f;
				tire.ScaleTractionBoost( 0.3f );
			}

			if ( tire.Slip > maxSlip )
			{
				maxSlip = tire.Slip;
				maxSlipWheel = i;
			}
		}

		if ( !state.drag_style && state.gear == MWGear.First && state.gas_input >= 1f )
			BurnoutUpdate( state.time, MWU.MPS2MPH( state.local_vel.z ), maxSlip, maxSlipWheel, state.slipangle );
		else
			ResetBurnout();

		if ( (state.flags & 1) != 0 )
			foreach ( var tire in Tires ) tire.ScaleTractionBoost( 0.25f );

		DoDrifting( state );
	}

	// ------------------------------------------------------------------ fuerzas
	/// <summary>Devuelve { split0, split1 } (en .csx no hay out).</summary>
	static float[] CalcSplit( bool locked, float bias, float factor, float av0, float av1, bool trac0, bool trac1 )
	{
		float split0, split1;
		if ( !trac0 || !trac1 || locked || factor <= 0f )
		{
			return new float[] { bias, 1f - bias };
		}
		float a0 = av0 * (1f - bias);
		float a1 = av1 * bias;
		float combined = MWU.Abs( a0 + a1 );
		if ( combined > EPSILON )
		{
			split0 = ((1f - factor) * bias) + ((factor * MWU.Abs( a1 )) / combined);
			split1 = ((1f - factor) * (1f - bias)) + ((factor * MWU.Abs( a0 )) / combined);
		}
		else
		{
			split0 = bias;
			split1 = 1f - bias;
		}
		return new float[] { MWU.Clamp( split0, 0f, 1f ), MWU.Clamp( split1, 0f, 1f ) };
	}

	void DoDriveForces( MWChassisState state )
	{
		if ( Transmission == null ) return;

		float driveTorque = Transmission.DriveTorque;
		if ( driveTorque == 0f ) return;

		var trans = _spec.Transmission;
		float[] centerSplit = new float[2];
		float centerFactor = trans.Differential[2];
		if ( centerFactor > 0f )
		{
			centerSplit = CalcSplit( false, trans.TorqueSplit, centerFactor,
				Tires[0].AV + Tires[1].AV, Tires[2].AV + Tires[3].AV,
				Tires[0].IsOnGround || Tires[1].IsOnGround, Tires[2].IsOnGround || Tires[3].IsOnGround );
		}
		else
		{
			centerSplit[0] = trans.TorqueSplit;
			centerSplit[1] = 1f - centerSplit[0];
		}

		for ( int axle = 0; axle < 2; ++axle )
		{
			float axleTorque = driveTorque * centerSplit[axle];
			if ( MWU.Abs( axleTorque ) <= EPSILON ) continue;

			float bias = 0.5f;
			float fwdSlip = 0f, latSlip = 0f;
			float tc0 = 1f, tc1 = 1f;
			float tb0 = 1f, tb1 = 1f;
			float factor = trans.Differential[axle];

			var t0 = Tires[axle * 2];
			var t1 = Tires[axle * 2 + 1];
			fwdSlip += centerSplit[axle] * t0.Slip * 0.5f + centerSplit[axle] * t1.Slip * 0.5f;
			latSlip += centerSplit[axle] * t0.LateralSpeed * 0.5f + centerSplit[axle] * t1.LateralSpeed * 0.5f;

			bool locked = false;
			if ( (_burnState & 1) != 0 )
			{
				tb1 = _burnTraction;
				bias = _burnTraction * 0.5f;
				locked = true;
			}
			else if ( (_burnState & 2) != 0 )
			{
				tb0 = _burnTraction;
				bias = 1f - _burnTraction * 0.5f;
				locked = true;
			}
			else
			{
				float deltaLat = latSlip - state.local_vel.x;
				if ( deltaLat * state.steer_input > 0f && axleTorque * fwdSlip > 0f )
				{
					float deltaFwd = fwdSlip - state.local_vel.z;
					float limit = MWU.Ramp( deltaFwd, 1f, Tweak_TractionFowardSlip );
					if ( limit > 0f )
					{
						float tractionAngle = MWU.Abs( state.steer_input * MWU.Atan2d( deltaLat, MWU.Abs( deltaFwd ) ) );
						limit *= MWU.Ramp( tractionAngle, 1f, Tweak_TractionControlMaxAngle );
						if ( limit > 0f )
						{
							if ( deltaLat > 0f )
							{
								tc1 = 1f - limit;
								tc0 = 1f - limit * 0.5f;
								tb0 = limit + 1f;
							}
							else
							{
								tc0 = 1f - limit;
								tc1 = 1f - limit * 0.5f;
								tb1 = limit + 1f;
							}
						}
					}
				}
			}

			var split = CalcSplit( locked, bias, factor, t0.AV, t1.AV, t0.IsOnGround, t1.IsOnGround );
			float s0 = split[0], s1 = split[1];

			if ( t0.IsOnGround )
			{
				t0.ApplyDriveTorque( axleTorque * s0 * tc0 );
				t0.ScaleTractionBoost( tb0 );
			}
			if ( t1.IsOnGround )
			{
				t1.ApplyDriveTorque( axleTorque * s1 * tc1 );
				t1.ScaleTractionBoost( tb1 );
			}
		}
	}

	void DoWheelForces( MWChassisState state )
	{
		float dT = state.time;

		DoSteering( state );
		var steerR = _ackRight;
		var steerL = _ackLeft;
		TuneWheelParams( state );

		int wheelsOnGround = 0;
		float maxDelta = 0f;

		var vFwd = state.matrix.Forward;
		var vUp = state.matrix.Up;
		float mass = state.mass;
		float time = _vehicle.SimTime;

		var c = Chassis;
		float rideExtra = RideExtra();
		float[] shockSpecs = new float[2], springSpecs = new float[2], swaySpecs = new float[2], travelSpecs = new float[2];
		float[] rideheightSpecs = new float[2], shockExtSpecs = new float[2], shockValving = new float[2], shockDigression = new float[2], progression = new float[2];
		for ( int i = 0; i < 2; ++i )
		{
			shockSpecs[i] = MWU.LBIN2NM( c.ShockStiffness[i] );
			shockExtSpecs[i] = MWU.LBIN2NM( c.ShockExtStiffness[i] );
			shockValving[i] = MWU.INCH2METERS( c.ShockValving[i] );
			shockDigression[i] = 1f - c.ShockDigression[i];
			springSpecs[i] = MWU.LBIN2NM( c.SpringStiffness[i] );
			swaySpecs[i] = MWU.LBIN2NM( c.SwaybarStiffness[i] );
			travelSpecs[i] = MWU.INCH2METERS( c.Travel[i] );
			rideheightSpecs[i] = MWU.INCH2METERS( c.RideHeight[i] + rideExtra );
			progression[i] = c.SpringProgression[i];
		}

		float[] swayStiffness = new float[4];
		swayStiffness[0] = (Tires[0].Compression - Tires[1].Compression) * swaySpecs[0];
		swayStiffness[1] = -swayStiffness[0];
		swayStiffness[2] = (Tires[2].Compression - Tires[3].Compression) * swaySpecs[1];
		swayStiffness[3] = -swayStiffness[2];

		var steeringNormals = new[] { steerL, steerR, vFwd, vFwd };

		bool resolve = false;
		for ( int i = 0; i < 4; ++i )
		{
			int axle = i / 2;
			var wheel = Tires[i];
			wheel.UpdatePosition( state.angular_vel, state.linear_vel, state.matrix, state.world_cog, state.time, wheel.Radius, _ground, state.dimension.y * 2f );
			var groundNormal = wheel.Normal;
			var forwardNormal = steeringNormals[i];
			var lateralNormal = MWV3.UnitCross( groundNormal, forwardNormal );

			float penetration = wheel.NormalW;
			float upness = MWU.Clamp( MWV3.Dot( groundNormal, vUp ), 0f, 1f );
			float newCompression = rideheightSpecs[axle] * upness + penetration;
			float maxCompression = travelSpecs[axle];
			if ( wheel.Compression == 0f )
				maxDelta = MWU.Max( maxDelta, newCompression - maxCompression );
			newCompression = MWU.Max( newCompression, 0f );

			if ( newCompression > maxCompression )
			{
				float delta = newCompression - maxCompression;
				maxDelta = MWU.Max( maxDelta, delta );
				newCompression = maxCompression;
				wheel.BottomOutTime = time;
			}

			if ( newCompression > 0f && upness > ENABLE_ROLL_STOPS_THRESHOLD )
			{
				++wheelsOnGround;

				float diff = newCompression - wheel.Compression;
				float rise = diff / dT;

				float spring = (newCompression * springSpecs[axle]) * (newCompression * progression[axle] + 1f);
				if ( shockValving[axle] > EPSILON && shockDigression[axle] < 1f )
				{
					float absRise = MWU.Abs( rise );
					float valving = shockValving[axle];
					if ( absRise > valving )
					{
						float digression = valving * MWU.Pow( absRise / valving, shockDigression[axle] );
						rise = rise > 0f ? digression : -digression;
					}
				}

				float damp = rise > 0f ? rise * shockSpecs[axle] : rise * shockExtSpecs[axle];
				if ( damp > c.ShockBlowout * 9.81f * mass ) damp = 0f;

				float springForce = MWU.Max( damp + spring + swayStiffness[i], 0f );
				var verticalForce = vUp * springForce;

				var cc = MWV3.Cross( forwardNormal, groundNormal );
				cc = MWV3.Cross( cc, forwardNormal );
				float d2 = MWV3.Dot( cc, groundNormal ) * 4f - 3f;
				float load = MWU.Max( d2, 0.3f ) * springForce;

				var pointVelocity = wheel.Velocity;
				float xspeed = MWV3.Dot( pointVelocity, lateralNormal );
				float zspeed = MWV3.Dot( pointVelocity, forwardNormal );

				float tractionForce = wheel.UpdateLoaded( xspeed, zspeed, state.speed, load, state.time );
				float maxTraction = MWU.Abs( xspeed / dT * (0.25f * mass) );
				var lateralForce = lateralNormal * MWU.Clamp( tractionForce, -maxTraction, maxTraction );

				var driveForce = MWV3.UnitCross( lateralNormal, groundNormal ) * wheel.LongitudeForce;
				wheel.Force = lateralForce + driveForce + verticalForce;
				resolve = true;
			}
			else
			{
				wheel.Force = MWV3.Zero;
				wheel.UpdateFree( dT );
			}

			if ( newCompression == 0f ) wheel.AirTime += dT;
			else wheel.AirTime = 0f;
			wheel.SetCompression( newCompression );
		}

		if ( resolve )
		{
			var totalTorque = MWV3.Zero;
			var totalForce = MWV3.Zero;
			for ( int i = 0; i < 4; ++i )
			{
				var wheel = Tires[i];
				var p = wheel.LocalArm;
				p = new Vector3( p.x, p.y + (wheel.Compression), p.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				p = new Vector3( p.x, p.y - (rideheightSpecs[i / 2]), p.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				var force = wheel.Force;
				p = state.matrix.RotateTranslate( p );
				wheel.Position = p;

				var r = p - state.world_cog - state.matrix.Position;
				totalForce += force;
				totalTorque += MWV3.Cross( r, force );
			}

			float yaw = MWV3.Dot( state.matrix.Up, totalTorque );
			float counterYaw = yaw * TireInfo.YawSpeed;
			if ( state.drag_style ) counterYaw *= Tweak_DragYawSpeed;
			totalTorque += state.matrix.Up * (counterYaw - yaw);
			_rb.Resolve( totalForce, totalTorque );
		}

		if ( maxDelta > 0f )
		{
			foreach ( var wheel in Tires )
				wheel.Position = new Vector3( wheel.Position.x, wheel.Position.y + maxDelta, wheel.Position.z );
			_rb.ModifyYPos( maxDelta );
		}

		if ( wheelsOnGround != 0 && NumWheelsOnGround == 0 )
		{
			state.local_angular_vel.z *= 0.5f;
			state.local_angular_vel.y *= 0.5f;
			state.angular_vel = state.matrix.Rotate( state.local_angular_vel );
			_rb.AngularVel = state.angular_vel;
		}
		NumWheelsOnGround = wheelsOnGround;
	}
}

/// <summary>Chassis::State (en Code/MW es el struct anidado MWSuspensionRacer.State).</summary>
public sealed class MWChassisState
{
	public MWBasis matrix;
	public Vector3 local_vel;
	public float gas_input;
	public Vector3 linear_vel;
	public float brake_input;
	public Vector3 angular_vel;
	public float ground_effect;
	public Vector3 cog;
	public float ebrake_input;
	public Vector3 dimension;
	public float steer_input;
	public Vector3 local_angular_vel;
	public float slipangle;
	public Vector3 inertia;
	public float mass;
	public Vector3 world_cog;
	public float speed;
	public float time;
	public int flags;      // 1 = IS_STAGING, 2 = IS_DESTROYED
	public bool drag_style;
	public int gear;
	public int blown_tires;
	public float nos_boost;
	public float shift_boost;
}

