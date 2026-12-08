

/// <summary>
/// MWSuspensionRacer::Tire: modelo del neumático (fuerzas lateral/longitudinal, frenos, bloqueo, velocidad angular).
/// </summary>
/// <summary>Incluye Wheel (Physics/Wheel.h): en .csx la herencia entre clases de script falla con tipos de script en firmas.</summary>
public sealed class MWTire
{
	// ------------------------------------------------------------------ Wheel
	public Vector3 Normal = new Vector3( 0f, 1f, 0f );
	public float NormalW;           // mNormal.w: penetración en el suelo
	public Vector3 Position;
	public Vector3 Force;
	public float AirTime;
	public Vector3 LocalArm;
	public float Compression;
	public Vector3 WorldArm;
	public Vector3 Velocity;
	public MWSimSurface Surface = MWSimSurface.Asphalt;

	public bool IsOnGround => Compression > 0f;

	public void SetCompression( float c ) => Compression = MWU.Max( c, 0f );

	public void Reset()
	{
		Compression = 0f;
		AirTime = 0f;
		Force = MWV3.Zero;
	}

	/// <summary>Wheel::UpdatePosition.</summary>
	public bool UpdatePosition( Vector3 bodyAV, Vector3 bodyLV, MWBasis bodyMatrix, Vector3 cog, float dT, float wheelRadius, MWVehicle ground, float vehicleHeight )
	{
		WorldArm = bodyMatrix.Rotate( LocalArm );
		Position = WorldArm + bodyMatrix.Position;

		var pos = WorldArm - cog;
		var pVel = MWV3.Cross( bodyAV, pos ) + bodyLV;
		Velocity = pVel;

		float tolerance = MWU.Max( -pVel.y * dT, 0f ) + wheelRadius + MWV3.LengthXZ( pVel ) * dT;
		tolerance = MWU.Min( tolerance, vehicleHeight * 0.5f );

		var gh = ground.Probe( Position, tolerance );
		bool hit = gh.Hit;
		if ( hit )
		{
			Normal = gh.Normal;
			NormalW = gh.W;
			Surface = gh.Surface;
		}
		else
		{
			Normal = new Vector3( 0, 1, 0 );
			NormalW = -1000f;
		}
		return hit;
	}
	// ------------------------------------------------------------------ Tire
	// ---- constantes globales del juego (MWSuspensionRacer.cpp), verificadas contra speed.exe donde había símbolo
	const float EPSILON = 0.000001f;
	const float NewCorneringScale = 1000f;
	const float LoadFactor = 0.8f;
	const float GripFactor = 2.5f;      // speed.exe: _GripFactor = 2.5
	const float BrakingTorque = 4f;
	const float EBrakingTorque = 10f;
	const float RollingFriction = 2f;   // speed.exe: ?RollingFriction = 2.0
	const float WheelMomentOfInertia = 10f; // speed.exe: ?WheelMomentOfInertia = 10.0
	const float TireForceEllipseRatio = 1.5f; // speed.exe: _TireForceEllipseRatio = 1.5
	const float StaticToDynamicBrakeForceRatio = 1.2f;
	const float BrakeLockAngularVelocityFactor = 100f;

	/// <summary>
	/// En PC se multiplica además por pLatForceMultipliers[2] (entero protegido por SecuROM; en disco vale -2
	/// y el código protegido lo corrige al arrancar). Se asume 1, igual que la fórmula de consola.
	/// TODO: confirmarlo leyendo 0x8F8A98 + 8 en memoria con el juego corriendo.
	/// </summary>
	public const int PcLatForceMultiplier = 1;

	static readonly MWTable[] LoadSensitivityTable = new MWTable[]
	{
		new MWTable( new float[6], 0f, 10f ),
		new MWTable( new float[] { 0f, 1.2f, 2.3f, 3.0f, 3.0f, 2.8f }, 0f, 10f ),
		new MWTable( new float[] { 0f, 1.7f, 3.2f, 4.3f, 5.1f, 5.2f }, 0f, 10f ),
		new MWTable( new float[] { 0f, 1.8f, 3.5f, 4.9f, 5.8f, 6.1f }, 0f, 10f ),
		new MWTable( new float[] { 0f, 1.83f, 3.6f, 5.0f, 5.96f, 6.4f }, 0f, 10f ),
		new MWTable( new float[] { 0f, 1.86f, 3.7f, 5.1f, 6.13f, 6.7f }, 0f, 10f ),
		new MWTable( new float[] { 0f, 1.9f, 3.8f, 5.2f, 6.3f, 7.1f }, 0f, 10f ),
	};

	public enum LastRotationSign { WasPositive, WasZero, WasNegative }

	public float Radius;
	public int WheelIndex;
	public int AxleIndex;
	MWTiresSpec _specs;
	MWBrakesSpec _brakes;

	public float Brake;
	public float EBrake;
	public float AV;            // velocidad angular (rad/s)
	public float Load;
	public float LateralForce;
	public float LongitudeForce;
	public float DriveTorque;
	public float BrakeTorque;
	public float LateralBoost = 1f;
	public float TractionBoost = 1f;
	public float Slip;
	float _lastTorque;
	public float RoadSpeed;
	public float AngularAcc;
	public float Traction = 1f;
	public float BottomOutTime;
	public float SlipAngle;     // en "Angle" (vueltas)
	float _tractionCircleX = 1f, _tractionCircleY = 1f;
	public float MaxSlip = 0.5f;
	float _gripBoost = 1f;
	float _driftFriction = 1f;
	public float LateralSpeed;
	public bool BrakeLocked;
	LastRotationSign _lastSign = LastRotationSign.WasZero;
	float _dragReduction;

	public MWTire( float radius, int index, MWTiresSpec specs, MWBrakesSpec brakes )
	{
		Radius = MWU.Max( radius, 0.1f );
		WheelIndex = index;
		AxleIndex = index >> 1;
		_specs = specs;
		_brakes = brakes;
	}

	/// <summary>Tuneo 04: estadísticas nuevas (mejoras de neumáticos y frenos) sin reiniciar el estado de la rueda.</summary>
	public void SetSpecs( float radius, MWTiresSpec specs, MWBrakesSpec brakes )
	{
		Radius = MWU.Max( radius, 0.1f );
		_specs = specs;
		_brakes = brakes;
	}

	public bool IsSteeringWheel => WheelIndex < 2;
	public bool IsSlipping => Traction >= 1f;
	public float TotalTorque => DriveTorque + BrakeTorque;

	public void SetDriftFriction( float scale ) => _driftFriction = scale;
	public void ScaleTractionBoost( float scale ) => TractionBoost *= scale;
	public void SetTractionCircle( float x, float y ) { _tractionCircleX = x; _tractionCircleY = y; }

	public void ApplyDriveTorque( float torque )
	{
		if ( !BrakeLocked ) DriveTorque += torque;
	}

	public void ApplyBrakeTorque( float torque )
	{
		if ( !BrakeLocked ) BrakeTorque += torque;
	}

	public void BeginFrame( float maxSlip, float gripBoost, float tractionBoost, float dragReduction )
	{
		MaxSlip = maxSlip;
		DriveTorque = 0f;
		BrakeTorque = 0f;
		Force = MWV3.Zero;
		LateralForce = 0f;
		LongitudeForce = 0f;
		_tractionCircleX = 1f;
		_tractionCircleY = 1f;
		TractionBoost = tractionBoost;
		_gripBoost = gripBoost;
		_driftFriction = 1f;
		_dragReduction = dragReduction;
	}

	public void MatchSpeed( float speed )
	{
		AV = speed / Radius;
		RoadSpeed = speed;
		Traction = 1f;
		BrakeLocked = false;
		Slip = 0f;
		AngularAcc = 0f;
		_lastTorque = 0f;
		Brake = 0f;
		EBrake = 0f;
		LateralSpeed = 0f;
	}

	float ComputeLateralForce( float load, float slipAngle )
	{
		float angle = MWU.ANGLE2DEG( slipAngle );
		float normAngle = angle * 0.5f;
		int table = (int)normAngle;
		load *= 0.001f; // kN
		float extra = normAngle - table;
		load *= LoadFactor;

		float scale = _specs.GripScale[AxleIndex] * NewCorneringScale * _gripBoost * GripFactor * PcLatForceMultiplier;
		if ( table > 5 )
			return scale * LoadSensitivityTable[6].GetValue( load );

		float low = LoadSensitivityTable[table].GetValue( load );
		float high = LoadSensitivityTable[table + 1].GetValue( load );
		return scale * (extra * (high - low) + low);
	}

	float GetPilotFactor( float speed )
	{
		float PilotFactor = 0.85f;
		if ( BrakeLocked || AV < 0f || IsSteeringWheel ) return 1f;

		float speedFactor = (speed - MWU.MPH2MPS( 30f )) / MWU.MPH2MPS( 20f );
		float val = MWU.Clamp( speedFactor, 0f, 1f );
		return val * (1f - PilotFactor) + PilotFactor;
	}

	void CheckForBrakeLock( float groundForce )
	{
		float brakeSpec = _brakes.BrakeLock[AxleIndex] * MWU.FTLB2NM( _brakes.Brakes[AxleIndex] ) * BrakingTorque;
		float ebrakeSpec = MWU.FTLB2NM( _brakes.EBrake ) * EBrakingTorque;

		float bt = Brake * brakeSpec;
		float ebt = EBrake * ebrakeSpec;
		float available = (bt + ebt) * StaticToDynamicBrakeForceRatio;

		if ( available > groundForce * Radius + MWU.Abs( AV ) * BrakeLockAngularVelocityFactor )
		{
			BrakeLocked = available > 1f;
			AV = 0f;
		}
		else
		{
			BrakeLocked = false;
		}
	}

	void CheckSign()
	{
		if ( _lastSign == LastRotationSign.WasPositive )
		{
			if ( AV < 0f ) AV = 0f;
		}
		else if ( _lastSign == LastRotationSign.WasNegative && AV > 0f )
		{
			AV = 0f;
		}

		if ( AV > EPSILON ) _lastSign = LastRotationSign.WasPositive;
		else if ( AV < -EPSILON ) _lastSign = LastRotationSign.WasNegative;
		else _lastSign = LastRotationSign.WasZero;
	}

	/// <summary>Rueda en el aire / sin carga.</summary>
	public void UpdateFree( float dT )
	{
		Load = 0f;
		Slip = 0f;
		Traction = 0f;
		SlipAngle = 0f;
		CheckForBrakeLock( 0f );

		if ( BrakeLocked )
		{
			AngularAcc = 0f;
			AV = 0f;
		}
		else
		{
			float brakeSpec = MWU.FTLB2NM( _brakes.Brakes[AxleIndex] ) * BrakingTorque;
			float ebrakeSpec = MWU.FTLB2NM( _brakes.EBrake ) * EBrakingTorque;
			float bt = Brake * brakeSpec;
			float ebt = EBrake * ebrakeSpec;
			ApplyBrakeTorque( AV > 0f ? -bt : bt );
			ApplyBrakeTorque( AV > 0f ? -ebt : ebt );

			AngularAcc = TotalTorque / WheelMomentOfInertia;
			AV += AngularAcc * dT;
		}
		CheckSign();
		LateralForce = 0f;
		LongitudeForce = 0f;
	}

	/// <summary>Rueda apoyada: devuelve la fuerza lateral.</summary>
	public float UpdateLoaded( float latVel, float fwdVel, float bodySpeed, float load, float dT )
	{
		float brakeSpec = MWU.FTLB2NM( _brakes.Brakes[AxleIndex] ) * BrakingTorque;
		float ebrakeSpec = MWU.FTLB2NM( _brakes.EBrake ) * EBrakingTorque;
		float dynamicGripSpec = _specs.DynamicGrip[AxleIndex];
		float staticGripSpec = _specs.StaticGrip[AxleIndex];

		if ( Load <= 0f && !BrakeLocked )
			AV = fwdVel / Radius;

		float fwdAcc = (fwdVel - RoadSpeed) / dT;

		RoadSpeed = fwdVel;
		Load = MWU.Max( load, 0f );
		LateralSpeed = latVel;

		float bt = Brake * brakeSpec;
		float ebt = EBrake * ebrakeSpec;
		float absFwd = MWU.Abs( fwdVel );
		if ( absFwd < 1f )
		{
			bt = -Brake * load * fwdVel / Radius;
			ebt = -EBrake * load * fwdVel / Radius;

			ApplyDriveTorque( -DriveTorque * EBrake );
			ApplyBrakeTorque( bt );
			ApplyBrakeTorque( ebt );
		}
		else
		{
			ApplyBrakeTorque( AV > 0f ? -bt : bt );
			ApplyBrakeTorque( AV > 0f ? -ebt : ebt );
		}

		SlipAngle = MWU.Atan2a( latVel, absFwd );
		float groundFriction = 0f;
		float slipSpeed = AV * Radius - fwdVel;
		float dynamicFriction = 1f;
		Slip = slipSpeed;
		float skidSpeed = MWU.Sqrt( slipSpeed * slipSpeed + latVel * latVel );
		float pilotFactor = GetPilotFactor( bodySpeed );
		if ( skidSpeed > EPSILON && (latVel != 0f || fwdVel != 0f) )
		{
			dynamicFriction = dynamicGripSpec * TractionBoost;
			dynamicFriction *= pilotFactor;
			groundFriction = Load * dynamicFriction / skidSpeed;
			float slipGroundFriction = Load * dynamicFriction / MWU.Sqrt( fwdVel * fwdVel + latVel * latVel );
			CheckForBrakeLock( absFwd * slipGroundFriction );
		}

		if ( Traction < 1f || BrakeLocked )
		{
			LongitudeForce = groundFriction * slipSpeed;
			LateralForce = -groundFriction * latVel;

			if ( bodySpeed < MWU.MPH2MPS( 1f ) && dynamicFriction > 0.1f )
			{
				LateralForce /= dynamicFriction;
				LongitudeForce /= dynamicFriction;
			}
			LongitudeForce = MWU.Limit( LongitudeForce, TotalTorque / Radius );
		}
		else
		{
			BrakeLocked = false;
			LongitudeForce = TotalTorque / Radius;
			LateralForce = ComputeLateralForce( Load, MWU.Abs( SlipAngle ) );
			if ( latVel > 0f ) LateralForce = -LateralForce;
		}

		LateralForce *= LateralBoost;
		if ( Traction >= 1f && !BrakeLocked )
		{
			float accDiff = AngularAcc * Radius - fwdAcc;
			LongitudeForce += accDiff * WheelMomentOfInertia / Radius;
		}

		bool useEllipse = false;
		if ( TotalTorque * fwdVel > 0f && !BrakeLocked )
		{
			useEllipse = true;
			LongitudeForce *= TireForceEllipseRatio;
		}

		LateralForce *= _tractionCircleX;
		LongitudeForce *= _tractionCircleY;

		float lenForce = MWU.Sqrt( LateralForce * LateralForce + LongitudeForce * LongitudeForce );
		float maxForce = Load * staticGripSpec * TractionBoost * _driftFriction;
		maxForce *= pilotFactor;

		Traction = 1f;
		float maxSlip = MaxSlip;

		if ( lenForce > maxForce && lenForce > 0.001f )
		{
			float ratio = maxForce / lenForce;
			Traction = ratio;
			LateralForce *= ratio;
			LongitudeForce *= ratio;
			maxSlip = (ratio * ratio) * maxSlip;
		}
		else if ( useEllipse )
		{
			LongitudeForce /= TireForceEllipseRatio;
		}

		if ( MWU.Abs( slipSpeed ) > maxSlip )
			Traction *= maxSlip / MWU.Abs( slipSpeed );

		LateralForce *= Surface.LateralGrip;
		LongitudeForce *= Surface.DriveGrip;

		if ( fwdVel > 1f )
			LongitudeForce -= MWU.Sina( SlipAngle ) * LateralForce * _dragReduction / _specs.GripScale[AxleIndex];
		else
			LateralForce *= MWU.Min( MWU.Abs( latVel ), 1f );

		if ( BrakeLocked )
		{
			AngularAcc = 0f;
		}
		else
		{
			if ( Traction < 1f )
			{
				float torque = (TotalTorque - LongitudeForce * Radius + _lastTorque) * 0.5f;
				_lastTorque = torque;
				float rollingResistance = RollingFriction * Surface.RollingResistance;
				float effectiveTorque = torque - AV * rollingResistance;
				AngularAcc = (effectiveTorque / WheelMomentOfInertia) - (Traction * Slip) / (Radius * dT);
			}
			AngularAcc = MWU.Lerp( AngularAcc, fwdAcc / Radius, Traction );
		}

		AV += AngularAcc * dT;
		CheckSign();
		return LateralForce;
	}
}

