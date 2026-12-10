using System;
using System.Collections.Generic;

/// <summary>Grupos de vinilos del menú de MW (CarCustomize.cpp ~2645: CC_VINYL_GROUP_*, vinyl_group_number 0..7) + los especiales.</summary>
public enum MWVinylGroup
{
	None,
	Flame,
	Tribal,
	Stripe,
	RaceFlag,
	NationalFlag,
	Body,
	Unique,
	Contest,
	/// <summary>Grupo 8 de DBCarParts: los que no salen en el menú (presets de la historia, autos de la lista negra).</summary>
	Special
}

/// <summary>Ranura Vinyls de un auto (tools/make_vinyls.py).</summary>
public sealed class MWVinylFile
{
	public int Size { get; set; }
	public MWVinylDefault Default { get; set; }
	public List<MWVinylEntry> Vinyls { get; set; }
}

/// <summary>Vinilo y colores del preset de la historia (null = el auto aparece sin vinilo).</summary>
public sealed class MWVinylDefault
{
	public string Name { get; set; }
	public string Preset { get; set; }
	/// <summary>RGB de las piezas VINYL_COLOUR0_0..2 del preset (null = ranura vacía).</summary>
	public List<int[]> Colors { get; set; }
}

/// <summary>Un vinilo: colores propios (o pesos de REMAP) y la imagen (PNG RGB: R = índice de color, G = máscara 0..128).</summary>
public sealed class MWVinylEntry
{
	public string Name { get; set; }
	public int Group { get; set; }
	public int Number { get; set; }
	public bool Remap { get; set; }
	public int NumColors { get; set; }
	public int Size { get; set; }
	public int[] Palette { get; set; }
	/// <summary>Tarea 15: ruta del PNG del vinilo (viaja con el paquete del addon, no como script).</summary>
	public string File { get; set; }
	/// <summary>Formato viejo (autos publicados antes de la tarea 15): el PNG en base64 dentro del JSON.</summary>
	public string Png { get; set; }
}

/// <summary>
/// Tuneo 07: vinilos de MW elegidos con la tecla C de Sandbox. Va en la RAÍZ del auto, solo si el auto trae la ranura Vinyls
/// (lo agrega tools/make_addon_data.py). Red como MWCarPaint: Sandbox pone el valor en el host (GameManager.ChangeProperty) y
/// Sync( FromHost ) lo lleva a todos; cada cliente compone su textura local.
/// Composición = PC CompositeSkin32 (0073b010) con RemapColour/GetBlendColour (0073afa0/0073ae60), decomp World/CarSkin.cpp:
/// la textura de la carrocería (DUMMY_SKIN en el juego) se llena con el color de la pintura y encima va el vinilo; con REMAP el
/// color del vinilo es la mezcla de los colores 1..3 con los pesos R, G, B del píxel; la máscara (G) &gt;= 0x80 reemplaza y
/// 0 &lt; m &lt; 0x80 mezcla con peso m/128. Como el resultado depende solo de (color del vinilo, máscara), se arma una tabla
/// colores × 129 y se aplica a cada píxel, repartido en varios cuadros (tope de instrucciones de .csx).
/// - Valor inicial: el vinilo del preset de la historia (BMW de la base: PSRTEST, preset M3GTRCAREERSTART) o ninguno; lo pone el
///   host la primera vez (<see cref="Initialized"/>).
/// APROXIMACIÓN: (1) colores del vinilo con selector libre (MW deja elegir entre las 80 piezas VINYL_L1_COLORxx); (2) sin ShowIf en
/// .csx se ven los tres colores aunque el vinilo no los use; (3) el brillo de la pintura y del vinilo (GLOSS 128 / 100, alfa de
/// DUMMY_SKIN) no se usa; (4) el menú muestra el grupo y el número (<see cref="Summary"/> tiene el nombre).
/// </summary>
[Title( "MW Car Vinyl" )]
[Category( "NFSMW" )]
[Icon( "texture" )]
public sealed class MWCarVinyl : Component
{
	/// <summary>Grupo del vinilo (None = sin vinilo).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Vinyl" ), Title( "Vinyl group" )]
	public MWVinylGroup VinylGroup { get; set; }

	/// <summary>Número del vinilo dentro del grupo (1 = el primero que tiene el auto en ese grupo).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Vinyl" ), Title( "Vinyl number" ), Range( 1, 41 ), Step( 1 )]
	public int VinylNumber { get; set; } = 1;

	/// <summary>Color 1 del vinilo (ranura VINYL_COLOUR0_0; peso R del píxel). Solo en vinilos con REMAP.</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Vinyl" ), Title( "Vinyl color 1" )]
	public Color VinylColor1 { get; set; }

	/// <summary>Color 2 del vinilo (VINYL_COLOUR0_1; peso G).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Vinyl" ), Title( "Vinyl color 2" )]
	public Color VinylColor2 { get; set; }

	/// <summary>Color 3 del vinilo (VINYL_COLOUR0_2; peso B).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Vinyl" ), Title( "Vinyl color 3" )]
	public Color VinylColor3 { get; set; }

	/// <summary>El host ya puso el valor inicial (no se muestra en el menú). Se guarda con el auto.</summary>
	[Property, Sync( SyncFlags.FromHost )]
	public bool Initialized { get; set; }

	/// <summary>Vinilo puesto, para depurar ("PSRTEST", "" = ninguno).</summary>
	public string Summary { get; private set; } = "";

	/// <summary>Cuántos vinilos tiene el auto en cada grupo (índice = (int)MWVinylGroup).</summary>
	public int[] GroupCounts { get; private set; }

	/// <summary>Textura compuesta (null mientras no hay vinilo puesto).</summary>
	public Texture Output { get; private set; }

	/// <summary>Filas por cuadro al aplicar la tabla (~20 instrucciones por píxel: 128 filas de 512 ≈ 1,3 M).</summary>
	const int RowsPerFrame = 128;

	MWCarModel _model;
	MWCarPaint _paint;
	MWVinylFile _file;
	bool _loaded;

	// vinilo decodificado
	MWVinylEntry _entry;
	Color32[] _pixels;
	int _size;

	// trabajo en curso
	string _wantKey = "";
	string _doneKey = "";
	bool _working;
	int _row;
	Color[] _lut;
	Color[] _out;
	Bitmap _bmp;
	bool _shown;

	static bool IsHostOrOffline() => !Networking.IsActive || Networking.IsHost;

	protected override void OnStart()
	{
		_model = Components.Get<MWCarModel>( FindMode.EverythingInSelf );
		_paint = Components.Get<MWCarPaint>( FindMode.EverythingInSelf );
		Load();
		if ( IsHostOrOffline() && !Initialized ) InitDefault();
	}

	void Load()
	{
		_loaded = true;
		var def = MWCarDefinition.Find( this );
		string json = def != null ? def.SlotQuiet( "Vinyls" ) : null;
		if ( json == null ) return;
		_file = Json.Deserialize<MWVinylFile>( json );
		GroupCounts = new int[10];
		if ( _file == null || _file.Vinyls == null ) { _file = null; return; }
		foreach ( var v in _file.Vinyls )
		{
			int g = v.Group + 1;
			if ( g >= 1 && g < GroupCounts.Length ) GroupCounts[g]++;
		}
	}

	/// <summary>Colores de las ranuras vacías: CompositeSkin pone 0xFF &lt;&lt; (j·8) (rojo, verde, azul).</summary>
	static Color Fallback( int j )
	{
		if ( j == 0 ) return new Color( 1f, 0f, 0f, 1f );
		if ( j == 1 ) return new Color( 0f, 1f, 0f, 1f );
		return new Color( 0f, 0f, 1f, 1f );
	}

	void InitDefault()
	{
		VinylColor1 = Fallback( 0 );
		VinylColor2 = Fallback( 1 );
		VinylColor3 = Fallback( 2 );
		VinylGroup = MWVinylGroup.None;
		VinylNumber = 1;
		var d = _file != null ? _file.Default : null;
		var e = d != null ? Find( d.Name ) : null;
		if ( e != null )
		{
			VinylGroup = (MWVinylGroup)( e.Group + 1 );
			VinylNumber = e.Number;
			for ( int j = 0; j < 3; j++ )
			{
				int[] c = d.Colors != null && j < d.Colors.Count ? d.Colors[j] : null;
				if ( c == null || c.Length < 3 ) continue;
				var col = new Color( c[0] / 255f, c[1] / 255f, c[2] / 255f, 1f );
				if ( j == 0 ) VinylColor1 = col;
				else if ( j == 1 ) VinylColor2 = col;
				else VinylColor3 = col;
			}
		}
		Initialized = true;
	}

	MWVinylEntry Find( string name )
	{
		if ( _file == null || name == null ) return null;
		foreach ( var v in _file.Vinyls ) if ( v.Name == name ) return v;
		return null;
	}

	MWVinylEntry Selected()
	{
		if ( _file == null || VinylGroup == MWVinylGroup.None ) return null;
		int g = (int)VinylGroup - 1;
		foreach ( var v in _file.Vinyls ) if ( v.Group == g && v.Number == VinylNumber ) return v;
		return null;
	}

	/// <summary>Host: deja el grupo y el número dentro de lo que tiene el auto.</summary>
	void Clamp()
	{
		if ( _file == null || GroupCounts == null ) return;
		int g = (int)VinylGroup;
		if ( g < 0 || g >= GroupCounts.Length ) { VinylGroup = MWVinylGroup.None; return; }
		if ( g == 0 ) return;
		int n = GroupCounts[g];
		if ( n == 0 ) { VinylGroup = MWVinylGroup.None; return; }
		if ( VinylNumber < 1 ) VinylNumber = 1;
		if ( VinylNumber > n ) VinylNumber = n;
	}

	static int Byte( float v )
	{
		int b = (int)MathF.Round( v * 255f );
		if ( b < 0 ) return 0;
		if ( b > 255 ) return 255;
		return b;
	}

	Color BaseColor()
	{
		if ( _paint != null ) return _paint.PaintColor;
		return new Color( 1f, 1f, 1f, 1f );
	}

	string Key( MWVinylEntry e )
	{
		if ( e == null ) return "";
		var b = BaseColor();
		return e.Name + "|" + Byte( b.r ) + "," + Byte( b.g ) + "," + Byte( b.b ) + "|" + ColorKey( VinylColor1 ) + "|" + ColorKey( VinylColor2 ) + "|" + ColorKey( VinylColor3 );
	}

	static string ColorKey( Color c ) => Byte( c.r ) + "," + Byte( c.g ) + "," + Byte( c.b );

	protected override void OnUpdate()
	{
		if ( !_loaded || _model == null ) return;
		if ( IsHostOrOffline() && Initialized ) Clamp();
		if ( !Initialized ) return;

		var e = Selected();
		string key = Key( e );
		if ( key != _wantKey )
		{
			_wantKey = key;
			if ( e == null ) { Hide(); _doneKey = ""; _working = false; Summary = ""; return; }
			Begin( e );
		}
		if ( _working ) Step();
	}

	/// <summary>Quita el vinilo: la carrocería vuelve al color plano de MWCarPaint.</summary>
	void Hide()
	{
		if ( !_shown ) return;
		_shown = false;
		var mat = _model.PaintMaterial;
		if ( mat != null ) mat.Set( "g_tColor", Texture.White );
		if ( _paint != null ) _paint.SetColorInTexture( false );
	}

	void Begin( MWVinylEntry e )
	{
		if ( _entry != e )
		{
			_entry = e;
			_pixels = null;
			if ( !string.IsNullOrEmpty( e.File ) )
			{
				// tarea 15: PNG suelto; Texture.Load lo decodifica sin premultiplicar y GetPixels da los bytes tal cual (probado)
				var tex = Texture.Load( e.File );
				if ( tex == null || tex.Width <= 1 ) { Log.Warning( $"[{MWBaseInfo.Name}] vinilo {e.Name}: no se pudo leer {e.File}" ); _working = false; return; }
				_size = tex.Width;
				_pixels = tex.GetPixels( 0 );
			}
			else
			{
				if ( _b64 == null ) _b64 = new MWBase64();
				var bytes = _b64.Decode( e.Png );
				var bmp = Bitmap.CreateFromBytes( bytes );
				if ( bmp == null ) { Log.Warning( $"[{MWBaseInfo.Name}] vinilo {e.Name}: no se pudo leer la imagen" ); _working = false; return; }
				_size = bmp.Width;
				_pixels = bmp.GetPixels32();
			}
		}
		if ( _pixels == null || _pixels.Length < _size * _size ) { _working = false; return; }
		BuildLut( e );
		if ( _out == null || _out.Length != _size * _size ) _out = new Color[_size * _size];
		_row = 0;
		_working = true;
		Summary = e.Name;
	}

	MWBase64 _b64;

	/// <summary>
	/// Tabla colores × 129: lut[k·129 + m] = resultado de CompositeSkin32 para un píxel del color k del vinilo con máscara m
	/// (m = 0: la pintura; 128: el vinilo reemplaza). Enteros truncados como GetBlendColour.
	/// </summary>
	void BuildLut( MWVinylEntry e )
	{
		var b = BaseColor();
		int br = Byte( b.r ), bg = Byte( b.g ), bb = Byte( b.b );
		int n = e.Palette != null ? e.Palette.Length / 3 : 0;
		if ( n < 1 ) n = 1;
		_lut = new Color[n * 129];
		int[] cr = new int[] { Byte( VinylColor1.r ), Byte( VinylColor2.r ), Byte( VinylColor3.r ) };
		int[] cg = new int[] { Byte( VinylColor1.g ), Byte( VinylColor2.g ), Byte( VinylColor3.g ) };
		int[] cb = new int[] { Byte( VinylColor1.b ), Byte( VinylColor2.b ), Byte( VinylColor3.b ) };
		var baseCol = new Color( br / 255f, bg / 255f, bb / 255f, 1f );
		for ( int k = 0; k < n; k++ )
		{
			int sr = 0, sg = 0, sb = 0;
			if ( e.Palette != null && k * 3 + 2 < e.Palette.Length )
			{
				sr = e.Palette[k * 3];
				sg = e.Palette[k * 3 + 1];
				sb = e.Palette[k * 3 + 2];
			}
			if ( e.Remap )
			{
				// RemapColour: pesos = R, G, B del píxel / 255 sobre los colores 1..3 (GetBlendColour, 3 colores)
				float w0 = sr * 0.003921569f, w1 = sg * 0.003921569f, w2 = sb * 0.003921569f;
				int r = 0, g = 0, bl = 0;
				if ( w0 > 1f / 255f ) { r += (int)( w0 * cr[0] ); g += (int)( w0 * cg[0] ); bl += (int)( w0 * cb[0] ); }
				if ( w1 > 1f / 255f ) { r += (int)( w1 * cr[1] ); g += (int)( w1 * cg[1] ); bl += (int)( w1 * cb[1] ); }
				if ( w2 > 1f / 255f ) { r += (int)( w2 * cr[2] ); g += (int)( w2 * cg[2] ); bl += (int)( w2 * cb[2] ); }
				sr = r > 255 ? 255 : r;
				sg = g > 255 ? 255 : g;
				sb = bl > 255 ? 255 : bl;
			}
			int o = k * 129;
			_lut[o] = baseCol;
			for ( int m = 1; m < 128; m++ )
			{
				// GetBlendColour( {src, dest}, {m/128, 1 − m/128}, 2 )
				float w = m * 0.0078125f;
				float wd = 1f - w;
				int r = 0, g = 0, bl = 0;
				if ( w > 1f / 255f ) { r += (int)( w * sr ); g += (int)( w * sg ); bl += (int)( w * sb ); }
				if ( wd > 1f / 255f ) { r += (int)( wd * br ); g += (int)( wd * bg ); bl += (int)( wd * bb ); }
				if ( r > 255 ) r = 255;
				if ( g > 255 ) g = 255;
				if ( bl > 255 ) bl = 255;
				_lut[o + m] = new Color( r / 255f, g / 255f, bl / 255f, 1f );
			}
			_lut[o + 128] = new Color( sr / 255f, sg / 255f, sb / 255f, 1f );
		}
	}

	void Step()
	{
		int w = _size;
		int end = _row + RowsPerFrame;
		if ( end > w ) end = w;
		int n = _lut.Length / 129;
		var px = _pixels;
		var lut = _lut;
		var outc = _out;
		for ( int i = _row * w; i < end * w; i++ )
		{
			var p = px[i];
			int k = p.r;
			if ( k >= n ) k = 0;
			int m = p.g;
			if ( m > 128 ) m = 128;
			outc[i] = lut[k * 129 + m];
		}
		_row = end;
		if ( _row < w ) return;

		_working = false;
		if ( _bmp == null || _bmp.Width != w ) _bmp = new Bitmap( w, w, false );
		_bmp.SetPixels( outc );
		if ( Output == null || Output.Width != w ) Output = Texture.Create( w, w, ImageFormat.RGBA8888 ).WithDynamicUsage().WithMips().Finish();
		Output.Update( _bmp );
		_doneKey = _wantKey;
		var mat = _model.PaintMaterial;
		if ( mat == null ) return;
		mat.Set( "g_tColor", Output );
		_shown = true;
		if ( _paint != null ) _paint.SetColorInTexture( true );
	}
}
