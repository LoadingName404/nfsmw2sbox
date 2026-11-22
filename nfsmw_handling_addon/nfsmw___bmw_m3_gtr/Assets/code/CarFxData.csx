using System;
using System.Collections.Generic;

/// <summary>
/// Efectos del auto (tarea 11), de tools/make_fx.py → data/fx/carfx_&lt;auto&gt;.json: grupos de emisores del ecar
/// (NOSEffect, MissShiftEffect) y los flares de luces (light_flares_cg + tablas de speed.exe).
/// Los emisores usan las clases de TireFxData.csx (GroupFx, EmitterFx, SpriteFx).
/// </summary>
public sealed class CarFxData
{
	public Dictionary<string, GroupFx> Groups { get; set; } = new Dictionary<string, GroupFx>();
	public Dictionary<string, EmitterFx> Emitters { get; set; } = new Dictionary<string, EmitterFx>();
	public Dictionary<string, SpriteFx> Sprites { get; set; } = new Dictionary<string, SpriteFx>();
	public CarFxCar Car { get; set; }
	public LightFlareData LightFlares { get; set; }
	public float MaxDistanceForVehicleEffects { get; set; } = 80f;

	public static CarFxData Load( ScriptResource res, string path )
	{
		var data = Json.Deserialize<CarFxData>( MWData.Text( res, path ) );
		if ( data is null ) throw new Exception( $"No se pudo leer '{path}'" );
		return data;
	}
}

public sealed class CarFxCar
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
public sealed class LightFlareData
{
	public List<LightFlareParams> Params { get; set; } = new List<LightFlareParams>();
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
public sealed class LightFlareParams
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

/// <summary>Marcadores de posición del modelo (ePositionMarker; tools/make_car_model.py, "Markers" del JSON del auto).</summary>
public sealed class MWCarMarkers
{
	public List<MWMarker> Markers { get; set; } = new List<MWMarker>();

	public static MWCarMarkers Load( ScriptResource res, string path )
	{
		var data = Json.Deserialize<MWCarMarkers>( MWData.Text( res, path ) );
		if ( data is null || data.Markers is null ) throw new Exception( $"No se pudieron leer los marcadores de '{path}'" );
		return data;
	}
}

public sealed class MWMarker
{
	public string Name { get; set; }
	public string Solid { get; set; }
	/// <summary>bMatrix4 en filas (v0, v1, v2, v3); v3 = posición. Ejes del modelo (X adelante, Y izquierda, Z arriba; m).</summary>
	public float[] Matrix { get; set; }

	public Vector3 Row( int i ) => new Vector3( Matrix[i * 4], Matrix[i * 4 + 1], Matrix[i * 4 + 2] );
}
