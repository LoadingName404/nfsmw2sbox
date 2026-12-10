using System;
using System.Collections.Generic;

/// <summary>
/// Tuneo 03: pintura editable del auto con la tecla C de Sandbox (BITACORA "Tuneo: investigación", puntos 2, 6 y 7).
/// Va en la RAÍZ del auto: el menú de C solo lista los componentes de la raíz de red y las propiedades con
/// [ClientEditable]. Sandbox pone el valor en el host (GameManager.ChangeProperty) y refresca el objeto; con
/// Sync( FromHost ) llega a todos, también al conductor, y a quien entra después. Cada cliente lo aplica a su copia local
/// del material de la carrocería (MWCarModel.PaintMaterial; en un auto Prefab, el material que el modelo tenga con
/// <see cref="PrefabMaterial"/> en el nombre).
/// - El valor inicial es la pintura de serie del auto (ranura Paint, tuneo 02); lo pone el host la primera vez
///   (<see cref="Initialized"/>) y de ahí en más manda lo que se edite, se guarde o se duplique ([Property]).
/// - <see cref="PaintPreset"/>: una de las 202 pinturas de MW (BASE_PAINT, dato común "paints"): al cambiarlo el host copia
///   su color y su tipo.
/// APROXIMACIÓN: MW no es PBR (BITACORA "Tuneo: investigación" punto 2): el color es RGB × difuso medio del material de luz
/// del tipo y la rugosidad/metalicidad por tipo son valores elegidos a ojo (ver <see cref="Metalness"/>, <see cref="Roughness"/>).
/// </summary>
[Title( "MW Car Paint" )]
[Category( "NFSMW" )]
[Icon( "format_paint" )]
public sealed class MWCarPaint : Component
{
	/// <summary>Color de la pintura (sRGB 0-1, como el RGB de la pieza de MW). El alfa no se usa.</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Paint" ), Title( "Color" )]
	public Color PaintColor { get; set; }

	/// <summary>Tipo de pintura (familias de MW).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Paint" ), Title( "Type" )]
	public MWPaintType PaintType { get; set; }

	/// <summary>Una de las 202 pinturas de MW (1..202; 0 = ninguna, el color y el tipo de arriba): al cambiarlo copia su color y su tipo.</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Paint" ), Title( "MW preset (0 = none)" ), Range( 0, 202 )]
	public int PaintPreset { get; set; }

	/// <summary>El host ya puso el valor de serie (no se muestra en el menú). Se guarda con el auto.</summary>
	[Property, Sync( SyncFlags.FromHost )]
	public bool Initialized { get; set; }

	/// <summary>
	/// El auto trae pintura de serie (ranura Paint). Si no (un auto Prefab sin ella), el valor inicial es blanco brillante y no se
	/// aplica mientras nadie lo edite: el modelo conserva el material que trae. Se guarda con el auto.
	/// </summary>
	[Property, Sync( SyncFlags.FromHost )]
	public bool HasStock { get; set; }

	/// <summary>
	/// Auto Prefab (ModelType = Prefab): texto que lleva en el nombre el material de la carrocería del modelo (sin importar
	/// mayúsculas). Un auto de MW no lo usa.
	/// </summary>
	[Property]
	public string PrefabMaterial { get; set; } = "paint";

	MWCarModel _model;
	MWPaintCatalog _catalog;
	Material _prefabMat;
	bool _prefabSearched;
	bool _applied;
	bool _everApplied; // ya se escribió el material alguna vez (volver a blanco brillante lo debe escribir)
	Color _lastColor;
	MWPaintType _lastType;
	int _lastPreset;

	/// <summary>Material que se está editando (null si el auto no tiene uno identificable).</summary>
	public Material Target { get; private set; }

	/// <summary>
	/// Tuneo 07: la textura de la carrocería ya trae el color de la pintura (MWCarVinyl compone pintura + vinilo, como DUMMY_SKIN
	/// en MW): el tinte queda solo con el difuso del material de luz.
	/// </summary>
	public bool ColorInTexture { get; private set; }

	/// <summary>Lo llama MWCarVinyl al poner o quitar su textura; vuelve a aplicar el material en el acto (sin un cuadro de color doble).</summary>
	public void SetColorInTexture( bool on )
	{
		if ( ColorInTexture == on ) return;
		ColorInTexture = on;
		if ( _model != null && Initialized ) Apply();
	}

	/// <summary>
	/// Metalicidad del material por tipo. APROXIMACIÓN: MW no tiene PBR (usa difuso + especular + envmap según el ángulo de
	/// vista); estos valores se eligieron comparando capturas con el juego (tuneo 03, ver BITACORA).
	/// </summary>
	public static float Metalness( MWPaintType t )
	{
		if ( t == MWPaintType.Metallic ) return 0.9f;
		if ( t == MWPaintType.Pearl ) return 0.5f;
		if ( t == MWPaintType.Chrome ) return 1f;
		return 0f; // Gloss, Matte
	}

	/// <summary>Rugosidad deseada del material por tipo (0 = espejo, 1 = opaco). APROXIMACIÓN igual que <see cref="Metalness"/>.</summary>
	public static float Roughness( MWPaintType t )
	{
		if ( t == MWPaintType.Metallic ) return 0.35f;
		if ( t == MWPaintType.Pearl ) return 0.2f;
		if ( t == MWPaintType.Chrome ) return 0.02f;
		if ( t == MWPaintType.Matte ) return 1f;
		return 0.1f; // Gloss
	}

	/// <summary>
	/// Valor que ve el shader de la textura constante de rugosidad del material (TextureRoughness de paint.vmat, la hace
	/// make_car_model.py). Tarea 17: el shader complex de Borealis usa rugosidad = 1 - textura × g_flRoughnessScaleFactor (el
	/// factor escala la SUAVIDAD, no la rugosidad; medido en Play: más factor = más espejo), el factor va de 0 a 2 y la compilación
	/// invierte la textura (processor=Inverse: el shader ve 1 - valor del vmat). Los autos nuevos traen 0,5 (lo dice
	/// MWPaintInfo.VmatRoughness); los publicados antes de la tarea 17 traen 0,3 y no lo dicen: el shader ve 0,7 y con la fórmula
	/// de 0,5 salían casi espejo (brillante, metalizada y perlada). Un auto Prefab (sin ranura Paint): 0,5 (no se sabe).
	/// </summary>
	public static float ShaderRoughnessTexture( MWPaintInfo info )
	{
		if ( info == null ) return 0.5f;
		if ( info.VmatRoughness <= 0f ) return 0.7f;
		return 1f - info.VmatRoughness;
	}

	/// <summary>Valor de g_flRoughnessScaleFactor para una rugosidad deseada (0 = espejo, 1 = opaco) con la textura que ve el shader.</summary>
	public static float RoughnessFactor( float roughness, float shaderTexture )
	{
		return MathF.Max( 0f, MathF.Min( 2f, ( 1f - roughness ) / MathF.Max( 0.05f, shaderTexture ) ) );
	}

	float _roughTex = 0.5f;

	static bool IsHostOrOffline()
	{
		return !Networking.IsActive || Networking.IsHost;
	}

	protected override void OnStart()
	{
		_model = Components.Get<MWCarModel>( FindMode.EverythingInSelf );
		_catalog = MWPaintCatalog.Load();
		var def = MWCarDefinition.Find( this );
		var info = def != null ? MWPaintInfo.Parse( def.SlotQuiet( "Paint" ) ) : null;
		_roughTex = ShaderRoughnessTexture( info );
		if ( IsHostOrOffline() && !Initialized ) InitFromStock( info );
		_lastPreset = PaintPreset;
	}

	/// <summary>Primer valor: la pintura de serie del auto (ranura Paint); sin ella, blanco brillante.</summary>
	void InitFromStock( MWPaintInfo info )
	{
		if ( info != null && info.Rgb != null && info.Rgb.Length >= 3 )
		{
			PaintColor = new Color( info.Rgb[0] / 255f, info.Rgb[1] / 255f, info.Rgb[2] / 255f, 1f );
			PaintType = MWPaintCatalog.TypeOf( info );
			PaintPreset = _catalog != null ? _catalog.IndexOf( info.Part ) + 1 : 0;
			HasStock = true;
		}
		else
		{
			PaintColor = new Color( 1f, 1f, 1f, 1f );
			PaintType = MWPaintType.Gloss;
			PaintPreset = 0;
		}
		Initialized = true;
	}

	protected override void OnUpdate()
	{
		if ( _model == null ) return;

		// elegir un preset de MW: solo el host copia su color y su tipo (llegan a todos por Sync)
		if ( IsHostOrOffline() && Initialized && PaintPreset != _lastPreset )
		{
			_lastPreset = PaintPreset;
			if ( _catalog != null && PaintPreset >= 1 && PaintPreset <= _catalog.Paints.Count )
			{
				var p = _catalog.Paints[PaintPreset - 1];
				if ( p.Rgb != null && p.Rgb.Length >= 3 )
				{
					PaintColor = new Color( p.Rgb[0] / 255f, p.Rgb[1] / 255f, p.Rgb[2] / 255f, 1f );
					PaintType = MWPaintCatalog.TypeOf( p );
				}
			}
		}

		if ( !Initialized ) return; // todavía no llegó el valor del host: queda la pintura de serie que puso MWCarModel
		if ( _applied && PaintType == _lastType && PaintColor.r == _lastColor.r && PaintColor.g == _lastColor.g && PaintColor.b == _lastColor.b ) return;
		// sin pintura de serie y sin editar (blanco brillante): no tocar el material del modelo
		bool untouched = !HasStock && !_everApplied && PaintType == MWPaintType.Gloss && PaintColor.r >= 1f && PaintColor.g >= 1f && PaintColor.b >= 1f;
		if ( untouched ) { _applied = true; _lastColor = PaintColor; _lastType = PaintType; return; }
		Apply();
	}

	/// <summary>Material de la carrocería: la copia local de MWCarModel o, en un auto Prefab, la del material del modelo.</summary>
	Material FindTarget()
	{
		if ( _model.PaintMaterial != null ) return _model.PaintMaterial;
		if ( !_model.IsPrefabModel || _prefabSearched ) return _prefabMat;
		_prefabSearched = true;
		var root = _model.PaintRoot;
		if ( root == null || !root.IsValid() ) return null;
		string match = ( PrefabMaterial ?? "" ).ToLower();
		foreach ( var r in root.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( r.Model == null ) continue;
			// MaterialAccessor (r.Materials) no sirve en .csx ("Count is unavailable"): los materiales del modelo y SetMaterial( mat, índice )
			var originals = new List<Material>( r.Model.Materials );
			for ( int i = 0; i < originals.Count; i++ )
			{
				var orig = originals[i];
				if ( orig == null || orig.Name == null ) continue;
				if ( match.Length > 0 && !orig.Name.ToLower().Contains( match ) ) continue;
				if ( _prefabMat == null ) _prefabMat = orig.CreateCopy( "mwpaint_prefab" );
				r.SetMaterial( _prefabMat, i );
			}
		}
		return _prefabMat;
	}

	void Apply()
	{
		_applied = true;
		_everApplied = true;
		_lastColor = PaintColor;
		_lastType = PaintType;
		var mat = FindTarget();
		Target = mat;
		if ( mat == null ) return;

		// RGB × difuso medio del material de luz del tipo (mismo cálculo que el color de serie, tuneo 02)
		var mid = new Vector3( 1f, 1f, 1f );
		if ( _catalog != null )
		{
			string lm = MWPaintCatalog.LightMaterialOf( PaintType );
			if ( _catalog.LightMaterials.ContainsKey( lm ) ) mid = _catalog.LightMaterials[lm].DiffuseMid();
		}
		var c = ColorInTexture ? new Color( 1f, 1f, 1f, 1f ) : PaintColor;
		float r = MathF.Min( 1f, c.r * mid.x );
		float g = MathF.Min( 1f, c.g * mid.y );
		float b = MathF.Min( 1f, c.b * mid.z );
		mat.Set( "g_vColorTint", new Vector4( r, g, b, 0f ) );
		mat.Set( "g_flMetalness", Metalness( PaintType ) );
		mat.Set( "g_flRoughnessScaleFactor", RoughnessFactor( Roughness( PaintType ), _roughTex ) );
	}
}
