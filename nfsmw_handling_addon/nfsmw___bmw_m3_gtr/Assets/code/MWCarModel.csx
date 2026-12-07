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

	protected override void OnAwake()
	{
		_wheels = new Sandbox.GameObject[4];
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
		if ( _info.Markers != null ) Markers = _info.Markers;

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
		var parts = ReadMwm( meshJson );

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
		AddPart( _body, "Body", parts, "body" );
		_brakeLights = AddPart( _body, "BrakeLights", parts, "brakelights" );
		if ( !string.IsNullOrEmpty( _info.BrakeLightOn ) ) _brakeOn = Material.Load( _info.BrakeLightOn );

		string[] names = new string[] { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };
		for ( int i = 0; i < 4; i++ )
		{
			bool left = i == 0 || i == 2;
			bool front = i < 2;
			var w = new Sandbox.GameObject( _root, true, names[i] );
			MakeLocal( w );
			AddPart( w, "Tire", parts, left ? "tire_left" : "tire_right" );
			AddPart( w, "Brake", parts, (front ? "brake_front_" : "brake_rear_") + (left ? "left" : "right") );
			_wheels[i] = w;
		}
		UpdateWheels( 0f );
	}

	/// <summary>Multijugador 01: objeto visual solo de este cliente (ver Build).</summary>
	static void MakeLocal( GameObject go )
	{
		go.Flags |= GameObjectFlags.NotSaved;
		go.Flags |= GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
	}

	ModelRenderer AddPart( GameObject parent, string name, Dictionary<string, Model> parts, string part )
	{
		if ( !parts.ContainsKey( part ) ) return null;
		var model = parts[part];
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
		foreach ( var n in names )
		{
			var all = new List<Sandbox.GameObject>();
			MWPrefabModel.FindAll( car, n, all );
			if ( all.Count > 1 ) repeated.Add( n );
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
		var union = new MWPartBounds();
		if ( body != null ) union.Union( MWPrefabModel.Bounds( car, body, exclude ) );
		var wheelBounds = new MWPartBounds[4];
		for ( int i = 0; i < 4; i++ )
		{
			if ( srcWheels[i] == null ) continue;
			wheelBounds[i] = MWPrefabModel.Bounds( car, srcWheels[i], null );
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

		// 7. marcadores (en cualquier nivel; normalmente hijos de Body)
		bool lights = false, pipes = false;
		foreach ( var n in markerNames )
		{
			var m = MWPrefabModel.Find( car, n );
			if ( m == null ) continue;
			var t = MWPrefabModel.RootLocal( car, m );
			Markers.Add( MWPrefabModel.Marker( n, new Transform( t.Position - origin, t.Rotation, t.Scale ) ) );
			if ( n.Contains( "EXHAUST" ) ) pipes = true; else lights = true;
		}
		_info.Markers = Markers;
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
	/// Lee el modelo y crea un Model por parte (una malla por material). En .csx no se pueden leer binarios: se usa
	/// la versión JSON del .mwm (tools/make_mwm_json.py) en mw_addon/&lt;archivo&gt;.mwm.json.
	/// </summary>
	static Dictionary<string, Model> ReadMwm( string json )
	{
		var result = new Dictionary<string, Model>();
		var data = Json.Deserialize<MWMwmFile>( json );
		if ( data == null || data.Parts == null ) throw new Exception( "no se pudo leer la ranura MwMesh" );

		foreach ( var part in data.Parts )
		{
			var builder = Model.Builder.WithName( part.Name );
			foreach ( var grp in part.Groups )
			{
				var mat = Material.Load( grp.Material );
				int nv = grp.C.Length;
				int ni = grp.I.Length;
				var v = grp.V;
				var verts = new Vertex[nv];
				var bbox = new BBox( Vector3.One * float.MaxValue, Vector3.One * float.MinValue );
				for ( int i = 0; i < nv; i++ )
				{
					int o = i * 8;
					var pos = new Vector3( v[o], v[o + 1], v[o + 2] );
					var nrm = new Vector3( v[o + 3], v[o + 4], v[o + 5] );
					uint c = grp.C[i];
					// tangente cualquiera perpendicular a la normal (el .mwm no trae): con (0,0,0) el sombreado da NaN y
					// la malla sale negra en algunas escenas (tarea 15, dentro de Sandbox)
					var tan = Vector3.Cross( nrm, MathF.Abs( nrm.z ) < 0.9f ? Vector3.Up : Vector3.Forward ).Normal;
					verts[i] = new Vertex( pos, nrm, tan, new Vector4( v[o + 6], v[o + 7], 0f, 0f ) )
					{
						Color = new Color32( (byte)(c & 255u), (byte)((c >> 8) & 255u), (byte)((c >> 16) & 255u), (byte)(c >> 24) )
					};
					bbox = bbox.AddPoint( pos );
				}

				var mesh = new Mesh( mat );
				mesh.CreateVertexBuffer<Vertex>( nv, new List<Vertex>( verts ) ); // en .csx solo acepta List
				mesh.CreateIndexBuffer( ni, new List<int>( grp.I ) );
				mesh.Bounds = bbox;
				builder.AddMesh( mesh );
			}
			result[part.Name] = builder.Create();
		}
		return result;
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

			_wheelPos[i] = new Vector3( off[0], off[1], z );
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
	public string BrakeLightOff { get; set; }
	public string BrakeLightOn { get; set; }
	/// <summary>Marcadores de las piezas del auto (tools/make_car_model.py).</summary>
	public List<MWMarker> Markers { get; set; }
}

/// <summary>Modelo .mwm en JSON (tools/make_mwm_json.py).</summary>
public sealed class MWMwmFile
{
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
}


