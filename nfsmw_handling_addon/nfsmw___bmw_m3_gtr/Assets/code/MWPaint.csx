using System.Collections.Generic;

/// <summary>
/// Tuneo 02: pintura de un auto (ranura Paint de MWCarDefinition, JSON de tools/carparts.py). Es la pieza de pintura de MW
/// (CarTypeInfo.DefaultBasePaint → RED/GREEN/BLUE, BRAND_NAME, LIGHT_MATERIAL_NAME) con el color ya convertido al que se
/// ve en s&amp;box. La base la aplica al aparecer, sobre una copia local del material de carrocería (nada se hornea en el .vmat).
/// </summary>
public sealed class MWPaintInfo
{
	/// <summary>Nombre de la pieza de MW (GLOSS_L1_COLOR44).</summary>
	public string Part { get; set; }
	/// <summary>Color de la pieza, sRGB 0-255.</summary>
	public int[] Rgb { get; set; }
	/// <summary>Familia (GLOSS, METAL, PEARL, VINYL...).</summary>
	public string Brand { get; set; }
	/// <summary>Material de luz de MW (REGPAINTRED...).</summary>
	public string LightMaterial { get; set; }
	/// <summary>
	/// Color que se pone al material (0..1) = RGB x difuso del material de luz. APROXIMACIÓN: punto medio entre el difuso
	/// mínimo y el máximo del juego (en MW cambia con el ángulo de vista; s&amp;box no tiene esa curva).
	/// </summary>
	public float[] Tint { get; set; }
	/// <summary>MetallicScale del material de luz. APROXIMACIÓN: s&amp;box no tiene el envmap ni el especular de MW.</summary>
	public float Metalness { get; set; }
	/// <summary>
	/// Valor de TextureRoughness del paint.vmat del auto (tools/make_car_model.py; carparts.PAINT_VMAT_ROUGHNESS). 0 = no viene:
	/// auto generado antes de la tarea 17, cuyo paint.vmat lleva 0,3 (ver MWCarPaint.ShaderRoughnessTexture).
	/// </summary>
	public float VmatRoughness { get; set; }

	public static MWPaintInfo Parse( string json )
	{
		if ( json == null ) return null;
		var p = Json.Deserialize<MWPaintInfo>( json );
		if ( p == null || p.Tint == null || p.Tint.Length < 3 ) return null;
		return p;
	}
}

/// <summary>Tipos de pintura de MW (familias de BRAND_NAME; cromo y mate son marca PEARL con material CUSTOMPAINT_11/12). Tuneo 03.</summary>
public enum MWPaintType
{
	Gloss,
	Metallic,
	Pearl,
	Chrome,
	Matte
}

/// <summary>Material de luz de MW (eLightMaterial, chunk 0x135200): solo los campos que usa la pintura. Tuneo 03.</summary>
public sealed class MWLightMaterialInfo
{
	public float DiffuseMinScale { get; set; }
	public float DiffuseMinR { get; set; }
	public float DiffuseMinG { get; set; }
	public float DiffuseMinB { get; set; }
	public float DiffuseMaxScale { get; set; }
	public float DiffuseMaxR { get; set; }
	public float DiffuseMaxG { get; set; }
	public float DiffuseMaxB { get; set; }
	public float MetallicScale { get; set; }

	/// <summary>Difuso a media vista = punto medio entre el mínimo y el máximo (en MW cambia con el ángulo: APROXIMACIÓN igual que MWPaintInfo.Tint).</summary>
	public Vector3 DiffuseMid()
	{
		return new Vector3(
			( DiffuseMinScale * DiffuseMinR + DiffuseMaxScale * DiffuseMaxR ) * 0.5f,
			( DiffuseMinScale * DiffuseMinG + DiffuseMaxScale * DiffuseMaxG ) * 0.5f,
			( DiffuseMinScale * DiffuseMinB + DiffuseMaxScale * DiffuseMaxB ) * 0.5f );
	}
}

/// <summary>Las 202 pinturas de BASE_PAINT de MW y sus materiales de luz (dato común "paints", tools/carparts.py). Tuneo 03.</summary>
public sealed class MWPaintCatalog
{
	public List<MWPaintInfo> Paints { get; set; }
	public Dictionary<string, MWLightMaterialInfo> LightMaterials { get; set; }

	public static MWPaintCatalog Load()
	{
		string json = MWData.Common( "paints" );
		if ( json == null ) return null;
		var c = Json.Deserialize<MWPaintCatalog>( json );
		if ( c == null || c.Paints == null || c.LightMaterials == null ) return null;
		return c;
	}

	/// <summary>Tipo de una pintura de MW: cromo y mate por su material, el resto por su familia.</summary>
	public static MWPaintType TypeOf( MWPaintInfo p )
	{
		if ( p.LightMaterial == "CUSTOMPAINT_11" ) return MWPaintType.Chrome;
		if ( p.LightMaterial == "CUSTOMPAINT_12" ) return MWPaintType.Matte;
		if ( p.Brand == "PEARL" ) return MWPaintType.Pearl;
		if ( p.Brand == "METAL" ) return MWPaintType.Metallic;
		return MWPaintType.Gloss;
	}

	/// <summary>Material de luz representativo de cada tipo (el de la pieza de pintura, si el color no es una pieza de MW).</summary>
	public static string LightMaterialOf( MWPaintType t )
	{
		if ( t == MWPaintType.Metallic ) return "METPAINTSILVER";
		if ( t == MWPaintType.Pearl ) return "PEARL";
		if ( t == MWPaintType.Chrome ) return "CUSTOMPAINT_11";
		if ( t == MWPaintType.Matte ) return "CUSTOMPAINT_12";
		return "REGPAINTRED";
	}

	/// <summary>Índice (desde 0) de la pintura con ese nombre de pieza, o -1.</summary>
	public int IndexOf( string part )
	{
		for ( int i = 0; i < Paints.Count; i++ )
			if ( Paints[i].Part == part ) return i;
		return -1;
	}
}
