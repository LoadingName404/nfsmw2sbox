using System;
using System.Collections.Generic;

/// <summary>
/// Efectos del auto (tarea 11), de tools/make_fx.py → data/fx/carfx_&lt;auto&gt;.json: grupos de emisores del ecar
/// (NOSEffect, MissShiftEffect) y los flares de luces (light_flares_cg + tablas de speed.exe).
/// Los emisores usan las clases de MWTireFxData.csx (MWGroupFx, MWEmitterFx, MWSpriteFx).
/// </summary>
public sealed class MWCarFxData
{
	public Dictionary<string, MWGroupFx> Groups { get; set; } = new Dictionary<string, MWGroupFx>();
	public Dictionary<string, MWEmitterFx> Emitters { get; set; } = new Dictionary<string, MWEmitterFx>();
	public Dictionary<string, MWSpriteFx> Sprites { get; set; } = new Dictionary<string, MWSpriteFx>();
	public MWCarFxCar Car { get; set; }
	public MWLightFlareData LightFlares { get; set; }
	public float MaxDistanceForVehicleEffects { get; set; } = 80f;

	public static MWCarFxData Load( string json )
	{
		var data = Json.Deserialize<MWCarFxData>( json );
		if ( data is null ) throw new Exception( "No se pudo leer la ranura CarFx" );
		return data;
	}
}

public sealed class MWCarFxCar
{
	public string Name { get; set; }
	public string NOSEffect { get; set; }
	public string MissShiftEffect { get; set; }
	public float ShiftAngle { get; set; }
	public float ShiftSpeed { get; set; }
	/// <summary>CF_BLOWOFF: llamas (NOSEffect) mientras dura mShifting.</summary>
	public bool Blowoff { get; set; }
}

/// <summary>Parámetros de eRenderLightFlare.</summary>
public sealed class MWLightFlareData
{
	public List<MWLightFlareParams> Params { get; set; } = new List<MWLightFlareParams>();
	/// <summary>Tipo de eLightFlare (0 faro, 1 freno, 3 reversa, ...) → índices de Params (capas que se dibujan).</summary>
	public List<int[]> Types { get; set; } = new List<int[]>();
	/// <summary>eLightFlareTextureInfos (índice = FlareTexture): HEADLIGHTFLAREINNER, ...OUTER, HEADLIGHTGLOW.</summary>
	public List<string> Textures { get; set; } = new List<string>();
	public float FlareSweep { get; set; }
	public int FlareDiv { get; set; }
	public float BrakeLightScaleFactor { get; set; }
	public int DrawLightFlares { get; set; }
	public float FadeStartDistSq { get; set; }
	public float FadeEndDistSq { get; set; }
	public float BaseHeadlightIntensity { get; set; }
	public float BaseBrakelightIntensity { get; set; }
	public float StreakMinSpeed { get; set; }
}

/// <summary>light_flares_cg (SingleLightFlareParameters).</summary>
public sealed class MWLightFlareParams
{
	public string Name { get; set; }
	public float[] Colour { get; set; } = new float[4];
	public float MinSize { get; set; }
	public float MaxSize { get; set; }
	public float MinScale { get; set; }
	public float Maxscale { get; set; }
	public float Power { get; set; }
	public float ZBias { get; set; }
	public int FlareTexture { get; set; }
}

public sealed class MWMarker
{
	public string Name { get; set; }
	public string Solid { get; set; }
	/// <summary>bMatrix4 en filas (v0, v1, v2, v3); v3 = posición. Ejes del modelo (X adelante, Y izquierda, Z arriba; m).</summary>
	public float[] Matrix { get; set; }

	public Vector3 Row( int i ) => new Vector3( Matrix[i * 4], Matrix[i * 4 + 1], Matrix[i * 4 + 2] );
}
