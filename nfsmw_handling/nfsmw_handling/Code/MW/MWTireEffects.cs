using System;
using System.Collections.Generic;
using MWHandling;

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
	readonly Dictionary<string, MWParticleRenderer> _renderers = new();
	readonly WheelFx[] _wheels = new WheelFx[4];
	readonly LinkedList<SkidSet> _skidSets = new();
	Material _skidMaterial;

	sealed class Effect
	{
		public string Group;
		public float Min, Max;
		public List<MWEmitterInstance> Emitters = new();
	}

	sealed class WheelFx
	{
		public Effect Slip, Slide, Drive;
		public SkidMaker Skids = new();
		public Vector3 PrevPos;
		public bool HasPrev;
	}

	protected override void OnStart()
	{
		Vehicle ??= Components.Get<MWVehicle>();
		_data = TireFxData.Load( FxFile );
		// como TrailRenderer: copia del material de líneas con nuestra textura
		_skidMaterial = Material.Load( "materials/default/default_line.vmat" ).CreateCopy();
		_skidMaterial.Set( "g_tColor", Texture.Load( "mw/textures/fx/skid_road_rot.png" ) );
		for ( int i = 0; i < 4; i++ ) _wheels[i] = new WheelFx();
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
		if ( !_data.Surfaces.TryGetValue( surface, out var s ) && !_data.Surfaces.TryGetValue( "default", out s ) ) return;

		int idx( List<TireEffectRecord> l ) => Raining && l.Count > 1 ? 1 : 0;
		foreach ( var w in _wheels )
		{
			w.Slip = MakeEffect( s.Slip.Count > 0 ? s.Slip[idx( s.Slip )] : null );
			w.Slide = MakeEffect( s.Slide.Count > 0 ? s.Slide[idx( s.Slide )] : null );
			w.Drive = MakeEffect( s.Drive.Count > 0 ? s.Drive[idx( s.Drive )] : null );
		}
	}

	Effect MakeEffect( TireEffectRecord rec )
	{
		var e = new Effect();
		if ( rec is null || rec.Group is null || !_data.Groups.TryGetValue( rec.Group, out var g ) ) return e;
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

	MWParticleRenderer GetRenderer( string emitter )
	{
		if ( _renderers.TryGetValue( emitter, out var r ) ) return r;
		if ( !_data.Emitters.TryGetValue( emitter, out var def ) ) return null;
		var spriteName = System.IO.Path.GetFileNameWithoutExtension( def.Sprite );
		bool additive = _data.Sprites.TryGetValue( spriteName, out var sp ) && sp.Additive;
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

	/// <summary>TireState::Effect::Update.</summary>
	static void UpdateEffect( Effect e, float value, float dt, Vector3 ground, Rotation orient, Vector3 carVel )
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
	void DoSkids( WheelFx w, int i, float skid, float slip, Vector3 ground, Rotation carRot, CarFx car )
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

	internal SkidSet CreateNewSkidSet( SkidMaker maker, Vector3 pos, Vector3 side, float intensity )
	{
		while ( _skidSets.Count >= MaxSkidSets )
		{
			var old = _skidSets.First.Value;
			_skidSets.RemoveFirst();
			old.Delete();
		}
		var set = new SkidSet( Scene.SceneWorld, _skidMaterial, maker, pos, side, intensity );
		_skidSets.AddLast( set );
		return set;
	}
}

/// <summary>World/Skids.cpp: SkidMaker. Une los puntos de una rueda en tramos (SkidSet).</summary>
sealed class SkidMaker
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

	public void MakeNoSkid() => Set?.FinishedAddingSkids();
}

/// <summary>
/// World/Skids.cpp: SkidSet. Hasta 8 segmentos; cada punto tiene centro, medio ancho y la intensidad, que es el
/// alfa del vértice (SkidSet::Render) y se interpola a lo largo del segmento. La textura se repite una vez por
/// segmento (cada ePoly del juego va de 0 a 1).
/// </summary>
sealed class SkidSet
{
	public struct Point
	{
		public Vector3 Position;
		public Vector3 Side;
		public float Intensity;
	}

	const int MaxSegments = 8;
	const float SkidWayTooCurvyFactor = 0.2f;
	const float SkidTooCurvyFactor = 0.002f;
	const float MinSegmentLength = 0.25f; // metros
	const float MaxSegmentLength = 3f;

	readonly SceneLineObject _so;
	readonly Point[] _points = new Point[MaxSegments];
	int _count;
	Vector3 _lastNormal;
	float _lastSegmentLength; // metros
	SkidMaker _maker;

	public Point LastPoint => _points[_count - 1];

	public SkidSet( SceneWorld world, Material material, SkidMaker maker, Vector3 pos, Vector3 side, float intensity )
	{
		_maker = maker;
		_so = new SceneLineObject( world )
		{
			Face = SceneLineObject.FaceMode.Normal,
			StartCap = SceneLineObject.CapStyle.None,
			EndCap = SceneLineObject.CapStyle.None,
			Opaque = false,
			Lighting = false,
			Smoothness = 0,
		};
		_so.Material = material;
		_so.Flags.CastShadows = false;
		_so.Attributes.SetComboEnum( "D_BLENDMODE", BlendMode.Normal );
		AddSegment( pos, side, intensity );
	}

	/// <summary>SkidSet::AddSegment. Devuelve 1 si el tramo está lleno.</summary>
	public int AddSegment( Vector3 pos, Vector3 side, float intensity )
	{
		Vector3 normal = default;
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

		_points[idx] = new Point { Position = pos, Side = side, Intensity = intensity };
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
		_so.Clear();
		if ( _count < 2 ) return;
		_so.StartLine();
		for ( int n = 0; n < _count; n++ )
		{
			ref var p = ref _points[n];
			var color = Color.White.WithAlpha( p.Intensity );
			_so.AddLinePoint( p.Position, Vector3.Up, color, p.Side.Length * 2f, n );
		}
		_so.EndLine();
	}

	public void Delete()
	{
		FinishedAddingSkids();
		if ( _so.IsValid() ) _so.Delete();
	}
}
