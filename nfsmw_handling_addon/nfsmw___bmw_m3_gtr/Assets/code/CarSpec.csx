using System;


/// <summary>
/// Parámetros de un auto tal como salen de attributes.bin (generado por tools/make_carspec.py).
/// Los nombres siguen las clases del juego: chassis, tires, brakes, engine, transmission, induction, nos.
/// Unidades originales del juego: pulgadas, lb/in, ft-lb... la conversión se hace donde la hace el juego.
/// Los pares por eje son [delantero, trasero].
/// </summary>
public sealed class CarSpec
{
	public string Name { get; set; }
	public string Model { get; set; }
	public float Mass { get; set; }
	public float[] TensorScale { get; set; } = new float[] { 1f, 1f, 1f };
	public float Gravity { get; set; } = -9.8128f;

	public ChassisSpec Chassis { get; set; } = new ChassisSpec();
	public TiresSpec Tires { get; set; } = new TiresSpec();
	public BrakesSpec Brakes { get; set; } = new BrakesSpec();
	public EngineSpec Engine { get; set; } = new EngineSpec();
	public TransmissionSpec Transmission { get; set; } = new TransmissionSpec();
	public InductionSpec Induction { get; set; } = new InductionSpec();
	public NosSpec Nos { get; set; } = new NosSpec();
	/// <summary>rigidbodyspecs: respuesta a choques (tarea 05).</summary>
	public RigidBodySpec RigidBody { get; set; } = new RigidBodySpec();

	public static CarSpec Load( ScriptResource res, string path )
	{
		var spec = Json.Deserialize<CarSpec>( MWData.Text( res, path ) );
		if ( spec is null )
			throw new Exception( $"No se pudo leer el auto '{path}'" );
		return spec;
	}
}

public sealed class ChassisSpec
{
	public float[] ShockDigression { get; set; }
	public float[] SpringProgression { get; set; }
	public float[] Travel { get; set; }
	public float[] RideHeight { get; set; }
	public float[] TrackWidth { get; set; }
	public float[] ShockExtStiffness { get; set; }
	public float[] ShockStiffness { get; set; }
	public float[] SpringStiffness { get; set; }
	public float[] ShockValving { get; set; }
	public float[] SwaybarStiffness { get; set; }
	public float RollCenter { get; set; }
	public float WheelBase { get; set; }
	public float ShockBlowout { get; set; }
	public float AeroCG { get; set; }
	public float RenderMotion { get; set; }
	public float FrontAxle { get; set; }
	public float AeroCoefficient { get; set; }
	public float FrontWeightBias { get; set; }
	public float DragCoefficient { get; set; }
}

public sealed class TiresSpec
{
	public float[] YawControl { get; set; }
	public float[] GripScale { get; set; }
	public float[] DynamicGrip { get; set; }
	public float[] AspectRatio { get; set; }
	public float[] RimSize { get; set; }
	public float[] StaticGrip { get; set; }
	public float[] SectionWidth { get; set; }
	public float Steering { get; set; }
	public float YawSpeed { get; set; }
}

public sealed class BrakesSpec
{
	public float[] BrakeLock { get; set; }
	public float[] Brakes { get; set; }
	public float EBrake { get; set; }
}

public sealed class EngineSpec
{
	public float[] Torque { get; set; }
	public float[] SpeedLimiter { get; set; } = new float[0];
	public float[] EngineBraking { get; set; }
	public float FlywheelMass { get; set; }
	public float MaxRpm { get; set; }
	public float RedLine { get; set; }
	public float Idle { get; set; }

	/// <summary>Los arrays vacíos del juego devuelven 0 al indexar fuera de rango (Attrib::Array::GetData).</summary>
	public float SpeedLimiterAt( int i ) => SpeedLimiter != null && i < SpeedLimiter.Length ? SpeedLimiter[i] : 0f;
}

public sealed class TransmissionSpec
{
	/// <summary>Índices: 0 = reversa, 1 = neutro, 2 = primera...</summary>
	public float[] GearRatio { get; set; }
	public float[] Differential { get; set; }
	public float[] GearEfficiency { get; set; }
	public float TorqueConverter { get; set; }
	public float TorqueSplit { get; set; }
	public float ClutchSlip { get; set; }
	public float OptimalShift { get; set; }
	public float ShiftSpeed { get; set; }
	public float FinalGear { get; set; }

	public float GearEfficiencyAt( int i ) => GearEfficiency != null && i < GearEfficiency.Length ? GearEfficiency[i] : 0f;
}

public sealed class InductionSpec
{
	public float LowBoost { get; set; }
	public float SpoolTimeDown { get; set; }
	public float Vacuum { get; set; }
	public float Spool { get; set; }
	public float SpoolTimeUp { get; set; }
	public float Psi { get; set; }
	public float HighBoost { get; set; }
}

public sealed class NosSpec
{
	public float NosDisengage { get; set; }
	public float TorqueBoost { get; set; }
	public float FlowRate { get; set; }
	public float RechargeMin { get; set; }
	public float NosCapacity { get; set; }
	public float RechargeMax { get; set; }
	public float RechargeMaxSpeed { get; set; }
	public float RechargeMinSpeed { get; set; }
}


/// <summary>
/// rigidbodyspecs (tarea 05). Los valores por defecto son los de "racers" por si el JSON es viejo; los reales los
/// escribe tools/make_carspec.py.
/// </summary>
public sealed class RigidBodySpec
{
	public float[] WallFriction { get; set; } = new float[] { 0.55f, 0.3f };
	public float[] WallElasticity { get; set; } = new float[] { 0f, 0f, 0f };
	public float[] WorldMomentScale { get; set; } = new float[] { 3f, 1.5f, 3f };
	public float[] GroundFriction { get; set; } = new float[] { 0.55f, 0.45f };
	public float[] GroundElasticity { get; set; } = new float[] { 0f, 0f, 0f };
	public float[] GroundMomentScale { get; set; } = new float[] { 1.5f, 3f, 1.5f };
	public float[] ObjFriction { get; set; } = new float[] { 0.55f, 0.35f };
	public float[] ObjElasticity { get; set; } = new float[] { 0f, 0f, 0.05f };
	public float[] ObjMomentScale { get; set; } = new float[] { 4f, 15f, 3f, 0f };
	public float SleepVelocity { get; set; } = 1f;
}
