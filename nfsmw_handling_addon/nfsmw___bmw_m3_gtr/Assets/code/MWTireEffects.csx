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

	/// <summary>Tramos de marcas (de hasta 8 segmentos) antes de borrar el más viejo. World.cpp: 128 (512 en drift).</summary>
	[Property] public int MaxSkidSets { get; set; } = 128;

	/// <summary>
	/// Multiplica el alfa de las marcas. La textura ya trae el alfa x2 (convención PS2, 0x80 = 1.0); si en el juego
	/// de PC las marcas se ven más claras, probar 0.5 (= sin el x2).
	/// </summary>
	[Property, Range( 0, 1 )] public float SkidOpacity { get; set; } = 1f;

	[Property] public bool Smoke { get; set; } = true;
	[Property] public bool SkidMarks { get; set; } = true;

	// CarRenderConn.cpp
	const float MinimumSkidWidthScale = 0.3f;
	const float MinimumSkidIntensityScale = 0.3f;
	const float SkidHeight = 0.02f; // metros sobre el suelo (el juego usa 0.05)

	TireFxData _data;
	Dictionary<string, MWParticleRenderer> _renderers = new Dictionary<string, MWParticleRenderer>();
	TireFxWheel[] _wheels = new TireFxWheel[4];
	List<SkidSet> _skidSets = new List<SkidSet>(); // en Code/MW es LinkedList (no disponible en .csx)
	Material _skidMaterial;



	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		_data = TireFxData.Load( FxData, FxFile );
		// como TrailRenderer: copia del material de líneas con nuestra textura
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

			if ( !tire.IsOnGround )
			{
				w.Skids.MakeNoSkid();
				w.HasPrev = false;
				continue;
			}

			// DrawCar.cpp: skid = |vel. lateral|, slip = |slip| - tolerado
			float skid = MathF.Abs( tire.LateralSpeed );
			float slip = MathF.Abs( tire.Slip );
			slip = slip > tire.MaxSlip ? slip - tire.MaxSlip : 0f;

			if ( SkidMarks ) DoSkids( w, i, skid, slip, ground, carRot, car );

			if ( Smoke )
			{
				float slipRatio = slip * car.SlipFX[axle];
				float skidRatio = skid * car.SkidFX[axle];
				UpdateEffect( w.Slip, slipRatio, dt, ground, carRot, carVelMps );
				UpdateEffect( w.Slide, skidRatio, dt, ground, carRot, carVelMps );
				UpdateEffect( w.Drive, carSpeed, dt, ground, carRot, carVelMps );
			}

			w.PrevPos = ground;
			w.HasPrev = true;
		}

		foreach ( var r in _renderers.Values ) r.Update( dt );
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
	/// <summary>TireState::DoSkids.</summary>
	void DoSkids( TireFxWheel w, int i, float skid, float slip, Vector3 ground, Rotation carRot, CarFx car )
	{
		float s1 = MathF.Max( MathF.Abs( skid * 0.05f ) - 0.1f, 0f );
		float s2 = MathF.Max( MathF.Abs( slip * 0.2f ) - 0.1f, 0f );
		float intensity = MathF.Sqrt( s1 * s1 + s2 * s2 );

		float skidWidth = car.TireSkidWidth[i];
		if ( intensity <= MinimumSkidWidthScale || skidWidth <= 0f || !w.HasPrev )
		{
			w.Skids.MakeNoSkid();
			return;
		}

		// perpendicular al movimiento de la rueda
		var delta = (ground - w.PrevPos).WithZ( 0 );
		if ( delta.Length < 0.0001f ) return;
		var perp = new Vector3( -delta.y, delta.x, 0 ).Normal;

		var tireSide = carRot.Left;
		if ( i < 2 )
		{
			float steer = Vehicle.Suspension.GetWheelSteerDegrees( i );
			tireSide = (carRot * Rotation.FromYaw( -steer )).Left;
		}
		float skidDot = MathF.Abs( Vector3.Dot( tireSide, perp ) );
		float halfWidth = skidWidth * MathF.Max( skidDot, 0.5f ) * 0.5f * MWSpace.MetersToInches;

		// el juego guarda la intensidad como byte (intensity * 255); se limita a 1
		float alpha = Math.Clamp( MathF.Max( skidDot * intensity, MinimumSkidIntensityScale ), 0f, 1f );
		var centre = ground + Vector3.Up * (SkidHeight * MWSpace.MetersToInches);
		w.Skids.MakeSkid( this, centre, perp * halfWidth, alpha * SkidOpacity );
	}

	public SkidSet CreateNewSkidSet( SkidMaker maker, Vector3 pos, Vector3 side, float intensity )
	{
		while ( _skidSets.Count >= MaxSkidSets )
		{
			var old = _skidSets[0];
			_skidSets.RemoveAt( 0 );
			old.Delete();
		}
		var set = new SkidSet( Scene, _skidMaterial, maker, pos, side, intensity );
		_skidSets.Add( set );
		return set;
	}
}

/// <summary>World/Skids.cpp: SkidMaker. Une los puntos de una rueda en tramos (SkidSet).</summary>
public sealed class SkidMaker
{
	public SkidSet Set;

	public void MakeSkid( MWTireEffects owner, Vector3 pos, Vector3 side, float intensity )
	{
		if ( Set is null )
		{
			Set = owner.CreateNewSkidSet( this, pos, side, intensity );
		}
		else if ( Set.AddSegment( pos, side, intensity ) != 0 )
		{
			// tramo lleno: el siguiente empieza en el último punto para que la marca sea continua
			var last = Set.LastPoint;
			Set.FinishedAddingSkids();
			var next = owner.CreateNewSkidSet( this, last.Position, last.Side, last.Intensity );
			next.AddSegment( pos, side, intensity );
			Set = next;
		}
	}

	public void MakeNoSkid() { if ( Set != null ) Set.FinishedAddingSkids(); }
}

/// <summary>
/// World/Skids.cpp: SkidSet. Hasta 8 segmentos; cada punto tiene centro, medio ancho y la intensidad, que es el
/// alfa del vértice (SkidSet::Render) y se interpola a lo largo del segmento. La textura se repite una vez por
/// segmento (cada ePoly del juego va de 0 a 1).
/// </summary>
public sealed class SkidSet
{

	const int MaxSegments = 8;
	const float SkidWayTooCurvyFactor = 0.2f;
	const float SkidTooCurvyFactor = 0.002f;
	const float MinSegmentLength = 0.25f; // metros
	const float MaxSegmentLength = 3f;

	GameObject _go;
	ModelRenderer _mr;
	Material _material;
	SkidPoint[] _points = new SkidPoint[MaxSegments];
	int _count;
	Vector3 _lastNormal;
	float _lastSegmentLength; // metros
	SkidMaker _maker;

	public SkidPoint LastPoint => _points[_count - 1];

	/// <summary>
	/// En .csx no hay SceneWorld / SceneLineObject (Code/MW), y los enums de LineRenderer (FaceMode) no se pueden
	/// nombrar: cada tramo es un GameObject con una malla plana (Model.Builder) y el material mw_addon/skid_road.vmat.
	/// APROXIMACIÓN: la intensidad va como alfa del color de vértice y además como Tint del tramo (promedio), por si
	/// el shader no usa el color de vértice.
	/// </summary>
	public SkidSet( Scene scene, Material material, SkidMaker maker, Vector3 pos, Vector3 side, float intensity )
	{
		_maker = maker;
		_material = material;
		_go = new Sandbox.GameObject( true, "skid" );
		_go.Flags |= GameObjectFlags.NotSaved;
		_mr = _go.Components.Create<ModelRenderer>();
		_mr.RenderType = ModelRenderer.ShadowRenderType.Off;
		AddSegment( pos, side, intensity );
	}

	/// <summary>SkidSet::AddSegment. Devuelve 1 si el tramo está lleno.</summary>
	public int AddSegment( Vector3 pos, Vector3 side, float intensity )
	{
		Vector3 normal = Vector3.Zero;
		float length = 0f;
		if ( _count > 0 )
		{
			var fwd = pos - _points[_count - 1].Position;
			length = fwd.Length * MWSpace.InchesToMeters;
			normal = fwd.Normal;
		}

		bool expand = false;
		if ( _count > 1 )
		{
			float error = 1f - Vector3.Dot( normal, _lastNormal );
			float newLength = _lastSegmentLength + length;
			if ( error > SkidWayTooCurvyFactor )
			{
				FinishedAddingSkids();
				return 0;
			}
			if ( newLength < MinSegmentLength ) expand = true;
			if ( error < SkidTooCurvyFactor ) expand = true;
			if ( newLength > MaxSegmentLength ) expand = false;
		}

		if ( !expand && _count == MaxSegments ) return 1;

		int idx;
		if ( expand )
		{
			idx = _count - 1;
			_lastSegmentLength += length;
		}
		else
		{
			idx = _count++;
			if ( _count > 1 ) _lastNormal = normal;
			_lastSegmentLength = length;
		}

		_points[idx] = new SkidPoint { Position = pos, Side = side, Intensity = intensity };
		Rebuild();
		return 0;
	}

	/// <summary>SkidSet::FinishedAddingSkids: la rueda deja de alimentar este tramo.</summary>
	public void FinishedAddingSkids()
	{
		if ( _maker is null ) return;
		_maker.Set = null;
		_maker = null;
	}

	void Rebuild()
	{
		if ( !_mr.IsValid() ) return;
		if ( _count < 2 ) { _mr.Enabled = false; return; }
		var verts = new Vertex[_count * 2];
		var idx = new int[(_count - 1) * 6];
		float sum = 0f;
		var bbox = new BBox( _points[0].Position, _points[0].Position );
		for ( int n = 0; n < _count; n++ )
		{
			var p = _points[n];
			var fwd = n + 1 < _count ? (_points[n + 1].Position - p.Position).Normal : (p.Position - _points[n - 1].Position).Normal;
			var col = new Color32( (byte)255, (byte)255, (byte)255, (byte)(System.Math.Clamp( p.Intensity, 0f, 1f ) * 255f) );
			// la textura se repite una vez por segmento (cada ePoly del juego va de 0 a 1): v = índice del punto
			verts[n * 2] = new Vertex( p.Position - p.Side, Vector3.Up, fwd, new Vector4( 0f, n, 0f, 0f ) ) { Color = col };
			verts[n * 2 + 1] = new Vertex( p.Position + p.Side, Vector3.Up, fwd, new Vector4( 1f, n, 0f, 0f ) ) { Color = col };
			bbox = bbox.AddPoint( p.Position - p.Side ).AddPoint( p.Position + p.Side );
			sum += p.Intensity;
		}
		for ( int n = 0; n < _count - 1; n++ )
		{
			int a = n * 2, k = n * 6;
			idx[k] = a; idx[k + 1] = a + 2; idx[k + 2] = a + 1;
			idx[k + 3] = a + 1; idx[k + 4] = a + 2; idx[k + 5] = a + 3;
		}
		var mesh = new Mesh( _material );
		mesh.CreateVertexBuffer<Vertex>( verts.Length, new List<Vertex>( verts ) ); // en .csx solo acepta List
		mesh.CreateIndexBuffer( idx.Length, new List<int>( idx ) );
		mesh.Bounds = bbox;
		_mr.Model = Model.Builder.AddMesh( mesh ).Create();
		_mr.Tint = Color.White.WithAlpha( System.Math.Clamp( sum / _count, 0f, 1f ) );
		_mr.Enabled = true;
	}

	public void Delete()
	{
		FinishedAddingSkids();
		if ( _go.IsValid() ) _go.Destroy();
	}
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

public sealed class SkidPoint
{
	public Vector3 Position;
	public Vector3 Side;
	public float Intensity;
}

