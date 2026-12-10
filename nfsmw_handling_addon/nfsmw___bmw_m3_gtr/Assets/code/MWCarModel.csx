using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Modelo del auto: la única puerta al modelo para los demás componentes (BodyPivot, ruedas, Markers, caja de la física).
/// Dos tipos según MWCarDefinition.ModelType:
/// - Mw: modelo exportado de NFS:MW (tools/make_car_model.py); construye las mallas en tiempo de ejecución.
/// - Prefab (tarea 06): modelo de s&amp;box; copia en objetos locales los hijos del prefab Body, Wheel_FL/FR/RL/RR y
///   BRAKELIGHT_ON, y arma los marcadores desde los objetos con nombre de MW (ver MWPrefabModel y BITACORA).
/// En los dos casos alinea el modelo con la caja de la física y anima ruedas (giro, dirección, suspensión) y luces de
/// freno como World/CarRenderConn.cpp.
/// </summary>
[Title( "MW Car Model" )]
[Category( "NFSMW" )]
[Icon( "directions_car_filled" )]
public sealed class MWCarModel : Component
{
	[Property] public MWVehicle Vehicle { get; set; }

	/// <summary>
	/// Marcadores del modelo (faros, luces de freno y reversa, escapes: nombre + matriz en ejes del modelo de MW). Los
	/// leen MWCarLights y MWExhaustFx; con ModelType = Prefab salen de los hijos del prefab (tarea 06). Se arma en OnAwake.
	/// </summary>
	public List<MWMarker> Markers { get; private set; } = new List<MWMarker>();

	/// <summary>Definición del auto (MWCarDefinition: ModelType, MwModel, MwMesh, FitPhysicsBox, HalfExtents).</summary>
	public MWCarDefinition Definition { get; private set; }

	MWModelInfo _info;
	GameObject _root;
	GameObject _body; // pivote de la carrocería (tarea 14: lo mueve MWBodyMotion; las ruedas no son hijas)
	MWBodyMotion _motion;
	MWCarLights _lights; // tarea 16: estado de luces (CarRenderInfo::mLights) para la textura de freno
	Vector3[] _wheelPos = new Vector3[4]; // centro de cada rueda en ejes del modelo (m)
	float[] _wheelRadius = new float[4];  // radio de render (ecar.TireOffsets.w, mín. 0,1)

	/// <summary>Carrocería (todo menos las ruedas): la gira/levanta MWBodyMotion (CarRenderConn::UpdateRenderMatrix).</summary>
	public GameObject BodyPivot => _body;
	ModelRenderer _brakeLights;
	Material _brakeOn;
	GameObject[] _wheels; // se crea en OnAwake (en .csx el inicializador "new GameObject[4]" choca con la propiedad GameObject)
	float[] _roll = new float[4];
	Vector3 _modelOffset; // origen del modelo respecto al GameObject del auto (pulgadas)

	// índice de rueda física (FL, FR, RL, RR) -> orden de ecar.TireOffsets (FL, FR, RR, RL)
	static readonly int[] RenderIndex = new int[] { 0, 1, 3, 2 };

	// ---- tipo Prefab (tarea 06)
	/// <summary>El modelo sale de los hijos del prefab (ModelType = Prefab).</summary>
	public bool IsPrefabModel { get; private set; }
	/// <summary>Tipo Prefab: están las cuatro ruedas con modelo (si no, no se dibujan las que faltan ni se mide la geometría).</summary>
	public bool PrefabWheelsComplete { get; private set; }
	/// <summary>
	/// Tipo Prefab: cuánto (pulgadas, ejes de la raíz) se corrieron carrocería y ruedas respecto de donde están en el
	/// prefab para que la caja de la física (centrada en la raíz) calce con el modelo. 0 si el prefab ya está centrado.
	/// </summary>
	public Vector3 PrefabShift { get; private set; }
	/// <summary>
	/// Tipo Prefab: geometría medida en las ruedas del prefab, en JSON con los nombres de Chassis de las estadísticas
	/// (FrontAxle, WheelBase, TrackWidth) más el radio de render y la media caja. Para copiarla al JSON del auto (07).
	/// </summary>
	public string PrefabGeometryJson { get; private set; }
	GameObject _brakeOnObject; // copia local de BRAKELIGHT_ON: prendida con las luces de freno

	/// <summary>
	/// Tuneo 03: copia local del material de la carrocería (paint.vmat) con la pintura de serie; MWCarPaint le cambia color y
	/// tipo. null en el tipo Prefab (MWCarPaint busca el material en el modelo del prefab) o si el auto no tiene paint.vmat.
	/// </summary>
	public Material PaintMaterial { get; private set; }
	/// <summary>Tuneo 03: el cuerpo (BodyPivot) con todas sus piezas, para que MWCarPaint busque el material en el tipo Prefab.</summary>
	public GameObject PaintRoot => _body;

	// ---- piezas visuales (tuneo 05; formato en BITACORA "Tuneo 05" y MWCarParts.csx)
	/// <summary>Ranuras y piezas del auto (ranura Parts de la definición); null si el auto no tiene piezas.</summary>
	public MWPartsData Parts { get; private set; }
	/// <summary>Sube cada vez que cambia <see cref="Markers"/> (otra pieza con otras luces o escapes): MWCarLights y MWExhaustFx los releen.</summary>
	public int MarkersVersion { get; private set; }
	int[] _partChoice;        // pieza puesta por ranura (índice de Parts.Slots)
	List<MWMarker> _allMarkers = new List<MWMarker>(); // todos los marcadores del modelo (MW) antes de filtrar por pieza
	ModelRenderer[] _brakes; // tarea 19: freno de cada rueda (se corre según el marcador FRONT/REAR_BRAKE de la llanta)
	float[] _kitWheelOffset = new float[2]; // ruedas hacia afuera por el kit (m) [delante, detrás]
	// tipo Mw: malla leída una vez y Model armado a pedido por parte del .mwm (las piezas que no se usan no se arman)
	Dictionary<string, MWMwmPart> _mwmParts;
	Dictionary<string, Model> _meshCache = new Dictionary<string, Model>();
	Dictionary<string, BBox> _meshBounds = new Dictionary<string, BBox>();   // caja de cada malla armada (tuneo 06)
	Material _paintMat;
	List<Sandbox.GameObject> _slotObjects; // se crea en OnAwake (el inicializador choca con la propiedad GameObject). Tipo Mw: contenedor local de cada ranura bajo BodyPivot
	int[] _builtChoice;
	ModelRenderer[] _tires;
	// tipo Prefab: por ranura y pieza, los objetos del prefab (originales) y sus copias locales
	List<List<MWPrefabPartObjects>> _prefabParts;
	List<MWPrefabMarkerSource> _prefabMarkers;
	Vector3 _prefabOrigin;

	protected override void OnAwake()
	{
		_wheels = new Sandbox.GameObject[4];
		_slotObjects = new List<Sandbox.GameObject>();
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		_motion = Components.Get<MWBodyMotion>();
		_lights = Components.Get<MWCarLights>();
		Definition = MWCarDefinition.Find( this );
		if ( Definition == null ) { MWCarDefinition.SlotOf( this, "MwModel" ); Enabled = false; return; }

		// ModelType.Prefab (tarea 06): el modelo es de los hijos del prefab; aquí no se lee nada de MW.
		if ( Definition.ModelType == MWModelType.Prefab )
		{
			BuildFromPrefab();
			return;
		}

		string modelJson = Definition.Slot( "MwModel" );
		if ( modelJson == null ) { Enabled = false; return; }
		_info = Json.Deserialize<MWModelInfo>( modelJson );
		if ( _info is null ) { Log.Error( $"[{MWBaseInfo.Name}] {Definition.Label}: no se pudo leer la ranura MwModel" ); Enabled = false; return; }
		if ( _info.Markers != null ) { _allMarkers = _info.Markers; Markers = new List<MWMarker>( _allMarkers ); }

		var min = _info.BoundsMin;
		var max = _info.BoundsMax;
		var half = new Vector3( (max[1] - min[1]) * 0.5f, (max[2] - min[2]) * 0.5f, (max[0] - min[0]) * 0.5f );
		if ( Vehicle is not null )
			Vehicle.HalfExtentsMeters = Definition.FitPhysicsBox ? half : Definition.HalfExtents;

		// origen del modelo: centro de la caja en X, fondo de la caja de la física en Z (MWSuspensionRacer: brazo en -dim.y)
		float halfHeight = Vehicle != null ? Vehicle.HalfExtentsMeters.y : half.y;
		_modelOffset = new Vector3( -(min[0] + max[0]) * 0.5f, 0f, -halfHeight ) * MWSpace.MetersToInches;

		Build();
	}

	void Build()
	{
		string meshJson = Definition.Slot( "MwMesh" );
		if ( meshJson == null ) { Enabled = false; return; }
		// tuneo 02: color de serie (ranura Paint; sin ella queda el material de la carrocería como está)
		var paint = MWPaintInfo.Parse( Definition.SlotQuiet( "Paint" ) );
		ReadMwm( meshJson, paint );
		// tuneo 05: piezas (opcional). Con ellas, "body" no trae las piezas de las ranuras: se ponen las de serie al final.
		Parts = LoadParts( $"[{MWBaseInfo.Name}] {Definition.Label}" );

		// Multijugador 01: el auto es un objeto de red y estos hijos se crean en ejecución en cada cliente. Sin marcarlos,
		// el dueño los mandaba en su snapshot (copias quietas, con mallas que no viajan) y una actualización de red
		// (GameObject.NetworkRefresh) borraba los propios del cliente (hijos en modo Snapshot ausentes del snapshot):
		// desaparecía el modelo y ruedas/carrocería/flares quedaban apuntando a objetos destruidos.
		// NotNetworked + NetworkMode.Never: fuera del snapshot y respetados al refrescar (código del motor, GameObject.Serialize.cs).
		_root = new Sandbox.GameObject( GameObject, true, "Model" );
		MakeLocal( _root );
		_root.LocalPosition = _modelOffset;

		_body = new Sandbox.GameObject( _root, true, "BodyPivot" );
		MakeLocal( _body );
		AddPart( _body, "Body", "body" );
		_brakeLights = AddPart( _body, "BrakeLights", "brakelights" );
		if ( !string.IsNullOrEmpty( _info.BrakeLightOn ) ) _brakeOn = Material.Load( _info.BrakeLightOn );

		string[] names = new string[] { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };
		_tires = new ModelRenderer[4];
		_brakes = new ModelRenderer[4];
		for ( int i = 0; i < 4; i++ )
		{
			bool left = i == 0 || i == 2;
			bool front = i < 2;
			var w = new Sandbox.GameObject( _root, true, names[i] );
			MakeLocal( w );
			_tires[i] = AddPart( w, "Tire", left ? "tire_left" : "tire_right" );
			_brakes[i] = AddPart( w, "Brake", (front ? "brake_front_" : "brake_rear_") + (left ? "left" : "right") );
			_wheels[i] = w;
		}
		if ( Parts != null ) ApplyParts( StockChoice() );
		UpdateWheels( 0f );
	}

	/// <summary>Multijugador 01: objeto visual solo de este cliente (ver Build).</summary>
	static void MakeLocal( GameObject go )
	{
		go.Flags |= GameObjectFlags.NotSaved;
		go.Flags |= GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
	}

	ModelRenderer AddPart( GameObject parent, string name, string part )
	{
		var model = MeshModel( part );
		if ( model == null ) return null;
		var go = new Sandbox.GameObject( parent, true, name );
		MakeLocal( go );
		var mr = go.Components.Create<ModelRenderer>();
		mr.Model = model;
		return mr;
	}

	/// <summary>
	/// Tipo Prefab (tarea 06, formato en BITACORA "Modelo propio"). Los hijos del prefab son la descripción del modelo y no
	/// se mueven nunca: se copian a objetos locales (como las mallas del tipo Mw) y los originales se apagan. Así cada
	/// cliente, también el que entra tarde y recibe el auto ya andando, parte de las mismas posiciones de reposo.
	/// - Caja: la de Body + ruedas en reposo (FitPhysicsBox) o HalfExtents. La física la centra en la raíz.
	/// - Ejes del modelo de MW = ejes de la raíz; origen = centro de la caja en X e Y y su fondo en Z (en el tipo Mw el fondo
	///   de la caja también es el origen del modelo). Si la raíz del prefab no está en el centro de la caja, carrocería,
	///   ruedas y marcadores se corren (PrefabShift) y se avisa: Seat, Eye y el resto de los hijos no se mueven.
	/// - Rueda: su centro y radio de render salen de la caja de su modelo (ecar.TireOffsets); el soporte local que mueve
	///   UpdateWheels está en ese centro, así gira bien aunque el origen del modelo de la rueda no esté en el eje.
	/// - Marcadores: posición y giro del objeto (MWPrefabModel.Marker).
	/// </summary>
	void BuildFromPrefab()
	{
		IsPrefabModel = true;
		var car = GameObject;
		string label = $"[{MWBaseInfo.Name}] {Definition.Label}";
		string[] wheelNames = MWPrefabModel.WheelNames();
		string[] markerNames = MWPrefabModel.MarkerNames();

		// 1. piezas originales (antes de crear nada: las copias llevan los mismos nombres)
		var body = MWPrefabModel.Find( car, MWPrefabModel.BodyName );
		var brakeOn = MWPrefabModel.Find( car, MWPrefabModel.BrakeLightOnName );
		var srcWheels = new Sandbox.GameObject[4];
		var missing = new List<string>();
		var repeated = new List<string>();
		var names = new List<string>();
		names.Add( MWPrefabModel.BodyName );
		names.Add( MWPrefabModel.BrakeLightOnName );
		for ( int i = 0; i < 4; i++ )
		{
			srcWheels[i] = MWPrefabModel.Find( car, wheelNames[i] );
			if ( srcWheels[i] == null ) missing.Add( wheelNames[i] );
			names.Add( wheelNames[i] );
		}
		foreach ( var n in markerNames ) names.Add( n );

		// tuneo 05: objetos de cada pieza (Objects de la ranura Parts). Los de las piezas que no son de serie no cuentan para
		// las cajas (la caja de la física es la del auto de serie) y sus marcadores valen solo con la pieza puesta.
		Parts = LoadParts( label );
		_prefabParts = new List<List<MWPrefabPartObjects>>();
		var partExclude = new List<Sandbox.GameObject>();
		var partOriginals = new List<Sandbox.GameObject>();
		if ( Parts != null )
		{
			foreach ( var slot in Parts.Slots )
			{
				var opts = new List<MWPrefabPartObjects>();
				for ( int o = 0; o < slot.Parts.Count; o++ )
				{
					var po = new MWPrefabPartObjects();
					var opt = slot.Parts[o];
					if ( opt.Objects != null )
						foreach ( var on in opt.Objects )
						{
							int before = po.Originals.Count;
							MWPrefabModel.FindAll( car, on, po.Originals );
							if ( po.Originals.Count == before ) Log.Warning( $"{label}: la pieza {slot.Name}/{opt.Name} nombra el objeto '{on}', que no está en el prefab." );
						}
					foreach ( var g in po.Originals )
					{
						partOriginals.Add( g );
						if ( o != slot.Stock ) partExclude.Add( g );
					}
					opts.Add( po );
				}
				_prefabParts.Add( opts );
			}
		}

		foreach ( var n in names )
		{
			var all = new List<Sandbox.GameObject>();
			MWPrefabModel.FindAll( car, n, all );
			int count = 0;
			foreach ( var g in all ) if ( !UnderAny( g, partOriginals ) ) count++; // repetidos en piezas distintas valen
			if ( count > 1 ) repeated.Add( n );
		}
		if ( repeated.Count > 0 )
			Log.Warning( $"{label}: hay más de un hijo llamado {string.Join( ", ", repeated )}; se usa el primero." );
		if ( body == null )
			Log.Warning( $"{label}: el prefab no tiene un hijo '{MWPrefabModel.BodyName}' (carrocería): el auto se ve sin carrocería." );
		if ( missing.Count > 0 )
			Log.Error( $"{label}: faltan las ruedas {string.Join( ", ", missing )} en el prefab: no se dibujan y no se mide la geometría (la física sale igual de Handling)." );

		// 2. cajas en reposo (ejes de la raíz, pulgadas); la de Body sin las ruedas si cuelgan de ella
		var exclude = new List<Sandbox.GameObject>();
		foreach ( var w in srcWheels ) if ( w != null ) exclude.Add( w );
		exclude.AddRange( partExclude );
		var union = new MWPartBounds();
		if ( body != null ) union.Union( MWPrefabModel.Bounds( car, body, exclude ) );
		var wheelBounds = new MWPartBounds[4];
		for ( int i = 0; i < 4; i++ )
		{
			if ( srcWheels[i] == null ) continue;
			wheelBounds[i] = MWPrefabModel.Bounds( car, srcWheels[i], partExclude );
			if ( !wheelBounds[i].Any ) Log.Error( $"{label}: la rueda {wheelNames[i]} no tiene ningún ModelRenderer con modelo: no se dibuja." );
			union.Union( wheelBounds[i] );
		}

		// 3. caja de la física (MWVehicle la usa en su OnStart, después de este OnAwake)
		if ( Vehicle is not null )
		{
			if ( !Definition.FitPhysicsBox ) Vehicle.HalfExtentsMeters = Definition.HalfExtents;
			else if ( union.Any ) Vehicle.HalfExtentsMeters = new Vector3( union.Size.y, union.Size.z, union.Size.x ) * (0.5f * MWSpace.InchesToMeters);
			else Log.Warning( $"{label}: FitPhysicsBox sin piezas con modelo: la caja de la física queda en {Vehicle.HalfExtentsMeters} m." );
		}
		float halfHeight = (Vehicle != null ? Vehicle.HalfExtentsMeters.y : union.Size.z * 0.5f * MWSpace.InchesToMeters) * MWSpace.MetersToInches;

		// 4. origen del modelo en los ejes del prefab y corrimiento hasta el fondo de la caja de la física
		_modelOffset = new Vector3( 0f, 0f, -halfHeight );
		var origin = union.Any ? new Vector3( union.Center.x, union.Center.y, union.Min.z ) : _modelOffset;
		PrefabShift = _modelOffset - origin;
		if ( PrefabShift.Length > 1f )
			Log.Warning( $"{label}: la raíz del prefab no está en el centro de la caja del modelo (Body + ruedas): carrocería, ruedas y marcadores se dibujan corridos " +
				$"({MWPrefabModel.F( PrefabShift.x )}, {MWPrefabModel.F( PrefabShift.y )}, {MWPrefabModel.F( PrefabShift.z )}) pulgadas; Seat, Eye y los demás hijos no. " +
				"Para que coincidan, mueve todos los hijos de la raíz del prefab ese mismo vector." );

		// 5. objetos locales: el mismo árbol que el tipo Mw (Model > BodyPivot, Model > WheelXX)
		_root = new Sandbox.GameObject( car, true, "Model" );
		MakeLocal( _root );
		_root.LocalPosition = _modelOffset;
		_body = new Sandbox.GameObject( _root, true, "BodyPivot" );
		MakeLocal( _body );

		if ( body != null )
		{
			var copy = ClonePart( body, _body, origin );
			// lo que se arma aparte no queda en la copia de la carrocería: las ruedas que cuelguen de Body
			var nested = new List<Sandbox.GameObject>();
			foreach ( var n in wheelNames ) MWPrefabModel.FindAll( copy, n, nested );
			foreach ( var g in nested ) { g.Enabled = false; g.Destroy(); }
			if ( brakeOn != null && MWPrefabModel.IsUnder( brakeOn, body ) ) _brakeOnObject = MWPrefabModel.Find( copy, MWPrefabModel.BrakeLightOnName );
		}
		if ( brakeOn != null && _brakeOnObject == null ) _brakeOnObject = ClonePart( brakeOn, _body, origin );
		if ( _brakeOnObject != null ) _brakeOnObject.Enabled = false;

		// 6. ruedas: soporte local en el centro de la rueda (lo mueve UpdateWheels) con la copia adentro
		_info = new MWModelInfo { TireOffsets = new List<float[]>(), Markers = new List<MWMarker>() };
		for ( int r = 0; r < 4; r++ ) _info.TireOffsets.Add( new float[] { 0f, 0f, 0f, 0.1f } );
		string[] holderNames = new string[] { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };
		bool complete = true;
		for ( int i = 0; i < 4; i++ )
		{
			if ( srcWheels[i] == null || !wheelBounds[i].Any ) { complete = false; continue; }
			var center = wheelBounds[i].Center - origin; // ejes del modelo, pulgadas
			float radius = wheelBounds[i].Size.z * 0.5f;
			var cm = center * MWSpace.InchesToMeters;
			float rm = radius * MWSpace.InchesToMeters;
			// ecar.TireOffsets: (x, y, z, radio de render) con z = centro − radio (en reposo UpdateWheels lo deja en el centro)
			_info.TireOffsets[RenderIndex[i]] = new float[] { cm.x, cm.y, cm.z - rm, rm };
			var holder = new Sandbox.GameObject( _root, true, holderNames[i] );
			MakeLocal( holder );
			holder.LocalPosition = center;
			ClonePart( srcWheels[i], holder, origin + center );
			_wheels[i] = holder;
		}
		PrefabWheelsComplete = complete;

		// 6b. tuneo 05: copias locales de los objetos de pieza. Los que están dentro de Body o de una rueda ya se copiaron con
		// ella; los de afuera se copian a BodyPivot (como BRAKELIGHT_ON) y el original se apaga.
		if ( _prefabParts.Count > 0 )
		{
			var copied = new List<Sandbox.GameObject>();
			if ( body != null ) copied.Add( body );
			if ( brakeOn != null ) copied.Add( brakeOn );
			foreach ( var w in srcWheels ) if ( w != null ) copied.Add( w );
			foreach ( var opts in _prefabParts )
				foreach ( var po in opts )
				{
					var outside = new List<Sandbox.GameObject>();
					foreach ( var g in po.Originals ) if ( !UnderAny( g, copied ) && !UnderAny( g, outside ) ) outside.Add( g );
					foreach ( var g in outside ) { ClonePart( g, _body, origin ); g.Enabled = false; }
				}
			// copias = los objetos con esos nombres en el árbol local (dentro de las copias de Body/ruedas o recién clonados)
			for ( int s = 0; s < _prefabParts.Count; s++ )
				for ( int o = 0; o < _prefabParts[s].Count; o++ )
				{
					var opt = Parts.Slots[s].Parts[o];
					if ( opt.Objects == null ) continue;
					foreach ( var on in opt.Objects ) MWPrefabModel.FindAll( _root, on, _prefabParts[s][o].Copies );
				}
		}

		// 7. marcadores (en cualquier nivel; normalmente hijos de Body): de cada nombre vale el primero que no cuelgue de una
		// pieza que no está puesta (RebuildMarkers)
		bool lights = false, pipes = false;
		_prefabMarkers = new List<MWPrefabMarkerSource>();
		foreach ( var n in markerNames )
		{
			var found = new List<Sandbox.GameObject>();
			MWPrefabModel.FindAll( car, n, found );
			foreach ( var m in found )
			{
				if ( MWPrefabModel.IsUnder( m, _root ) ) continue; // las copias locales no: los marcadores salen de los originales
				var src = new MWPrefabMarkerSource();
				src.Name = n;
				src.Object = m;
				_prefabMarkers.Add( src );
				if ( n.Contains( "EXHAUST" ) ) pipes = true; else lights = true;
			}
		}
		_prefabOrigin = origin;
		if ( Parts != null ) ApplyParts( StockChoice() );
		else RebuildMarkers();
		if ( !lights ) Log.Warning( $"{label}: el prefab no tiene marcadores de luces (LEFT_HEADLIGHT, LEFT_BRAKELIGHT...): el auto no tiene flares." );
		if ( !pipes ) Log.Warning( $"{label}: el prefab no tiene marcadores de escape (EXHAUST, LEFT_EXHAUST, RIGHT_EXHAUST): sin llamas del escape." );

		// 8. originales apagados (después de copiar: una copia nace prendida en su padre nuevo aunque el original cuelgue
		// de un objeto apagado). Los marcadores no se apagan: no se dibujan.
		foreach ( var w in srcWheels ) if ( w != null ) w.Enabled = false;
		if ( brakeOn != null ) brakeOn.Enabled = false;
		if ( body != null ) body.Enabled = false;

		// 9. geometría medida y comparación con las estadísticas
		if ( complete ) MeasurePrefabGeometry( label );
		UpdateWheels( 0f );
	}

	/// <summary>
	/// Copia local de una pieza del prefab bajo <paramref name="parent"/>, en la posición de reposo de la pieza menos
	/// <paramref name="originInches"/> (ejes de la raíz = ejes del modelo; parent en reposo no tiene giro).
	/// </summary>
	GameObject ClonePart( GameObject src, GameObject parent, Vector3 originInches )
	{
		var t = MWPrefabModel.RootLocal( GameObject, src );
		var copy = src.Clone();
		MWPrefabModel.MakeLocalTree( copy );
		copy.SetParent( parent, false );
		copy.LocalPosition = t.Position - originInches;
		copy.LocalRotation = t.Rotation;
		copy.LocalScale = t.Scale;
		copy.Enabled = true;
		return copy;
	}

	/// <summary>
	/// Tarea 06, paso 2: como en MW, la física sale de Handling (WheelBase, TrackWidth, FrontAxle, medidas del neumático)
	/// y las ruedas del prefab son solo el render. Se mide la geometría de las ruedas, queda en PrefabGeometryJson y se
	/// avisa si difiere de la de Handling más de 5 cm.
	/// APROXIMACIÓN: en MW la posición de render (ecar.TireOffsets) y la física no están atadas (en el M3 GTR las ruedas
	/// se dibujan a ±0,91 m y TRACK_WIDTH es 1,608 m). Aquí FrontAxle = eje delantero respecto del centro de la caja,
	/// WheelBase = distancia entre ejes y TrackWidth = distancia entre los centros de las ruedas de un eje (el sentido
	/// real de "trocha"; MWSuspensionRacer pone el brazo a (TrackWidth − SectionWidth)/2).
	/// </summary>
	void MeasurePrefabGeometry( string label )
	{
		var off = _info.TireOffsets; // orden de render FL, FR, RR, RL; ejes del modelo (x adelante = x de la física)
		float front = (off[0][0] + off[1][0]) * 0.5f;
		float rear = (off[2][0] + off[3][0]) * 0.5f;
		float wheelBase = front - rear;
		float trackF = MathF.Abs( off[0][1] - off[1][1] );
		float trackR = MathF.Abs( off[3][1] - off[2][1] );
		float radiusF = (off[0][3] + off[1][3]) * 0.5f;
		float radiusR = (off[2][3] + off[3][3]) * 0.5f;
		var h = Vehicle != null ? Vehicle.HalfExtentsMeters : Vector3.Zero;
		PrefabGeometryJson = "{ \"FrontAxle\": " + MWPrefabModel.F( front ) + ", \"WheelBase\": " + MWPrefabModel.F( wheelBase ) +
			", \"TrackWidth\": [" + MWPrefabModel.F( trackF ) + ", " + MWPrefabModel.F( trackR ) + "]" +
			", \"RenderTireRadius\": [" + MWPrefabModel.F( radiusF ) + ", " + MWPrefabModel.F( radiusR ) + "]" +
			", \"HalfExtents\": [" + MWPrefabModel.F( h.x ) + ", " + MWPrefabModel.F( h.y ) + ", " + MWPrefabModel.F( h.z ) + "] }";

		string json = Definition.Slot( "Handling" );
		if ( json == null ) return;
		MWCarSpec spec = null;
		try { spec = Json.Deserialize<MWCarSpec>( json ); } catch ( Exception ) { } // el error claro lo da MWVehicle (MWCarSpec.Load)
		if ( spec == null ) return;
		var specErrors = new List<string>();
		spec.Validate( specErrors, new List<string>() );
		if ( specErrors.Count > 0 ) return; // estadísticas inválidas: el error claro lo da MWVehicle (MWCarSpec.Load)
		var c = spec.Chassis;
		float tol = 0.05f;
		var diffs = new List<string>();
		if ( MathF.Abs( front - c.FrontAxle ) > tol ) diffs.Add( $"FrontAxle {MWPrefabModel.F( c.FrontAxle )} → ruedas {MWPrefabModel.F( front )}" );
		if ( MathF.Abs( wheelBase - c.WheelBase ) > tol ) diffs.Add( $"WheelBase {MWPrefabModel.F( c.WheelBase )} → ruedas {MWPrefabModel.F( wheelBase )}" );
		if ( MathF.Abs( trackF - c.TrackWidth[0] ) > tol ) diffs.Add( $"TrackWidth[0] {MWPrefabModel.F( c.TrackWidth[0] )} → ruedas {MWPrefabModel.F( trackF )}" );
		if ( MathF.Abs( trackR - c.TrackWidth[1] ) > tol ) diffs.Add( $"TrackWidth[1] {MWPrefabModel.F( c.TrackWidth[1] )} → ruedas {MWPrefabModel.F( trackR )}" );
		if ( spec.Tires != null && spec.Tires.RimSize != null )
		{
			float physF = MWPhysicsInfo.WheelDiameter( spec.Tires, true ) * 0.5f;
			float physR = MWPhysicsInfo.WheelDiameter( spec.Tires, false ) * 0.5f;
			if ( MathF.Abs( physF - radiusF ) > tol || MathF.Abs( physR - radiusR ) > tol )
				diffs.Add( $"radio de la rueda (SectionWidth/AspectRatio/RimSize) {MWPrefabModel.F( physF )}/{MWPrefabModel.F( physR )} → modelo {MWPrefabModel.F( radiusF )}/{MWPrefabModel.F( radiusR )}" );
		}
		if ( diffs.Count > 0 )
			Log.Warning( $"{label}: la geometría de Handling (física) y la de las ruedas del prefab (render) difieren más de 5 cm, en metros: {string.Join( "; ", diffs )}. " +
				$"Medidas del prefab para copiar a Chassis: {PrefabGeometryJson}" );
	}

	protected override void OnStart()
	{
		// Tipo Prefab: MWBodyMotion (ecar) toma los TireOffsets de las ruedas del prefab. Si el auto no trae su BodyMotion y
		// usa el de BaseCar, sus retoques de pose estáticos (RideHeight, ExtraPitch, WheelWell) son de la malla de otro auto:
		// se anulan y la carrocería queda como está en el prefab respecto de las ruedas.
		// APROXIMACIÓN (tarea 06): en MW esos tres valores son de cada auto; aquí no hay de dónde sacarlos.
		if ( !IsPrefabModel || _motion == null || _motion.Data == null ) return;
		var d = _motion.Data;
		if ( PrefabWheelsComplete )
		{
			var o = _info.TireOffsets;
			d.TireOffsets = new float[][] { o[0], o[1], o[2], o[3] };
		}
		if ( !Definition.HasOwn( "BodyMotion" ) )
		{
			d.RideHeight = 0f;
			d.ExtraPitch = 0f;
			d.WheelWell = 0f;
		}
	}

	/// <summary>
	/// Lee el índice del modelo (ranura MwMesh, tools/make_mwm_json.py) y prepara la copia local del material de carrocería.
	/// Los Model se arman a pedido (<see cref="MeshModel"/>): con piezas (tuneo 05) el .mwm trae todos los kits y capós, y solo
	/// se arman (y se decodifican, <see cref="DecodeGroup"/>) los que se ponen.
	/// Tarea 15: formato 2 = índice chico + datos binarios en un PNG (Data); los autos publicados antes traen el JSON con todo
	/// (V, C, I en cada grupo) y se siguen leyendo igual.
	/// </summary>
	void ReadMwm( string json, MWPaintInfo paint )
	{
		var data = Json.Deserialize<MWMwmFile>( json );
		if ( data == null || data.Parts == null ) throw new Exception( "no se pudo leer la ranura MwMesh" );
		_meshDataPath = data.Data;
		_meshPixels = null;
		_mwmParts = new Dictionary<string, MWMwmPart>();
		foreach ( var part in data.Parts )
		{
			_mwmParts[part.Name] = part;
			foreach ( var grp in part.Groups )
			{
				if ( _paintMat != null || !grp.Material.EndsWith( "/paint.vmat" ) ) continue;
				// copia local del material de carrocería (una por auto, la comparten todas las piezas): color de serie y, después, el de MWCarPaint
				_paintMat = Material.Load( grp.Material ).CreateCopy( "mwpaint_" + ( paint != null ? paint.Part : "car" ) );
				if ( paint != null )
				{
					_paintMat.Set( "g_vColorTint", new Vector4( paint.Tint[0], paint.Tint[1], paint.Tint[2], 0f ) );
					_paintMat.Set( "g_flMetalness", paint.Metalness );
				}
				PaintMaterial = _paintMat;
			}
		}
	}

	/// <summary>Tuneo 07: Model de una malla del MwMesh (null si no existe) para lo que arma otro componente.</summary>
	public Model PartModel( string name ) { return MeshModel( name ); }

	/// <summary>Model de una parte del .mwm (una malla por material), armado la primera vez que se pide; null si no existe.</summary>
	Model MeshModel( string name )
	{
		if ( name == null || _mwmParts == null ) return null;
		if ( _meshCache.ContainsKey( name ) ) return _meshCache[name];
		// tuneo 06: "<malla>~L" = la misma malla reflejada en Y (la llanta izquierda se arma desde la derecha en vez de guardarse dos
		// veces; mismo reflejo que make_car_model.solid_groups(mirror=True)). La tarea 15 lo devolvió: el commit del tuneo 07 lo
		// había pisado y las llantas izquierdas no salían ("nombra la malla '..~L', que no está en MwMesh").
		bool mirror = name.EndsWith( "~L" );
		string srcName = mirror ? name.Substring( 0, name.Length - 2 ) : name;
		if ( !_mwmParts.ContainsKey( srcName ) ) return null;
		var part = _mwmParts[srcName];
		var builder = Model.Builder.WithName( mirror ? part.Name + "_mirror" : part.Name );
		var allMin = Vector3.One * float.MaxValue;
		var allMax = Vector3.One * float.MinValue;
		bool any = false;
		foreach ( var grp in part.Groups )
		{
			var mesh = GroupMesh( grp, mirror );
			if ( mesh == null ) continue;
			if ( _groupHasVerts )
			{
				any = true;
				allMin = new Vector3( MathF.Min( allMin.x, _groupMin.x ), MathF.Min( allMin.y, _groupMin.y ), MathF.Min( allMin.z, _groupMin.z ) );
				allMax = new Vector3( MathF.Max( allMax.x, _groupMax.x ), MathF.Max( allMax.y, _groupMax.y ), MathF.Max( allMax.z, _groupMax.z ) );
			}
			builder.AddMesh( mesh );
		}
		var model = builder.Create();
		_meshCache[name] = model;
		_meshBounds[name] = any ? new BBox( allMin, allMax ) : new BBox( Vector3.Zero, Vector3.Zero );
		return model;
	}

	/// <summary>
	/// Tuneo 07: cuántos grupos (materiales) tiene una parte del MwMesh (0 si no existe). Con <see cref="PartGroupModel"/> otro
	/// componente arma un objeto por grupo y le cambia el material con MaterialOverride: en .csx, ModelRenderer.SetMaterial(
	/// mat, índice ) no usa el índice (solo pone MaterialOverride, visto en el IL), así que no sirve para cambiar un material
	/// de un modelo con varios.
	/// </summary>
	public int PartGroupCount( string name )
	{
		if ( name == null || _mwmParts == null || !_mwmParts.ContainsKey( name ) ) return 0;
		return _mwmParts[name].Groups.Count;
	}

	/// <summary>Tuneo 07: material (ruta del .vmat) del grupo de una parte del MwMesh; null si no existe.</summary>
	public string PartGroupMaterial( string name, int group )
	{
		if ( group < 0 || group >= PartGroupCount( name ) ) return null;
		return _mwmParts[name].Groups[group].Material;
	}

	/// <summary>Tuneo 07: Model con un solo grupo de una parte del MwMesh (armado la primera vez); null si no existe.</summary>
	public Model PartGroupModel( string name, int group )
	{
		if ( group < 0 || group >= PartGroupCount( name ) ) return null;
		string key = name + "#" + group;
		if ( _meshCache.ContainsKey( key ) ) return _meshCache[key];
		var builder = Model.Builder.WithName( key );
		var mesh = GroupMesh( _mwmParts[name].Groups[group], false );
		if ( mesh != null ) builder.AddMesh( mesh );
		var model = builder.Create();
		_meshCache[key] = model;
		return model;
	}

	// caja del último grupo armado por GroupMesh (en .csx no hay out; BBox.AddPoint no cambiaba nada: se calcula a mano)
	Vector3 _groupMin;
	Vector3 _groupMax;
	bool _groupHasVerts;

	/// <summary>
	/// Malla de un grupo del .mwm con su material (la carrocería usa la copia local de la pintura); mirror = reflejada en Y
	/// (tuneo 06). Deja su caja en _groupMin/_groupMax. null si los datos del grupo no se pudieron leer.
	/// </summary>
	Mesh GroupMesh( MWMwmGroup grp, bool mirror )
	{
		if ( !DecodeGroup( grp ) ) return null;
		var mat = Material.Load( grp.Material );
		if ( grp.Material.EndsWith( "/paint.vmat" ) && _paintMat != null ) mat = _paintMat;
		int nv = grp.C.Length;
		int ni = grp.I.Length;
		var v = grp.V;
		var verts = new Vertex[nv];
		var gMin = Vector3.One * float.MaxValue;
		var gMax = Vector3.One * float.MinValue;
		for ( int i = 0; i < nv; i++ )
		{
			int o = i * 8;
			var pos = new Vector3( v[o], mirror ? -v[o + 1] : v[o + 1], v[o + 2] );
			var nrm = new Vector3( v[o + 3], mirror ? -v[o + 4] : v[o + 4], v[o + 5] );
			uint c = grp.C[i];
			// tangente cualquiera perpendicular a la normal (el .mwm no trae): con (0,0,0) el sombreado da NaN y
			// la malla sale negra en algunas escenas (tarea 15, dentro de Sandbox)
			var tan = Vector3.Cross( nrm, MathF.Abs( nrm.z ) < 0.9f ? Vector3.Up : Vector3.Forward ).Normal;
			verts[i] = new Vertex( pos, nrm, tan, new Vector4( v[o + 6], v[o + 7], 0f, 0f ) )
			{
				Color = new Color32( (byte)(c & 255u), (byte)((c >> 8) & 255u), (byte)((c >> 16) & 255u), (byte)(c >> 24) )
			};
			gMin = new Vector3( MathF.Min( gMin.x, pos.x ), MathF.Min( gMin.y, pos.y ), MathF.Min( gMin.z, pos.z ) );
			gMax = new Vector3( MathF.Max( gMax.x, pos.x ), MathF.Max( gMax.y, pos.y ), MathF.Max( gMax.z, pos.z ) );
		}

		var mesh = new Mesh( mat );
		mesh.CreateVertexBuffer<Vertex>( nv, new List<Vertex>( verts ) ); // en .csx solo acepta List
		var indices = new List<int>( grp.I );
		if ( mirror ) // el reflejo da vuelta el orden de los triángulos
			for ( int t = 0; t + 2 < ni; t += 3 ) { int tmp = indices[t + 1]; indices[t + 1] = indices[t + 2]; indices[t + 2] = tmp; }
		mesh.CreateIndexBuffer( ni, indices );
		_groupHasVerts = nv > 0;
		_groupMin = gMin;
		_groupMax = gMax;
		if ( nv > 0 ) mesh.Bounds = new BBox( gMin, gMax );
		return mesh;
	}

	// tarea 15: datos binarios de la malla (formato 2): PNG con los vértices e índices cuantizados (tools/make_mwm_json.py)
	string _meshDataPath;
	Color32[] _meshPixels;
	bool _meshDataFailed;

	/// <summary>
	/// Tarea 15: llena V, C, I de un grupo del formato 2 leyendo sus píxeles del PNG de datos (la primera vez que se arma). Los
	/// grupos del formato viejo ya los traen del JSON. Formato y cuantización: docstring de tools/make_mwm_json.py.
	/// APROXIMACIÓN: posiciones, UV y normales cuantizadas a 16 bits (error medido en el 911 Turbo: 0,035 mm, UV 6e-5, normal
	/// 2e-5); los índices y colores son exactos.
	/// </summary>
	bool DecodeGroup( MWMwmGroup g )
	{
		if ( g.V != null && g.C != null && g.I != null ) return true;
		if ( _meshDataFailed ) return false;
		string label = $"[{MWBaseInfo.Name}] {( Definition != null ? Definition.Label : "?" )}";
		if ( _meshPixels == null )
		{
			Texture tex = string.IsNullOrEmpty( _meshDataPath ) ? null : Texture.Load( _meshDataPath );
			if ( tex == null || tex.Width <= 1 ) { Log.Error( $"{label}: no se pudo leer los datos de la malla '{_meshDataPath}'" ); _meshDataFailed = true; return false; }
			_meshPixels = tex.GetPixels( 0 );
		}
		var px = _meshPixels;
		int nv = g.NV;
		int ni = g.NI;
		int stride = g.VC ? 5 : 4;
		if ( g.Pos == null || g.Pos.Length < 6 || g.Uv == null || g.Uv.Length < 4 || g.VOff < 0 || g.IOff < 0
			|| g.VOff + nv * stride > px.Length || g.IOff + ( ni + 1 ) / 2 > px.Length )
		{
			Log.Error( $"{label}: datos de malla fuera de rango ({g.Material})" );
			_meshDataFailed = true;
			return false;
		}
		float x0 = g.Pos[0], y0 = g.Pos[1], z0 = g.Pos[2], sx = g.Pos[3], sy = g.Pos[4], sz = g.Pos[5];
		float u0 = g.Uv[0], v0 = g.Uv[1], su = g.Uv[2], sv = g.Uv[3];
		float kn = 1f / 32767f; // (en .csx no hay const local)
		var v = new float[nv * 8];
		var c = new uint[nv];
		var idx = new int[ni];
		for ( int i = 0; i < nv; i++ )
		{
			int o = g.VOff + i * stride;
			var p0 = px[o];
			var p1 = px[o + 1];
			var p2 = px[o + 2];
			var p3 = px[o + 3];
			int w = i * 8;
			v[w] = x0 + ( p0.r | ( p0.g << 8 ) ) * sx;
			v[w + 1] = y0 + ( p0.b | ( p0.a << 8 ) ) * sy;
			v[w + 2] = z0 + ( p1.r | ( p1.g << 8 ) ) * sz;
			float nx = ( ( p2.b | ( p2.a << 8 ) ) - 32768 ) * kn;
			float ny = ( ( p3.r | ( p3.g << 8 ) ) - 32768 ) * kn;
			float nz = ( ( p3.b | ( p3.a << 8 ) ) - 32768 ) * kn;
			float len = MathF.Sqrt( nx * nx + ny * ny + nz * nz );
			if ( len > 0f ) { nx /= len; ny /= len; nz /= len; }
			v[w + 3] = nx;
			v[w + 4] = ny;
			v[w + 5] = nz;
			v[w + 6] = u0 + ( p1.b | ( p1.a << 8 ) ) * su;
			v[w + 7] = v0 + ( p2.r | ( p2.g << 8 ) ) * sv;
			if ( g.VC )
			{
				var p4 = px[o + 4];
				c[i] = (uint)p4.r | ( (uint)p4.g << 8 ) | ( (uint)p4.b << 16 ) | ( (uint)p4.a << 24 );
			}
			else c[i] = g.Rgba;
		}
		for ( int j = 0; j + 1 < ni; j += 2 )
		{
			var p = px[g.IOff + ( j >> 1 )];
			idx[j] = p.r | ( p.g << 8 );
			idx[j + 1] = p.b | ( p.a << 8 );
		}
		if ( ( ni & 1 ) == 1 )
		{
			var p = px[g.IOff + ( ni >> 1 )];
			idx[ni - 1] = p.r | ( p.g << 8 );
		}
		g.V = v;
		g.C = c;
		g.I = idx;
		return true;
	}

	// ================================================================ piezas (tuneo 05)

	/// <summary>
	/// Ranura Parts (opcional). Las piezas nombran mallas del MwMesh u objetos del prefab, así que salen de donde sale el
	/// modelo: un auto Prefab, o uno con su propio MwMesh, solo usa su propio recurso Parts (no el de BaseCar).
	/// </summary>
	MWPartsData LoadParts( string label )
	{
		bool own = Definition.HasOwn( "Parts" );
		if ( !own && ( IsPrefabModel || Definition.HasOwn( "MwMesh" ) ) ) return null;
		return MWPartsData.Parse( Definition.SlotQuiet( "Parts" ), label );
	}

	static bool UnderAny( GameObject go, List<Sandbox.GameObject> ancestors )
	{
		foreach ( var a in ancestors ) if ( a != null && MWPrefabModel.IsUnder( go, a ) ) return true;
		return false;
	}

	/// <summary>Pieza de serie de cada ranura de <see cref="Parts"/>.</summary>
	public int[] StockChoice()
	{
		var c = new int[Parts != null ? Parts.Slots.Count : 0];
		for ( int i = 0; i < c.Length; i++ ) c[i] = Parts.Slots[i].Stock;
		return c;
	}

	/// <summary>Pieza puesta en cada ranura (copia); null si el auto no tiene piezas.</summary>
	public int[] PartChoice()
	{
		if ( _partChoice == null ) return null;
		var c = new int[_partChoice.Length];
		for ( int i = 0; i < c.Length; i++ ) c[i] = _partChoice[i];
		return c;
	}

	/// <summary>Piezas puestas como texto ("Body=KIT01 Hood=STYLE05"), para depurar.</summary>
	public string PartsSummary()
	{
		if ( Parts == null || _partChoice == null ) return "";
		var list = new List<string>();
		for ( int i = 0; i < Parts.Slots.Count; i++ )
		{
			var s = Parts.Slots[i];
			list.Add( s.Name + "=" + ( s.Parts.Count > 0 ? s.Parts[_partChoice[i]].Name : "-" ) );
		}
		return string.Join( " ", list );
	}

	/// <summary>
	/// Hay una pieza que no es la de serie (ni "nada") en una ranura Aero: CustomTuningScreen::IsTuningAvailable (PC 00593f20)
	/// habilita la aerodinámica si el alerón (44) o el kit (23) elegidos existen y no son los de serie.
	/// </summary>
	public bool HasAeroParts()
	{
		if ( Parts == null || _partChoice == null ) return false;
		for ( int i = 0; i < Parts.Slots.Count; i++ )
		{
			var s = Parts.Slots[i];
			if ( !s.Aero || s.Parts.Count == 0 || _partChoice[i] == s.Stock ) continue;
			if ( !s.Parts[_partChoice[i]].IsEmpty() ) return true;
		}
		return false;
	}

	/// <summary>
	/// Pone una pieza por ranura (índices de Parts.Slots[i].Parts; fuera de rango = la de serie) en la carrocería local de
	/// este cliente y rehace los marcadores. Lo llama MWCarParts en cada cliente al ver valores nuevos; MWCarModel pone las de
	/// serie al armar el modelo (un auto sin MWCarParts queda de serie). Solo cambia lo visual, como en MW.
	/// </summary>
	public void ApplyParts( int[] choice )
	{
		if ( Parts == null || choice == null || _root == null || !_root.IsValid() ) return;
		int n = Parts.Slots.Count;
		var c = new int[n];
		for ( int i = 0; i < n; i++ )
		{
			var s = Parts.Slots[i];
			int v = i < choice.Length ? choice[i] : s.Stock;
			c[i] = v >= 0 && v < s.Parts.Count ? v : s.Stock;
		}
		_partChoice = c;
		if ( _builtChoice == null )
		{
			_builtChoice = new int[n];
			for ( int i = 0; i < n; i++ ) { _builtChoice[i] = -1; _slotObjects.Add( null ); }
		}

		_kitWheelOffset = new float[2];
		for ( int i = 0; i < n; i++ )
		{
			var s = Parts.Slots[i];
			if ( s.Parts.Count == 0 ) continue;
			var opt = s.Parts[c[i]];
			if ( opt.WheelOffset != null && opt.WheelOffset.Length >= 2 )
			{
				_kitWheelOffset[0] += opt.WheelOffset[0];
				_kitWheelOffset[1] += opt.WheelOffset[1];
			}
			if ( _builtChoice[i] == c[i] ) continue;
			_builtChoice[i] = c[i];
			if ( IsPrefabModel ) ApplyPrefabSlot( i );
			else if ( s.Name == "Wheels" ) ApplyMwWheels( s, opt );
			else ApplyMwSlot( i, s, opt );
		}
		RebuildMarkers();
	}

	/// <summary>Tipo Mw: rehace el contenedor local de la ranura con las mallas de la pieza (en el origen y en su marcador).</summary>
	void ApplyMwSlot( int index, MWPartSlot slot, MWPartOption opt )
	{
		var old = _slotObjects[index];
		if ( old != null && old.IsValid() ) { old.Enabled = false; old.Destroy(); }
		var holder = new Sandbox.GameObject( _body, true, "Part_" + slot.Name );
		MakeLocal( holder );
		_slotObjects[index] = holder;
		string label = $"[{MWBaseInfo.Name}] {Definition.Label}";
		if ( opt.Meshes != null )
			foreach ( var m in opt.Meshes )
				if ( AddPart( holder, m, m ) == null ) Log.Warning( $"{label}: la pieza {slot.Name}/{opt.Name} nombra la malla '{m}', que no está en MwMesh." );
		if ( opt.MarkerMeshes != null && opt.MarkerMeshes.Count > 0 )
		{
			// CarRenderInfo::Render (CarRender.cpp ~3258-3317): en el marcador del sólido BASE (SPOILER2 si la pieza tiene
			// USEMARKER2 y el auto lo tiene, si no SPOILER; ROOF_SCOOP); sin marcador, en el origen del modelo.
			var at = new Sandbox.GameObject( holder, true, "AtMarker" );
			MakeLocal( at );
			var mk = PlacementMarker( opt.Marker );
			if ( mk != null ) at.LocalTransform = MarkerTransform( mk );
			foreach ( var m in opt.MarkerMeshes )
				if ( AddPart( at, m, m ) == null ) Log.Warning( $"{label}: la pieza {slot.Name}/{opt.Name} nombra la malla '{m}', que no está en MwMesh." );
		}
	}

	/// <summary>Primer marcador del modelo con uno de esos nombres (prefiere el del sólido BASE, como el juego); null si no hay.</summary>
	MWMarker PlacementMarker( List<string> names )
	{
		if ( names == null ) return null;
		foreach ( var n in names )
		{
			MWMarker any = null;
			foreach ( var m in _allMarkers )
			{
				if ( m.Name != n ) continue;
				if ( m.Solid != null && m.Solid.Contains( "_BASE_" ) ) return m;
				if ( any == null ) any = m;
			}
			if ( any != null ) return any;
		}
		return null;
	}

	/// <summary>Matriz de marcador de MW (filas v0..v3, ejes del modelo, metros) → transformación local en pulgadas.</summary>
	static Transform MarkerTransform( MWMarker m )
	{
		var v0 = m.Row( 0 );
		var v1 = m.Row( 1 );
		var v2 = m.Row( 2 );
		float sx = MathF.Max( v0.Length, 1e-6f ), sy = MathF.Max( v1.Length, 1e-6f ), sz = MathF.Max( v2.Length, 1e-6f );
		// un punto p de la pieza va a p.x·v0 + p.y·v1 + p.z·v2 + v3 (eMulMatrix con vectores fila): v0 = adelante, v2 = arriba
		var rot = Rotation.LookAt( v0 / sx, v2 / sz );
		return new Transform( m.Row( 3 ) * MWSpace.MetersToInches, rot, new Vector3( sx, sy, sz ) );
	}

	/// <summary>
	/// Tipo Mw, ranura Wheels: cambia el modelo de las cuatro llantas. Una pieza sin mallas = las ruedas del modelo, sin escala.
	/// Con mallas: radio escalado al de render de cada rueda (ecar.TireOffsets.w, como WheelRadiusScales en
	/// CarRenderInfo::UpdateWheelYRenderOffset) y ancho al de la rueda de serie del modelo.
	/// APROXIMACIÓN: MW escala el ancho de TODAS las ruedas (también las de serie) a TireSkidWidth × TireSkidWidthKitScale y
	/// las corre medio ancho (WheelPivotTranslationAmount); el port dibuja las de serie sin escalar, así que la llanta nueva toma
	/// el ancho de la de serie y se escala desde el origen de su malla (la cara de afuera).
	/// </summary>
	void ApplyMwWheels( MWPartSlot slot, MWPartOption opt )
	{
		if ( _tires == null ) return;
		bool stock = opt.Meshes == null || opt.Meshes.Count == 0;
		for ( int i = 0; i < 4; i++ )
		{
			var tire = _tires[i];
			if ( tire == null || !tire.IsValid() ) continue;
			bool left = i == 0 || i == 2;
			// tarea 19: el freno de serie ya lleva horneado el marcador de la llanta de serie (make_car_model.py); con otra llanta
			// se corre la diferencia (CarRenderInfo ~3374: marcador × escala de ancho, hacia adentro: +Y a la derecha, -Y a la izquierda)
			float stockMark = _info.BrakeMarkerY != null && _info.BrakeMarkerY.Length >= 2 ? _info.BrakeMarkerY[i < 2 ? 0 : 1] : 0f;
			float newMark = stockMark;
			float brakeScale = 1f;
			var stockModel = MeshModel( left ? "tire_left" : "tire_right" );
			Model model = null;
			string name = null;
			if ( !stock )
			{
				var list = i >= 2 && opt.RearMeshes != null && opt.RearMeshes.Count > 0 ? opt.RearMeshes : opt.Meshes;
				name = list.Count >= 2 ? list[left ? 0 : 1] : list[0];
				model = MeshModel( name );
				if ( model == null ) Log.Warning( $"[{MWBaseInfo.Name}] {Definition.Label}: la llanta {opt.Name} nombra la malla '{name}', que no está en MwMesh." );
			}
			if ( model == null )
			{
				tire.Model = stockModel;
				tire.GameObject.LocalScale = Vector3.One;
				MoveBrake( i, left, 0f );
				continue;
			}
			tire.Model = model;
			var off = _info.TireOffsets[RenderIndex[i]];
			float radius = MathF.Max( off[3], 0.1f ) * MWSpace.MetersToInches; // pulgadas, como la malla
			// Model.Bounds de un Model.Builder da ±float.MaxValue (no sirve): la caja de cada malla se guarda al armarla (_meshBounds)
			var mb = _meshBounds.ContainsKey( name ) ? _meshBounds[name] : new BBox( Vector3.Zero, Vector3.Zero );
			string stockName = left ? "tire_left" : "tire_right";
			float modelRadius = MathF.Abs( mb.Maxs.x - mb.Mins.x ) * 0.5f;
			float modelWidth = MathF.Abs( mb.Maxs.y - mb.Mins.y );
			float stockWidth = _meshBounds.ContainsKey( stockName ) ? MathF.Abs( _meshBounds[stockName].Maxs.y - _meshBounds[stockName].Mins.y ) : modelWidth;
			float rs = modelRadius > 0f ? radius / modelRadius : 1f;
			float ws = modelWidth > 0f ? stockWidth / modelWidth : 1f;
			tire.GameObject.LocalScale = new Vector3( rs, ws, rs );
			if ( opt.BrakeMarkerY != null && opt.BrakeMarkerY.Length >= 2 ) newMark = opt.BrakeMarkerY[i < 2 ? 0 : 1];
			MoveBrake( i, left, newMark * ws - stockMark );
		}
	}

	/// <summary>Tarea 19: corre el freno de la rueda i hacia adentro (metros, en el eje Y del modelo; a la izquierda el signo se invierte).</summary>
	void MoveBrake( int i, bool left, float inwardMeters )
	{
		if ( _brakes == null || _brakes[i] == null || !_brakes[i].IsValid() ) return;
		float y = inwardMeters * MWSpace.MetersToInches;
		_brakes[i].GameObject.LocalPosition = new Vector3( 0f, left ? -y : y, 0f );
	}

	/// <summary>Tipo Prefab: prende las copias locales de la pieza elegida de la ranura y apaga las de las otras.</summary>
	void ApplyPrefabSlot( int index )
	{
		if ( _prefabParts == null ) return;
		var opts = _prefabParts[index];
		int chosen = _partChoice[index];
		for ( int o = 0; o < opts.Count; o++ )
			if ( o != chosen ) foreach ( var g in opts[o].Copies ) if ( g.IsValid() && g.Enabled ) g.Enabled = false;
		if ( chosen < opts.Count )
			foreach ( var g in opts[chosen].Copies ) if ( g.IsValid() && !g.Enabled ) g.Enabled = true;
	}

	/// <summary>
	/// Marcadores con las piezas puestas (CarRenderInfo::CreateCarLightFlares / GetEmitterPositions recorren los modelos de las
	/// ranuras instaladas): un marcador de un sólido de pieza (Solids, tipo Mw) o que cuelga de un objeto de pieza (tipo Prefab)
	/// cuenta solo con esa pieza puesta. Ej.: los escapes de cada kit del 911.
	/// </summary>
	void RebuildMarkers()
	{
		var list = new List<MWMarker>();
		if ( IsPrefabModel )
		{
			if ( _prefabMarkers == null ) return;
			var taken = new List<string>();
			foreach ( var src in _prefabMarkers )
			{
				if ( taken.Contains( src.Name ) || !PrefabObjectActive( src.Object ) ) continue;
				taken.Add( src.Name ); // como antes: el primero de cada nombre
				var t = MWPrefabModel.RootLocal( GameObject, src.Object );
				list.Add( MWPrefabModel.Marker( src.Name, new Transform( t.Position - _prefabOrigin, t.Rotation, t.Scale ) ) );
			}
		}
		else
		{
			var owned = new List<string>();
			var active = new List<string>();
			for ( int i = 0; i < Parts.Slots.Count; i++ )
			{
				var s = Parts.Slots[i];
				for ( int o = 0; o < s.Parts.Count; o++ )
				{
					var solids = s.Parts[o].Solids;
					if ( solids == null ) continue;
					foreach ( var sol in solids )
					{
						if ( !owned.Contains( sol ) ) owned.Add( sol );
						if ( o == _partChoice[i] && !active.Contains( sol ) ) active.Add( sol );
					}
				}
			}
			foreach ( var m in _allMarkers )
				if ( m.Solid == null || !owned.Contains( m.Solid ) || active.Contains( m.Solid ) ) list.Add( m );
		}
		Markers = list;
		MarkersVersion++;
	}

	/// <summary>Tipo Prefab: el objeto original no cuelga de una pieza que no esté puesta.</summary>
	bool PrefabObjectActive( GameObject go )
	{
		if ( _prefabParts == null || _partChoice == null ) return true;
		for ( int s = 0; s < _prefabParts.Count; s++ )
		{
			var opts = _prefabParts[s];
			for ( int o = 0; o < opts.Count; o++ )
			{
				if ( o == _partChoice[s] ) continue;
				foreach ( var orig in opts[o].Originals ) if ( MWPrefabModel.IsUnder( go, orig ) ) return false;
			}
		}
		return true;
	}

	protected override void OnUpdate()
	{
		if ( _root is null || !_root.IsValid() || Vehicle == null || Vehicle.Suspension == null || Vehicle.Engine == null ) return;
		// orden de CarRenderConn::Update: UpdateTires (salto de ruedas) -> ... -> UpdateRenderMatrix
		_motion?.BeginFrame( Time.Delta );
		UpdateWheels( Time.Delta );
		_motion?.EndFrame( Time.Delta, _body, i => _wheelPos[i], i => _wheelRadius[i] );

		// CarRenderInfo::UpdateLightStateTextures (PC @ 00737e30): BRAKELIGHT_ON si la luz de freno está encendida y no
		// rota (bits LIGHT_LBRAKE/RBRAKE/CBRAKE de mLights, que pone PVehicle::OnTaskFX = MWCarLights.BrakeOn, también
		// en los clientes). La reversa no cambia texturas en el juego: solo enciende sus flares (MWCarLights).
		// Tipo Prefab: en vez de cambiar la textura se prende el objeto BRAKELIGHT_ON (lo que el autor ponga ahí).
		if ( _brakeLights is not null || _brakeOnObject is not null )
		{
			bool brake = _lights != null ? _lights.BrakeOn : Vehicle.Engine.Controls.Brake > 0f;
			if ( _brakeLights is not null ) _brakeLights.MaterialOverride = brake ? _brakeOn : null;
			if ( _brakeOnObject is not null && _brakeOnObject.IsValid() && _brakeOnObject.Enabled != brake ) _brakeOnObject.Enabled = brake;
		}
	}

	/// <summary>CarRenderConn: posición, compresión, giro y dirección de cada rueda.</summary>
	void UpdateWheels( float dt )
	{
		var susp = Vehicle?.Suspension;
		for ( int i = 0; i < 4; i++ )
		{
			var w = _wheels[i];
			if ( w is null ) continue;
			var off = _info.TireOffsets[RenderIndex[i]];

			float renderRadius = MathF.Max( off[3], 0.1f ); // Tweak_MinRenderTireRadius
			float z = off[2] + renderRadius;
			if ( susp is not null )
			{
				var tire = susp.Tires[i];
				// DrawCar.cpp: compresión del paquete = compresión - altura de manejo + radio físico;
				// UpdateTires (PC @ 00746750): + (radio de render - radio físico) + TireOffsets.z (+ salto de rueda)
				float compression = tire.Compression - susp.GetRideHeight( i ) + tire.Radius;
				compression += renderRadius - tire.Radius;
				// .csx: Breen no asigna float? a float ("Cannot assign Nullable`1 to Single"): sin ?. ni ??
				if ( _motion != null ) compression += _motion.GetTireHopCompression( i );
				z = off[2] + compression;
				// giro: dW = velocidad de la rueda / radio de render · dT, limitado a 17° por cuadro
				float speed = susp.GetWheelAngularVelocity( i ) * tire.Radius;
				float dW = Math.Clamp( speed / renderRadius * dt, -17f.DegreeToRadian(), 17f.DegreeToRadian() );
				_roll[i] = (_roll[i] + dW) % MathF.Tau;
			}

			// tuneo 05: el kit corre las ruedas hacia afuera (CarRenderInfo::UpdateWheelYRenderOffset, KitWheelOffsetFront/Rear)
			float y = off[1];
			float kit = _kitWheelOffset[i < 2 ? 0 : 1];
			y += y >= 0f ? kit : -kit;
			_wheelPos[i] = new Vector3( off[0], y, z );
			_wheelRadius[i] = renderRadius;
			w.LocalPosition = _wheelPos[i] * MWSpace.MetersToInches;
			float steer = susp is not null && i < 2 ? -susp.GetWheelSteerDegrees( i ) : 0f;
			w.LocalRotation = Rotation.FromYaw( steer ) * Rotation.FromPitch( _roll[i].RadianToDegree() );
		}
	}
}

public sealed class MWModelInfo
{
	public string Mesh { get; set; }
	public List<float[]> TireOffsets { get; set; }
	public float[] BoundsMin { get; set; }
	public float[] BoundsMax { get; set; }
	/// <summary>Tarea 19: marcador FRONT/REAR_BRAKE (m) que ya lleva horneado el freno de serie [delante, detrás].</summary>
	public float[] BrakeMarkerY { get; set; }
	public string BrakeLightOff { get; set; }
	public string BrakeLightOn { get; set; }
	/// <summary>Marcadores de las piezas del auto (tools/make_car_model.py).</summary>
	public List<MWMarker> Markers { get; set; }
	/// <summary>Geometría de choque del juego (tools/collision_geom.py, tarea 14; la usa MWVehicle).</summary>
	public MWCollisionGeomData Collision { get; set; }
}

/// <summary>Tipo Prefab, tuneo 05: objetos de una pieza en el prefab (originales, no se mueven) y sus copias locales.</summary>
public sealed class MWPrefabPartObjects
{
	public List<GameObject> Originals { get; set; } = new List<GameObject>();
	public List<GameObject> Copies { get; set; } = new List<GameObject>();
}

/// <summary>Tipo Prefab, tuneo 05: un objeto marcador del prefab (original) y su nombre de MW.</summary>
public sealed class MWPrefabMarkerSource
{
	public string Name { get; set; }
	public GameObject Object { get; set; }
}

/// <summary>
/// Ranura MwMesh (tools/make_mwm_json.py). Formato 2 (tarea 15): índice con Data = PNG de datos y, en cada grupo, NV/NI/VOff/
/// IOff/Pos/Uv/VC/Color; V, C, I se llenan al decodificar (MWCarModel.DecodeGroup). Formato viejo (autos publicados antes de
/// la tarea 15): sin Data y con V, C, I en el JSON.
/// </summary>
public sealed class MWMwmFile
{
	public int Format { get; set; }
	/// <summary>Formato 2: ruta del PNG con los datos binarios (null en el formato viejo).</summary>
	public string Data { get; set; }
	public int Width { get; set; }
	public List<MWMwmPart> Parts { get; set; }
}

public sealed class MWMwmPart
{
	public string Name { get; set; }
	public List<MWMwmGroup> Groups { get; set; }
}

public sealed class MWMwmGroup
{
	public string Material { get; set; }
	/// <summary>Por vértice: pos(3) normal(3) uv(2).</summary>
	public float[] V { get; set; }
	/// <summary>Color RGBA por vértice (uint32).</summary>
	public uint[] C { get; set; }
	public int[] I { get; set; }
	/// <summary>Formato 2: vértices e índices del grupo.</summary>
	public int NV { get; set; }
	public int NI { get; set; }
	/// <summary>Formato 2: primer píxel de los vértices y de los índices en el PNG de datos.</summary>
	public int VOff { get; set; }
	public int IOff { get; set; }
	/// <summary>Formato 2: cuantización de la posición: mínimo x, y, z y paso x, y, z.</summary>
	public float[] Pos { get; set; }
	/// <summary>Formato 2: cuantización de la UV: mínimo u, v y paso u, v.</summary>
	public float[] Uv { get; set; }
	/// <summary>Formato 2: color por vértice en el PNG (si no, Rgba para todo el grupo; no se llama Color para no tapar el tipo).</summary>
	public bool VC { get; set; }
	public uint Rgba { get; set; }
}


