using System;
using System.Collections.Generic;

/// <summary>
/// Tuneo 05: piezas visuales elegidas con la tecla C de Sandbox (formato en BITACORA "Tuneo 05: piezas visuales").
/// Va en la RAÍZ del auto (el menú de C solo lista los componentes de la raíz de red y las propiedades [ClientEditable]),
/// y solo en los autos que traen la ranura Parts (lo agrega tools/make_addon_data.py): un auto sin piezas no muestra nada.
/// - Una propiedad int por ranura con nombre fijo (<see cref="Body"/>, <see cref="Spoiler"/>, <see cref="Hood"/>,
///   <see cref="Roof"/>, <see cref="Wheels"/>): índice de la pieza en la lista de esa ranura del auto (Slots[].Parts).
///   La ranura del dato elige la propiedad por su Name. Un enum no sirve (las piezas son de cada auto).
/// - Red como MWCarPaint/MWCarTuning: Sandbox pone el valor en el host (GameManager.ChangeProperty); Sync( FromHost ) lo
///   lleva a todos y a quien entra después. Cada cliente arma su carrocería local (MWCarModel.ApplyParts) al ver que cambió.
/// - El valor inicial es la pieza de serie de cada ranura (Stock); lo pone el host la primera vez (<see cref="Initialized"/>).
/// APROXIMACIÓN: ShowIf no existe en .csx: se muestran las cinco propiedades aunque el auto no tenga esa ranura, y el
/// host deja cada una entre 0 y la última pieza de la ranura (0 si no la tiene). El menú muestra el número, no el nombre
/// de la pieza (<see cref="Summary"/> lo tiene para depurar).
/// </summary>
[Title( "MW Car Parts" )]
[Category( "NFSMW" )]
[Icon( "build" )]
public sealed class MWCarParts : Component
{
	/// <summary>Kit de carrocería (MW: ranura BODY 23, KITxx).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Parts" ), Title( "Body kit" ), Range( 0, 9 ), Step( 1 )]
	public int Body { get; set; }

	/// <summary>Alerón (MW: ranura SPOILER 44; propio del auto o universal en el marcador SPOILER/SPOILER2).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Parts" ), Title( "Spoiler" ), Range( 0, 130 ), Step( 1 )]
	public int Spoiler { get; set; }

	/// <summary>Capó (MW: ranura HOOD 63, KIT00_HOOD o STYLExx_HOOD).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Parts" ), Title( "Hood" ), Range( 0, 20 ), Step( 1 )]
	public int Hood { get; set; }

	/// <summary>Toma de techo (MW: ranura ROOF 62, en el marcador ROOF_SCOOP).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Parts" ), Title( "Roof scoop" ), Range( 0, 70 ), Step( 1 )]
	public int Roof { get; set; }

	/// <summary>Llantas (MW: ranuras FRONT/REAR_WHEEL 66/67, escaladas al radio de la rueda del auto).</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Parts" ), Title( "Rims" ), Range( 0, 170 ), Step( 1 )]
	public int Wheels { get; set; }

	/// <summary>El host ya puso las piezas de serie (no se muestra en el menú). Se guarda con el auto.</summary>
	[Property, Sync( SyncFlags.FromHost )]
	public bool Initialized { get; set; }

	/// <summary>Nombres de las propiedades, en el orden en que se leen (los Name válidos de una ranura del dato).</summary>
	public static string[] SlotNames() => new string[] { "Body", "Spoiler", "Hood", "Roof", "Wheels" };

	/// <summary>Piezas puestas, para depurar: "Body=KIT02 Hood=STYLE05 ...".</summary>
	public string Summary { get; private set; } = "";

	/// <summary>
	/// Hay una pieza que no es la de serie en una ranura marcada Aero (alerón o kit, CustomTuningScreen::IsTuningAvailable
	/// AERODYNAMICS, PC 00593f20). La copia a MWCarTuning.HasAeroParts en cada cliente.
	/// </summary>
	public bool HasAeroParts { get; private set; }

	MWCarModel _model;
	MWCarTuning _tuning;
	int[] _applied;
	bool _warned;

	static bool IsHostOrOffline() => !Networking.IsActive || Networking.IsHost;

	protected override void OnStart()
	{
		_model = Components.Get<MWCarModel>( FindMode.EverythingInSelf );
		_tuning = Components.Get<MWCarTuning>( FindMode.EverythingInSelf );
	}

	/// <summary>Valor de la propiedad de esa ranura (-1 si el nombre no es de una propiedad).</summary>
	public int Get( string name )
	{
		if ( name == "Body" ) return Body;
		if ( name == "Spoiler" ) return Spoiler;
		if ( name == "Hood" ) return Hood;
		if ( name == "Roof" ) return Roof;
		if ( name == "Wheels" ) return Wheels;
		return -1;
	}

	/// <summary>Pone la propiedad de esa ranura (solo si cambia: cada escritura de una [Sync] viaja por la red).</summary>
	public void Set( string name, int v )
	{
		if ( Get( name ) == v ) return;
		if ( name == "Body" ) Body = v;
		else if ( name == "Spoiler" ) Spoiler = v;
		else if ( name == "Hood" ) Hood = v;
		else if ( name == "Roof" ) Roof = v;
		else if ( name == "Wheels" ) Wheels = v;
	}

	protected override void OnUpdate()
	{
		if ( _model == null || !_model.IsValid() ) return;
		var data = _model.Parts;
		if ( data == null || data.Slots == null ) return;

		if ( IsHostOrOffline() )
		{
			if ( !Initialized ) InitFromStock( data );
			Clamp( data );
		}
		if ( !Initialized ) return; // todavía no llegó el valor del host: queda la carrocería de serie que armó MWCarModel

		var choice = new int[data.Slots.Count];
		for ( int i = 0; i < choice.Length; i++ )
		{
			int v = Get( data.Slots[i].Name );
			choice[i] = v < 0 ? data.Slots[i].Stock : v;
		}
		if ( _applied == null || !Same( choice, _applied ) )
		{
			_applied = choice;
			_model.ApplyParts( choice );
			Summary = _model.PartsSummary();
			HasAeroParts = _model.HasAeroParts();
		}
		if ( _tuning != null && _tuning.HasAeroParts != HasAeroParts ) _tuning.HasAeroParts = HasAeroParts;
	}

	/// <summary>Primer valor: la pieza de serie de cada ranura.</summary>
	void InitFromStock( MWPartsData data )
	{
		foreach ( var s in data.Slots )
		{
			if ( Get( s.Name ) < 0 )
			{
				if ( !_warned ) Log.Warning( $"[{MWBaseInfo.Name}] {GameObject.Name}: la ranura de piezas '{s.Name}' no es una de {string.Join( ", ", SlotNames() )}: queda siempre la de serie." );
				continue;
			}
			Set( s.Name, s.Stock );
		}
		_warned = true;
		Initialized = true;
	}

	/// <summary>Host: cada propiedad entre 0 y la última pieza de su ranura (0 si el auto no tiene esa ranura).</summary>
	void Clamp( MWPartsData data )
	{
		foreach ( var name in SlotNames() )
		{
			var slot = data.Find( name );
			int max = slot != null && slot.Parts != null ? slot.Parts.Count - 1 : 0;
			int v = Get( name );
			int c = Math.Clamp( v, 0, Math.Max( max, 0 ) );
			if ( c != v ) Set( name, c );
		}
	}

	static bool Same( int[] a, int[] b )
	{
		if ( a.Length != b.Length ) return false;
		for ( int i = 0; i < a.Length; i++ ) if ( a[i] != b[i] ) return false;
		return true;
	}
}

/// <summary>Ranura Parts de un auto (JSON; formato en BITACORA "Tuneo 05"). Lo lee MWCarModel al armar el modelo.</summary>
public sealed class MWPartsData
{
	public List<MWPartSlot> Slots { get; set; }

	public MWPartSlot Find( string name )
	{
		if ( Slots == null ) return null;
		foreach ( var s in Slots ) if ( s.Name == name ) return s;
		return null;
	}

	/// <summary>Lee el JSON; null si no hay o no tiene ranuras. Corrige lo que está fuera de rango (Stock) con un aviso.</summary>
	public static MWPartsData Parse( string json, string label )
	{
		if ( string.IsNullOrEmpty( json ) ) return null;
		MWPartsData d = null;
		try { d = Json.Deserialize<MWPartsData>( json ); } catch ( Exception e ) { Log.Error( $"{label}: no se pudo leer la ranura Parts: {e.Message}" ); return null; }
		if ( d == null || d.Slots == null || d.Slots.Count == 0 ) return null;
		foreach ( var s in d.Slots )
		{
			if ( s.Parts == null ) s.Parts = new List<MWPartOption>();
			if ( s.Parts.Count == 0 ) { Log.Warning( $"{label}: la ranura de piezas '{s.Name}' no tiene piezas." ); s.Stock = 0; continue; }
			if ( s.Stock < 0 || s.Stock >= s.Parts.Count )
			{
				Log.Warning( $"{label}: la ranura de piezas '{s.Name}' tiene Stock {s.Stock} fuera de 0..{s.Parts.Count - 1}: se usa 0." );
				s.Stock = 0;
			}
		}
		return d;
	}
}

/// <summary>Una ranura (kit, alerón, capó, techo, llantas) y sus piezas.</summary>
public sealed class MWPartSlot
{
	/// <summary>Nombre fijo: elige la propiedad de MWCarParts (Body, Spoiler, Hood, Roof, Wheels).</summary>
	public string Name { get; set; }
	/// <summary>CarSlotID de MW (23 BODY, 44 SPOILER, 63 HOOD, 62 ROOF, 66 FRONT_WHEEL); 0 en un auto Prefab. Informativo.</summary>
	public int MwSlot { get; set; }
	/// <summary>Una pieza que no es la de serie habilita el ajuste de aerodinámica (MW: BODY y SPOILER).</summary>
	public bool Aero { get; set; }
	/// <summary>Índice de la pieza de serie.</summary>
	public int Stock { get; set; }
	public List<MWPartOption> Parts { get; set; }
}

/// <summary>
/// Una pieza. Auto de MW: mallas del MwMesh (Meshes en el origen del modelo; MarkerMeshes en el primer marcador de Marker
/// que tenga el modelo, o en el origen si no tiene ninguno, como CarRenderInfo::Render). Auto Prefab: Objects = nombres de
/// hijos del prefab que se prenden con esta pieza (y se apagan con las otras de la ranura). Sin mallas ni objetos = "nada".
/// </summary>
public sealed class MWPartOption
{
	/// <summary>Nombre de la pieza en MW (KIT01, STYLE05_HOOD...) o el que quiera el autor.</summary>
	public string Name { get; set; }
	/// <summary>Partes del MwMesh dibujadas en el origen del modelo. En la ranura Wheels: [izquierda, derecha] de las ruedas.</summary>
	public List<string> Meshes { get; set; }
	/// <summary>Ranura Wheels: [izquierda, derecha] de las ruedas traseras (si no, las de Meshes).</summary>
	public List<string> RearMeshes { get; set; }
	/// <summary>Partes del MwMesh dibujadas en el marcador (alerón universal, toma de techo).</summary>
	public List<string> MarkerMeshes { get; set; }
	/// <summary>Marcadores donde va MarkerMeshes, en orden de preferencia (SPOILER2 si la pieza tiene USEMARKER2, SPOILER).</summary>
	public List<string> Marker { get; set; }
	/// <summary>Sólidos de MW de la pieza: sus marcadores (luces, escapes) cuentan solo con la pieza puesta.</summary>
	public List<string> Solids { get; set; }
	/// <summary>Kit: corrimiento de las ruedas hacia afuera (m) [delante, detrás] (ecar KitWheelOffsetFront/Rear × 0,001).</summary>
	public float[] WheelOffset { get; set; }
	/// <summary>Ranura Wheels (tarea 19): marcador FRONT/REAR_BRAKE del modelo de la llanta (m) [delante, detrás]; corre los frenos hacia adentro.</summary>
	public float[] BrakeMarkerY { get; set; }
	/// <summary>Auto Prefab: nombres de los hijos del prefab de esta pieza.</summary>
	public List<string> Objects { get; set; }

	/// <summary>La pieza no pone nada (alerón "ninguno"): no cuenta para la aerodinámica.</summary>
	public bool IsEmpty()
	{
		return ( Meshes == null || Meshes.Count == 0 ) && ( MarkerMeshes == null || MarkerMeshes.Count == 0 ) && ( Objects == null || Objects.Count == 0 );
	}
}
