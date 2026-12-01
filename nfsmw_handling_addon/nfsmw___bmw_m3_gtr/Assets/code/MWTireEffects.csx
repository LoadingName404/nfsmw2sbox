using System;
using System.Collections.Generic;

/// <summary>
/// Humo y marcas de neumáticos como en NFS:MW (World/CarRenderConn.cpp: TireState::DoFX / DoSkids,
/// World/Skids.cpp). Usa los emisores y umbrales reales de attributes.bin (tools/make_fx.py).
/// </summary>
[Title( "MW Tire Effects" )]
[Category( "NFSMW" )]
[Icon( "blur_on" )]
public sealed class MWTireEffects : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public string FxFile { get; set; } = "data/fx/tirefx_bmwm3gtre46.json";
	[Property] public ScriptResource FxData { get; set; }

	/// <summary>Superficie del juego para todas las ruedas (por ahora no hay mapeo de materiales de s&box).</summary>
	[Property] public string Surface { get; set; } = "asphalt";
	[Property] public bool Raining { get; set; }

	/// <summary>Tramos de marcas (de hasta 8 segmentos) antes de borrar el más viejo. World.cpp: InitSkids(128) (512 en drift).</summary>
	[Property] public int MaxSkidSets { get; set; } = 128;

	/// <summary>
	/// Multiplica el alfa de las marcas. La textura trae el alfa x2 (convención 0x80 = 1.0 del motor de MW: el ePoly
	/// lleva color 0x80808080). Si en el juego de PC las marcas se ven más claras, probar 0.5 (= sin el x2).
	/// </summary>
	[Property, Range( 0, 1 )] public float SkidOpacity { get; set; } = 1f;

	[Property] public bool Smoke { get; set; } = true;
	[Property] public bool SkidMarks { get; set; } = true;

	// CarRenderConn.cpp
	const float MinimumSkidWidthScale = 0.3f;
	const float MinimumSkidIntensityScale = 0.3f;

	TireFxData _data;
	Dictionary<string, MWParticleRenderer> _renderers = new Dictionary<string, MWParticleRenderer>();
	TireFxWheel[] _wheels = new TireFxWheel[4];
	List<SkidSet> _skidSets = new List<SkidSet>(); // SkidSetList (índice 0 = cabeza); LinkedList no existe en .csx
	List<SkidSet> _visibleTmp = new List<SkidSet>();
	List<SkidSet> _hiddenTmp = new List<SkidSet>();
	Material _skidMaterial;



	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		_data = TireFxData.Load( FxData, FxFile );
		// shaders/line.shader con SKID_ROAD: textura x color de vértice, sin luz, mezcla alfa (TEXBLEND_BLEND)
		_skidMaterial = Material.Load( "mw_addon/skid_road.vmat" );
		for ( int i = 0; i < 4; i++ ) _wheels[i] = new TireFxWheel();
		SetSurface( Surface );
	}

	protected override void OnDestroy()
	{
		foreach ( var r in _renderers.Values ) r.GameObject.Destroy();
		foreach ( var s in _skidSets ) s.Delete();
		_renderers.Clear();
		_skidSets.Clear();
	}

	/// <summary>TireState::SetSurface.</summary>
	public void SetSurface( string surface )
	{
		Surface = surface;
		SurfaceFx s = null;
		if ( _data.Surfaces.ContainsKey( surface ) ) s = _data.Surfaces[surface];
		else if ( _data.Surfaces.ContainsKey( "default" ) ) s = _data.Surfaces["default"];
		if ( s == null ) return;

		int idx( List<TireEffectRecord> l ) => Raining && l.Count > 1 ? 1 : 0;
		foreach ( var w in _wheels )
		{
			w.Slip = MakeEffect( s.Slip.Count > 0 ? s.Slip[idx( s.Slip )] : null );
			w.Slide = MakeEffect( s.Slide.Count > 0 ? s.Slide[idx( s.Slide )] : null );
			w.Drive = MakeEffect( s.Drive.Count > 0 ? s.Drive[idx( s.Drive )] : null );
		}
	}

	TireFxEffect MakeEffect( TireEffectRecord rec )
	{
		var e = new TireFxEffect();
		if ( rec is null || rec.Group is null || !_data.Groups.ContainsKey( rec.Group ) ) return e;
		var g = _data.Groups[rec.Group];
		e.Group = rec.Group;
		e.Min = rec.Min;
		e.Max = rec.Max;

		bool setRanges = g.IntensityRanges.Count == g.Emitters.Count;
		for ( int i = 0; i < g.Emitters.Count; i++ )
		{
			var r = GetRenderer( g.Emitters[i] );
			if ( r is null ) continue;
			var inst = new MWEmitterInstance { Renderer = r };
			if ( setRanges )
			{
				var range = g.IntensityRanges[i];
				float lo = range[0], hi = range[1];
				if ( lo >= hi ) { lo = 0f; hi = 1f; }
				inst.MinIntensity = lo;
				inst.MaxIntensity = hi;
			}
			e.Emitters.Add( inst );
		}
		return e;
	}

	/// <summary>System.IO.Path no está disponible en .csx.</summary>
	static string FileNameWithoutExtension( string path )
	{
		if ( path == null ) return "";
		int slash = System.Math.Max( path.LastIndexOf( '/' ), path.LastIndexOf( (char)92 ) );
		string name = path.Substring( slash + 1 );
		int dot = name.LastIndexOf( '.' );
		return dot > 0 ? name.Substring( 0, dot ) : name;
	}

	MWParticleRenderer GetRenderer( string emitter )
	{
		if ( _renderers.ContainsKey( emitter ) ) return _renderers[emitter];
		if ( !_data.Emitters.ContainsKey( emitter ) ) return null;
		var def = _data.Emitters[emitter];
		MWParticleRenderer r;
		var spriteName = FileNameWithoutExtension( def.Sprite );
		bool additive = _data.Sprites.ContainsKey( spriteName ) && _data.Sprites[spriteName].Additive;
		r = new MWParticleRenderer( Scene, emitter, def, additive );
		_renderers[emitter] = r;
		return r;
	}

	protected override void OnUpdate()
	{
		if ( _data is null || Vehicle?.Suspension is null ) return;

		float dt = Time.Delta;
		var susp = Vehicle.Suspension;
		var carRot = Vehicle.WorldRotation;
		var carVel = Vehicle.Components.Get<Rigidbody>()?.Velocity ?? Vector3.Zero;
		var carVelMps = carVel * MWSpace.InchesToMeters;
		float carSpeed = carVelMps.Length;
		var car = _data.Car ?? new CarFx();

		for ( int i = 0; i < 4; i++ )
		{
			var tire = susp.Tires[i];
			var w = _wheels[i];
			int axle = i / 2;
			var ground = MWSpace.ToSbox( tire.Position );
			if ( !tire.IsOnGround ) continue;

			// DrawCar.cpp: skid = |vel. lateral|, slip = |slip| - tolerado
			float skid = MathF.Abs( tire.LateralSpeed );
			float slip = MathF.Abs( tire.Slip );
			slip = slip > tire.MaxSlip ? slip - tire.MaxSlip : 0f;

			if ( Smoke )
			{
				float slipRatio = slip * car.SlipFX[axle];
				float skidRatio = skid * car.SkidFX[axle];
				UpdateEffect( w.Slip, slipRatio, dt, ground, carRot, carVelMps );
				UpdateEffect( w.Slide, skidRatio, dt, ground, carRot, carVelMps );
				UpdateEffect( w.Drive, carSpeed, dt, ground, carRot, carVelMps );
			}
		}

		foreach ( var r in _renderers.Values ) r.Update( dt );
		if ( SkidMarks ) TouchVisibleSkids();
	}

	/// <summary>
	/// Marcas: parte de CarRenderConn::Update (~l.960). En el juego corre en cada cuadro con la posición de render de
	/// la rueda, que cambia en todos los cuadros. Aquí la posición de la rueda solo cambia en el paso de física (60 Hz):
	/// en OnUpdate saldrían cuadros con mTirePos − mPrevTirePos = 0, que bNormalize convierte en (1, 0, 0) y la marca
	/// se cruza. APROXIMACIÓN: se hace una vez por paso de física.
	/// </summary>
	protected override void OnFixedUpdate()
	{
		if ( _data is null || Vehicle?.Suspension is null ) return;
		var susp = Vehicle.Suspension;
		var carRot = Vehicle.WorldRotation;
		var car = _data.Car ?? new CarFx();

		for ( int i = 0; i < 4; i++ )
		{
			var tire = susp.Tires[i];
			var w = _wheels[i];
			var tirePos = MWSpace.ToSbox( tire.Position );

			if ( !SkidMarks || !tire.IsOnGround || !w.HasPrev )
			{
				// CarRenderConn::Update: KillSkids (mPrevTirePos se actualiza igual)
				w.Skids.MakeNoSkid();
			}
			else
			{
				// DrawCar.cpp: skid = |vel. lateral|, slip = |slip| - tolerado
				float skid = MathF.Abs( tire.LateralSpeed );
				float slip = MathF.Abs( tire.Slip );
				slip = slip > tire.MaxSlip ? slip - tire.MaxSlip : 0f;

				float sk = MathF.Max( MathF.Abs( skid * 0.05f ) - 0.1f, 0f );
				float sl = MathF.Max( MathF.Abs( slip * 0.2f ) - 0.1f, 0f );
				float skidmarkIntensity = MathF.Sqrt( sk * sk + sl * sl );
				if ( skidmarkIntensity > 0f ) DoSkids( w, i, skidmarkIntensity, tirePos - w.PrevPos, tirePos, carRot, car.TireSkidWidth[i] );
				else w.Skids.MakeNoSkid(); // KillSkids
			}

			w.PrevPos = tirePos;
			w.HasPrev = true;
		}
	}

	/// <summary>TireState::TireFxEffect::Update.</summary>
	static void UpdateEffect( TireFxEffect e, float value, float dt, Vector3 ground, Rotation orient, Vector3 carVel )
	{
		if ( e is null || e.Emitters.Count == 0 ) return;
		float intensity = U.Ramp( value, e.Min, e.Max );
		if ( intensity <= 0f )
		{
			foreach ( var em in e.Emitters ) em.Accumulation = 0f;
			return;
		}
		foreach ( var em in e.Emitters ) em.Spawn( dt, intensity, ground, orient, carVel );
	}

	// ------------------------------------------------------------------ marcas
	/// <summary>
	/// TireState::DoSkids (World/CarRenderConn.cpp ~l.275; PC @ 00745580). Los ejes del mundo de bWare (x adelante,
	/// y izquierda, z arriba, metros) son los de s&box salvo la unidad, así que se calcula en metros con ejes de s&box.
	/// <paramref name="tirePos"/> = mTirePos (centro de la rueda, pulgadas), <paramref name="deltaPosIn"/> = mTirePos − mPrevTirePos.
	/// </summary>
	void DoSkids( TireFxWheel w, int i, float intensity, Vector3 deltaPosIn, Vector3 tirePos, Rotation carRot, float skidWidth )
	{
		// mWPos.OnValidFace(): el triángulo bajo la rueda (WWorldPos::Update) = traza hacia abajo desde la rueda
		var face = Scene.Trace.Ray( tirePos + Vector3.Up * (0.5f * MWSpace.MetersToInches), tirePos - Vector3.Up * (2f * MWSpace.MetersToInches) )
			.IgnoreGameObjectHierarchy( Vehicle.GameObject )
			.Run();
		if ( !face.Hit || !(intensity > MinimumSkidWidthScale) || !(skidWidth > 0f) )
		{
			w.Skids.MakeNoSkid();
			return;
		}

		var dpos = deltaPosIn * MWSpace.InchesToMeters;
		var pos = tirePos * MWSpace.InchesToMeters; // WorldMatrix.v3

		var deltaPos = BNormalize( new Vector3( -dpos.y, dpos.x, 0f ), 1f );

		// WorldMatrix = bodymatrix * tirematrix; tire_direction = WorldMatrix * (0,1,0) = eje lateral de la rueda
		// (la rueda delantera gira con eRotateZ( -steer ) en CarRenderConn; el giro de rodadura es sobre ese mismo eje)
		var tireDirection = carRot.Left;
		if ( i < 2 ) tireDirection = (carRot * Rotation.FromYaw( -Vehicle.Suspension.GetWheelSteerDegrees( i ) )).Left;

		float skidDot = MathF.Abs( Vector3.Dot( tireDirection, deltaPos ) );
		float skidWidthScale = skidDot;
		if ( skidWidthScale < 0.5f ) skidWidthScale = 0.5f;
		float halfSkidWidth = skidWidth * skidWidthScale * 0.5f;

		deltaPos = BNormalize( deltaPos, halfSkidWidth );

		var rightPoint = pos + deltaPos;
		var leftPoint = pos - deltaPos;
		float rightElevation = HeightAtPoint( face, rightPoint );
		float leftElevation = HeightAtPoint( face, leftPoint );

		var skidCentre = new Vector3( pos.x, pos.y, (rightElevation + leftElevation) * 0.5f );
		deltaPos = deltaPos.WithZ( rightElevation * 0.5f - leftElevation * 0.5f );
		deltaPos = BNormalize( deltaPos, halfSkidWidth );

		float skidIntensityScale = skidDot * intensity;
		if ( skidIntensityScale < MinimumSkidIntensityScale ) skidIntensityScale = MinimumSkidIntensityScale;

		w.Skids.MakeSkid( this, skidCentre, deltaPos, skidIntensityScale );
	}

	/// <summary>bNormalize( dest, v, length ) de PC (@ 0045f510): un vector nulo da (length, 0, 0).</summary>
	static Vector3 BNormalize( Vector3 v, float length )
	{
		float len = v.Length / length;
		if ( len != 0f ) return v * (1f / len);
		return new Vector3( length, 0f, 0f );
	}

	/// <summary>
	/// WWorldPos::HeightAtPoint (PC @ 00768200): altura del plano del triángulo bajo la rueda en (x, y) del punto
	/// (metros, ejes de s&box).
	/// </summary>
	static float HeightAtPoint( SceneTraceResult face, Vector3 pt )
	{
		var p0 = face.HitPosition * MWSpace.InchesToMeters;
		var n = face.Normal;
		if ( n.z == 0f ) return p0.z;
		return p0.z - ((pt.x - p0.x) * n.x + (pt.y - p0.y) * n.y) / n.z;
	}

	/// <summary>
	/// CreateNewSkidSet (Skids.cpp; PC @ 0072f030). SkidSetList: el nuevo va a la cabeza (índice 0) y, con el pool
	/// lleno, se borra la cola. RenderSkids pasa a la cabeza cada tramo que dibuja, así que la cola es el tramo que
	/// hace más tiempo que no se ve (ver <see cref="TouchVisibleSkids"/>).
	/// </summary>
	public SkidSet CreateNewSkidSet( SkidMaker maker, Vector3 pos, Vector3 delta, float intensity )
	{
		while ( _skidSets.Count >= MaxSkidSets && _skidSets.Count > 0 )
		{
			var old = _skidSets[_skidSets.Count - 1];
			_skidSets.RemoveAt( _skidSets.Count - 1 );
			old.Delete();
		}
		var set = new SkidSet( _skidMaterial, SkidOpacity, maker, pos, delta, intensity );
		_skidSets.Insert( 0, set );
		return set;
	}

	/// <summary>
	/// RenderSkids (Skids.cpp; PC @ 007267c0): cada tramo visible (GetVisibleState de su caja) se dibuja y pasa a la
	/// cabeza de SkidSetList. La reducción de intensidad por tamaño en pantalla no actúa en la práctica: PC llama a
	/// eView::GetPixelSize( distancia, 1.0 ) con los argumentos al revés (radio = distancia, distancia = 1), que da
	/// distancia * H (o 2 * H a más de 2 m), siempre > 10 píxeles salvo a menos de 10/H metros de la cámara. Por eso
	/// el alfa no se reduce nunca y no se porta.
	/// APROXIMACIÓN: la visibilidad es "la caja está delante de la cámara local" (no el frustum exacto del juego);
	/// solo decide qué tramo se borra primero.
	/// </summary>
	void TouchVisibleSkids()
	{
		var cam = Scene.Camera;
		if ( cam is null || _skidSets.Count == 0 ) return;
		var camPos = cam.WorldPosition;
		var camFwd = cam.WorldRotation.Forward;
		// cada visible se quita y se pone en la cabeza en orden de recorrido: quedan al revés, delante del resto
		_visibleTmp.Clear();
		_hiddenTmp.Clear();
		foreach ( var s in _skidSets )
		{
			if ( s.IsVisibleFrom( camPos, camFwd ) ) _visibleTmp.Add( s );
			else _hiddenTmp.Add( s );
		}
		if ( _visibleTmp.Count == 0 ) return;
		_visibleTmp.Reverse();
		_skidSets.Clear();
		_skidSets.AddRange( _visibleTmp );
		_skidSets.AddRange( _hiddenTmp );
	}
}

/// <summary>World/Skids.cpp: SkidMaker (PC @ 0072f120). Une los puntos de una rueda en tramos (SkidSet).</summary>
public sealed class SkidMaker
{
	public SkidSet Set;

	/// <summary>pCar es nullptr desde TireState::DoSkids, así que no se mira la distancia al auto.</summary>
	public void MakeSkid( MWTireEffects owner, Vector3 pos, Vector3 delta, float intensity )
	{
		if ( Set is null )
		{
			Set = owner.CreateNewSkidSet( this, pos, delta, intensity );
		}
		else if ( Set.AddSegment( pos, delta, intensity ) != 0 )
		{
			// tramo lleno: el siguiente empieza en el último punto (GetLastPoints / GetLastIntensity)
			var last = Set.LastSegment;
			float lastIntensity = last.Intensity * (1f / 255f);
			Set.FinishedAddingSkids();
			var next = owner.CreateNewSkidSet( this, last.Position, last.GetDelta(), lastIntensity );
			next.AddSegment( pos, delta, intensity );
			Set = next;
		}
	}

	public void MakeNoSkid() { if ( Set != null ) Set.FinishedAddingSkids(); }
}

/// <summary>
/// World/Skids.cpp: SkidSet (PC: AddSegment @ 0072b780, Render @ 00722140). Hasta 8 SkidSegment; cada uno guarda el
/// centro (metros, ejes de s&box = mundo de bWare), el medio ancho cuantizado a 1/64 m en int8 y la intensidad en byte.
/// Render dibuja un ePoly por par de segmentos (ver Rebuild).
/// En .csx no hay SceneWorld / SceneLineObject: cada tramo es un GameObject con una malla (Model.Builder) y el
/// material mw_addon/skid_road.vmat (shaders/line.shader, que hace lo mismo que el ePoly: textura x color de vértice,
/// sin luz, mezcla alfa).
/// </summary>
public sealed class SkidSet
{
	const int MaxSkidSegmentsPerSkidSet = 8;
	const float SkidWayTooCurvyFactor = 0.2f;
	const float SkidTooCurvyFactor = 0.002f;
	const float SkidExtraHeight = 0.05f; // SkidSet::Render: extra_height

	GameObject _go;
	ModelRenderer _mr;
	Material _material;
	float _opacity = 1f; // MWTireEffects.SkidOpacity
	SkidSegment[] _segments = new SkidSegment[8];
	int _numSkidSegments;
	Vector3 _lastNormal;
	float _lastSegmentLength;
	SkidMaker _skidMaker;
	BBox _bbox; // pulgadas (para la visibilidad)

	public SkidSegment LastSegment => _segments[_numSkidSegments - 1];

	public SkidSet( Material material, float opacity, SkidMaker maker, Vector3 pos, Vector3 delta, float intensity )
	{
		_skidMaker = maker;
		_material = material;
		_opacity = opacity;
		_go = new Sandbox.GameObject( true, "skid" );
		_go.Flags |= GameObjectFlags.NotSaved;
		// multijugador 01: objeto visual local de cada cliente (no viaja en la red ni lo borra una actualización de red)
		_go.Flags |= GameObjectFlags.NotNetworked;
		_go.NetworkMode = NetworkMode.Never;
		_mr = _go.Components.Create<ModelRenderer>();
		_mr.RenderType = ModelRenderer.ShadowRenderType.Off;
		_mr.Enabled = false;
		var p = pos * MWSpace.MetersToInches;
		_bbox = new BBox( p, p );
		AddSegment( pos, delta, intensity );
	}

	/// <summary>SkidSet::AddSegment. Devuelve 1 si el tramo está lleno.</summary>
	public int AddSegment( Vector3 position, Vector3 deltaPosition, float intensity )
	{
		var newSegmentNormal = Vector3.Zero;
		float length = 0f;
		if ( _numSkidSegments > 0 )
		{
			var newSegmentForward = position - _segments[_numSkidSegments - 1].Position;
			length = newSegmentForward.Length;
			newSegmentNormal = Normalize( newSegmentForward );
		}

		bool expandLastSkidSegment = false;
		if ( _numSkidSegments > 1 )
		{
			float error = 1f - Vector3.Dot( newSegmentNormal, _lastNormal );
			float newSegmentLength = _lastSegmentLength + length;
			if ( error > SkidWayTooCurvyFactor )
			{
				FinishedAddingSkids();
				return 0;
			}
			if ( newSegmentLength < 0.25f ) expandLastSkidSegment = true;
			if ( error < SkidTooCurvyFactor ) expandLastSkidSegment = true;
			if ( newSegmentLength > 3f ) expandLastSkidSegment = false;
		}

		if ( !expandLastSkidSegment && _numSkidSegments == MaxSkidSegmentsPerSkidSet ) return 1;

		SkidSegment seg;
		if ( expandLastSkidSegment )
		{
			seg = _segments[_numSkidSegments - 1];
			_lastSegmentLength += length;
		}
		else
		{
			seg = new SkidSegment();
			_segments[_numSkidSegments] = seg;
			_numSkidSegments++;
			if ( _numSkidSegments > 1 ) _lastNormal = newSegmentNormal;
			_lastSegmentLength = length;
		}

		seg.SetPoints( position, deltaPosition );
		// SetIntensity( (uchar)( intensity * 255 ) ): PC hace __ftol2 y guarda el byte bajo, así que más de 1.0 da
		// la vuelta (1.1 -> 280 -> 24) en vez de limitarse.
		seg.Intensity = ((int)(intensity * 255f)) & 0xFF;

		_bbox = _bbox.AddPoint( position * MWSpace.MetersToInches );
		Rebuild();
		return 0;
	}

	/// <summary>bNormalize( dest, v ) de PC: un vector nulo da (1, 0, 0).</summary>
	static Vector3 Normalize( Vector3 v )
	{
		float len = v.Length;
		if ( len != 0f ) return v * (1f / len);
		return new Vector3( 1f, 0f, 0f );
	}

	/// <summary>SkidSet::FinishedAddingSkids: la rueda deja de alimentar este tramo.</summary>
	public void FinishedAddingSkids()
	{
		if ( _skidMaker is null ) return;
		_skidMaker.Set = null;
		_skidMaker = null;
	}

	/// <summary>Para RenderSkids (ver MWTireEffects.TouchVisibleSkids).</summary>
	public bool IsVisibleFrom( Vector3 camPos, Vector3 camFwd )
	{
		if ( _numSkidSegments < 2 ) return false;
		var c = _bbox.Center;
		float r = _bbox.Size.Length * 0.5f;
		return Vector3.Dot( c - camPos, camFwd ) > -r;
	}

	/// <summary>
	/// SkidSet::Render: por cada par de segmentos un ePoly con
	///   Vertices[0] = izq(n), [1] = izq(n+1), [2] = der(n+1), [3] = der(n) (GetEndPoints: izq = pos + delta),
	///   z + 0.05 m, UV (0,0) (1,0) (1,1) (0,1) (ePoly::ePoly: u a lo largo, v a lo ancho; la textura se repite una
	///   vez por segmento), color 0x808080 y alfa = intensidad del segmento.
	/// La textura skid_road_rot.png está transpuesta (ancho = v del juego, alto = u), así que aquí la coordenada x
	/// de la malla es v (0 a la izquierda, 1 a la derecha) y la y es u (= índice del segmento).
	/// Color 0x80 = 1.0 en el motor de MW (x2): el color del vértice va blanco y el x2 del alfa ya está en la textura.
	/// </summary>
	void Rebuild()
	{
		if ( !_mr.IsValid() ) return;
		if ( _numSkidSegments < 2 ) { _mr.Enabled = false; return; }
		var verts = new List<Vertex>();
		var idx = new List<int>();
		var lift = Vector3.Up * (SkidExtraHeight * MWSpace.MetersToInches);
		var p0 = _segments[0].Position * MWSpace.MetersToInches;
		var bbox = new BBox( p0, p0 );
		for ( int n = 0; n < _numSkidSegments; n++ )
		{
			var s = _segments[n];
			var pos = s.Position * MWSpace.MetersToInches;
			var d = s.GetDelta() * MWSpace.MetersToInches;
			var left = pos + d + lift;
			var right = pos - d + lift;
			var fwd = n + 1 < _numSkidSegments ? _segments[n + 1].Position - s.Position : s.Position - _segments[n - 1].Position;
			var tangent = fwd.Normal;
			var col = new Color32( (byte)255, (byte)255, (byte)255, (byte)(int)(s.Intensity * _opacity) );
			verts.Add( new Vertex( left, Vector3.Up, tangent, new Vector4( 0f, n, 0f, 0f ) ) { Color = col } );
			verts.Add( new Vertex( right, Vector3.Up, tangent, new Vector4( 1f, n, 0f, 0f ) ) { Color = col } );
			bbox = bbox.AddPoint( left ).AddPoint( right );
		}
		for ( int n = 0; n < _numSkidSegments - 1; n++ )
		{
			int a = n * 2;
			// ePoly en abanico: izq(n), izq(n+1), der(n+1) / izq(n), der(n+1), der(n)
			idx.Add( a ); idx.Add( a + 2 ); idx.Add( a + 3 );
			idx.Add( a ); idx.Add( a + 3 ); idx.Add( a + 1 );
		}
		var mesh = new Mesh( _material );
		mesh.CreateVertexBuffer<Vertex>( verts.Count, verts ); // en .csx solo acepta List
		mesh.CreateIndexBuffer( idx.Count, idx );
		mesh.Bounds = bbox;
		_mr.Model = Model.Builder.AddMesh( mesh ).Create();
		_mr.Enabled = true;
		// Si no, el motor la trata como opaca: entra al pase de profundidad, el piso no se dibuja debajo y la marca
		// se mezcla contra el cielo (se ve azulada).
		var so = _mr.SceneObject;
		if ( so != null )
		{
			so.Flags.IsOpaque = false;
			so.Flags.IsTranslucent = true;
		}
	}

	public void Delete()
	{
		// ~SkidSet: si una rueda lo sigue alimentando, MakeNoSkid
		FinishedAddingSkids();
		if ( _go.IsValid() ) _go.Destroy();
	}
}

/// <summary>
/// World/Skids.hpp: SkidSegment (0x10 bytes). Position en float; DeltaPosition = (int8)(int)( delta * 64 )
/// (SetPoints), se lee como delta / 64 (GetPoints / GetEndPoints); Intensity en byte.
/// </summary>
public sealed class SkidSegment
{
	public Vector3 Position;
	public int Dx, Dy, Dz;
	public int Intensity;

	public void SetPoints( Vector3 position, Vector3 deltaPosition )
	{
		Position = position;
		Dx = ToInt8( (int)(deltaPosition.x * 64f) );
		Dy = ToInt8( (int)(deltaPosition.y * 64f) );
		Dz = ToInt8( (int)(deltaPosition.z * 64f) );
	}

	/// <summary>static_cast a signed char: se queda el byte bajo con signo.</summary>
	static int ToInt8( int v )
	{
		int b = v & 0xFF;
		return b >= 128 ? b - 256 : b;
	}

	public Vector3 GetDelta() => new Vector3( Dx * (1f / 64f), Dy * (1f / 64f), Dz * (1f / 64f) );
}

public sealed class TireFxEffect
{
	public string Group;
	public float Min, Max;
	public List<MWEmitterInstance> Emitters = new List<MWEmitterInstance>();
}

public sealed class TireFxWheel
{
	public TireFxEffect Slip, Slide, Drive;
	public SkidMaker Skids = new SkidMaker();
	public Vector3 PrevPos;
	public bool HasPrev;
}

