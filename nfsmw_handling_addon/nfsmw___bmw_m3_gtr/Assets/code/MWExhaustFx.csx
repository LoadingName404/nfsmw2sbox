using System;
using System.Collections.Generic;

/// <summary>
/// Llamas del escape (tarea 11). Port de CarRenderConn::UpdateEffects (PC @ 007561c0) para los efectos de escape
/// (mPipeEffects) y de VehicleRenderConn::Effect::Update (@ 00744a50):
///
/// - Un efecto por marcador EXHAUST / LEFT_EXHAUST / RIGHT_EXHAUST del modelo (CarRenderConn::OnLoaded con
///   EmitterPositionList[CARFXPOS_EXHAUST], CarRenderInfo::GetEmitterPositions). P. ej. en el M3 GTR los dos marcadores
///   están en el lado derecho (escape lateral): sale de los datos del modelo, no del código.
/// - Con nitro (Pkt_Car_Service.mNos) → grupo ecar.NOSEffect.
/// - Si no, con CF_BLOWOFF y mShifting != 0 (CarRenderConn::OnEvent E_UPSHIFT/E_DOWNSHIFT; decae en
///   UpdateEngineAnimation, ver MWBodyMotion) → el mismo grupo NOSEffect: son las llamas al cambiar de marcha. No es
///   azar: salen en cada cambio con más de 10 m/s y en 1.ª o más, durante ShiftAngle/ShiftSpeed s (0,28 s en el M3).
/// - Si no, se detiene (EmitterGroup::Disable: las partículas vivas terminan su vida).
///
/// La matriz del emisor es la del marcador × la matriz de render del auto (el pivote de la carrocería de
/// MWCarModel, que ya lleva el balanceo de MWBodyMotion). Partículas: MWParticleRenderer (EmitterSystem).
///
/// Red (multijugador 06): cada cliente lee nitro y cambio del motor (en los demás lo carga MWNetState) y dibuja.
/// </summary>
[Title( "MW Exhaust FX" )]
[Category( "NFSMW" )]
[Icon( "local_fire_department" )]
public sealed class MWExhaustFx : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public MWCarModel CarModel { get; set; }

	/// <summary>Pkt_Car_Service.mNos.</summary>
	public bool NosOn { get; private set; }
	/// <summary>CF_BLOWOFF && mShifting != 0.</summary>
	public bool BlowoffOn { get; private set; }

	MWCarFxData _data;
	MWBodyMotion _motion;
	List<MWExhaustPipe> _pipes = new List<MWExhaustPipe>();
	int _markersVersion;
	Dictionary<string, MWParticleRenderer> _renderers = new Dictionary<string, MWParticleRenderer>();
	Vector3 _lastPos;
	bool _hasLastPos;

	/// <summary>Cantidad de escapes encontrados en el modelo (depuración).</summary>
	public int PipeCount => _pipes.Count;
	/// <summary>Si los escapes están emitiendo este cuadro (depuración).</summary>
	public bool Emitting { get; private set; }

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( CarModel == null ) CarModel = Components.Get<MWCarModel>();
		_motion = Components.Get<MWBodyMotion>();
		string fx = MWCarDefinition.SlotOf( this, "CarFx" );
		if ( fx == null ) { Enabled = false; return; }
		_data = MWCarFxData.Load( fx );
		BuildPipes( CarModel != null ? CarModel.Markers : new List<MWMarker>() );
		_markersVersion = CarModel != null ? CarModel.MarkersVersion : 0;
	}

	/// <summary>Un escape por marcador EXHAUST/LEFT_EXHAUST/RIGHT_EXHAUST (tuneo 05: se rehace si el kit trae otros escapes).</summary>
	void BuildPipes( List<MWMarker> markers )
	{
		_pipes.Clear();
		// CARFXPOS_EXHAUST: {STRINGHASH_EXHAUST, STRINGHASH_LEFT_EXHAUST, STRINGHASH_RIGHT_EXHAUST}
		string group = _data.Car != null ? _data.Car.NOSEffect : null;
		foreach ( var m in markers )
		{
			if ( m.Name != "EXHAUST" && m.Name != "LEFT_EXHAUST" && m.Name != "RIGHT_EXHAUST" ) continue;
			var pipe = new MWExhaustPipe();
			pipe.Name = m.Name;
			pipe.Pos = m.Row( 3 );
			pipe.X = m.Row( 0 );
			pipe.Y = m.Row( 1 );
			pipe.Z = m.Row( 2 );
			pipe.Emitters = MakeGroup( group );
			_pipes.Add( pipe );
		}
	}

	protected override void OnDestroy()
	{
		foreach ( var r in _renderers.Values ) r.GameObject.Destroy();
		_renderers.Clear();
	}

	/// <summary>EmitterGroup::SetEmitters: rangos de intensidad (0..999999 si no hay uno por emisor).</summary>
	List<MWEmitterInstance> MakeGroup( string name )
	{
		var list = new List<MWEmitterInstance>();
		if ( name is null || !_data.Groups.ContainsKey( name ) ) return list;
		var g = _data.Groups[name];
		bool setRanges = g.IntensityRanges.Count == g.Emitters.Count;
		for ( int i = 0; i < g.Emitters.Count; i++ )
		{
			var r = GetRenderer( g.Emitters[i] );
			if ( r is null ) continue;
			var inst = new MWEmitterInstance { Renderer = r, MinIntensity = 0f, MaxIntensity = 999999f };
			if ( setRanges )
			{
				var range = g.IntensityRanges[i];
				float lo = range[0], hi = range[1];
				if ( lo >= hi ) { lo = 0f; hi = 1f; }
				inst.MinIntensity = lo;
				inst.MaxIntensity = hi;
			}
			list.Add( inst );
		}
		return list;
	}

	MWParticleRenderer GetRenderer( string emitter )
	{
		if ( _renderers.ContainsKey( emitter ) ) return _renderers[emitter];
		if ( !_data.Emitters.ContainsKey( emitter ) ) return null;
		var def = _data.Emitters[emitter];
		string sprite = def.Sprite ?? "";
		int slash = sprite.LastIndexOf( '/' );
		string spriteName = sprite.Substring( slash + 1 ).Replace( ".png", "" );
		bool additive = _data.Sprites.ContainsKey( spriteName ) && _data.Sprites[spriteName].Additive;
		var r = new MWParticleRenderer( Scene, emitter, def, additive );
		_renderers[emitter] = r;
		return r;
	}

	protected override void OnUpdate()
	{
		if ( _data is null ) return;
		if ( CarModel != null && CarModel.MarkersVersion != _markersVersion )
		{
			_markersVersion = CarModel.MarkersVersion;
			BuildPipes( CarModel.Markers );
		}

		// ---- Pkt_Car_Service.mNos y CF_BLOWOFF && mShifting != 0, en cada cliente. Multijugador 06: el nitro y la
		// marcha llegan a los demás por MWNetState.ApplyTo (NosOn, Gear) y MWBodyMotion saca mShifting del cambio de
		// marcha en cada cliente: no hacen falta [Sync] propios.
		if ( Vehicle != null && Vehicle.Engine != null )
		{
			NosOn = Vehicle.Engine.IsNOSEngaged;
			BlowoffOn = _data.Car != null && _data.Car.Blowoff && _motion != null && _motion.Shifting != 0f;
		}

		float dt = Time.Delta;
		if ( dt <= 0f ) return;

		// velocidad del auto (GetVelocity) para SetInheritVelocity. APROXIMACIÓN: se mide con la posición del objeto
		// por cuadro (también vale en los clientes que no simulan).
		var pos = WorldPosition;
		Vector3 velMps = _hasLastPos ? (pos - _lastPos) * MWSpace.InchesToMeters / dt : Vector3.Zero;
		_lastPos = pos;
		_hasLastPos = true;

		// TestVisibility(renderModifier · Tweak_MaxDistanceForVehicleEffects). APROXIMACIÓN: solo la distancia a la
		// cámara local (sin la prueba de visibilidad del cuadro anterior; renderModifier = 1).
		bool visible = true;
		var cam = Scene.Camera;
		if ( cam != null )
		{
			float dist = (cam.WorldPosition - pos).Length * MWSpace.InchesToMeters;
			visible = dist <= _data.MaxDistanceForVehicleEffects;
		}

		var pivot = CarModel != null ? CarModel.BodyPivot : null;
		bool on = visible && pivot != null && (NosOn || BlowoffOn);
		Emitting = on && _pipes.Count > 0;

		if ( on )
		{
			var tr = pivot.WorldTransform;
			foreach ( var p in _pipes )
			{
				// mLocalWorld = matriz del marcador × matriz de render (ejes del modelo = ejes locales de s&box)
				var worldPos = tr.PointToWorld( p.Pos * MWSpace.MetersToInches );
				var orient = tr.Rotation * Rotation.LookAt( p.X, p.Z );
				foreach ( var e in p.Emitters )
					e.Spawn( dt, 1f, worldPos, orient, velMps ); // Effect::Update(..., emitter_intensity = 1.0)
			}
		}

		// EmitterSystem::UpdateParticles: las partículas vivas siguen aunque el efecto se detenga
		foreach ( var r in _renderers.Values ) r.Update( dt );
	}
}

/// <summary>VehicleRenderConn::Effect de un escape: matriz del marcador y su grupo de emisores.</summary>
public sealed class MWExhaustPipe
{
	public string Name;
	public Vector3 Pos, X, Y, Z; // filas de la matriz del marcador (ejes del modelo, m)
	public List<MWEmitterInstance> Emitters = new List<MWEmitterInstance>();
}
