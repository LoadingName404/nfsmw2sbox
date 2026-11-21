
/// <summary>Physics/PhysicsTypes.h: índices de marcha.</summary>
public static class Gear
{
	public const int Reverse = 0;
	public const int Neutral = 1;
	public const int First = 2;
}

public enum InductionType { None, TurboCharger, SuperCharger }

/// <summary>Physics::Info (Physics/PhysicsInfo.cpp). Sin tunings: autos de serie.</summary>
public static class PhysicsInfo
{
	public static float AerodynamicDownforce( ChassisSpec chassis, float speed ) => speed * 2f * chassis.AeroCoefficient * 1000f;

	public static float EngineInertia( EngineSpec engine, bool loaded )
	{
		float scale = loaded ? 1f : 0.35f;
		return scale * (engine.FlywheelMass * 0.025f + 0.25f);
	}

	public static InductionType GetInductionType( InductionSpec induction )
	{
		if ( induction.HighBoost > 0f || induction.LowBoost > 0f )
			return induction.Spool > 0f ? InductionType.TurboCharger : InductionType.SuperCharger;
		return InductionType.None;
	}

	public static float NosBoost( NosSpec nos ) => nos.TorqueBoost + 1f;

	public static float NosCapacity( NosSpec nos ) => nos.NosCapacity;

	public static float InductionRPM( EngineSpec engine, InductionSpec induction )
		=> induction.Spool * (engine.RedLine - engine.Idle) + engine.Idle;

	/// <summary>InductionBoost del juego; en .csx no hay out: devuelve { boost, psi }.</summary>
	static float[] InductionBoostPsi( EngineSpec engine, InductionSpec induction, float rpm, float spool )
	{
		float psi = 0f;
		spool = U.Clamp( spool, 0f, 1f );
		float rpmMin = engine.Idle;
		float rpmMax = engine.RedLine;
		float boost = 0f;
		float spoolRpm = InductionRPM( engine, induction );
		float high = induction.HighBoost;
		float low = induction.LowBoost;
		float drag = induction.Vacuum;

		if ( high > 0f || low > 0f )
		{
			if ( rpm >= spoolRpm )
			{
				float ratio = U.Ramp( rpm, spoolRpm, rpmMax );
				boost = ratio * high + (1f - ratio) * low;
				psi = spool * induction.Psi * U.Ramp( boost, 0f, U.Max( high, low ) );
			}
			else if ( drag < 0f )
			{
				float dragRatio = U.Ramp( rpm, rpmMin, spoolRpm );
				boost = dragRatio * drag;
				psi = dragRatio * -induction.Psi * U.Ramp( -boost, 0f, U.Max( high, low ) );
			}
		}
		return new float[] { boost * spool, psi };
	}

	public static float InductionBoost( EngineSpec engine, InductionSpec induction, float rpm, float spool ) => InductionBoostPsi( engine, induction, rpm, spool )[0];

	/// <summary>El psi que InductionBoost del juego devuelve por puntero.</summary>
	public static float InductionPsi( EngineSpec engine, InductionSpec induction, float rpm, float spool ) => InductionBoostPsi( engine, induction, rpm, spool )[1];

	/// <summary>Torque del motor en ft-lb para unas RPM (curva TORQUE repartida entre IDLE y MAX_RPM).</summary>
	public static float Torque( EngineSpec engine, float rpm )
	{
		float rpmMin = engine.Idle;
		float rpmMax = engine.MaxRpm;
		rpm = U.Clamp( rpm, engine.Idle, engine.RedLine );
		int numpts = engine.Torque.Length;
		if ( numpts > 1 )
		{
			int index = U.InterpolateIndex( numpts - 1, rpm, rpmMin, rpmMax );
			float ratio = U.InterpolateRatio( numpts - 1, rpm, rpmMin, rpmMax );
			float power = engine.Torque[index];
			int second = System.Math.Min( numpts - 1, index + 1 );
			return U.Lerp( power, engine.Torque[second], ratio );
		}
		return 0f;
	}

	public static float WheelDiameter( TiresSpec tires, bool front )
	{
		int axle = front ? 0 : 1;
		float diameter = U.INCH2METERS( tires.RimSize[axle] );
		return diameter + tires.SectionWidth[axle] * 0.001f * 2f * (tires.AspectRatio[axle] * 0.01f);
	}

	/// <summary>
	/// Physics::Info::ShiftPoints. Ojo: el juego pasa (1.0, rpm) a InductionBoost con los parámetros
	/// rpm/spool intercambiados; se replica tal cual.
	/// </summary>
	public static void ShiftPoints( TransmissionSpec trans, EngineSpec engine, InductionSpec induction, float[] shiftUp, float[] shiftDown )
	{
		for ( int i = 0; i < shiftUp.Length; i++ )
		{
			shiftUp[i] = 0f;
			shiftDown[i] = 0f;
		}

		int numRatios = trans.GearRatio.Length;
		if ( shiftUp.Length < numRatios ) return;

		float redline = engine.RedLine;
		int topgear = numRatios - 1;
		for ( int j = Gear.First; j < topgear; ++j )
		{
			float g1 = trans.GearRatio[j];
			float g2 = trans.GearRatio[j + 1];
			float rpm = (redline + engine.Idle) * 0.5f;
			float max = rpm;
			bool flag = false;

			if ( rpm < redline )
			{
				while ( !flag )
				{
					float current = Torque( engine, max ) * (InductionBoost( engine, induction, 1f, max ) + 1f);
					float shiftUpTorque;
					if ( U.Abs( g1 ) > 0.00001f )
					{
						float nextRpm = (g2 / g1) * max;
						shiftUpTorque = Torque( engine, nextRpm ) * (InductionBoost( engine, induction, 1f, nextRpm ) + 1f) * g2 / g1;
					}
					else
					{
						shiftUpTorque = 0f;
					}

					if ( shiftUpTorque > current ) break;

					max += 50f;
					flag = !(max < redline);
				}
				if ( !flag ) shiftUp[j] = max;
			}
			else
			{
				flag = true;
			}

			if ( flag ) shiftUp[j] = redline - 100f;

			shiftDown[j + 1] = U.Abs( g1 ) > 0.00001f ? (g2 / g1) * shiftUp[j] : 0f;
		}

		shiftUp[topgear] = engine.RedLine;
	}

	public static float Speedometer( TransmissionSpec trans, EngineSpec engine, TiresSpec tires, float rpm, int gear )
	{
		float speed = 0f;
		float gearRatio = U.Abs( trans.GearRatio[gear] * trans.FinalGear );
		float powerRange = engine.RedLine - engine.Idle;
		if ( gearRatio > 0f && powerRange > 0f )
		{
			float rear = WheelDiameter( tires, false ) * 0.5f;
			float front = WheelDiameter( tires, true ) * 0.5f;
			float avgRadius = (rear + front) * 0.5f;
			float clutchRpm = (rpm - engine.Idle) / gearRatio / powerRange * engine.RedLine;
			speed = U.RPM2RPS( clutchRpm ) * avgRadius;
		}

		float limiter = U.MPH2MPS( engine.SpeedLimiterAt( 0 ) );
		if ( limiter > 0f ) speed = U.Min( speed, limiter );
		return speed;
	}

	/// <summary>
	/// Physics::Info::MaxInductedPower (PC @ 0066bfa0): potencia máxima (hp) con inducción a full, evaluada en cada
	/// punto de la curva TORQUE (rpm = IDLE + i·(MAX_RPM − IDLE)/(n − 1)); hp = (1 + boost)·torque·rpm/5252.
	/// (Agregado por la tarea 14: lo usa DrawPerformanceCar para la animación del motor.)
	/// </summary>
	public static float MaxInductedPower( EngineSpec engine, InductionSpec induction )
	{
		int n = engine.Torque != null ? engine.Torque.Length : 0;
		if ( n < 2 ) return 0f;
		float rpm = engine.Idle;
		float step = (engine.MaxRpm - engine.Idle) / (n - 1);
		float best = 0f;
		for ( int i = 0; i < n; i++ )
		{
			float hp = (InductionBoost( engine, induction, rpm, 1f ) + 1f) * engine.Torque[i] * rpm * 0.00019040366f;
			if ( best < hp ) best = hp;
			rpm += step;
		}
		return best;
	}

	/// <summary>
	/// Torque máximo (ft-lb) y RPM a la que ocurre, con inducción a full (MaxInductedTorque).
	/// TODO: la versión del juego no está decompilada; se aproxima barriendo la curva cada 50 rpm.
	/// </summary>
	public static float MaxInductedTorque( EngineSpec engine, InductionSpec induction ) => MaxInductedTorqueAt( engine, induction )[0];

	/// <summary>RPM del torque máximo (en Code/MW era un parámetro de salida de MaxInductedTorque).</summary>
	public static float MaxInductedTorqueRPM( EngineSpec engine, InductionSpec induction ) => MaxInductedTorqueAt( engine, induction )[1];

	static float[] MaxInductedTorqueAt( EngineSpec engine, InductionSpec induction )
	{
		float atRpm = engine.Idle;
		float best = 0f;
		for ( float rpm = engine.Idle; rpm <= engine.RedLine; rpm += 50f )
		{
			float t = Torque( engine, rpm ) * (1f + InductionBoost( engine, induction, rpm, 1f ));
			if ( t > best )
			{
				best = t;
				atRpm = rpm;
			}
		}
		return new float[] { best, atRpm };
	}
}

