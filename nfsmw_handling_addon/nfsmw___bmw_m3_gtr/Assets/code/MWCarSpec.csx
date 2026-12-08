using System;
using System.Collections.Generic;


/// <summary>
/// Parámetros de un auto tal como salen de attributes.bin (generado por tools/make_carspec.py).
/// Los nombres siguen las clases del juego: chassis, tires, brakes, engine, transmission, induction, nos.
/// Unidades originales del juego: pulgadas, lb/in, ft-lb... la conversión se hace donde la hace el juego.
/// Los pares por eje son [delantero, trasero].
/// </summary>
public sealed class MWCarSpec
{
	public string Name { get; set; }
	public string Model { get; set; }
	public float Mass { get; set; }
	public float[] TensorScale { get; set; } = new float[] { 1f, 1f, 1f };
	public float Gravity { get; set; } = -9.8128f;

	public MWChassisSpec Chassis { get; set; } = new MWChassisSpec();
	public MWTiresSpec Tires { get; set; } = new MWTiresSpec();
	public MWBrakesSpec Brakes { get; set; } = new MWBrakesSpec();
	public MWEngineSpec Engine { get; set; } = new MWEngineSpec();
	public MWTransmissionSpec Transmission { get; set; } = new MWTransmissionSpec();
	public MWInductionSpec Induction { get; set; } = new MWInductionSpec();
	public MWNosSpec Nos { get; set; } = new MWNosSpec();
	/// <summary>rigidbodyspecs: respuesta a choques (tarea 05).</summary>
	public MWRigidBodySpec RigidBody { get; set; } = new MWRigidBodySpec();
	/// <summary>
	/// Tuneo 04: mejoras de rendimiento por paquete (máximo y arreglo de piezas de pvehicle; las mezcla MWUpgrades.Apply).
	/// Opcional: un auto sin ella (p. ej. uno propio de new_car.py) no tiene mejoras.
	/// </summary>
	public MWUpgradesSpec Upgrades { get; set; }

	/// <summary>
	/// Lee y valida las estadísticas (tarea 07). Si falta algo que la física necesita (una sección, un arreglo, un valor
	/// imposible) deja UN error claro en la consola con la lista de problemas y devuelve null: quien llama apaga el
	/// componente en vez de fallar con una NullReferenceException en medio de la física. Los valores raros pero
	/// posibles se avisan (Warning) y el auto anda igual. Formato y rangos: docs/car_stats.md.
	/// </summary>
	public static MWCarSpec Load( string json, string label )
	{
		MWCarSpec spec = null;
		try
		{
			spec = Json.Deserialize<MWCarSpec>( json );
		}
		catch ( Exception e )
		{
			Log.Error( $"[{MWBaseInfo.Name}] {label}: las estadísticas (Handling) no son un JSON válido: {e.Message}" );
			return null;
		}
		if ( spec is null )
		{
			Log.Error( $"[{MWBaseInfo.Name}] {label}: las estadísticas (Handling) están vacías." );
			return null;
		}

		var errors = new List<string>();
		var warnings = new List<string>();
		spec.Validate( errors, warnings );
		if ( warnings.Count > 0 )
			Log.Warning( $"[{MWBaseInfo.Name}] {label}: estadísticas con valores raros (el auto anda igual; ver docs/car_stats.md): " + string.Join( "; ", warnings ) );
		if ( errors.Count > 0 )
		{
			Log.Error( $"[{MWBaseInfo.Name}] {label}: estadísticas inválidas, el auto no se simula (docs/car_stats.md): " + string.Join( "; ", errors ) );
			return null;
		}
		return spec;
	}

	/// <summary>
	/// Revisa las estadísticas. <paramref name="errors"/>: lo que haría fallar la física (falta una sección o un arreglo,
	/// o el valor es imposible); <paramref name="warnings"/>: valores fuera del rango razonable de los autos de MW.
	/// Los nombres son los del JSON ("Chassis.Travel").
	/// </summary>
	public void Validate( List<string> errors, List<string> warnings )
	{
		if ( Mass <= 0f ) errors.Add( $"Mass debe ser > 0 (es {Mass})" );
		else if ( Mass < 300f || Mass > 8000f ) warnings.Add( $"Mass {Mass} kg fuera de 300–8000" );
		if ( TensorScale == null || TensorScale.Length < 3 ) errors.Add( "TensorScale necesita 3 números [x, y, z]" );
		else if ( TensorScale[0] <= 0f || TensorScale[1] <= 0f || TensorScale[2] <= 0f ) errors.Add( "TensorScale debe ser > 0" );
		if ( Gravity >= 0f ) warnings.Add( $"Gravity {Gravity} debería ser negativa (−9.81)" );

		if ( Chassis == null ) errors.Add( "falta la sección Chassis" );
		else
		{
			var c = Chassis;
			Pair( errors, "Chassis.ShockDigression", c.ShockDigression );
			Pair( errors, "Chassis.SpringProgression", c.SpringProgression );
			Pair( errors, "Chassis.Travel", c.Travel );
			Pair( errors, "Chassis.RideHeight", c.RideHeight );
			Pair( errors, "Chassis.TrackWidth", c.TrackWidth );
			Pair( errors, "Chassis.ShockExtStiffness", c.ShockExtStiffness );
			Pair( errors, "Chassis.ShockStiffness", c.ShockStiffness );
			Pair( errors, "Chassis.SpringStiffness", c.SpringStiffness );
			Pair( errors, "Chassis.ShockValving", c.ShockValving );
			Pair( errors, "Chassis.SwaybarStiffness", c.SwaybarStiffness );
			if ( c.WheelBase <= 0f ) errors.Add( $"Chassis.WheelBase debe ser > 0 m (es {c.WheelBase})" );
			else if ( c.WheelBase < 1.5f || c.WheelBase > 5f ) warnings.Add( $"Chassis.WheelBase {c.WheelBase} m fuera de 1.5–5" );
			if ( c.WheelBase > 0f && ( c.FrontAxle <= 0f || c.FrontAxle >= c.WheelBase ) )
				warnings.Add( $"Chassis.FrontAxle {c.FrontAxle} m debería estar entre 0 y WheelBase ({c.WheelBase}): es la distancia del eje delantero al centro de masa" );
			if ( c.FrontWeightBias < 0f || c.FrontWeightBias > 100f ) warnings.Add( $"Chassis.FrontWeightBias {c.FrontWeightBias} fuera de 0–100 (%)" );
			if ( c.AeroCG < 0f || c.AeroCG > 100f ) warnings.Add( $"Chassis.AeroCG {c.AeroCG} fuera de 0–100 (%)" );
			if ( c.DragCoefficient < 0f ) warnings.Add( "Chassis.DragCoefficient negativo" );
			if ( c.ShockBlowout <= 0f ) warnings.Add( $"Chassis.ShockBlowout {c.ShockBlowout} <= 0: los amortiguadores se anulan siempre" );
			if ( c.Travel != null && c.Travel.Length >= 2 && c.RideHeight != null && c.RideHeight.Length >= 2 )
				for ( int i = 0; i < 2; i++ )
				{
					string axle = i == 0 ? "delantero" : "trasero";
					if ( c.Travel[i] <= 0f ) errors.Add( $"Chassis.Travel[{i}] ({axle}) debe ser > 0 in" );
					if ( c.RideHeight[i] <= 0f ) warnings.Add( $"Chassis.RideHeight[{i}] ({axle}) {c.RideHeight[i]} <= 0 in" );
					if ( c.TrackWidth != null && c.TrackWidth.Length >= 2 && ( c.TrackWidth[i] < 0.8f || c.TrackWidth[i] > 3f ) )
						warnings.Add( $"Chassis.TrackWidth[{i}] ({axle}) {c.TrackWidth[i]} m fuera de 0.8–3 (¿está en pulgadas?)" );
					if ( c.SpringStiffness != null && c.SpringStiffness.Length >= 2 && c.SpringStiffness[i] <= 0f ) errors.Add( $"Chassis.SpringStiffness[{i}] ({axle}) debe ser > 0 lb/in" );
				}
		}

		if ( Tires == null ) errors.Add( "falta la sección Tires" );
		else
		{
			var t = Tires;
			Pair( errors, "Tires.GripScale", t.GripScale );
			Pair( errors, "Tires.DynamicGrip", t.DynamicGrip );
			Pair( errors, "Tires.StaticGrip", t.StaticGrip );
			Pair( errors, "Tires.AspectRatio", t.AspectRatio );
			Pair( errors, "Tires.RimSize", t.RimSize );
			Pair( errors, "Tires.SectionWidth", t.SectionWidth );
			if ( t.YawControl == null || t.YawControl.Length < 1 ) errors.Add( "Tires.YawControl necesita al menos 1 número (la curva por velocidad; el M3 tiene 4)" );
			if ( t.Steering <= 0f ) warnings.Add( $"Tires.Steering {t.Steering} <= 0: el auto no gira" );
			if ( t.SectionWidth != null && t.SectionWidth.Length >= 2 && t.AspectRatio != null && t.AspectRatio.Length >= 2 && t.RimSize != null && t.RimSize.Length >= 2 )
				for ( int i = 0; i < 2; i++ )
				{
					string axle = i == 0 ? "delantero" : "trasero";
					if ( t.SectionWidth[i] < 100f || t.SectionWidth[i] > 450f ) warnings.Add( $"Tires.SectionWidth[{i}] ({axle}) {t.SectionWidth[i]} fuera de 100–450 (mm)" );
					if ( t.AspectRatio[i] < 10f || t.AspectRatio[i] > 100f ) warnings.Add( $"Tires.AspectRatio[{i}] ({axle}) {t.AspectRatio[i]} fuera de 10–100 (%)" );
					if ( t.RimSize[i] < 10f || t.RimSize[i] > 30f ) warnings.Add( $"Tires.RimSize[{i}] ({axle}) {t.RimSize[i]} fuera de 10–30 (pulgadas)" );
				}
			if ( t.StaticGrip != null && t.StaticGrip.Length >= 2 && ( t.StaticGrip[0] <= 0f || t.StaticGrip[1] <= 0f ) ) errors.Add( "Tires.StaticGrip debe ser > 0" );
			if ( t.DynamicGrip != null && t.DynamicGrip.Length >= 2 && ( t.DynamicGrip[0] <= 0f || t.DynamicGrip[1] <= 0f ) ) errors.Add( "Tires.DynamicGrip debe ser > 0" );
			if ( t.GripScale != null && t.GripScale.Length >= 2 && ( t.GripScale[0] <= 0f || t.GripScale[1] <= 0f ) ) errors.Add( "Tires.GripScale debe ser > 0 (se divide por él)" );
		}

		if ( Brakes == null ) errors.Add( "falta la sección Brakes" );
		else
		{
			Pair( errors, "Brakes.BrakeLock", Brakes.BrakeLock );
			Pair( errors, "Brakes.Brakes", Brakes.Brakes );
			if ( Brakes.Brakes != null && Brakes.Brakes.Length >= 2 && ( Brakes.Brakes[0] <= 0f || Brakes.Brakes[1] <= 0f ) ) warnings.Add( "Brakes.Brakes <= 0: sin freno en un eje" );
		}

		if ( Engine == null ) errors.Add( "falta la sección Engine" );
		else
		{
			var e = Engine;
			if ( e.Torque == null || e.Torque.Length < 2 ) errors.Add( "Engine.Torque necesita al menos 2 puntos (ft-lb, repartidos entre Idle y MaxRpm)" );
			else
			{
				bool neg = false;
				for ( int i = 0; i < e.Torque.Length; i++ ) if ( e.Torque[i] < 0f ) neg = true;
				if ( neg ) warnings.Add( "Engine.Torque tiene valores negativos" );
			}
			if ( e.EngineBraking == null || e.EngineBraking.Length < 1 ) errors.Add( "Engine.EngineBraking necesita al menos 1 número (0–1)" );
			if ( e.Idle <= 0f ) errors.Add( $"Engine.Idle debe ser > 0 rpm (es {e.Idle})" );
			if ( e.MaxRpm <= e.Idle ) errors.Add( $"Engine.MaxRpm ({e.MaxRpm}) debe ser mayor que Idle ({e.Idle})" );
			if ( e.RedLine <= e.Idle ) errors.Add( $"Engine.RedLine ({e.RedLine}) debe ser mayor que Idle ({e.Idle})" );
			else if ( e.RedLine > e.MaxRpm ) warnings.Add( $"Engine.RedLine ({e.RedLine}) mayor que MaxRpm ({e.MaxRpm}): la curva de torque se acaba antes del corte" );
			if ( e.MaxRpm > 20000f ) warnings.Add( $"Engine.MaxRpm {e.MaxRpm} mayor que 20000" );
			if ( e.FlywheelMass <= 0f ) warnings.Add( "Engine.FlywheelMass <= 0" );
		}

		if ( Transmission == null ) errors.Add( "falta la sección Transmission" );
		else
		{
			var tr = Transmission;
			if ( tr.GearRatio == null || tr.GearRatio.Length < 3 ) errors.Add( "Transmission.GearRatio necesita al menos 3 números: [reversa, neutro, 1ª, ...]" );
			else
			{
				if ( tr.GearRatio[0] <= 0f ) warnings.Add( $"Transmission.GearRatio[0] (reversa) {tr.GearRatio[0]} debería ser > 0 (en MW la reversa es positiva, p. ej. 3.2)" );
				for ( int i = 2; i < tr.GearRatio.Length; i++ )
					if ( tr.GearRatio[i] <= 0f ) errors.Add( $"Transmission.GearRatio[{i}] (marcha {i - 1}) debe ser > 0" );
				if ( tr.GearEfficiency == null || tr.GearEfficiency.Length < tr.GearRatio.Length )
					warnings.Add( "Transmission.GearEfficiency tiene menos números que GearRatio: las marchas que faltan tendrán eficiencia 0 y no avanzarán" );
			}
			if ( tr.Differential == null || tr.Differential.Length < 3 ) errors.Add( "Transmission.Differential necesita 3 números [delantero, trasero, central]" );
			if ( tr.FinalGear <= 0f ) errors.Add( $"Transmission.FinalGear debe ser > 0 (es {tr.FinalGear})" );
			if ( tr.TorqueSplit < 0f || tr.TorqueSplit > 1f ) warnings.Add( $"Transmission.TorqueSplit {tr.TorqueSplit} fuera de 0–1 (0 = tracción trasera, 1 = delantera)" );
		}

		if ( Induction == null ) errors.Add( "falta la sección Induction (aunque sea con ceros)" );
		if ( Nos == null ) errors.Add( "falta la sección Nos (aunque sea con ceros)" );
		else if ( Nos.NosCapacity < 0f || Nos.TorqueBoost < 0f ) warnings.Add( "Nos.NosCapacity o Nos.TorqueBoost negativo" );

		if ( RigidBody == null ) errors.Add( "falta la sección RigidBody (copia la del auto de partida)" );
		else
		{
			var r = RigidBody;
			Len( errors, "RigidBody.WallFriction", r.WallFriction, 2 );
			Len( errors, "RigidBody.WallElasticity", r.WallElasticity, 3 );
			Len( errors, "RigidBody.WorldMomentScale", r.WorldMomentScale, 3 );
			Len( errors, "RigidBody.GroundFriction", r.GroundFriction, 2 );
			Len( errors, "RigidBody.GroundElasticity", r.GroundElasticity, 3 );
			Len( errors, "RigidBody.GroundMomentScale", r.GroundMomentScale, 3 );
			Len( errors, "RigidBody.ObjFriction", r.ObjFriction, 2 );
			Len( errors, "RigidBody.ObjElasticity", r.ObjElasticity, 3 );
			Len( errors, "RigidBody.ObjMomentScale", r.ObjMomentScale, 4 );
		}
	}

	/// <summary>Un par por eje [delantero, trasero]: tiene que existir y tener 2 números.</summary>
	static void Pair( List<string> errors, string name, float[] a )
	{
		Len( errors, name, a, 2 );
	}

	static void Len( List<string> errors, string name, float[] a, int n )
	{
		if ( a == null ) errors.Add( $"{name} falta (necesita {n} números)" );
		else if ( a.Length < n ) errors.Add( $"{name} tiene {a.Length} números y necesita {n}" );
	}
}

public sealed class MWChassisSpec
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

public sealed class MWTiresSpec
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

public sealed class MWBrakesSpec
{
	public float[] BrakeLock { get; set; }
	public float[] Brakes { get; set; }
	public float EBrake { get; set; }
}

public sealed class MWEngineSpec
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

public sealed class MWTransmissionSpec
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

public sealed class MWInductionSpec
{
	public float LowBoost { get; set; }
	public float SpoolTimeDown { get; set; }
	public float Vacuum { get; set; }
	public float Spool { get; set; }
	public float SpoolTimeUp { get; set; }
	public float Psi { get; set; }
	public float HighBoost { get; set; }
}

public sealed class MWNosSpec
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
public sealed class MWRigidBodySpec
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
	/// <summary>COLLISION_BOX_PAD: se suma a las cajas de la geometría de choque (RigidBody::AddCollisionBox, tarea 14).</summary>
	public float[] CollisionBoxPad { get; set; } = new float[] { 0f, 0f, 0f };
}
