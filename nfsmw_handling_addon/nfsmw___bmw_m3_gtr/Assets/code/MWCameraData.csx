using System.Collections.Generic;


/// <summary>
/// Datos de la cámara de manejo exportados por <c>tools/make_camera.py</c> (camerainfo del auto, tablas de ajuste
/// por POV y curvas/constantes leídas de speed.exe). Archivo: <c>data/camera/camera_&lt;auto&gt;.json</c>.
/// </summary>
public sealed class MWCameraData
{
	public string Car { get; set; }
	public List<MWCamPovInfo> POV { get; set; }
	public List<MWCamTweakTable> Tweaks { get; set; }
	public MWCamCurve AccelCurve { get; set; }
	public float AccelCurveScale { get; set; }
	public MWCamCurve GearCurve { get; set; }
	public MWCamCurve ImpactCurveH { get; set; }
	public MWCamCurve ImpactCurveV { get; set; }
	public MWCamVecCurve LagSpeedCurve { get; set; }
	public MWCamVecCurve TerrainNoiseCurve { get; set; }
	public float[] TerrainNoise { get; set; }
	public float[] HandheldNoise { get; set; }
	public float[] HandheldScale { get; set; }
	public float[] TerrainScale { get; set; }
	public float[] TerrainScale2 { get; set; }
	public float[][] DirectionGraph { get; set; }
	public float ImpactThreshold { get; set; }
	public int BurnoutAngle { get; set; }
	public int NitroFovAdd { get; set; }
	public float[] BurnoutEye { get; set; }
	public int NoiseReferenceFov { get; set; }
	public float TweakSpeedScale { get; set; }
	public Dictionary<string, float[]> SurfaceCameraNoise { get; set; }
	public MWCamCollisionTimers CollisionTimers { get; set; }
	public MWCamShakeData CameraShake { get; set; }

	public static MWCameraData Load( string json ) => Json.Deserialize<MWCameraData>( json );

	/// <summary>Entrada de ajuste interpolada (FUN_0046f2b0: tTable de entradas de 0xB0 bytes).</summary>
	public MWCamTweakEntry Tweak( int pov, float arg )
	{
		var tab = Tweaks[pov];
		int n = tab.Entries.Count;
		float scale = (n - 1) / (tab.Max - tab.Min);
		float f = (arg - tab.Min) * scale;
		int i = (int)f;
		if ( i < 0 ) return tab.Entries[0];
		if ( n - 1 <= i ) return tab.Entries[n - 1];
		float fi = i;
		if ( f < fi ) fi -= 1f;
		float t = f - fi;
		var a = tab.Entries[i];
		var b = tab.Entries[i + 1];
		var r = new MWCamTweakEntry { Durations = new float[4], Vectors = new float[10][] };
		for ( int k = 0; k < 4; k++ ) r.Durations[k] = a.Durations[k] * (1f - t) + b.Durations[k] * t;
		for ( int v = 0; v < 10; v++ )
		{
			r.Vectors[v] = new float[3];
			for ( int k = 0; k < 3; k++ ) r.Vectors[v][k] = a.Vectors[v][k] * (1f - t) + b.Vectors[v][k] * t;
		}
		return r;
	}

	/// <summary>Graph::GetValue @ 00653790 sobre <see cref="DirectionGraph"/>.</summary>
	public float DirectionWeight( float x )
	{
		var p = DirectionGraph;
		int n = p.Length;
		if ( n < 2 ) return p[0][1];
		if ( x <= p[0][0] ) return p[0][1];
		if ( p[n - 1][0] <= x ) return p[n - 1][1];
		for ( int i = 0; i < n - 1; i++ )
		{
			if ( p[i][0] <= x && x < p[i + 1][0] )
			{
				float dx = p[i + 1][0] - p[i][0];
				if ( System.MathF.Abs( dx ) <= 1e-06f ) return (p[i + 1][1] - p[i][1]) * 0.5f + p[i][1];
				return (x - p[i][0]) / dx * (p[i + 1][1] - p[i][1]) + p[i][1];
			}
		}
		return p[0][1];
	}
}

// clases de datos (en Code/MW son clases anidadas de MWCameraData)
/// <summary>Un POV (camerainfo, índice 0 = pantalla completa). Ángulos en grados, distancias en metros.</summary>
public sealed class MWCamPovInfo
{
	public int Type { get; set; }
	public string Name { get; set; }
	public string Collection { get; set; }
	public float Lag { get; set; }
	public float Height { get; set; }
	public float LatOffset { get; set; }
	public float Angle { get; set; }
	public float Fov { get; set; }
	public float Stiffness { get; set; }
	public bool Tilting { get; set; }
	public bool Selectable { get; set; }
}

/// <summary>Entrada de 0xB0 bytes de las tablas de ajuste (FUN_0046ab60 = mezcla lineal de todo).</summary>
public sealed class MWCamTweakEntry
{
	/// <summary>Duraciones (s) de los cúbicos: [0] ojo, [1] mira, [2] FOV, [3] vector arriba.</summary>
	public float[] Durations { get; set; }
	/// <summary>10 bVector3 (offsets 0x10..0xA0): 0 escala de inclinación, 1/2 mín/máx de arriba, 3 escala del
	/// ojo, 4/5 mín/máx del ojo, 6 escala de la mira, 7/8 mín/máx de la mira, 9 duraciones de la dirección.</summary>
	public float[][] Vectors { get; set; }
}

public sealed class MWCamTweakTable
{
	public float Min { get; set; }
	public float Max { get; set; }
	public List<MWCamTweakEntry> Entries { get; set; }
}

public sealed class MWCamCurve
{
	public float Min { get; set; }
	public float Max { get; set; }
	public float[] Values { get; set; }
	public float Get( float x ) => MWCamTable.Get( Values, Min, Max, x );
}

public sealed class MWCamVecCurve
{
	public float Min { get; set; }
	public float Max { get; set; }
	public float[][] Values { get; set; }
	public float[] Get( float x ) => MWCamTable.Get( Values, Min, Max, x );
	public float[] Get( float x, float max ) => MWCamTable.Get( Values, Min, max, x );
}


/// <summary>Constantes del oyente de choques de CDActionDrive (FUN_00472460), por tipo de COLLISION_INFO.</summary>
public sealed class MWCamCollisionTimers
{
	public float Duration { get; set; }
	public MWCamCollisionTimer Object { get; set; }
	public MWCamCollisionTimer World { get; set; }
	public MWCamCollisionTimer Ground { get; set; }
}

public sealed class MWCamCollisionTimer
{
	public float Threshold { get; set; }
	public float Scale { get; set; }
}

/// <summary>Sacudón por aceleración: MaybeCameraShake @ 0064c5f0 + tShaker + ApplyCameraShake @ 0064c420.</summary>
public sealed class MWCamShakeData
{
	public float[] AccelScale { get; set; }
	public float Threshold { get; set; }
	public float Max { get; set; }
	public float RangeScale { get; set; }
	public float AmpScale { get; set; }
	public float AmpBase { get; set; }
	public float DurationScale { get; set; }
	public float DurationBase { get; set; }
	public float Frequency { get; set; }
	public float MagScale { get; set; }
	public float[] RotScale { get; set; }
	public float[][] Envelope { get; set; }

	/// <summary>tEnvelope::GetValue @ 0064bdf0 (+ GetIndex @ 0064bc80): 0 fuera de [x0, xÚltimo), lineal por tramos.</summary>
	public float EnvelopeValue( float t )
	{
		var p = Envelope;
		int n = p.Length;
		if ( t < p[0][0] || p[n - 1][0] <= t ) return 0f;
		int i = 0;
		while ( i < n && !(t < p[i][0]) ) i++;
		if ( 0 < i ) i--;
		if ( i <= n - 2 ) return (t - p[i][0]) * ((p[i + 1][1] - p[i][1]) / (p[i + 1][0] - p[i][0])) + p[i][1];
		return p[i][1];
	}
}
