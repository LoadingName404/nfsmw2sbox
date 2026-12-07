using System;
using System.Collections.Generic;

/// <summary>
/// Efectos visuales de los choques (tarea 05): chispas, polvo y restos. Port de:
/// - Effects / EffectsCar (Physics/Behaviors/Effects.cpp): OnCollision → OnHit*/OnScrape* (World, Object, Ground) y,
///   con más de 2 ruedas en el suelo, OnBottomOut/OnBottomScrape para los golpes de la panza. DoHit dispara un efecto
///   una vez (Sim::Effect::Fire) si |v de cierre|² &gt; 1 (Tweak_MinSpeedForImpacts) con intensidad
///   rampa(impulso, Min, Max); DoScrape mantiene un efecto continuo mientras dure el roce (se pausa 0,2 s después del
///   último) con intensidad (|v de deslizamiento| − Min)/(Max − Min) limitada a 0,1..1.
/// - EffectLookup::Init: el registro de la superficie "default" y, si hay, el de la superficie o de su cadena de padres.
/// - World_OneShotEffect / WorldEffectConn::Update (World/WorldConn.cpp): intensidad de emisores =
///   clamp(EmitterQuadratic(|magnitud|), 0, 1), corte por VisualCullDist a la cámara, matriz = giro mínimo de arriba a la
///   normal en el punto, velocidad heredada = velocidad del auto × InheritVelocity.
/// - EmitterControl::Update (Ecstasy/EmitterSystem.cpp): retardo, ciclos on/off y one-shot por emisor
///   (<see cref="MWFxEmitter"/>). Partículas: MWParticleRenderer.
/// Datos: data/fx/collisionfx_&lt;auto&gt;.json (tools/make_fx.py).
///
/// Red: los choques se detectan en el host (MWVehicle); los golpes se mandan a todos por RPC y el roce va en [Sync].
/// APROXIMACIONES: superficies fijas (suelo = asphalt, pared = concrete, auto = carbody; falta mapear las de s&box,
/// tarea 04); texturas animadas: un cuadro al azar por tanda de partículas (no se anima durante la vida); sin la prueba
/// IsCloseEnough del EmitterSystem (solo VisualCullDist).
/// </summary>
[Title( "MW Collision FX" )]
[Category( "NFSMW" )]
[Icon( "flare" )]
public sealed class MWCollisionFx : Component
{
	[Property] public MWVehicle Vehicle { get; set; }

	/// <summary>Efecto de roce activo (Effects::mScrape), lo escribe el host.</summary>
	[Sync] public string NetScrapeEffect { get; set; }
	[Sync] public bool NetScraping { get; set; }
	[Sync] public Vector3 NetScrapePos { get; set; }     // s&box, pulgadas
	[Sync] public Vector3 NetScrapeNormal { get; set; }  // s&box
	[Sync] public float NetScrapeIntensity { get; set; } // |magnitud| del Sim::Effect

	MWCollisionFxData _data;
	Dictionary<string, List<MWParticleRenderer>> _renderers = new Dictionary<string, List<MWParticleRenderer>>();
	List<MWFxGroup> _oneShots = new List<MWFxGroup>();
	MWFxGroup _scrape;
	string _scrapeName;
	float _scrapeTimeOut;
	Random _rng = new Random();
	Vector3 _lastPos;
	bool _hasLastPos;
	Vector3 _velMps; // velocidad del auto (s&box, m/s) medida por cuadro

	/// <summary>Datos de collisionfx (tarea 05: MWCollisionSound lee los AudioFX de cada efecto).</summary>
	public MWCollisionFxData Data => _data;
	/// <summary>Oyentes de cada golpe (World_OneShotEffect, en todos los clientes), antes de los cortes visuales.</summary>
	public List<Action<MWCollisionFxHit>> HitListeners = new List<Action<MWCollisionFxHit>>();
	/// <summary>Velocidad del auto medida por cuadro (s&amp;box, m/s).</summary>
	public Vector3 VelocityMps => _velMps;

	/// <summary>Golpes disparados desde que apareció el auto (depuración).</summary>
	public int HitCount { get; private set; }
	/// <summary>Último efecto de golpe (depuración).</summary>
	public string LastHitEffect { get; private set; }
	/// <summary>Partículas vivas (depuración).</summary>
	public int LiveGroups => _oneShots.Count + (_scrape != null ? 1 : 0);

	const float Tweak_MinSpeedForImpacts = 1f;      // Effects.cpp
	const float ENABLE_ROLL_STOPS_THRESHOLD = 0.2f; // VehicleSystem

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		string fx = MWCarDefinition.SlotOf( this, "CollisionFx" );
		if ( fx == null ) { Enabled = false; return; }
		_data = Json.Deserialize<MWCollisionFxData>( fx );
		if ( Vehicle != null ) Vehicle.CollisionListeners.Add( OnCollision );
	}

	protected override void OnDestroy()
	{
		if ( Vehicle != null ) Vehicle.CollisionListeners.Remove( OnCollision );
		foreach ( var list in _renderers.Values )
			foreach ( var r in list ) r.GameObject.Destroy();
		_renderers.Clear();
	}

	// ------------------------------------------------------------------ host: Effects / EffectsCar
	/// <summary>Effects::OnCollision (oyente de MWVehicle, en el host).</summary>
	void OnCollision( MWCollisionInfo c )
	{
		if ( _data is null || IsProxy ) return;
		if ( c.Type == MWCollisionInfo.WORLD )
		{
			DoHit( c.OtherSurface, c.ImpulseA, c.Position, c.ClosingVel, c.Normal, "OnHitWorld" );
			DoScrape( c.OtherSurface, c.Position, c.SlidingVel, c.Normal, "OnScrapeWorld" );
		}
		if ( c.Type == MWCollisionInfo.OBJECT )
		{
			DoHit( c.OtherSurface, c.ImpulseA, c.Position, c.ClosingVel, c.Normal, "OnHitObject" );
			DoScrape( c.OtherSurface, c.Position, c.SlidingVel, c.Normal, "OnScrapeObject" );
		}
		if ( c.Type == MWCollisionInfo.GROUND )
		{
			// EffectsCar::OnHitGround / OnScrapeGround: con más de 2 ruedas en el suelo y el suelo "debajo", es la panza
			var body = Vehicle.Body;
			if ( Vehicle.Suspension != null && Vehicle.Suspension.NumWheelsOnGround > 2 && MWV3.Dot( body.Matrix.Up, c.Normal ) > ENABLE_ROLL_STOPS_THRESHOLD )
			{
				var pt = body.Matrix.Position - body.Matrix.Up * body.Dimension.y - body.Matrix.Forward * (body.Dimension.z * 0.75f);
				DoHit( c.OtherSurface, -MWV3.Dot( c.ClosingVel, c.Normal ), pt, c.ClosingVel, c.Normal, "OnBottomOut" );
				DoScrape( c.OtherSurface, pt, c.SlidingVel, c.Normal, "OnBottomScrape" );
				return;
			}
			DoHit( c.OtherSurface, c.ImpulseA, c.Position, c.ClosingVel, c.Normal, "OnHitGround" );
			DoScrape( c.OtherSurface, c.Position, c.SlidingVel, c.Normal, "OnScrapeGround" );
		}
	}

	/// <summary>EffectLookup::Init + Find: registro de "default" y luego el primero de la cadena de la superficie.</summary>
	MWEffectLinkage Lookup( string action, string surface )
	{
		if ( !_data.Actions.ContainsKey( action ) ) return null;
		var list = _data.Actions[action];
		MWEffectLinkage rec = Find( list, "default" );
		List<string> chain = null;
		if ( surface != null && _data.Surfaces.ContainsKey( surface ) ) chain = _data.Surfaces[surface].Chain;
		if ( chain == null )
		{
			chain = new List<string>();
			if ( surface != null ) chain.Add( surface );
		}
		foreach ( var s in chain )
		{
			var r = Find( list, s );
			if ( r != null ) return r;
		}
		return rec;
	}

	static MWEffectLinkage Find( List<MWEffectLinkage> list, string surface )
	{
		foreach ( var r in list ) if ( r.Surface == surface ) return r;
		return null;
	}

	/// <summary>Effects::DoHit: velocity = velocidad de cierre, impact = impulso (m/s).</summary>
	bool DoHit( string surface, float impact, Vector3 positionMW, Vector3 velocity, Vector3 normalMW, string action )
	{
		if ( velocity.LengthSquared <= Tweak_MinSpeedForImpacts ) return false;
		var rec = Lookup( action, surface );
		if ( rec == null || rec.Effect == null ) return false;
		float intensity = MWU.Ramp( impact, rec.Min, rec.Max );
		if ( intensity <= 0f ) return false;
		HitCount++;
		LastHitEffect = rec.Effect;
		// Sim::Effect::Fire(effect, position, normal × intensity): la magnitud viaja como normal + largo
		FireHit( rec.Effect, MWSpace.ToSbox( positionMW ), MWSpace.DirToSbox( normalMW ), intensity );
		return true;
	}

	/// <summary>Effects::DoScrape: velocity = velocidad de deslizamiento.</summary>
	bool DoScrape( string surface, Vector3 positionMW, Vector3 velocity, Vector3 normalMW, string action )
	{
		float speed = velocity.Length;
		if ( speed <= 1f ) return false;
		var rec = Lookup( action, surface );
		if ( rec == null || rec.Effect == null || speed < rec.Min || rec.Max <= rec.Min )
		{
			NetScraping = false; // mScrape.Pause(true)
			return false;
		}
		float intensity = (speed - rec.Min) / (rec.Max - rec.Min);
		NetScrapeEffect = rec.Effect;
		NetScrapePos = MWSpace.ToSbox( positionMW );
		NetScrapeNormal = MWSpace.DirToSbox( normalMW );
		NetScrapeIntensity = MWU.Clamp( intensity, 0.1f, 1f );
		NetScraping = true;
		_scrapeTimeOut = 0.2f;
		return true;
	}

	protected override void OnFixedUpdate()
	{
		// Effects::OnTaskSimulate: el roce se pausa 0,2 s después del último DoScrape
		if ( IsProxy || !NetScraping ) return;
		_scrapeTimeOut -= Time.Delta;
		if ( _scrapeTimeOut < 0f ) NetScraping = false;
	}

	// ------------------------------------------------------------------ todos: World_OneShotEffect / WorldEffectConn
	[Rpc.Broadcast]
	void FireHit( string effect, Vector3 posInches, Vector3 normal, float magnitude )
	{
		if ( _data is null || !_data.Effects.ContainsKey( effect ) ) return;
		if ( HitListeners.Count > 0 )
		{
			var hit = new MWCollisionFxHit { Effect = effect, Position = posInches, Normal = normal, Magnitude = magnitude };
			foreach ( var l in HitListeners ) l( hit );
		}
		var e = _data.Effects[effect];
		if ( DistanceToView( posInches ) > e.VisualCullDist ) return;
		float ei = SolveEffectQuadratic( magnitude, e.EmitterQuadratic );
		if ( ei <= 0f || e.Group == null ) return;
		var g = MakeGroup( e.Group, true );
		if ( g == null ) return;
		g.Intensity = ei;
		g.Position = posInches;
		g.Orient = UpTo( normal );
		g.InheritVel = _velMps * e.InheritVelocity;
		_oneShots.Add( g );
	}

	protected override void OnUpdate()
	{
		if ( _data is null ) return;
		float dt = Time.Delta;
		if ( dt <= 0f ) return;

		var pos = WorldPosition;
		_velMps = _hasLastPos ? (pos - _lastPos) * MWSpace.InchesToMeters / dt : Vector3.Zero;
		_lastPos = pos;
		_hasLastPos = true;

		UpdateScrape( dt );

		for ( int i = _oneShots.Count - 1; i >= 0; i-- )
		{
			var g = _oneShots[i];
			g.Update( dt );
			if ( g.Finished ) _oneShots.RemoveAt( i );
		}

		foreach ( var list in _renderers.Values )
			foreach ( var r in list ) r.Update( dt );
	}

	/// <summary>WorldEffectConn::Update del efecto de roce.</summary>
	void UpdateScrape( float dt )
	{
		string name = NetScraping ? NetScrapeEffect : null;
		if ( name != null && name != _scrapeName )
		{
			// Sim::Effect::Set con otro efecto: conexión nueva (las partículas vivas siguen en sus renderizadores)
			_scrapeName = name;
			_scrape = _data.Effects.ContainsKey( name ) && _data.Effects[name].Group != null ? MakeGroup( _data.Effects[name].Group, false ) : null;
		}
		if ( name == null || _scrape == null ) return; // pausado: EmitterGroup::Disable

		var e = _data.Effects[_scrapeName];
		float ei = SolveEffectQuadratic( NetScrapeIntensity, e.EmitterQuadratic );
		if ( ei > 0f && DistanceToView( NetScrapePos ) < e.VisualCullDist )
		{
			_scrape.Intensity = ei;
			_scrape.Position = NetScrapePos;
			_scrape.Orient = UpTo( NetScrapeNormal );
			_scrape.InheritVel = _velMps * e.InheritVelocity;
			_scrape.Update( dt );
		}
	}

	/// <summary>SolveEffectQuadratic: A + Bx + Cx² + Dx³ limitado a 0..1.</summary>
	static float SolveEffectQuadratic( float x, float[] q )
	{
		float y = q[0] + q[1] * x + q[2] * x * x + q[3] * x * x * x;
		return MWU.Clamp( y, 0f, 1f );
	}

	/// <summary>Sound::DistanceToView en metros (cámara local).</summary>
	float DistanceToView( Vector3 posInches )
	{
		var cam = Scene.Camera;
		if ( cam == null ) return 0f;
		return (cam.WorldPosition - posInches).Length * MWSpace.InchesToMeters;
	}

	/// <summary>UQuat::BuildDeltaAxis(arriba, normal): giro mínimo que lleva el eje Z (arriba) a la normal.</summary>
	static Rotation UpTo( Vector3 n )
	{
		float len = n.Length;
		if ( len < 1e-6f ) return Rotation.Identity;
		n = n / len;
		var axis = Vector3.Cross( Vector3.Up, n );
		float s = axis.Length;
		float c = n.z;
		if ( s < 1e-6f ) return c >= 0f ? Rotation.Identity : Rotation.FromAxis( Vector3.Forward, 180f );
		return Rotation.FromAxis( axis / s, MathF.Atan2( s, c ) * (180f / MathF.PI) );
	}

	/// <summary>gEmitterSystem.CreateEmitterGroup: un MWFxEmitter por emisor del grupo, con su rango de intensidad.</summary>
	MWFxGroup MakeGroup( string name, bool oneShot )
	{
		if ( !_data.Groups.ContainsKey( name ) ) return null;
		var gd = _data.Groups[name];
		var g = new MWFxGroup();
		bool setRanges = gd.IntensityRanges.Count == gd.Emitters.Count;
		for ( int i = 0; i < gd.Emitters.Count; i++ )
		{
			string en = gd.Emitters[i];
			if ( !_data.Emitters.ContainsKey( en ) ) continue;
			var rs = GetRenderers( en );
			if ( rs.Count == 0 ) continue;
			var em = new MWFxEmitter();
			em.Def = _data.Emitters[en];
			em.Renderers = rs;
			em.OneShot = oneShot || em.Def.IsOneShot != 0;
			em.Rng = _rng;
			if ( setRanges )
			{
				float lo = gd.IntensityRanges[i][0], hi = gd.IntensityRanges[i][1];
				if ( lo >= hi ) { lo = 0f; hi = 1f; }
				em.MinIntensity = lo;
				em.MaxIntensity = hi;
			}
			g.Emitters.Add( em );
		}
		return g;
	}

	/// <summary>Un renderizador por emisor (o por cuadro si la textura es animada).</summary>
	List<MWParticleRenderer> GetRenderers( string emitter )
	{
		if ( _renderers.ContainsKey( emitter ) ) return _renderers[emitter];
		var list = new List<MWParticleRenderer>();
		var def = _data.Emitters[emitter];
		string sprite = def.Sprite ?? "";
		int slash = sprite.LastIndexOf( '/' );
		string spriteName = sprite.Substring( slash + 1 ).Replace( ".png", "" );
		bool additive = _data.Sprites.ContainsKey( spriteName ) && _data.Sprites[spriteName].Additive;
		if ( def.Frames != null && def.Frames.Count > 0 )
		{
			// MWParticleRenderer solo lee Sprite en el constructor
			foreach ( var f in def.Frames )
			{
				def.Sprite = f;
				list.Add( new MWParticleRenderer( Scene, emitter, def, additive ) );
			}
			def.Sprite = sprite;
		}
		else list.Add( new MWParticleRenderer( Scene, emitter, def, additive ) );
		_renderers[emitter] = list;
		return list;
	}
}

/// <summary>Un golpe (Sim::Effect::Fire): efecto, posición (s&amp;box, pulgadas), normal (s&amp;box) y magnitud.</summary>
public sealed class MWCollisionFxHit
{
	public string Effect;
	public Vector3 Position;
	public Vector3 Normal;
	public float Magnitude;
}

/// <summary>EmitterGroup de un efecto de choque.</summary>
public sealed class MWFxGroup
{
	public List<MWFxEmitter> Emitters = new List<MWFxEmitter>();
	public float Intensity = 1f;
	public Vector3 Position;   // s&box, pulgadas
	public Rotation Orient = Rotation.Identity;
	public Vector3 InheritVel; // s&box, m/s

	/// <summary>Todos los emisores one-shot terminaron (ECS_OFF).</summary>
	public bool Finished
	{
		get
		{
			foreach ( var e in Emitters ) if ( !e.OneShot || e.State != MWFxEmitter.ECS_OFF ) return false;
			return true;
		}
	}

	/// <summary>EmitterGroup::Update: control de cada emisor y SpawnParticles(dt + rollover, intensidad).</summary>
	public void Update( float dt )
	{
		foreach ( var e in Emitters )
		{
			if ( e.ControlUpdate( dt ) && dt + e.Rollover > 0f )
				e.Spawn( dt + e.Rollover, Intensity, Position, Orient, InheritVel );
		}
	}
}

/// <summary>Emitter + EmitterControl (Ecstasy/EmitterSystem.cpp).</summary>
public sealed class MWFxEmitter
{
	public const int ECS_NOT_STARTED = 0;
	public const int ECS_DELAYING = 1;
	public const int ECS_ON_CYCLE = 2;
	public const int ECS_OFF_CYCLE = 3;
	public const int ECS_ON = 4;
	public const int ECS_OFF = 5;

	public MWEmitterFx Def;
	public List<MWParticleRenderer> Renderers;
	public bool OneShot;
	public float MinIntensity;
	public float MaxIntensity = 999999f;
	public int State;
	public float Time;
	public float Rollover;
	public float Accumulation;
	public Random Rng;

	float Rand( float range ) => (float)Rng.NextDouble() * range;

	/// <summary>EmitterControl::Update: devuelve si hay que generar partículas este paso (y deja el sobrante en Rollover).</summary>
	public bool ControlUpdate( float dt )
	{
		var d = Def;
		Rollover = 0f;
		float startDelay = d.StartDelay;
		if ( d.StartDelayRandomVariance != 0 ) startDelay = Rand( startDelay );
		bool hasStartDelay = startDelay != 0f;
		bool hasOnCycle = d.OnCycle != 0f || d.OnCycleVariance != 0f;
		bool hasOffCycle = d.OffCycle != 0f || d.OffCycleVariance != 0f;
		if ( hasOnCycle && !OneShot && !hasOffCycle ) hasOnCycle = false;

		switch ( State )
		{
			case ECS_NOT_STARTED:
				if ( hasStartDelay )
				{
					State = ECS_DELAYING;
					Time = startDelay - dt;
					return false;
				}
				if ( hasOnCycle )
				{
					State = ECS_ON_CYCLE;
					Time = d.OnCycle + Rand( d.OnCycleVariance ) - dt;
					if ( Time < 0f ) Time = 0f;
					return true;
				}
				Time = 0f;
				State = ECS_ON;
				return true;
			case ECS_DELAYING:
				Time -= dt;
				if ( Time > 0f ) return false;
				Rollover = Time;
				if ( hasOnCycle )
				{
					State = ECS_ON_CYCLE;
					Time += d.OnCycle + Rand( d.OnCycleVariance );
					return true;
				}
				Time = 0f;
				State = ECS_ON;
				return true;
			case ECS_ON_CYCLE:
				Time -= dt;
				if ( Time > 0f ) return true;
				Rollover = Time + dt;
				if ( OneShot )
				{
					State = ECS_OFF;
					Time = 0f;
					return true;
				}
				State = ECS_OFF_CYCLE;
				Time += d.OffCycle + Rand( d.OffCycleVariance );
				return true;
			case ECS_OFF_CYCLE:
				Time -= dt;
				if ( Time > 0f ) return false;
				Rollover = Time;
				State = ECS_ON_CYCLE;
				Time += d.OnCycle + Rand( d.OnCycleVariance );
				return true;
			case ECS_ON:
				return true;
			default:
				return false;
		}
	}

	/// <summary>
	/// Emitter::SpawnParticles. Un one-shot sin ciclo genera de una vez lo de toda su vida (time_delta_to_use = life).
	/// Con textura animada se usa un cuadro al azar (o el 0 si no es aleatorio ni anima) por tanda.
	/// </summary>
	public void Spawn( float dt, float intensity, Vector3 pos, Rotation orient, Vector3 inheritVel )
	{
		if ( intensity <= 0f || intensity > MaxIntensity || intensity < MinIntensity ) return;
		var d = Def;
		bool hasOnCycle = d.OnCycle != 0f || d.OnCycleVariance != 0f;
		if ( OneShot && !hasOnCycle ) dt = d.Life - d.LifeVariance * d.Life;
		int frame = 0;
		if ( Renderers.Count > 1 && (d.RandomStartFrame != 0 || d.AnimFPS != 0) ) frame = Rng.Next( Renderers.Count );
		Accumulation = Renderers[frame].Spawn( dt, intensity, Accumulation, pos, orient, inheritVel );
	}
}

// ------------------------------------------------------------------ datos (tools/make_fx.py → collisionfx_<auto>.json)
public sealed class MWCollisionFxData
{
	public Dictionary<string, List<MWEffectLinkage>> Actions { get; set; } = new Dictionary<string, List<MWEffectLinkage>>();
	public Dictionary<string, MWCollisionEffect> Effects { get; set; } = new Dictionary<string, MWCollisionEffect>();
	public Dictionary<string, MWCollisionSurface> Surfaces { get; set; } = new Dictionary<string, MWCollisionSurface>();
	public Dictionary<string, MWGroupFx> Groups { get; set; } = new Dictionary<string, MWGroupFx>();
	public Dictionary<string, MWEmitterFx> Emitters { get; set; } = new Dictionary<string, MWEmitterFx>();
	public Dictionary<string, MWSpriteFx> Sprites { get; set; } = new Dictionary<string, MWSpriteFx>();
}

/// <summary>EffectLinkageRecord: superficie, colección effects, MinSpeed, MaxSpeed.</summary>
public sealed class MWEffectLinkage
{
	public string Surface { get; set; }
	public string Effect { get; set; }
	public float Min { get; set; }
	public float Max { get; set; }
}

/// <summary>Colección effects (Attrib::Gen::effects).</summary>
public sealed class MWCollisionEffect
{
	public float[] EmitterQuadratic { get; set; } = new float[] { 0f, 1f, 0f, 0f };
	public float[] AudioQuadratic { get; set; } = new float[] { 0f, 1f, 0f, 0f };
	public float VisualCullDist { get; set; }
	public float AudioCullDist { get; set; }
	public float InheritVelocity { get; set; }
	public string Group { get; set; }
	public Dictionary<string, MWCollisionAudioRef> Audio { get; set; } = new Dictionary<string, MWCollisionAudioRef>();
}

public sealed class MWCollisionAudioRef
{
	public string Class { get; set; }
	public string Collection { get; set; }
}

public sealed class MWCollisionSurface
{
	public List<string> Chain { get; set; } = new List<string>();
	public float WorldFriction { get; set; } = 1f;
	public float GroundFriction { get; set; } = 1f;
}
