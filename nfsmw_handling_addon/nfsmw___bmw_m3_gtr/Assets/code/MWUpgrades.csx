using System;
using System.Collections.Generic;

/// <summary>
/// Tuneo 04: Physics::Upgrades::Type (Physics/PhysicsUpgrades.hpp). Mismo orden que la tabla put_maps de speed.exe
/// (0x8f87a0): cada entrada tiene el atributo de piezas de pvehicle (tires, brakes...) y el nivel máximo (&lt;x&gt;_upgrades).
/// </summary>
public enum MWUpgradeType { Tires = 0, Brakes = 1, Chassis = 2, Transmission = 3, Engine = 4, Induction = 5, Nos = 6 }

/// <summary>Physics::Tunings::Path (Physics/PhysicsTunings.h).</summary>
public enum MWTuningPath { Steering = 0, Handling = 1, Brakes = 2, RideHeight = 3, Aerodynamics = 4, Nos = 5, Induction = 6 }

/// <summary>
/// Physics::Tunings (PhysicsTunings.h): 7 valores; los límites (Tunings::LowerLimit/UpperLimit, tabla TuningLimits de
/// speed.exe @ 0x8A9350) son −1 y 1 en todos. Lo lee la física por <see cref="MWVehicleContext.Tunings"/>
/// (PVehicle::GetTunings); null = sin ajustes, como un auto que no es del jugador.
/// </summary>
public sealed class MWTunings
{
	public const int MaxTunings = 7;
	public const float LowerLimit = -1f;
	public const float UpperLimit = 1f;

	public float[] Value = new float[MaxTunings];

	public float Get( MWTuningPath path ) => Value[(int)path];
}

// ---------------------------------------------------------------- datos (tools/make_carspec.py, "Upgrades")
// Por paquete: Max = <x>_upgrades de pvehicle; Parts = el arreglo de piezas de pvehicle (<x>), cada una en el formato de su
// sección: [de serie, _top] o [de serie, _base, _top]. Parts[0] es la sección de serie (la misma que MWCarSpec.<x>).

public sealed class MWTiresUpgrade { public int Max { get; set; } public MWTiresSpec[] Parts { get; set; } }
public sealed class MWBrakesUpgrade { public int Max { get; set; } public MWBrakesSpec[] Parts { get; set; } }
public sealed class MWChassisUpgrade { public int Max { get; set; } public MWChassisSpec[] Parts { get; set; } }
public sealed class MWTransmissionUpgrade { public int Max { get; set; } public MWTransmissionSpec[] Parts { get; set; } }
public sealed class MWEngineUpgrade { public int Max { get; set; } public MWEngineSpec[] Parts { get; set; } }
public sealed class MWInductionUpgrade { public int Max { get; set; } public MWInductionSpec[] Parts { get; set; } }
public sealed class MWNosUpgrade { public int Max { get; set; } public MWNosSpec[] Parts { get; set; } }

public sealed class MWUpgradesSpec
{
	public MWTiresUpgrade Tires { get; set; }
	public MWBrakesUpgrade Brakes { get; set; }
	public MWChassisUpgrade Chassis { get; set; }
	public MWTransmissionUpgrade Transmission { get; set; }
	public MWEngineUpgrade Engine { get; set; }
	public MWInductionUpgrade Induction { get; set; }
	public MWNosUpgrade Nos { get; set; }
}

/// <summary>
/// Tuneo 04: mejoras de rendimiento por paquete, portadas del código de PC (el PhysicsUpgrades.cpp del decomp está vacío).
/// <list type="bullet">
/// <item>Physics::Upgrades::SetLevel (00678ad0): nivel &lt;= 0 → RemovePart (la pieza de serie); si 0 &lt; nivel &lt;= máximo →
/// UpgradeInternal con p = nivel / máximo; un nivel mayor que el máximo no hace nada.</item>
/// <item>UpgradeInternal (00678730): necesita un arreglo de piezas de 2 o más; mezcla Parts[0]→Parts[1] o, si son 3,
/// Parts[1]→Parts[2] (_base→_top), y pone el resultado como pieza 0 del pvehicle (FUN_006763c0).</item>
/// <item>PUPartNode (00677ce0): p &gt;= 1 → la pieza de tope tal cual; 0 &lt; p &lt; 1 → copia de la de partida con cada
/// atributo float / AxlePair / int mezclado (BlendParts_float_ 00676280: tope·p + (1 − p)·partida).</item>
/// </list>
/// Los arreglos: todos los atributos de física están en el layout de la clase, así que Collection::AddAttribute no los
/// agranda (Contains da verdadero) y el resultado conserva el largo de la pieza de partida; si la de tope es más corta, lo
/// que falta vale 0 (Array::GetData fuera de rango = null → 0). Pasa en 6 autos con una marcha más en la caja de tope
/// (cobaltss, cts, is300, lancerevo8, mustanggt, rx7): la marcha extra aparece solo en el nivel máximo.
/// Junkman (multiplicadores de los premios) no se porta.
/// </summary>
public static class MWUpgrades
{
	public const int NumTypes = 7;

	/// <summary>Physics::Upgrades::GetMaxLevel: &lt;x&gt;_upgrades del auto (0 si no tiene datos de mejoras).</summary>
	public static int GetMaxLevel( MWCarSpec stock, MWUpgradeType type )
	{
		var u = stock?.Upgrades;
		if ( u == null ) return 0;
		int max = 0;
		int parts = 0;
		if ( type == MWUpgradeType.Tires && u.Tires != null && u.Tires.Parts != null ) { max = u.Tires.Max; parts = u.Tires.Parts.Length; }
		else if ( type == MWUpgradeType.Brakes && u.Brakes != null && u.Brakes.Parts != null ) { max = u.Brakes.Max; parts = u.Brakes.Parts.Length; }
		else if ( type == MWUpgradeType.Chassis && u.Chassis != null && u.Chassis.Parts != null ) { max = u.Chassis.Max; parts = u.Chassis.Parts.Length; }
		else if ( type == MWUpgradeType.Transmission && u.Transmission != null && u.Transmission.Parts != null ) { max = u.Transmission.Max; parts = u.Transmission.Parts.Length; }
		else if ( type == MWUpgradeType.Engine && u.Engine != null && u.Engine.Parts != null ) { max = u.Engine.Max; parts = u.Engine.Parts.Length; }
		else if ( type == MWUpgradeType.Induction && u.Induction != null && u.Induction.Parts != null ) { max = u.Induction.Max; parts = u.Induction.Parts.Length; }
		else if ( type == MWUpgradeType.Nos && u.Nos != null && u.Nos.Parts != null ) { max = u.Nos.Max; parts = u.Nos.Parts.Length; }
		// UpgradeInternal no hace nada con menos de 2 piezas (GetLength > 1): sin piezas, el paquete no se puede subir
		return parts > 1 ? Math.Max( max, 0 ) : 0;
	}

	/// <summary>
	/// Estadísticas con las mejoras de cada paquete (levels[MWUpgradeType]) sobre las de serie. Devuelve una copia: las secciones
	/// que no cambian son las mismas instancias de serie (nadie las modifica).
	/// </summary>
	public static MWCarSpec Apply( MWCarSpec stock, int[] levels )
	{
		var s = new MWCarSpec
		{
			Name = stock.Name,
			Model = stock.Model,
			Mass = stock.Mass,
			TensorScale = stock.TensorScale,
			Gravity = stock.Gravity,
			Chassis = stock.Chassis,
			Tires = stock.Tires,
			Brakes = stock.Brakes,
			Engine = stock.Engine,
			Transmission = stock.Transmission,
			Induction = stock.Induction,
			Nos = stock.Nos,
			RigidBody = stock.RigidBody,
			Upgrades = stock.Upgrades,
		};
		var u = stock.Upgrades;
		if ( u == null || levels == null ) return s;

		// UpgradeInternal: con 3 piezas mezcla [1]→[2] (_base→_top); con 2, [0]→[1]. .csx: sin métodos genéricos ni out.
		float p = Percent( stock, MWUpgradeType.Tires, levels );
		if ( p > 0f ) { var a = u.Tires.Parts; int f = a.Length == 3 ? 1 : 0; s.Tires = BlendTires( a[f], a[f + 1], p ); }
		p = Percent( stock, MWUpgradeType.Brakes, levels );
		if ( p > 0f ) { var a = u.Brakes.Parts; int f = a.Length == 3 ? 1 : 0; s.Brakes = BlendBrakes( a[f], a[f + 1], p ); }
		p = Percent( stock, MWUpgradeType.Chassis, levels );
		if ( p > 0f ) { var a = u.Chassis.Parts; int f = a.Length == 3 ? 1 : 0; s.Chassis = BlendChassis( a[f], a[f + 1], p ); }
		p = Percent( stock, MWUpgradeType.Transmission, levels );
		if ( p > 0f ) { var a = u.Transmission.Parts; int f = a.Length == 3 ? 1 : 0; s.Transmission = BlendTransmission( a[f], a[f + 1], p ); }
		p = Percent( stock, MWUpgradeType.Engine, levels );
		if ( p > 0f ) { var a = u.Engine.Parts; int f = a.Length == 3 ? 1 : 0; s.Engine = BlendEngine( a[f], a[f + 1], p ); }
		p = Percent( stock, MWUpgradeType.Induction, levels );
		if ( p > 0f ) { var a = u.Induction.Parts; int f = a.Length == 3 ? 1 : 0; s.Induction = BlendInduction( a[f], a[f + 1], p ); }
		p = Percent( stock, MWUpgradeType.Nos, levels );
		if ( p > 0f ) { var a = u.Nos.Parts; int f = a.Length == 3 ? 1 : 0; s.Nos = BlendNos( a[f], a[f + 1], p ); }
		return s;
	}

	/// <summary>
	/// SetLevel: p = nivel / máximo si 0 &lt; nivel &lt;= máximo; 0 (queda la pieza de serie, RemovePart) con nivel 0, sin mejoras
	/// o con un nivel fuera de rango (MWCarTuning lo limita con Range, así que no pasa).
	/// </summary>
	public static float Percent( MWCarSpec stock, MWUpgradeType type, int[] levels )
	{
		int i = (int)type;
		int level = levels != null && i < levels.Length ? levels[i] : 0;
		int max = GetMaxLevel( stock, type );
		if ( level <= 0 || max <= 0 || level > max ) return 0f;
		return (float)level / (float)max;
	}

	/// <summary>BlendParts_float_ (00676280): tope·p + (1 − p)·partida.</summary>
	static float F( float from, float to, float p ) => to * p + (1f - p) * from;

	/// <summary>
	/// Arreglo o AxlePair (BlendParts_AxlePair_ 00672bc0 hace lo mismo con x e y): largo de la pieza de partida (copia del
	/// layout); el índice que la de tope no tiene vale 0.
	/// </summary>
	static float[] A( float[] from, float[] to, float p )
	{
		if ( from == null ) return null;
		var r = new float[from.Length];
		for ( int i = 0; i < r.Length; i++ )
		{
			float t = to != null && i < to.Length ? to[i] : 0f;
			r[i] = F( from[i], t, p );
		}
		return r;
	}

	public static MWTiresSpec BlendTires( MWTiresSpec a, MWTiresSpec b, float p )
	{
		if ( p >= 1f ) return b; // PUPartNode: ChangeWithDefault( tope )
		return new MWTiresSpec
		{
			YawControl = A( a.YawControl, b.YawControl, p ),
			GripScale = A( a.GripScale, b.GripScale, p ),
			DynamicGrip = A( a.DynamicGrip, b.DynamicGrip, p ),
			AspectRatio = A( a.AspectRatio, b.AspectRatio, p ),
			RimSize = A( a.RimSize, b.RimSize, p ),
			StaticGrip = A( a.StaticGrip, b.StaticGrip, p ),
			SectionWidth = A( a.SectionWidth, b.SectionWidth, p ),
			Steering = F( a.Steering, b.Steering, p ),
			YawSpeed = F( a.YawSpeed, b.YawSpeed, p ),
		};
	}

	public static MWBrakesSpec BlendBrakes( MWBrakesSpec a, MWBrakesSpec b, float p )
	{
		if ( p >= 1f ) return b;
		return new MWBrakesSpec
		{
			BrakeLock = A( a.BrakeLock, b.BrakeLock, p ),
			Brakes = A( a.Brakes, b.Brakes, p ),
			EBrake = F( a.EBrake, b.EBrake, p ),
		};
	}

	public static MWChassisSpec BlendChassis( MWChassisSpec a, MWChassisSpec b, float p )
	{
		if ( p >= 1f ) return b;
		return new MWChassisSpec
		{
			ShockDigression = A( a.ShockDigression, b.ShockDigression, p ),
			SpringProgression = A( a.SpringProgression, b.SpringProgression, p ),
			Travel = A( a.Travel, b.Travel, p ),
			RideHeight = A( a.RideHeight, b.RideHeight, p ),
			TrackWidth = A( a.TrackWidth, b.TrackWidth, p ),
			ShockExtStiffness = A( a.ShockExtStiffness, b.ShockExtStiffness, p ),
			ShockStiffness = A( a.ShockStiffness, b.ShockStiffness, p ),
			SpringStiffness = A( a.SpringStiffness, b.SpringStiffness, p ),
			ShockValving = A( a.ShockValving, b.ShockValving, p ),
			SwaybarStiffness = A( a.SwaybarStiffness, b.SwaybarStiffness, p ),
			RollCenter = F( a.RollCenter, b.RollCenter, p ),
			WheelBase = F( a.WheelBase, b.WheelBase, p ),
			ShockBlowout = F( a.ShockBlowout, b.ShockBlowout, p ),
			AeroCG = F( a.AeroCG, b.AeroCG, p ),
			RenderMotion = F( a.RenderMotion, b.RenderMotion, p ),
			FrontAxle = F( a.FrontAxle, b.FrontAxle, p ),
			AeroCoefficient = F( a.AeroCoefficient, b.AeroCoefficient, p ),
			FrontWeightBias = F( a.FrontWeightBias, b.FrontWeightBias, p ),
			DragCoefficient = F( a.DragCoefficient, b.DragCoefficient, p ),
		};
	}

	public static MWTransmissionSpec BlendTransmission( MWTransmissionSpec a, MWTransmissionSpec b, float p )
	{
		if ( p >= 1f ) return b;
		return new MWTransmissionSpec
		{
			GearRatio = A( a.GearRatio, b.GearRatio, p ),
			Differential = A( a.Differential, b.Differential, p ),
			GearEfficiency = A( a.GearEfficiency, b.GearEfficiency, p ),
			TorqueConverter = F( a.TorqueConverter, b.TorqueConverter, p ),
			TorqueSplit = F( a.TorqueSplit, b.TorqueSplit, p ),
			ClutchSlip = F( a.ClutchSlip, b.ClutchSlip, p ),
			OptimalShift = F( a.OptimalShift, b.OptimalShift, p ),
			ShiftSpeed = F( a.ShiftSpeed, b.ShiftSpeed, p ),
			FinalGear = F( a.FinalGear, b.FinalGear, p ),
		};
	}

	public static MWEngineSpec BlendEngine( MWEngineSpec a, MWEngineSpec b, float p )
	{
		if ( p >= 1f ) return b;
		return new MWEngineSpec
		{
			Torque = A( a.Torque, b.Torque, p ),
			SpeedLimiter = A( a.SpeedLimiter, b.SpeedLimiter, p ) ?? new float[0],
			EngineBraking = A( a.EngineBraking, b.EngineBraking, p ),
			FlywheelMass = F( a.FlywheelMass, b.FlywheelMass, p ),
			MaxRpm = F( a.MaxRpm, b.MaxRpm, p ),
			RedLine = F( a.RedLine, b.RedLine, p ),
			Idle = F( a.Idle, b.Idle, p ),
		};
	}

	public static MWInductionSpec BlendInduction( MWInductionSpec a, MWInductionSpec b, float p )
	{
		if ( p >= 1f ) return b;
		return new MWInductionSpec
		{
			LowBoost = F( a.LowBoost, b.LowBoost, p ),
			SpoolTimeDown = F( a.SpoolTimeDown, b.SpoolTimeDown, p ),
			Vacuum = F( a.Vacuum, b.Vacuum, p ),
			Spool = F( a.Spool, b.Spool, p ),
			SpoolTimeUp = F( a.SpoolTimeUp, b.SpoolTimeUp, p ),
			Psi = F( a.Psi, b.Psi, p ),
			HighBoost = F( a.HighBoost, b.HighBoost, p ),
		};
	}

	public static MWNosSpec BlendNos( MWNosSpec a, MWNosSpec b, float p )
	{
		if ( p >= 1f ) return b;
		return new MWNosSpec
		{
			NosDisengage = F( a.NosDisengage, b.NosDisengage, p ),
			TorqueBoost = F( a.TorqueBoost, b.TorqueBoost, p ),
			FlowRate = F( a.FlowRate, b.FlowRate, p ),
			RechargeMin = F( a.RechargeMin, b.RechargeMin, p ),
			NosCapacity = F( a.NosCapacity, b.NosCapacity, p ),
			RechargeMax = F( a.RechargeMax, b.RechargeMax, p ),
			RechargeMaxSpeed = F( a.RechargeMaxSpeed, b.RechargeMaxSpeed, p ),
			RechargeMinSpeed = F( a.RechargeMinSpeed, b.RechargeMinSpeed, p ),
		};
	}
}
