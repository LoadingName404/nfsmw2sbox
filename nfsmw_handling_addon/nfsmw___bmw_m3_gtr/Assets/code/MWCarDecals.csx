using System;
using System.Collections.Generic;

/// <summary>Catálogo común de calcomanías (dato común "decals", tools/make_decals.py --common).</summary>
public sealed class MWDecalCatalog
{
	public List<MWDecalEntry> Decals { get; set; }
	/// <summary>Dígitos 0..9 del hueco izquierdo del número de carrera (NUMBER_LEFT_x), PNG base64.</summary>
	public List<string> NumberLeft { get; set; }
	/// <summary>Dígitos 0..9 del hueco derecho (NUMBER_RIGHT_x).</summary>
	public List<string> NumberRight { get; set; }
}

public sealed class MWDecalEntry
{
	/// <summary>Nombre de la pieza de MW (con " (white)" para la versión blanca).</summary>
	public string Name { get; set; }
	/// <summary>Nombre de la textura sin la forma.</summary>
	public string Tex { get; set; }
	/// <summary>Textura &lt;NAME&gt;_RECT (puertas y paneles traseros), PNG RGBA en base64.</summary>
	public string Rect { get; set; }
	/// <summary>Textura &lt;NAME&gt;_WIDE (ventanas).</summary>
	public string Wide { get; set; }
}

/// <summary>Modelos de calcomanía de un auto (ranura Decals, data/decals/decals_&lt;auto&gt;.json, tools/make_car_model.py).</summary>
public sealed class MWDecalCarData
{
	public List<MWDecalLocation> Locations { get; set; }
}

public sealed class MWDecalLocation
{
	/// <summary>FrontWindow, RearWindow, LeftDoor, RightDoor, LeftQuarter, RightQuarter.</summary>
	public string Name { get; set; }
	/// <summary>Ranura del juego (70..75).</summary>
	public int Slot { get; set; }
	/// <summary>RECT o WIDE: qué versión de la textura usa.</summary>
	public string Shape { get; set; }
	public List<MWDecalModel> Models { get; set; }
}

public sealed class MWDecalModel
{
	/// <summary>Kit de carrocería ("KIT00".."KIT06"); "" = el mismo con todos los kits.</summary>
	public string Kit { get; set; }
	/// <summary>Malla del MwMesh.</summary>
	public string Mesh { get; set; }
}

/// <summary>
/// Tuneo 07: calcomanías de MW editables con la tecla C de Sandbox (va en la RAÍZ del auto, como MWCarPaint).
/// Como CarRenderInfo::UpdateDecalTextures (decomp World/CarRender.cpp ~2029): cada ubicación (ventanas, puertas, paneles
/// traseros; ranuras 70..75) es un modelo de calcomanía del auto que cambia con el kit de carrocería, con hasta 8 huecos
/// (texturas DUMMY_DECAL1..6, DUMMY_NUMBER_LEFT/RIGHT). Cada hueco toma la textura &lt;NAME&gt;_&lt;SHAPE&gt; de la calcomanía
/// elegida; vacío = DEFAULTALPHA (no se ve: el material dummy_* que trae el modelo). Las puertas llevan además el número
/// de carrera en los huecos 7 y 8.
/// Cada valor es el número de la calcomanía en el catálogo común (1..204, 0 = ninguna). Lo elige quien maneja; el host lo
/// pone (GameManager.ChangeProperty) y llega a todos por Sync; cada cliente arma lo visual local.
/// APROXIMACIÓN: en MW se elige la calcomanía por nombre en el menú de tuneo; aquí, el número (<see cref="Summary"/> dice
/// qué hay puesto). El número de carrera es uno para las dos puertas (en MW cada puerta tiene sus dos ranuras de dígito);
/// de 0 a 9 solo se pone el dígito derecho. El juego no pone calcomanías si el auto no tiene capó (ranura HOOD): eso lo decide
/// la herramienta (sin capó no hay ranura Decals).
/// </summary>
[Title( "MW Car Decals" )]
[Category( "NFSMW" )]
[Icon( "local_offer" )]
public sealed class MWCarDecals : Component
{
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: windows" ), Title( "Windshield" ), Range( 0, 204 )]
	public int FrontWindow { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: windows" ), Title( "Rear window" ), Range( 0, 204 )]
	public int RearWindow { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: left door" ), Title( "Left door 1" ), Range( 0, 204 )]
	public int LeftDoor1 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: left door" ), Title( "Left door 2" ), Range( 0, 204 )]
	public int LeftDoor2 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: left door" ), Title( "Left door 3" ), Range( 0, 204 )]
	public int LeftDoor3 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: left door" ), Title( "Left door 4" ), Range( 0, 204 )]
	public int LeftDoor4 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: left door" ), Title( "Left door 5" ), Range( 0, 204 )]
	public int LeftDoor5 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: left door" ), Title( "Left door 6" ), Range( 0, 204 )]
	public int LeftDoor6 { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: right door" ), Title( "Right door 1" ), Range( 0, 204 )]
	public int RightDoor1 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: right door" ), Title( "Right door 2" ), Range( 0, 204 )]
	public int RightDoor2 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: right door" ), Title( "Right door 3" ), Range( 0, 204 )]
	public int RightDoor3 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: right door" ), Title( "Right door 4" ), Range( 0, 204 )]
	public int RightDoor4 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: right door" ), Title( "Right door 5" ), Range( 0, 204 )]
	public int RightDoor5 { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: right door" ), Title( "Right door 6" ), Range( 0, 204 )]
	public int RightDoor6 { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: rear" ), Title( "Left quarter" ), Range( 0, 204 )]
	public int LeftQuarter { get; set; }
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: rear" ), Title( "Right quarter" ), Range( 0, 204 )]
	public int RightQuarter { get; set; }

	/// <summary>Número de carrera de las puertas (-1 = ninguno, 0..99).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Decals: number" ), Title( "Race number (-1 = none)" ), Range( -1, 99 )]
	public int RaceNumber { get; set; } = -1;

	/// <summary>Qué hay puesto ("LeftDoor1=SPARCO ..."), para depurar.</summary>
	public string Summary { get; private set; } = "";
	/// <summary>Cuántas calcomanías hay en el catálogo (0 si todavía no se cargó).</summary>
	public int DecalCount { get; private set; }
	/// <summary>Huecos con textura puesta en el último armado.</summary>
	public int SpotsShown { get; private set; }

	/// <summary>Texturas que se arman por cuadro como mucho (cada una decodifica un PNG).</summary>
	const int TexturesPerFrame = 4;

	MWCarModel _model;
	MWDecalCarData _car;
	MWDecalCatalog _catalog;
	bool _catalogTried;
	MWBase64 _b64;
	Dictionary<string, Texture> _textures;
	Dictionary<string, Material> _materials; // copia del material dummy por (ubicación, hueco, textura)
	List<string> _failed; // texturas que no se pudieron armar: el hueco queda vacío
	int _budget;

	GameObject _pivot;
	string _builtKit;
	int _builtMarkers = -1;
	string _builtKey = "";
	List<Sandbox.GameObject> _objects; // un objeto local por ubicación (en OnAwake: el inicializador choca con la propiedad GameObject)
	// un ModelRenderer por hueco (un grupo del modelo de calcomanía): ver MWCarModel.PartGroupCount
	List<ModelRenderer> _spots;
	List<MWDecalLocation> _spotLocs;
	List<int> _spotIndex;

	static bool IsHostOrOffline() => !Networking.IsActive || Networking.IsHost;

	protected override void OnAwake()
	{
		_objects = new List<Sandbox.GameObject>();
		_spots = new List<ModelRenderer>();
		_spotLocs = new List<MWDecalLocation>();
		_spotIndex = new List<int>();
		_textures = new Dictionary<string, Texture>();
		_materials = new Dictionary<string, Material>();
		_failed = new List<string>();
	}

	protected override void OnStart()
	{
		_model = Components.Get<MWCarModel>( FindMode.EverythingInSelf );
		var def = MWCarDefinition.Find( this );
		string json = def != null ? def.SlotQuiet( "Decals" ) : null;
		if ( json != null )
		{
			try { _car = Json.Deserialize<MWDecalCarData>( json ); }
			catch ( Exception e ) { Log.Error( $"MWCarDecals: no se pudo leer la ranura Decals: {e.Message}" ); }
		}
		if ( _car != null && ( _car.Locations == null || _car.Locations.Count == 0 ) ) _car = null;
	}

	protected override void OnDestroy()
	{
		ClearObjects();
	}

	/// <summary>Valor de cada hueco de una ubicación (índice del catálogo 1..N, 0 = nada); los huecos 7 y 8 son los dígitos.</summary>
	int[] Values( string location )
	{
		if ( location == "FrontWindow" ) return new int[] { FrontWindow };
		if ( location == "RearWindow" ) return new int[] { RearWindow };
		if ( location == "LeftQuarter" ) return new int[] { LeftQuarter };
		if ( location == "RightQuarter" ) return new int[] { RightQuarter };
		if ( location == "LeftDoor" ) return new int[] { LeftDoor1, LeftDoor2, LeftDoor3, LeftDoor4, LeftDoor5, LeftDoor6 };
		if ( location == "RightDoor" ) return new int[] { RightDoor1, RightDoor2, RightDoor3, RightDoor4, RightDoor5, RightDoor6 };
		return new int[0];
	}

	string Key()
	{
		return $"{FrontWindow},{RearWindow},{LeftDoor1},{LeftDoor2},{LeftDoor3},{LeftDoor4},{LeftDoor5},{LeftDoor6},"
			+ $"{RightDoor1},{RightDoor2},{RightDoor3},{RightDoor4},{RightDoor5},{RightDoor6},{LeftQuarter},{RightQuarter},{RaceNumber}";
	}

	bool AnySet()
	{
		if ( RaceNumber >= 0 ) return true;
		return FrontWindow != 0 || RearWindow != 0 || LeftQuarter != 0 || RightQuarter != 0
			|| LeftDoor1 != 0 || LeftDoor2 != 0 || LeftDoor3 != 0 || LeftDoor4 != 0 || LeftDoor5 != 0 || LeftDoor6 != 0
			|| RightDoor1 != 0 || RightDoor2 != 0 || RightDoor3 != 0 || RightDoor4 != 0 || RightDoor5 != 0 || RightDoor6 != 0;
	}

	int Clamp( int v ) { return v < 0 ? 0 : ( v > 204 ? 204 : v ); }

	/// <summary>Host: deja los valores dentro de rango (los demás clientes los reciben por Sync).</summary>
	void ClampValues()
	{
		FrontWindow = Clamp( FrontWindow ); RearWindow = Clamp( RearWindow );
		LeftQuarter = Clamp( LeftQuarter ); RightQuarter = Clamp( RightQuarter );
		LeftDoor1 = Clamp( LeftDoor1 ); LeftDoor2 = Clamp( LeftDoor2 ); LeftDoor3 = Clamp( LeftDoor3 );
		LeftDoor4 = Clamp( LeftDoor4 ); LeftDoor5 = Clamp( LeftDoor5 ); LeftDoor6 = Clamp( LeftDoor6 );
		RightDoor1 = Clamp( RightDoor1 ); RightDoor2 = Clamp( RightDoor2 ); RightDoor3 = Clamp( RightDoor3 );
		RightDoor4 = Clamp( RightDoor4 ); RightDoor5 = Clamp( RightDoor5 ); RightDoor6 = Clamp( RightDoor6 );
		if ( RaceNumber < -1 ) RaceNumber = -1;
		if ( RaceNumber > 99 ) RaceNumber = 99;
	}

	protected override void OnUpdate()
	{
		if ( _car == null || _model == null || _model.IsPrefabModel ) return;
		if ( IsHostOrOffline() ) ClampValues();
		var pivot = _model.BodyPivot;
		if ( pivot == null || !pivot.IsValid() ) return;

		string kit = CurrentKit();
		bool rebuild = pivot != _pivot || kit != _builtKit || _model.MarkersVersion != _builtMarkers;
		string key = Key();
		if ( !rebuild && key == _builtKey ) return;
		if ( _objects.Count == 0 && !rebuild && !AnySet() ) { _builtKey = key; return; }

		if ( rebuild )
		{
			ClearObjects();
			_pivot = pivot;
			_builtKit = kit;
			_builtMarkers = _model.MarkersVersion;
			_builtKey = "";
			if ( !AnySet() ) { _builtKey = key; Summary = ""; SpotsShown = 0; return; } // sin nada puesto no hace falta el modelo
			BuildObjects( pivot, kit );
		}
		else if ( _objects.Count == 0 ) BuildObjects( pivot, kit );

		_budget = TexturesPerFrame;
		if ( ApplyTextures() ) _builtKey = key; // si se acabó el presupuesto de texturas, sigue el cuadro que viene
	}

	/// <summary>Kit de carrocería puesto: la malla "kitNN_..." de la pieza de la ranura Body (MWCarParts); sin ella, KIT00.</summary>
	string CurrentKit()
	{
		var parts = _model.Parts;
		var choice = _model.PartChoice();
		if ( parts == null || choice == null || parts.Slots == null ) return "KIT00";
		for ( int i = 0; i < parts.Slots.Count && i < choice.Length; i++ )
		{
			var s = parts.Slots[i];
			if ( s.Name != "Body" || s.Parts == null || choice[i] < 0 || choice[i] >= s.Parts.Count ) continue;
			var opt = s.Parts[choice[i]];
			if ( opt.Meshes == null ) continue;
			foreach ( var m in opt.Meshes )
				if ( m != null && m.Length >= 5 && m.StartsWith( "kit" ) ) return m.Substring( 0, 5 ).ToUpper();
		}
		return "KIT00";
	}

	void ClearObjects()
	{
		if ( _objects == null ) return;
		foreach ( var go in _objects )
			if ( go != null && go.IsValid() ) { go.Enabled = false; go.Destroy(); }
		_objects.Clear();
		_spots.Clear();
		_spotLocs.Clear();
		_spotIndex.Clear();
	}

	/// <summary>
	/// Un objeto local por ubicación bajo BodyPivot con el modelo de calcomanía del kit puesto (o el común a todos), y dentro un
	/// objeto por hueco (grupo del modelo). APROXIMACIÓN: un ModelRenderer por hueco en vez de un modelo con 8 materiales:
	/// ModelRenderer.SetMaterial( mat, índice ) no usa el índice en s&amp;box (solo pone MaterialOverride).
	/// </summary>
	void BuildObjects( GameObject pivot, string kit )
	{
		foreach ( var loc in _car.Locations )
		{
			if ( loc.Models == null ) continue;
			MWDecalModel pick = null;
			foreach ( var m in loc.Models ) if ( m.Kit == kit ) pick = m;
			if ( pick == null ) foreach ( var m in loc.Models ) if ( string.IsNullOrEmpty( m.Kit ) ) pick = m;
			if ( pick == null ) continue; // el kit no tiene esa ubicación (en MW tampoco hay pieza de calcomanía)
			int groups = _model.PartGroupCount( pick.Mesh );
			if ( groups == 0 ) { Log.Warning( $"MWCarDecals: la malla '{pick.Mesh}' no está en MwMesh." ); continue; }
			var go = new Sandbox.GameObject( pivot, true, "Decal_" + loc.Name );
			MakeLocal( go );
			_objects.Add( go );
			for ( int g = 0; g < groups; g++ )
			{
				int spot = SpotOf( _model.PartGroupMaterial( pick.Mesh, g ) );
				if ( spot < 0 ) continue;
				var sgo = new Sandbox.GameObject( go, true, "Spot" + ( spot + 1 ) );
				MakeLocal( sgo );
				var mr = sgo.Components.Create<ModelRenderer>();
				mr.Model = _model.PartGroupModel( pick.Mesh, g );
				mr.RenderType = ModelRenderer.ShadowRenderType.Off; // una calcomanía no hace sombra
				_spots.Add( mr );
				_spotLocs.Add( loc );
				_spotIndex.Add( spot );
			}
		}
	}

	static void MakeLocal( GameObject go )
	{
		go.Flags |= GameObjectFlags.NotSaved;
		go.Flags |= GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
	}

	/// <summary>Hueco que dibuja un material (ruta del .vmat dummy_*): 0..5 calcomanías, 6/7 dígitos izquierdo/derecho; -1 si ninguno.</summary>
	static int SpotOf( string material )
	{
		if ( material == null ) return -1;
		string n = material.ToLower();
		if ( n.Contains( "dummy_number_left" ) ) return 6;
		if ( n.Contains( "dummy_number_right" ) ) return 7;
		int i = n.IndexOf( "dummy_decal" );
		if ( i < 0 || i + 11 >= n.Length ) return -1;
		int d = n[i + 11] - '1';
		return d >= 0 && d < 6 ? d : -1;
	}

	/// <summary>Pone la textura de cada hueco. false si faltó presupuesto de texturas (se termina en otro cuadro).</summary>
	bool ApplyTextures()
	{
		if ( _catalog == null && !_catalogTried && AnySet() ) LoadCatalog();
		var summary = new List<string>();
		int shown = 0;
		bool complete = true;
		for ( int k = 0; k < _spots.Count; k++ )
		{
			var mr = _spots[k];
			var loc = _spotLocs[k];
			int spot = _spotIndex[k];
			if ( mr == null || !mr.IsValid() || mr.Model == null ) continue;
			var vals = Values( loc.Name );
			bool door = loc.Name == "LeftDoor" || loc.Name == "RightDoor";
			string texKey = null;
			string label = null;
			if ( spot < 6 )
			{
				int v = spot < vals.Length ? vals[spot] : 0;
				if ( v >= 1 && _catalog != null && v <= _catalog.Decals.Count )
				{
					texKey = ( loc.Shape == "WIDE" ? "W" : "R" ) + v;
					label = $"{loc.Name}{( vals.Length > 1 ? ( spot + 1 ).ToString() : "" )}={_catalog.Decals[v - 1].Name}";
				}
			}
			else if ( door && RaceNumber >= 0 && _catalog != null )
			{
				// dígito izquierdo = decenas (solo de 10 en adelante), derecho = unidades
				if ( spot == 6 && RaceNumber >= 10 ) texKey = "NL" + ( RaceNumber / 10 );
				if ( spot == 7 ) texKey = "NR" + ( RaceNumber % 10 );
			}
			if ( texKey == null ) { mr.MaterialOverride = null; continue; } // vacío: el material dummy del modelo (DEFAULTALPHA)
			string matKey = loc.Shape + "|" + spot + "|" + texKey;
			if ( !_materials.ContainsKey( matKey ) )
			{
				var tex = GetTexture( texKey );
				if ( tex == null )
				{
					if ( _failed.Contains( texKey ) ) mr.MaterialOverride = null;
					else complete = false;
					continue;
				}
				var orig = new List<Material>( mr.Model.Materials );
				if ( orig.Count == 0 || orig[0] == null ) continue;
				var copy = orig[0].CreateCopy( "mwdecal_" + texKey );
				copy.Set( "g_tColor", tex );
				_materials[matKey] = copy;
			}
			mr.MaterialOverride = _materials[matKey];
			shown++;
			if ( label != null ) summary.Add( label );
		}
		if ( RaceNumber >= 0 ) summary.Add( "Number=" + RaceNumber );
		Summary = string.Join( " ", summary );
		SpotsShown = shown;
		return complete;
	}

	void LoadCatalog()
	{
		_catalogTried = true;
		string json = MWData.Common( "decals" );
		if ( json == null ) { Log.Warning( "MWCarDecals: falta el dato común 'decals' (tools/make_decals.py --common)." ); return; }
		try { _catalog = Json.Deserialize<MWDecalCatalog>( json ); }
		catch ( Exception e ) { Log.Error( $"MWCarDecals: no se pudo leer el dato común 'decals': {e.Message}" ); }
		if ( _catalog != null && ( _catalog.Decals == null || _catalog.NumberLeft == null || _catalog.NumberRight == null ) ) _catalog = null;
		DecalCount = _catalog != null ? _catalog.Decals.Count : 0;
	}

	/// <summary>
	/// Textura de una calcomanía ("R12", "W12") o de un dígito ("NL3", "NR3"), armada la primera vez; null si se acabó el
	/// presupuesto del cuadro o si no se pudo armar (queda en _failed).
	/// </summary>
	Texture GetTexture( string key )
	{
		if ( _textures.ContainsKey( key ) ) return _textures[key];
		if ( _failed.Contains( key ) || _budget <= 0 ) return null;
		_budget--;
		string png = null;
		char kind = key[0];
		if ( kind == 'N' )
		{
			int d = key[2] - '0';
			var list = key[1] == 'L' ? _catalog.NumberLeft : _catalog.NumberRight;
			if ( d >= 0 && d < list.Count ) png = list[d];
		}
		else
		{
			int v = int.Parse( key.Substring( 1 ) );
			var e = _catalog.Decals[v - 1];
			png = kind == 'W' ? e.Wide : e.Rect;
		}
		Texture tex = null;
		if ( png != null )
		{
			if ( _b64 == null ) _b64 = new MWBase64();
			var bmp = Bitmap.CreateFromBytes( _b64.Decode( png ) );
			if ( bmp != null )
			{
				tex = Texture.Create( bmp.Width, bmp.Height, ImageFormat.RGBA8888 ).WithDynamicUsage().WithMips().Finish();
				tex.Update( bmp );
			}
		}
		if ( tex == null ) { _failed.Add( key ); Log.Warning( $"MWCarDecals: no se pudo armar la textura {key}." ); return null; }
		_textures[key] = tex;
		return tex;
	}
}
