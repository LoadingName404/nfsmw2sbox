
/// <summary>
/// EngineRacer (Physics/Behaviors/EngineRacer.cpp): motor, embrague, caja, nitro, turbo y cambios automáticos.
/// Sin IA (catch-up), sin drag race (EngineDragster) y sin sabotaje del prólogo.
/// </summary>
public sealed class EngineRacer
{
	const float Tweak_ClutchEngageTime = 0.25f;
	const float Tweak_1stGearClutchEngageTime = 0.05f;
	const float Tweak_CoastingPercent = 0.65f;
	const float Tweak_MinSpeedForNosMPH = 10f;
	const float Tweak_IdleClutchRPM = 800f;
	const float Tweak_SeizeRPM = 2000f;
	const float ClutchStiffness = 20f;  // speed.exe: ?ClutchStiffness = 20.0
	const float ClutchLimiter = 300f;   // speed.exe: ?ClutchLimiter = 300.0
	static readonly float[] SmoothRPMDecel = new float[] { 2.5f, 15f };
	static readonly Graph ClutchPlayTable = new Graph( new float[] { -10f, 1f, -7.5f, 0.96f, -3.5f, 0.925f, -0.3f, 0.875f, -0.05f, 0f } );

	public enum ShiftPotential { None, Down, Up, Perfect, Miss }

	CarSpec _spec;
	VehicleContext _vehicle;
	public SuspensionRacer Suspension;

	public float DriveTorque;
	public int CurrentGear = Gear.Neutral;
	float _gearShiftTimer;
	public float Throttle;
	float _spool;
	public float PSI;
	float _inductionBoost;
	float[] _shiftUpRPM = new float[10];
	float[] _shiftDownRPM = new float[10];
	float _angularVelocity;
	float _angularAcceleration;
	float _transmissionVelocity;
	public float NOSCapacity = 1f;
	public float NOSBoost = 1f;
	float _nosEngaged;
	float _clutchRPMDiff;
	public bool EngineBraking;
	float _sportShifting;
	public float RPM;
	public ShiftPotential Potential;
	float _peakTorque;
	float _peakTorqueRPM;
	EngineClutch _clutch = new EngineClutch();
	public bool IsBlown;

	public InputControls Controls;

	public EngineRacer( CarSpec spec, VehicleContext vehicle )
	{
		_spec = spec;
		_vehicle = vehicle;
		Reset();
		NOSCapacity = _spec.Nos.NosCapacity > 0f ? 1f : 0f;
	}

	EngineSpec EngineInfo => _spec.Engine;
	TransmissionSpec TranyInfo => _spec.Transmission;

	public int TopGear => TranyInfo.GearRatio.Length - 1;
	public bool IsGearChanging => _gearShiftTimer > 0f;
	public bool IsNOSEngaged => _nosEngaged >= 1f;
	public bool HasNOS => _spec.Nos.NosCapacity > 0f && _spec.Nos.TorqueBoost > 0f;
	public float Redline => EngineInfo.RedLine;
	public float ClutchRatioDebug { get; private set; }

	// ---- solo lectura, para DrawPerformanceCar::OnService (animación del motor de MWBodyMotion, tarea 14)
	/// <summary>EngineRacer::GetHorsePower: NM2HP(GetEngineTorque(rpm)·acelerador, rpm).</summary>
	public float GetHorsePower() => U.NM2HP( GetEngineTorque( RPM ) * Throttle, RPM );
	/// <summary>EngineRacer::GetMinHorsePower: FTLB2HP(Torque(IDLE)·IDLE, 1).</summary>
	public float GetMinHorsePower() => U.FTLB2HP( PhysicsInfo.Torque( EngineInfo, EngineInfo.Idle ) * EngineInfo.Idle, 1f );
	/// <summary>EngineRacer::GetMaxHorsePower: mMaxHP = Physics::Info::MaxInductedPower.</summary>
	/// .csx (tarea 16): sin "float? ??=": Breen no asigna float? a float ("Cannot assign Nullable`1 to Single") y
	/// esto tiraba un error por cuadro en MWCarModel.Update al poner reversa o neutro (MWBodyMotion lo pide ahí).
	public float GetMaxHorsePower()
	{
		if ( !_hasMaxHP ) { _maxHP = PhysicsInfo.MaxInductedPower( EngineInfo, _spec.Induction ); _hasMaxHP = true; }
		return _maxHP;
	}
	float _maxHP;
	bool _hasMaxHP;
	public float GetMinRPM() => EngineInfo.Idle;
	public float GetMaxRPM() => EngineInfo.MaxRpm;

	bool RearWheelDrive => TranyInfo.TorqueSplit < 1f;
	bool FrontWheelDrive => TranyInfo.TorqueSplit > 0f;

	float GearRatio( int idx ) => TranyInfo.GearRatio[idx];
	float FinalGear => TranyInfo.FinalGear;

	float GetRatioChange( int from, int to )
	{
		float r1 = TranyInfo.GearRatio[from];
		float r2 = TranyInfo.GearRatio[to];
		return r1 > 0f && r2 > U.Epsilon ? r1 / r2 : 0f;
	}

	float GetShiftDelay( int gear ) => TranyInfo.ShiftSpeed * GearRatio( gear );

	/// <summary>
	/// Red (tarea 15, no es del juego): en los clientes que no simulan este auto, MWNetState carga aquí el estado que
	/// manda el dueño, para que sonido, HUD y efectos lo lean como si se simulara.
	/// </summary>
	public void SetNetState( float rpm, int gear, float throttle, bool shifting, bool nos, float nosCapacity, float psi )
	{
		RPM = rpm;
		CurrentGear = gear;
		Throttle = throttle;
		_gearShiftTimer = shifting ? 1f : 0f;
		_nosEngaged = nos ? 1f : 0f;
		NOSCapacity = nosCapacity;
		PSI = psi;
	}

	public void Reset()
	{
		DriveTorque = 0f;
		_angularVelocity = U.RPM2RPS( EngineInfo.Idle );
		_angularAcceleration = 0f;
		RPM = EngineInfo.Idle;
		_transmissionVelocity = 0f;
		_clutch.Reset();
		_gearShiftTimer = 0f;
		_spool = 0f;
		PSI = 0f;
		_inductionBoost = 0f;
		Potential = ShiftPotential.None;
		CurrentGear = Gear.First;
		_nosEngaged = 0f;
		_clutchRPMDiff = 0f;
		Throttle = 0f;
		NOSBoost = 1f;
		_sportShifting = 0f;
		CalcShiftPoints();
	}

	void CalcShiftPoints()
	{
		PhysicsInfo.ShiftPoints( TranyInfo, EngineInfo, _spec.Induction, _shiftUpRPM, _shiftDownRPM );
		_peakTorque = U.FTLB2NM( PhysicsInfo.MaxInductedTorque( EngineInfo, _spec.Induction ) );
		_peakTorqueRPM = PhysicsInfo.MaxInductedTorqueRPM( EngineInfo, _spec.Induction );
	}

	float GetEngineTorque( float rpm )
	{
		float result = U.FTLB2NM( PhysicsInfo.Torque( EngineInfo, rpm ) );
		result *= 1f + _inductionBoost;
		result *= NOSBoost;
		return result;
	}

	float GuessRPM( float speed, int atGear )
	{
		float rear = PhysicsInfo.WheelDiameter( _spec.Tires, false ) * 0.5f;
		float front = PhysicsInfo.WheelDiameter( _spec.Tires, true ) * 0.5f;
		float avgRadius = (rear + front) * 0.5f;
		if ( avgRadius <= 0f ) return EngineInfo.Idle;

		float differentialW = U.Abs( speed ) / avgRadius;
		float maxW = U.RPM2RPS( EngineInfo.RedLine );
		float minW = U.RPM2RPS( EngineInfo.Idle );
		float totalRatio = FinalGear * GearRatio( atGear );
		float av = U.RPS2RPM( minW + differentialW * totalRatio * (maxW - minW) / maxW );
		return U.Clamp( av, EngineInfo.Idle, EngineInfo.RedLine );
	}

	int GuessGear( float speed )
	{
		if ( speed < 0f ) return Gear.Reverse;
		int result = Gear.First;
		for ( int i = Gear.First; i < TopGear; ++i )
		{
			float shiftAt = GetShiftPoint( i, i + 1 );
			if ( GuessRPM( speed, i ) <= shiftAt ) break;
			result = i + 1;
		}
		return result;
	}

	public void MatchSpeed( float speed )
	{
		Reset();
		CurrentGear = GuessGear( speed );
		RPM = GuessRPM( speed, CurrentGear );
		_angularVelocity = U.RPM2RPS( RPM );
		_transmissionVelocity = _angularVelocity;
		_clutch.Engage( 0f );
	}

	float GetBrakingTorque( float engineTorque, float rpm )
	{
		var eb = EngineInfo.EngineBraking;
		int numpts = eb.Length;
		if ( numpts > 1 )
		{
			float crpm = U.Clamp( rpm, EngineInfo.Idle, EngineInfo.RedLine );
			int index = U.InterpolateIndex( numpts - 1, crpm, EngineInfo.Idle, EngineInfo.MaxRpm );
			float ratio = U.InterpolateRatio( numpts - 1, crpm, EngineInfo.Idle, EngineInfo.MaxRpm );
			float baseV = eb[index];
			float step = eb[System.Math.Min( numpts - 1, index + 1 )];
			float loadPct = baseV + (step - baseV) * ratio;
			return -engineTorque * U.Clamp( loadPct, 0f, 1f );
		}
		return -engineTorque * eb[0];
	}

	public float GetShiftPoint( int from, int to )
	{
		if ( from <= Gear.Reverse || to <= Gear.Neutral ) return 0f;
		if ( to > from ) return _shiftUpRPM[from];
		if ( to < from ) return _shiftDownRPM[from];
		return 0f;
	}

	ShiftPotential FindShiftPotential( int gear, float rpm )
	{
		if ( gear <= Gear.Neutral ) return ShiftPotential.None;

		float shiftUp = _shiftUpRPM[gear];
		float shiftDown = _shiftDownRPM[gear];
		float lowerRatio = GearRatio( gear - 1 );

		if ( gear != Gear.First && lowerRatio > 0f )
		{
			float lowerShiftUp = ((_shiftUpRPM[gear - 1] * GearRatio( gear )) / lowerRatio) - 200f;
			float offThrottle = U.Lerp( EngineInfo.Idle, shiftDown, Tweak_CoastingPercent );
			shiftDown = U.Lerp( offThrottle, shiftDown, Throttle );
			shiftDown = U.Min( shiftDown, lowerShiftUp );
		}

		if ( rpm >= shiftUp && gear < TopGear ) return ShiftPotential.Up;
		if ( rpm <= shiftDown && gear > Gear.First ) return ShiftPotential.Down;
		return ShiftPotential.None;
	}

	void AutoShift()
	{
		if ( CurrentGear == Gear.Reverse || _gearShiftTimer > 0f || _vehicle.IsStaging || _sportShifting > 0f ) return;

		if ( CurrentGear == Gear.Neutral )
		{
			CurrentGear = Gear.First;
			return;
		}

		switch ( Potential )
		{
			case ShiftPotential.Down:
			{
				int next = CurrentGear - 1;
				if ( next > Gear.First )
				{
					float currentRpm = U.RPS2RPM( _transmissionVelocity );
					float rpm = currentRpm * GetRatioChange( next, CurrentGear );
					while ( next > Gear.First && FindShiftPotential( next, rpm ) == ShiftPotential.Down )
						rpm = currentRpm * GetRatioChange( --next, CurrentGear );
				}
				DoGearChange( next );
				break;
			}
			case ShiftPotential.Up:
			case ShiftPotential.Perfect:
			case ShiftPotential.Miss:
			{
				bool haveTraction = true;
				for ( int i = 0; i < 4; ++i )
					haveTraction &= Suspension.IsWheelOnGround( i ) && Suspension.GetWheelSlip( i ) < 4f;
				if ( haveTraction ) DoGearChange( CurrentGear + 1 );
				break;
			}
		}
	}

	bool OnGearChange( int gear )
	{
		if ( gear >= TranyInfo.GearRatio.Length ) return false;
		if ( gear != CurrentGear && gear >= Gear.Reverse )
		{
			_gearShiftTimer = gear < CurrentGear ? GetShiftDelay( gear ) * 0.25f : GetShiftDelay( gear );
			CurrentGear = gear;
			_clutch.Disengage();
			return true;
		}
		return false;
	}

	public bool DoGearChange( int gear )
	{
		if ( gear > TopGear || gear < Gear.Reverse ) return false;
		if ( OnGearChange( gear ) )
		{
			Potential = ShiftPotential.None;
			return true;
		}
		return false;
	}

	/// <summary>ITiptronic::SportShift: cambio manual estando en automático.</summary>
	public bool SportShift( int gear )
	{
		if ( gear == CurrentGear || gear <= Gear.Neutral || IsGearChanging ) return false;
		if ( gear > CurrentGear && Potential == ShiftPotential.Down ) return false;
		if ( gear < CurrentGear && Potential == ShiftPotential.Up ) return false;
		if ( DoGearChange( gear ) )
		{
			_sportShifting = 1.25f;
			return true;
		}
		return false;
	}

	float GetDifferentialAngularVelocity( bool locked )
	{
		float intoGearbox = 0f;
		bool inReverse = CurrentGear == Gear.Reverse;

		if ( FrontWheelDrive )
		{
			float w = (Suspension.GetWheelAngularVelocity( 0 ) + Suspension.GetWheelAngularVelocity( 1 )) * 0.5f;
			if ( !locked )
			{
				if ( U.Abs( w ) > 0f ) intoGearbox = w;
			}
			else
			{
				intoGearbox = inReverse ? U.Min( w, 0f ) : U.Max( w, 0f );
			}
		}

		if ( RearWheelDrive )
		{
			float w = (Suspension.GetWheelAngularVelocity( 2 ) + Suspension.GetWheelAngularVelocity( 3 )) * 0.5f;
			if ( !locked )
			{
				if ( U.Abs( w ) > U.Abs( intoGearbox ) ) intoGearbox = w;
			}
			else
			{
				intoGearbox = inReverse ? U.Min( w, intoGearbox ) : U.Max( w, intoGearbox );
			}
		}
		return intoGearbox;
	}

	float GetDriveWheelSlippage()
	{
		float ret = 0f;
		int n = 0;
		if ( RearWheelDrive )
		{
			n += 2;
			ret += Suspension.GetWheelSlip( 2 ) + Suspension.GetWheelSlip( 3 );
		}
		if ( FrontWheelDrive )
		{
			n += 2;
			ret += Suspension.GetWheelSlip( 0 ) + Suspension.GetWheelSlip( 1 );
		}
		return ret / n;
	}

	void SetDifferentialAngularVelocity( float w )
	{
		float current = GetDifferentialAngularVelocity( false );
		float diff = w - current;
		float speed = U.MPS2MPH( _vehicle.AbsoluteSpeed );

		bool lockdiff = speed < 40f;
		if ( RearWheelDrive )
		{
			if ( !Suspension.IsWheelOnGround( 2 ) && !Suspension.IsWheelOnGround( 3 ) ) lockdiff = true;
			float w1 = Suspension.GetWheelAngularVelocity( 2 );
			float w2 = Suspension.GetWheelAngularVelocity( 3 );
			if ( lockdiff ) w2 = w1 = (w1 + w2) * 0.5f;
			Suspension.SetWheelAngularVelocity( 2, w1 + diff );
			Suspension.SetWheelAngularVelocity( 3, w2 + diff );
		}

		lockdiff = speed < 40f;
		if ( FrontWheelDrive )
		{
			if ( !Suspension.IsWheelOnGround( 0 ) && !Suspension.IsWheelOnGround( 1 ) ) lockdiff = true;
			float w1 = Suspension.GetWheelAngularVelocity( 0 );
			float w2 = Suspension.GetWheelAngularVelocity( 1 );
			if ( lockdiff ) w2 = w1 = (w1 + w2) * 0.5f;
			Suspension.SetWheelAngularVelocity( 0, w1 + diff );
			Suspension.SetWheelAngularVelocity( 1, w2 + diff );
		}
	}

	float CalcSpeedometer( float rpm, int gear ) => PhysicsInfo.Speedometer( TranyInfo, EngineInfo, _spec.Tires, rpm, gear );

	public float GetMaxSpeedometer()
	{
		int n = TranyInfo.GearRatio.Length;
		if ( n <= 0 ) return 0f;
		float limiter = U.MPH2MPS( EngineInfo.SpeedLimiterAt( 0 ) );
		float max = CalcSpeedometer( EngineInfo.RedLine, n - 1 );
		return limiter > 0f ? U.Min( max, limiter ) : max;
	}

	public float GetSpeedometer() => CalcSpeedometer( U.RPS2RPM( _transmissionVelocity ), CurrentGear );

	void LimitFreeWheels( float w )
	{
		for ( int i = 0; i < 4; ++i )
		{
			if ( Suspension.IsWheelOnGround( i ) ) continue;
			if ( i < 2 ) { if ( !FrontWheelDrive ) continue; }
			else if ( !RearWheelDrive ) continue;

			float ww = Suspension.GetWheelAngularVelocity( i );
			if ( ww * w < 0f ) ww = 0f;
			else if ( ww > 0f ) ww = U.Min( ww, w );
			else if ( ww < 0f ) ww = U.Max( ww, w );
			Suspension.SetWheelAngularVelocity( i, ww );
		}
	}

	static float SmoothRPM( bool isShifting, int gear, float dT, float oldRpm, float newRpm, float engineInertia )
	{
		bool fastShifting = (isShifting && gear > Gear.First) || gear == Gear.Neutral;
		float maxRpmDecel = -SmoothRPMDecel[fastShifting ? 1 : 0];
		float rpm = newRpm;
		float maxDecel = maxRpmDecel * 1000f / engineInertia;
		if ( dT > 0f && (rpm - oldRpm) / dT < maxDecel )
		{
			float n = maxDecel * dT + oldRpm;
			if ( n < rpm ) n = rpm;
			rpm = n;
		}
		return rpm * 0.55f + oldRpm * 0.45f;
	}

	void DoECU()
	{
		if ( CurrentGear <= Gear.Neutral ) return;
		float limiter = U.MPH2MPS( EngineInfo.SpeedLimiterAt( 0 ) );
		if ( limiter > 0f )
		{
			float cutoff = U.MPH2MPS( EngineInfo.SpeedLimiterAt( 1 ) );
			if ( cutoff > 0f )
			{
				float speedometer = GetSpeedometer();
				if ( speedometer > limiter )
					Throttle *= 1f - U.Clamp( (speedometer - limiter) / cutoff, 0f, 1f );
			}
		}
	}

	float DoNos( float dT, bool engaged )
	{
		if ( !HasNOS ) return 1f;
		var nos = _spec.Nos;

		float speedMph = U.MPS2MPH( _vehicle.AbsoluteSpeed );
		float rechargeRate = 0f;
		if ( speedMph >= nos.RechargeMinSpeed && CurrentGear >= Gear.First )
		{
			float t = U.Ramp( speedMph, nos.RechargeMinSpeed, nos.RechargeMaxSpeed );
			rechargeRate = U.Lerp( nos.RechargeMin, nos.RechargeMax, t );
		}

		if ( CurrentGear < Gear.First || Throttle <= 0f || IsBlown ) engaged = false;
		if ( (speedMph < Tweak_MinSpeedForNosMPH && !IsNOSEngaged) || (speedMph < Tweak_MinSpeedForNosMPH * 0.5f && IsNOSEngaged) )
			engaged = false;

		float discharge = PhysicsInfo.NosCapacity( nos );
		float torqueScale = 1f;
		if ( discharge > 0f )
		{
			float disengage = nos.NosDisengage;
			if ( engaged && NOSCapacity > 0f )
			{
				NOSCapacity -= dT / discharge;
				torqueScale = PhysicsInfo.NosBoost( nos );
				_nosEngaged = 1f;
				NOSCapacity = U.Max( NOSCapacity, 0f );
			}
			else if ( _nosEngaged > 0f && disengage > 0f )
			{
				_nosEngaged = U.Max( _nosEngaged - dT / disengage, 0f );
			}
			else if ( NOSCapacity < 1f && rechargeRate > 0f )
			{
				NOSCapacity = U.Min( NOSCapacity + dT / rechargeRate, 1f );
				_nosEngaged = 0f;
			}
			else
			{
				_nosEngaged = 0f;
			}
		}
		else
		{
			NOSCapacity = 0f;
			_nosEngaged = 0f;
		}
		return torqueScale;
	}

	void DoInduction( float dT )
	{
		var ind = _spec.Induction;
		var type = PhysicsInfo.GetInductionType( ind );
		if ( type == InductionType.None )
		{
			_spool = 0f;
			_inductionBoost = 0f;
			PSI = 0f;
			return;
		}

		float desired = U.Ramp( Throttle, 0f, 0.5f );
		float rpm = U.RPS2RPM( _angularVelocity );
		if ( IsGearChanging ) desired = 0f;
		if ( type == InductionType.TurboCharger && rpm < PhysicsInfo.InductionRPM( EngineInfo, ind ) ) desired = 0f;

		if ( _spool > desired )
		{
			float t = ind.SpoolTimeDown;
			_spool = t > U.Epsilon ? U.Max( _spool - dT / t, desired ) : desired;
		}
		else if ( _spool < desired )
		{
			float t = ind.SpoolTimeUp;
			_spool = t > U.Epsilon ? U.Min( _spool + dT / t, desired ) : desired;
		}

		_spool = U.Clamp( _spool, 0f, 1f );
		_inductionBoost = PhysicsInfo.InductionBoost( EngineInfo, ind, rpm, _spool );
		float targetPsi = PhysicsInfo.InductionPsi( EngineInfo, ind, rpm, _spool );
		if ( PSI > targetPsi ) PSI = U.Max( PSI - dT * 20f, targetPsi );
		else if ( PSI < targetPsi ) PSI = U.Min( PSI + dT * 20f, targetPsi );
	}

	void DoShifting( float dT )
	{
		if ( _vehicle.AutomaticShift ) AutoShift();

		if ( _gearShiftTimer > 0f )
		{
			_gearShiftTimer -= dT;
			if ( _gearShiftTimer <= 0f ) _gearShiftTimer = 0f;
		}

		if ( _sportShifting > 0f && Potential != ShiftPotential.None )
			_sportShifting = U.Max( _sportShifting - dT * (2f - Controls.Gas), 0f );
	}

	/// <summary>EngineRacer::OnTaskSimulate. Ejecutar antes de SuspensionRacer.Simulate.</summary>
	public void Simulate( float dT )
	{
		if ( Suspension == null ) return;

		bool isStaging = _vehicle.IsStaging;
		Throttle = IsBlown ? 0f : Controls.Gas;
		NOSBoost = DoNos( dT, Controls.Nos );
		DoECU();
		DoInduction( dT );
		DoShifting( dT );

		float maxRpm = EngineInfo.RedLine; // UseRevLimiter() == true para EngineRacer
		float maxW = U.RPM2RPS( maxRpm );
		float minW = U.RPM2RPS( EngineInfo.Idle );
		float engineInertia = PhysicsInfo.EngineInertia( EngineInfo, CurrentGear != Gear.Neutral );
		float axleW = GetDifferentialAngularVelocity( false );
		float differentialW = GetDifferentialAngularVelocity( true );
		int numOnGround = Suspension.NumWheelsOnGround;
		float wheelRatio = U.Max( 0.25f, numOnGround * 0.25f );
		float clutchRatio = _clutch.Update( dT );
		ClutchRatioDebug = clutchRatio;
		float gearDirection = CurrentGear == Gear.Reverse ? -1f : 1f;
		float totalGearRatio = GearRatio( CurrentGear ) * FinalGear * gearDirection;
		float rpm = U.RPS2RPM( _angularVelocity );

		float torqueConverter = TranyInfo.TorqueConverter;
		if ( torqueConverter > 0f )
		{
			float converterRatio = torqueConverter * Throttle * (1f - U.Ramp( rpm, EngineInfo.Idle, _peakTorqueRPM ));
			if ( IsGearChanging ) converterRatio *= clutchRatio;
			totalGearRatio *= 1f + converterRatio;
		}

		if ( totalGearRatio == 0f && CurrentGear != Gear.Neutral ) return;

		if ( CurrentGear == Gear.Reverse || CurrentGear == Gear.First )
		{
			float idleLimit = Tweak_IdleClutchRPM;
			if ( CurrentGear == Gear.Reverse ) idleLimit *= 3f;
			float idleW = U.RPM2RPS( idleLimit ) + minW;
			if ( _angularVelocity > idleW || _transmissionVelocity > idleW || Throttle >= 0.1f )
				_clutch.Engage( Tweak_1stGearClutchEngageTime );
			else
				_clutch.Disengage();
		}
		else if ( CurrentGear == Gear.Neutral )
		{
			_clutch.Disengage();
		}
		else
		{
			_clutch.Engage( Tweak_ClutchEngageTime );
		}

		float engineTorque = GetEngineTorque( rpm );
		float brakingTorque = GetBrakingTorque( engineTorque, rpm );
		if ( !isStaging && _vehicle.PerfectLaunch > 0f && Throttle > 0f )
		{
			Throttle = 1f;
			engineTorque = _peakTorque * NOSBoost;
			brakingTorque = 0f;
		}

		float oldClutchV = _transmissionVelocity;
		_transmissionVelocity = minW + differentialW * totalGearRatio * (maxW - minW) / maxW;
		float transAcceleration = (_transmissionVelocity - oldClutchV) / dT;
		float overrevTorque = 0f;
		if ( CurrentGear != Gear.Neutral && _clutch.State == ClutchState.Engaged && brakingTorque * axleW * gearDirection > overrevTorque )
			brakingTorque = -brakingTorque;

		float totalEngineTorque = engineTorque * Throttle + brakingTorque * (1f - Throttle);
		float driveTorque = 0f;
		float roadTorque = overrevTorque;
		EngineBraking = totalEngineTorque < 0f;

		if ( CurrentGear != Gear.Neutral )
		{
			switch ( _clutch.State )
			{
				case ClutchState.Engaged:
					_clutchRPMDiff = 0f;
					driveTorque = totalEngineTorque;
					roadTorque -= totalEngineTorque * wheelRatio;
					break;
				case ClutchState.Engaging:
				{
					float diff = U.Clamp( _angularVelocity - _transmissionVelocity, -ClutchLimiter, ClutchLimiter );
					float stiffness = ClutchStiffness;
					float rpmdiff = U.RPS2RPM( _transmissionVelocity - _angularVelocity );
					if ( _clutchRPMDiff != 0f && rpmdiff * _clutchRPMDiff < 0f && U.Abs( rpmdiff ) > Tweak_SeizeRPM && U.Abs( _clutchRPMDiff ) > Tweak_SeizeRPM )
						stiffness *= 0.5f;
					_clutchRPMDiff = rpmdiff;
					float clutchingTorque = diff * stiffness * clutchRatio;
					driveTorque += clutchingTorque;
					roadTorque -= clutchingTorque * wheelRatio;
					break;
				}
				case ClutchState.Disengaged:
					_clutchRPMDiff = 0f;
					break;
			}
		}

		if ( CurrentGear != Gear.Neutral && _clutch.State == ClutchState.Engaged )
		{
			float ae = (totalEngineTorque + roadTorque) / engineInertia;
			float diff = ae - transAcceleration;
			float wheelResponse = 0.1f;
			float response = 1f / engineInertia;
			float torquesplit = 1f - TranyInfo.TorqueSplit;
			if ( FrontWheelDrive )
			{
				float g = U.Abs( totalGearRatio );
				response += (1f - torquesplit) * wheelResponse * g * g * 0.5f;
			}
			if ( RearWheelDrive )
			{
				float g = U.Abs( totalGearRatio );
				response += torquesplit * wheelResponse * g * g * 0.5f;
			}
			float response1 = diff / response;
			driveTorque += U.Min( response1, 0f );
			roadTorque -= response1 * wheelRatio;
		}

		if ( CurrentGear != Gear.Neutral )
		{
			if ( _clutch.State == ClutchState.Engaged && numOnGround > 0 )
			{
				float slip = GetDriveWheelSlippage();
				float delta = _transmissionVelocity - _angularVelocity;
				if ( Throttle > 0.2f && slip * gearDirection > 0.1f && CurrentGear <= Gear.First && delta < 0f )
				{
					_transmissionVelocity = _angularVelocity;
					SetDifferentialAngularVelocity( _angularVelocity / totalGearRatio );
				}
				else
				{
					float maxTorque = U.Abs( totalEngineTorque );
					roadTorque += U.Clamp( delta * ClutchStiffness, -maxTorque, maxTorque );
				}
			}

			if ( CurrentGear == Gear.First || CurrentGear == Gear.Reverse )
			{
				float torqueDiff = totalEngineTorque + roadTorque;
				if ( roadTorque < totalEngineTorque && torqueDiff < 0f )
				{
					float coeff = ClutchPlayTable.GetValue( torqueDiff * 1000f );
					roadTorque += coeff * torqueDiff * TranyInfo.ClutchSlip;
				}
			}
		}

		if ( CurrentGear != Gear.Neutral && Throttle > 0f && CurrentGear <= Gear.First && _clutch.State == ClutchState.Engaged &&
			roadTorque * totalEngineTorque < 0f )
		{
			float clutchSlip = TranyInfo.ClutchSlip * Throttle;
			float powerRatio = 1f - Throttle * U.Ramp( rpm, EngineInfo.Idle, _peakTorqueRPM );
			clutchSlip *= powerRatio;
			float allowed = 1f - clutchSlip;
			roadTorque *= allowed * allowed;
		}

		_angularAcceleration = (totalEngineTorque + roadTorque) / engineInertia;
		_angularVelocity += _angularAcceleration * dT;
		_angularVelocity = U.Clamp( _angularVelocity, minW, maxW );

		if ( totalGearRatio != 0f ) LimitFreeWheels( maxW / totalGearRatio );

		if ( _transmissionVelocity > maxW && totalGearRatio != 0f )
		{
			if ( driveTorque * totalGearRatio > 0f ) driveTorque = 0f;
			_transmissionVelocity = maxW;
			SetDifferentialAngularVelocity( maxW / totalGearRatio );
		}

		DriveTorque = driveTorque * totalGearRatio * TranyInfo.GearEfficiencyAt( CurrentGear );
		RPM = SmoothRPM( IsGearChanging || _clutch.State == ClutchState.Disengaged, CurrentGear, dT, RPM, U.RPS2RPM( _angularVelocity ), engineInertia );

		Potential = (_clutch.State != ClutchState.Engaged || isStaging)
			? ShiftPotential.None
			: FindShiftPotential( CurrentGear, U.RPS2RPM( _transmissionVelocity ) );
	}
}

public enum ClutchState { Engaged, Engaging, Disengaged }

/// <summary>Embrague de EngineRacer (en Code/MW es un struct anidado).</summary>
public sealed class EngineClutch
{
	public ClutchState State;
	float _time;
	float _engageTime;

	public void Disengage()
	{
		if ( State == ClutchState.Engaged ) State = ClutchState.Disengaged;
	}

	public void Engage( float time )
	{
		if ( State == ClutchState.Disengaged )
		{
			State = time > 0f ? ClutchState.Engaging : ClutchState.Engaged;
			_time = time;
			_engageTime = time;
		}
	}

	public void Reset()
	{
		State = ClutchState.Engaged;
		_time = 0f;
	}

	public float Update( float dT )
	{
		if ( _time > 0f )
		{
			_time -= dT;
			if ( _time <= 0f && State == ClutchState.Engaging ) State = ClutchState.Engaged;
		}
		return State switch
		{
			ClutchState.Disengaged => 0.25f,
			ClutchState.Engaging => 1f - U.Ramp( _time, 0f, _engageTime ) * 0.75f,
			_ => 1f,
		};
	}
}

