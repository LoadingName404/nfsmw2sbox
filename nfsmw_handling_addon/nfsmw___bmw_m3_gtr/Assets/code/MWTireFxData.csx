using System;
using System.Collections.Generic;


/// <summary>Efectos de neumático exportados de attributes.bin por tools/make_fx.py.</summary>
public sealed class MWTireFxData
{
	public Dictionary<string, MWSurfaceFx> Surfaces { get; set; } = new Dictionary<string, MWSurfaceFx>();
	public Dictionary<string, MWGroupFx> Groups { get; set; } = new Dictionary<string, MWGroupFx>();
	public Dictionary<string, MWEmitterFx> Emitters { get; set; } = new Dictionary<string, MWEmitterFx>();
	public Dictionary<string, MWSpriteFx> Sprites { get; set; } = new Dictionary<string, MWSpriteFx>();
	public MWCarFx Car { get; set; }

	public static MWTireFxData Load( string json )
	{
		var data = Json.Deserialize<MWTireFxData>( json );
		if ( data is null ) throw new Exception( "No se pudo leer la ranura TireFx" );
		return data;
	}
}

/// <summary>simsurface: TireSlipEffects / TireSlideEffects / TireDriveEffects. Índice 0 = seco, 1 = lluvia, 2 = pinchado.</summary>
public sealed class MWSurfaceFx
{
	public List<MWTireEffectRecord> Slip { get; set; } = new List<MWTireEffectRecord>();
	public List<MWTireEffectRecord> Slide { get; set; } = new List<MWTireEffectRecord>();
	public List<MWTireEffectRecord> Drive { get; set; } = new List<MWTireEffectRecord>();
}

public sealed class MWTireEffectRecord
{
	public string Group { get; set; }
	public float Min { get; set; }
	public float Max { get; set; }
}

public sealed class MWGroupFx
{
	public List<string> Emitters { get; set; } = new List<string>();
	public List<float[]> IntensityRanges { get; set; } = new List<float[]>();
	public float FarClip { get; set; }
}

public sealed class MWSpriteFx
{
	public bool Additive { get; set; }
	public bool Animated { get; set; }
}

public sealed class MWCarFx
{
	public string Name { get; set; }
	public float[] TireSkidWidth { get; set; } = new float[] { 0.3f, 0.3f, 0.3f, 0.3f };
	public float[] SlipFX { get; set; } = new float[] { 1f, 1f };
	public float[] SkidFX { get; set; } = new float[] { 0.1f, 1f };
}

/// <summary>emitterdata. Vectores en espacio de render de MW (X adelante, Y izquierda, Z arriba; metros).</summary>
public sealed class MWEmitterFx
{
	public float[] VelocityStart { get; set; } = new float[4];
	public float[] VelocityDelta { get; set; } = new float[4];
	public float[] AccelStart { get; set; } = new float[4];
	public float[] AccelDelta { get; set; } = new float[4];
	public float[] VolumeCenter { get; set; } = new float[4];
	public float[] VolumeExtent { get; set; } = new float[4];
	public float[] Size { get; set; } = new float[4];
	public float[] KeyPositions { get; set; } = new float[] { 0f, 1f, 2f, 3f };
	public float[] RelativeAngle { get; set; } = new float[4];
	public int[] Color1 { get; set; } = new int[4];
	public int[] Color2 { get; set; } = new int[4];
	public int[] Color3 { get; set; } = new int[4];
	public int[] Color4 { get; set; } = new int[4];
	public float Life { get; set; }
	public float LifeVariance { get; set; }
	public float NumParticles { get; set; }
	public float NumParticlesVariance { get; set; }
	public float MotionInherit { get; set; }
	public float MotionInheritVariance { get; set; }
	public float Drag { get; set; }
	public float Gravity { get; set; }
	public float InitialAngleRange { get; set; }
	public int RandomRotationDirection { get; set; }
	public float RotationVariance { get; set; }
	public float Speed { get; set; }
	// tarea 11: velocidad en cono/disco (Speed != 0) y velocidad sin girar (EliminateUnnecessaryRandomness)
	public float SpeedVariance { get; set; }
	public float SpreadAngle { get; set; }
	public int SpreadAsDisc { get; set; }
	public int EliminateUnnecessaryRandomness { get; set; }
	public int NoKillAtAlpha { get; set; }
	public int AlphaToKillAt { get; set; }
	public int MotionLive { get; set; }
	public string Sprite { get; set; }
	public int AnimType { get; set; }
	// tarea 05: ciclos del emisor (EmitterControl::Update), los usan los efectos de choque
	public int IsOneShot { get; set; }
	public float OnCycle { get; set; }
	public float OnCycleVariance { get; set; }
	public float OffCycle { get; set; }
	public float OffCycleVariance { get; set; }
	public float StartDelay { get; set; }
	public int StartDelayRandomVariance { get; set; }
	// tarea 05: cuadros de una textura animada (ParticleAnimationInfo), exportados aparte por make_fx.py
	public List<string> Frames { get; set; }
	public int AnimFPS { get; set; }
	public int RandomStartFrame { get; set; }
}

