using System;
using System.Collections.Generic;

/// <summary>
/// Sonido de los choques (tarea 05). Port de:
/// - WorldConn.cpp: World_OneShotEffect (golpes) y WorldEffectConn::Update (roce): intensidad de audio =
///   SolveEffectQuadratic(|magnitud|, AudioQuadratic), corte por AudioCullDist a la cámara, ChooseAudioAttributes
///   (FRONT/REAR/TOP/BOTTOM/SIDE según la normal y la matriz del auto; si no hay, DEFAULT).
/// - SoundCollision.cpp: Sound::CollisionEvent (Play/PlayScrape, descripción SD_*, intensidad 0..127, InitAsImpact:
///   nivel = round(magnitud·(niveles−1)), variante = contador % cantidad, volumen del nivel; InitAsScrape: CSIS_EFFECT).
/// - STATEMGR_Collision.cpp: 10 estados; GetFreeState con prioridades (GetCollisionPriority).
/// - SFXObj_Collision.cpp: entradas del mezclador (0 dos autos, 1 auto/mundo, 2 "smokable", 4 intensidad·0xFF) solo en
///   el primer cuadro; salidas eVOL_COLLISION_* (volumen según el tipo, pitch, reverb); el roce se corta 0,25 s después
///   de que el evento deja de estar activo (SCRAPE_FADE_OUT_MS).
/// - STICH_PlayBack.cpp: cStichWrapper / cSampleWarpper (volumen y pitch locales con su azar, pitch × (4096 −
///   pitch del mezclador)/4096 al arrancar, volumen = local · volumen del evento en cada cuadro).
/// - Las muestras de un stitch suenan con el módulo AEMS_StichCollision: emulado (tools/aems_sim.py) solo espera
///   `Offset` ms (+40 ms de su grafo) y toca la muestra con ese pitch y volumen; aquí se hace eso sin correr el módulo.
/// - El roce corre el módulo real Csis::FX_Scrape (MWAems.csx, aems_fx_scrape.json) con las salidas del mezclador.
/// Datos: mw_addon/sound/collision_sound.json + aems_fx_scrape.json (tools/make_collision_sound.py).
/// Corre dentro del paso de 60 Hz de <see cref="MWCarSound"/> (UpdateParams antes del mezclador, ProcessUpdate después).
/// APROXIMACIONES: sin azimut/reverb/filtros (SoundHandle: 2D para quien maneja, 3D para los demás, como el resto del
/// auto); sin el stream "sweetener" de choques entre autos (EMomentStrm); sin la poda de golpes "smokable" repetidos
/// (no hay objetos rompibles); límite de 25 muestras por tipo (Prune) no portado.
/// </summary>
[Title( "MW Collision Sound" )]
[Category( "NFSMW" )]
[Icon( "volume_up" )]
public sealed class MWCollisionSound : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public MWCollisionFx Fx { get; set; }
	[Property] public MWCarSound CarSound { get; set; }
	[Property] public MWSandboxCar SandboxCar { get; set; }
	[Property] public string SoundFile { get; set; } = "mw_addon/sound/collision_sound.json";
	[Property] public ScriptResource SoundData { get; set; }
	[Property] public string ScrapeModuleFile { get; set; } = "mw_addon/sound/aems_fx_scrape.json";
	[Property] public ScriptResource ScrapeModuleData { get; set; }
	[Property, Range( 0, 2 )] public float Volume { get; set; } = 1f;

	// SD_* (SoundCollision.hpp)
	const int SD_IS_PRIMARY = 1, SD_SMOKABLE_INVOLVED = 2, SD_WALL_INVOLVED = 4, SD_TWO_CAR_COLLISION = 8, SD_IS_CAR_INVOLVED = 0x10,
		SD_IS_ROLLOVER = 0x20, SD_IS_BOTTOMOUT = 0x40, SD_IS_FRONT = 0x80, SD_IS_SIDE = 0x100, SD_IS_SCRAPE = 0x200, SD_IS_EVENT = 0x400;
	// eVOL_COLLISION (SFXObj_Enums.hpp)
	const int eAZI_COLLISION_COLLISION_AZI = 0, eAZI_COLLISION_SCRAPE_AZI = 1, eVOL_COLLISION_SMACKABLE_AZI = 2,
		eVOL_COLLISION_CAR_FRONT = 3, eVOL_COLLISION_CAR_SIDE = 4, eVOL_COLLISION_WORLD_ROLLOVER = 5, eVOL_COLLISION_WORLD_BOTTEMOUT = 6,
		eVOL_COLLISION_WORLD_WALL_FRONT = 7, eVOL_COLLISION_WORLD_WALL_SIDE = 8, eVOL_COLLISION_SMOKABLE_CAR = 10,
		eVOL_COLLISION_SMOKABLE_WORLD = 11, eVOL_COLLISION_SCRAPE = 12, eVRB_COLLISION_RVRB_COL = 13, eVRB_COLLISION_RVRB_SMAK = 14,
		eVRB_COLLISION_RVRB_SCRP = 15, ePCH_COLLISION_COL_PITCH = 16, ePCH_COLLISION_SMAK_PITCH = 17, ePCH_COLLISION_SCRAPE_PITCH = 18;
	const float SCRAPE_FADE_OUT_MS = 0.25f; // (en segundos, como lo usa el juego)
	const float MaxEventDistance = 100f;    // CollisionEvent::Play/PlayScrape: DistanceToView > 100 m
	const float StitchModuleLatency = 0.04f; // AEMS_StichCollision: 2 pasos de 20 ms antes del delaytrig (aems_sim.py)

	CollisionSoundData _data;
	AemsModuleData _scrapeModule;
	List<SndCollisionSlot> _slots = new List<SndCollisionSlot>();
	Random _rnd = new Random();
	int _impactCounter; // static int counter de InitAsImpact
	bool _ready;

	// roce (WorldEffectConn del Sim::Effect mScrape)
	string _scrapeName;
	SndCollisionEvent _scrapeEvent;
	bool _scrapeSilent;

	/// <summary>Golpes que llegaron a sonar (depuración).</summary>
	public int ImpactCount { get; private set; }
	/// <summary>Último golpe: colección audioimpact, nivel, stitch (depuración).</summary>
	public string LastImpact { get; private set; }
	/// <summary>Estados ocupados (depuración).</summary>
	public int ActiveSlots { get { int n = 0; foreach ( var s in _slots ) if ( s.Attached ) n++; return n; } }
	/// <summary>Volumen/pitch del último ProcessUpdate de un golpe (depuración: salidas del mezclador).</summary>
	public int LastImpactVol { get; private set; }
	public int LastImpactPitch { get; private set; }
	public int LastScrapeVol { get; private set; }
	public int LastScrapePitch { get; private set; }

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( Fx == null ) Fx = Components.Get<MWCollisionFx>();
		if ( CarSound == null ) CarSound = Components.Get<MWCarSound>();
		if ( SandboxCar == null ) SandboxCar = Components.Get<MWSandboxCar>();
		_data = Json.Deserialize<CollisionSoundData>( MWData.Text( SoundData, SoundFile ) );
		_scrapeModule = Json.Deserialize<AemsModuleData>( MWData.Text( ScrapeModuleData, ScrapeModuleFile ) );
		if ( _data == null || Fx == null || CarSound == null ) { Log.Warning( "MWCollisionSound: faltan datos o componentes" ); return; }
		for ( int i = 0; i < MWMixer.CollisionInstances; i++ ) _slots.Add( new SndCollisionSlot { Inst = i } );
		Fx.HitListeners.Add( OnHit );
		if ( !CarSound.CollisionSounds.Contains( this ) ) CarSound.CollisionSounds.Add( this );
		_ready = true;
	}

	protected override void OnDestroy()
	{
		if ( !_ready ) return;
		Fx.HitListeners.Remove( OnHit );
		CarSound.CollisionSounds.Remove( this );
		foreach ( var s in _slots ) Detach( s );
	}

	bool IsLocalDriver => SandboxCar.IsValid() && SandboxCar.IsLocalDriver;

	/// <summary>
	/// Multijugador 05: MWCarSound se apagó (auto sin conductor). Corta golpes y roce y suelta los estados, para que al
	/// volver a subirse no quede nada en cola. No es del juego (en MW no hay autos vacíos).
	/// </summary>
	public void StopAll()
	{
		if ( !_ready ) return;
		ReleaseScrape();
		_scrapeName = null;
		_scrapeSilent = false;
		foreach ( var s in _slots ) Detach( s );
	}

	// ------------------------------------------------------------------ eventos (WorldConn / SoundCollision)

	/// <summary>World_OneShotEffect, parte de audio (todos los clientes, por la RPC de MWCollisionFx).</summary>
	void OnHit( CollisionFxHit h )
	{
		if ( !_ready || Fx.Data == null || !Fx.Data.Effects.ContainsKey( h.Effect ) ) return;
		if ( !CarSound.IsRunning ) return; // multijugador 05: sin conductor el sonido está apagado
		var e = Fx.Data.Effects[h.Effect];
		float distance = DistanceToView( h.Position );
		if ( distance > e.AudioCullDist ) return;
		float ai = SolveEffectQuadratic( h.Magnitude, e.AudioQuadratic );
		if ( ai <= 0f ) return;
		var aref = ChooseAudioAttributes( e, h.Normal );
		if ( aref == null || aref.Class != "audioimpact" ) return;
		// CollisionEvent::Play
		if ( distance > MaxEventDistance || !_data.Impacts.ContainsKey( aref.Collection ) ) return;
		var imp = _data.Impacts[aref.Collection];
		var ev = NewEvent( imp.Description, ai, h.Position );
		if ( (ev.Description & 6) == 6 && ev.Intensity <= 9 ) return;
		InitAsImpact( ev, imp, ai, aref.Collection );
		if ( ev.Stitch == null ) return;
		var slot = GetFreeState( ev );
		if ( slot == null ) return;
		ImpactCount++;
		Attach( slot, ev );
	}

	SndCollisionEvent NewEvent( int description, float magnitude, Vector3 posInches )
	{
		var ev = new SndCollisionEvent();
		ev.Description = description;
		if ( IsLocalDriver ) ev.Description |= SD_IS_PRIMARY; // IsPrimaryTarget: el auto que sigue la cámara
		ev.Intensity = (int)(Math.Clamp( magnitude, 0f, 1f ) * 127f);
		ev.InitialPos = posInches;
		ev.CurrentPos = posInches;
		ev.Velocity = Fx.VelocityMps;
		return ev;
	}

	/// <summary>CollisionEvent::InitAsImpact.</summary>
	void InitAsImpact( SndCollisionEvent ev, AudioImpactData imp, float magnitude, string name )
	{
		int numLevels = 0;
		for ( int i = 0; i < 4 && i < imp.Levels.Count && imp.Levels[i].Count != 0; i++ ) numLevels++;
		if ( numLevels == 0 ) return;
		float mag = Math.Clamp( magnitude, 0f, 1f );
		int level = Math.Clamp( (int)(mag * (numLevels - 1) + 0.5f), 0, numLevels - 1 );
		var ids = imp.Levels[level];
		_impactCounter++;
		int id = ids[_impactCounter % ids.Count];
		ev.Volume = imp.Volumes[level];
		string key = id.ToString();
		ev.Stitch = _data.Stitches.ContainsKey( key ) ? _data.Stitches[key] : null;
		LastImpact = name + " nivel " + level + " stitch " + id;
	}

	/// <summary>
	/// WorldEffectConn::Update del efecto de roce (audio) + CollisionEvent::PlayScrape / Update / Release. Lo maneja el
	/// estado [Sync] de MWCollisionFx (todos los clientes).
	/// </summary>
	void UpdateScrapeEvent()
	{
		string name = Fx.NetScraping ? Fx.NetScrapeEffect : null;
		if ( name != _scrapeName )
		{
			// otro efecto o pausa: la conexión vieja suelta su evento (Release) y la nueva empieza sin mSilent
			ReleaseScrape();
			_scrapeName = name;
			_scrapeSilent = false;
		}
		if ( name == null || Fx.Data == null || !Fx.Data.Effects.ContainsKey( name ) ) return;
		var e = Fx.Data.Effects[name];
		var pos = Fx.NetScrapePos;
		float distance = DistanceToView( pos );
		float ai = SolveEffectQuadratic( Fx.NetScrapeIntensity, e.AudioQuadratic );
		if ( _scrapeEvent == null )
		{
			if ( _scrapeSilent || ai <= 0f || distance >= e.AudioCullDist ) return;
			_scrapeEvent = PlayScrape( e, ai, pos, Fx.NetScrapeNormal, distance );
			if ( _scrapeEvent == null ) _scrapeSilent = true;
		}
		else if ( ai > 0f && distance < e.AudioCullDist )
		{
			// CollisionEvent::Update
			_scrapeEvent.Intensity = (int)(Math.Clamp( ai, 0f, 1f ) * 127f);
			_scrapeEvent.CurrentPos = pos;
			_scrapeEvent.Velocity = Fx.VelocityMps;
		}
		else ReleaseScrape();
	}

	/// <summary>CollisionEvent::PlayScrape + InitAsScrape.</summary>
	SndCollisionEvent PlayScrape( CollisionEffect e, float magnitude, Vector3 pos, Vector3 normal, float distance )
	{
		if ( distance > MaxEventDistance ) return null;
		var aref = ChooseAudioAttributes( e, normal );
		if ( aref == null || aref.Class != "audioscrape" || !_data.Scrapes.ContainsKey( aref.Collection ) ) return null;
		var sc = _data.Scrapes[aref.Collection];
		var ev = NewEvent( sc.Description, magnitude, pos );
		if ( (ev.Description & 6) == 6 && ev.Intensity <= 9 ) return null;
		if ( string.IsNullOrEmpty( sc.Csis ) || _scrapeModule == null ) return null; // sin CSIS_EFFECT: no hay sonido
		ev.Description |= SD_IS_SCRAPE;
		ev.Active = true;
		var slot = GetFreeState( ev );
		if ( slot == null ) return null;
		Attach( slot, ev );
		return ev;
	}

	/// <summary>CollisionEvent::Release: el evento deja de estar activo (el estado lo suelta tras el fundido).</summary>
	void ReleaseScrape()
	{
		if ( _scrapeEvent != null ) _scrapeEvent.Active = false;
		_scrapeEvent = null;
	}

	/// <summary>ChooseAudioAttributes: normal contra adelante y arriba del auto.</summary>
	CollisionAudioRef ChooseAudioAttributes( CollisionEffect e, Vector3 normal )
	{
		if ( e.Audio == null ) return null;
		var rot = WorldRotation;
		float front = Vector3.Dot( rot.Forward, normal );
		float top = Vector3.Dot( rot.Up, normal );
		string zone = "SIDE";
		if ( front < -0.707f ) zone = "FRONT";
		else if ( front > 0.707f ) zone = "REAR";
		else if ( top < -0.707f ) zone = "TOP";
		else if ( top > 0.707f ) zone = "BOTTOM";
		if ( e.Audio.ContainsKey( zone ) ) return e.Audio[zone];
		return e.Audio.ContainsKey( "DEFAULT" ) ? e.Audio["DEFAULT"] : null;
	}

	// ------------------------------------------------------------------ estados (STATEMGR_Collision / CSTATE_Collision)

	/// <summary>CSTATEMGR_Collision::GetFreeState (sin la poda de "smokables" repetidos).</summary>
	SndCollisionSlot GetFreeState( SndCollisionEvent ev )
	{
		foreach ( var s in _slots ) if ( !s.Attached ) return s;
		int cur = GetCollisionPriority( ev );
		SndCollisionSlot smallest = null;
		int smallestPri = 11;
		foreach ( var s in _slots )
		{
			int p = GetCollisionPriority( s.Event );
			if ( smallestPri > p ) { smallest = s; smallestPri = p; }
		}
		if ( smallest != null && cur > smallestPri )
		{
			Detach( smallest );
			return smallest;
		}
		return null;
	}

	static int GetCollisionPriority( SndCollisionEvent c )
	{
		if ( c.IsDescribed( SD_IS_EVENT ) ) return 10;
		if ( c.IsDescribed( SD_IS_PRIMARY ) )
		{
			if ( c.IsDescribed( SD_WALL_INVOLVED ) || c.IsDescribed( SD_TWO_CAR_COLLISION ) ) return c.Intensity > 100 ? 9 : 8;
			if ( c.IsDescribed( SD_SMOKABLE_INVOLVED ) ) return c.Intensity > 100 ? 7 : 6;
			return 7;
		}
		if ( c.IsDescribed( SD_IS_CAR_INVOLVED ) )
		{
			if ( c.IsDescribed( SD_WALL_INVOLVED ) || c.IsDescribed( SD_TWO_CAR_COLLISION ) ) return c.Intensity > 100 ? 6 : 5;
			if ( c.IsDescribed( SD_SMOKABLE_INVOLVED ) && c.Intensity > 100 ) return 5;
			return 4;
		}
		if ( c.IsDescribed( SD_SMOKABLE_INVOLVED ) && c.IsDescribed( SD_WALL_INVOLVED ) && c.Intensity > 100 ) return 4;
		return 3;
	}

	/// <summary>CSTATE_Base::Attach → SFXObj_Collision::InitSFX.</summary>
	void Attach( SndCollisionSlot s, SndCollisionEvent ev )
	{
		s.Event = ev;
		s.Attached = true;
		s.FirstUpdate = true;
		s.AzimSlot = eAZI_COLLISION_COLLISION_AZI;
		s.PitchSlot = ePCH_COLLISION_COL_PITCH;
		s.ReverbSlot = eVRB_COLLISION_RVRB_COL;
		s.VolSlot = eVOL_COLLISION_WORLD_WALL_FRONT;
		if ( ev.IsDescribed( 0x412 ) )
		{
			s.VolSlot = eVOL_COLLISION_SMOKABLE_CAR;
			s.AzimSlot = eVOL_COLLISION_SMACKABLE_AZI;
			s.PitchSlot = ePCH_COLLISION_SMAK_PITCH;
		}
		else if ( ev.IsDescribed( SD_SMOKABLE_INVOLVED ) )
		{
			s.VolSlot = eVOL_COLLISION_SMOKABLE_WORLD;
			s.AzimSlot = eVOL_COLLISION_SMACKABLE_AZI;
			s.PitchSlot = ePCH_COLLISION_SMAK_PITCH;
			s.ReverbSlot = eVRB_COLLISION_RVRB_SMAK;
		}
		else if ( ev.IsDescribed( SD_IS_CAR_INVOLVED ) )
		{
			if ( ev.IsDescribed( SD_WALL_INVOLVED ) ) s.VolSlot = ev.IsDescribed( SD_IS_FRONT ) ? eVOL_COLLISION_WORLD_WALL_FRONT : eVOL_COLLISION_WORLD_WALL_SIDE;
			else if ( ev.IsDescribed( SD_IS_BOTTOMOUT ) ) s.VolSlot = eVOL_COLLISION_WORLD_BOTTEMOUT;
			else if ( ev.IsDescribed( SD_IS_ROLLOVER ) ) s.VolSlot = eVOL_COLLISION_WORLD_ROLLOVER;
			else if ( ev.IsDescribed( SD_IS_SIDE ) ) s.VolSlot = eVOL_COLLISION_CAR_SIDE;
			else if ( ev.IsDescribed( SD_IS_FRONT ) ) s.VolSlot = eVOL_COLLISION_CAR_FRONT;
		}
		// (SD_IS_PRIMARY + dos autos o SD_IS_EVENT: stream "sweetener", no portado)

		if ( ev.IsDescribed( SD_IS_SCRAPE ) )
		{
			s.ScrapeFade = 1f;
			s.Scrape = new AemsRuntime( _scrapeModule, _data.ScrapeBank );
			// Csis::FX_Scrape(volume 0, pitch 0, azimuth 0, terrain 0, impulse 0, LoPass 25000, HiPass 0, Dry 0x7FFF, Wet 0)
			int[] init = new int[] { 0, 0, 0, 0, 0, 25000, 0, 0x7FFF, 0 };
			for ( int i = 0; i < init.Length; i++ ) s.Scrape.SetClass( i, init[i] );
		}
		else
		{
			// cStichWrapper::Play(0, 0, 0): cada muestra queda en cola hasta el próximo cSTICH_PlayBack::Update
			s.Samples = new List<StitchVoice>();
			foreach ( var r in ev.Stitch.Samples ) s.Samples.Add( new StitchVoice { Data = r, State = StitchVoice.QUEUED } );
			s.StitchPlaying = true;
			s.ParamVol = 0;
			s.ParamPitch = 0;
		}
	}

	/// <summary>CSTATE_Collision::Detach → SFXObj_Collision::Destroy (corta las voces).</summary>
	void Detach( SndCollisionSlot s )
	{
		if ( s.Samples != null ) foreach ( var v in s.Samples ) v.Voice.Stop();
		s.Samples = null;
		if ( s.Scrape != null ) foreach ( var p in s.Scrape.Players ) p.Voice.Stop();
		s.Scrape = null;
		if ( s.Event != null ) s.Event.Active = false;
		s.Event = null;
		s.Attached = false;
		s.StitchPlaying = false;
		var mixer = Mixer;
		if ( mixer != null ) for ( int i = 0; i < 16; i++ ) mixer.SetCollisionInput( s.Inst, i, 0 ); // bMemSet del bloque
	}

	MWMixer Mixer => CarSound.Mixer != null && CarSound.Mixer.IsReady ? CarSound.Mixer : null;

	/// <summary>SndBase::GetDMixOutput de la instancia (sin mezclador: VOL 0x7FFF, PITCH 0x1000).</summary>
	int Out( SndCollisionSlot s, int idx, int type )
	{
		var m = Mixer;
		if ( m != null ) return m.GetCollisionOutput( s.Inst, idx, type );
		if ( type == NFSMixMap.DMX_PITCH ) return 0x1000;
		if ( type == NFSMixMap.DMX_AZIM ) return 0;
		return 0x7FFF;
	}

	// ------------------------------------------------------------------ paso de MWCarSound

	/// <summary>cSTICH_PlayBack::Update + eventos del mundo + SFXObj_Collision::UpdateParams (antes del mezclador).</summary>
	/// <summary>Lo llama MWCarSound en su paso (antes del mezclador).</summary>
	public void UpdateParams( float t )
	{
		// cSTICH_PlayBack::Update: arranca las muestras en cola con los SND_Params del stitch (cSampleWarpper::Play)
		foreach ( var s in _slots )
		{
			if ( !s.Attached || s.Samples == null ) continue;
			foreach ( var v in s.Samples )
			{
				if ( v.State != StitchVoice.QUEUED ) continue;
				var d = v.Data;
				v.LocalVol = d.RndVol != 0 ? d.Volume - _rnd.Next( Math.Abs( d.RndVol ) ) : d.Volume;
				v.LocalPitch = d.RndPitch != 0 ? d.Pitch - _rnd.Next( Math.Abs( d.RndPitch ) ) : d.Pitch;
				float pitchScale = (4096 - s.ParamPitch) * (1f / 4096f);
				v.Pitch = (int)(v.LocalPitch * pitchScale);
				v.Delay = d.Offset * 0.001f + StitchModuleLatency;
				v.State = StitchVoice.DELAYING;
			}
		}

		UpdateScrapeEvent();

		var mixer = Mixer;
		foreach ( var s in _slots )
		{
			if ( mixer != null )
			{
				mixer.SetCollisionInput( s.Inst, 0, 0 );
				mixer.SetCollisionInput( s.Inst, 1, 0 );
				mixer.SetCollisionInput( s.Inst, 2, 0 );
			}
			if ( s.Attached )
			{
				var ev = s.Event;
				if ( s.Samples != null && !s.StitchPlaying ) { Detach( s ); }
				else
				{
					if ( s.FirstUpdate && s.Scrape == null && mixer != null )
					{
						if ( ev.IsDescribed( SD_TWO_CAR_COLLISION ) ) mixer.SetCollisionInput( s.Inst, 0, 0x7FFF );
						else if ( ev.IsDescribed( SD_SMOKABLE_INVOLVED ) ) mixer.SetCollisionInput( s.Inst, 2, 0x7FFF );
						else if ( ev.IsDescribed( SD_IS_CAR_INVOLVED ) ) mixer.SetCollisionInput( s.Inst, 1, 0x7FFF );
						mixer.SetCollisionInput( s.Inst, 4, ev.Intensity * 0xFF );
					}
				}
			}
			// SFXCTL_3DColPos (posición inicial) y SFXCTL_3DScrapePos (punto de contacto actual)
			if ( mixer != null )
			{
				bool has = s.Attached;
				var ev = s.Event;
				mixer.SetCollisionPos( s.Inst, 0, has, has ? ev.InitialPos * MWSpace.InchesToMeters : Vector3.Zero, has ? ev.Velocity : Vector3.Zero );
				mixer.SetCollisionPos( s.Inst, 1, has, has ? ev.CurrentPos * MWSpace.InchesToMeters : Vector3.Zero, has ? ev.Velocity : Vector3.Zero );
			}
		}
	}

	/// <summary>SFXObj_Collision::ProcessUpdate (después del mezclador).</summary>
	/// <summary>Lo llama MWCarSound en su paso (después del mezclador).</summary>
	public void ProcessUpdate( float t )
	{
		foreach ( var s in _slots )
		{
			if ( !s.Attached ) continue;
			var ev = s.Event;
			s.FirstUpdate = false;
			int vol = Out( s, s.VolSlot, NFSMixMap.DMX_VOL ) * ev.Volume >> 15;
			int pitch = Out( s, s.PitchSlot, NFSMixMap.DMX_PITCH );

			if ( s.Samples != null )
			{
				// cStichWrapper::Update(&impactParams)
				s.ParamVol = vol;
				s.ParamPitch = pitch;
				LastImpactVol = vol;
				LastImpactPitch = pitch;
				bool any = false;
				foreach ( var v in s.Samples )
				{
					if ( v.State == StitchVoice.OFF ) continue;
					int tempVol = v.LocalVol * vol >> 15;
					if ( v.State == StitchVoice.DELAYING )
					{
						v.Delay -= t;
						if ( v.Delay <= 0f )
						{
							v.State = StitchVoice.PLAYING;
							v.Voice.Play( v.Data.File, SndMath.Vol( tempVol ), v.Pitch / 4096f );
						}
					}
					else if ( v.State == StitchVoice.PLAYING && !v.Voice.IsPlaying ) v.State = StitchVoice.OFF;
					v.Voice.Volume = SndMath.Vol( tempVol );
					if ( v.State != StitchVoice.OFF ) any = true;
				}
				s.StitchPlaying = any;
			}

			if ( s.Scrape != null )
			{
				if ( !ev.Active )
				{
					s.ScrapeFade -= t / SCRAPE_FADE_OUT_MS;
					if ( s.ScrapeFade < 0f ) { Detach( s ); continue; }
				}
				int svol = Out( s, eVOL_COLLISION_SCRAPE, NFSMixMap.DMX_VOL );
				int spitch = Out( s, ePCH_COLLISION_SCRAPE_PITCH, NFSMixMap.DMX_PITCH );
				LastScrapeVol = svol;
				LastScrapePitch = spitch;
				// FX_ScrapeStruct: volume, pitch, azimuth, terrain_type, impulse_magnitude, LoPass, HiPass, Dry, Wet
				s.Scrape.SetClass( 0, Math.Clamp( svol, 0, 0x7FFF ) );
				s.Scrape.SetClass( 1, spitch );
				s.Scrape.SetClass( 2, Out( s, eAZI_COLLISION_SCRAPE_AZI, NFSMixMap.DMX_AZIM ) );
				s.Scrape.SetClass( 4, ev.Intensity );
				s.Scrape.SetClass( 5, 25000 );
				s.Scrape.SetClass( 7, 0x7FFF );
				s.Scrape.SetClass( 8, Out( s, eVRB_COLLISION_RVRB_SCRP, NFSMixMap.DMX_VOL ) );
				s.Scrape.Update( t );
			}
		}
	}

	protected override void OnUpdate()
	{
		if ( !_ready ) return;
		bool spatial = !IsLocalDriver;
		float master = Volume;
		foreach ( var s in _slots )
		{
			if ( !s.Attached ) continue;
			if ( s.Samples != null ) foreach ( var v in s.Samples ) v.Voice.Apply( s.Event.InitialPos, spatial, master );
			if ( s.Scrape != null ) foreach ( var p in s.Scrape.Players ) p.Voice.Apply( s.Event.CurrentPos, spatial, master );
		}
	}

	/// <summary>SolveEffectQuadratic: A + Bx + Cx² + Dx³ limitado a 0..1.</summary>
	static float SolveEffectQuadratic( float x, float[] q )
	{
		float y = q[0] + q[1] * x + q[2] * x * x + q[3] * x * x * x;
		return Math.Clamp( y, 0f, 1f );
	}

	/// <summary>Sound::DistanceToView en metros (cámara local).</summary>
	float DistanceToView( Vector3 posInches )
	{
		var cam = Scene.Camera;
		if ( cam == null ) return 0f;
		return (cam.WorldPosition - posInches).Length * MWSpace.InchesToMeters;
	}
}

/// <summary>Sound::CollisionEvent (lo que usa el sonido).</summary>
public sealed class SndCollisionEvent
{
	public int Description;
	public int Intensity;
	public int Volume = 0x7FFF; // mVolume
	public StitchData Stitch;
	public bool Active;
	public Vector3 InitialPos; // s&box, pulgadas
	public Vector3 CurrentPos;
	public Vector3 Velocity;   // m/s
	public bool IsDescribed( int d ) => (Description & d) == d;
}

/// <summary>Un CSTATE_Collision con su SFXObj_Collision.</summary>
public sealed class SndCollisionSlot
{
	public int Inst;
	public bool Attached;
	public SndCollisionEvent Event;
	public bool FirstUpdate;
	public int VolSlot;
	public int AzimSlot;
	public int PitchSlot;
	public int ReverbSlot;
	// cStichWrapper
	public List<StitchVoice> Samples;
	public bool StitchPlaying;
	public int ParamVol;   // SndParams.Vol
	public int ParamPitch; // SndParams.Pitch
	// Csis::FX_Scrape
	public AemsRuntime Scrape;
	public float ScrapeFade;
}

/// <summary>cSampleWarpper + la voz del módulo AEMS_StichCollision.</summary>
public sealed class StitchVoice
{
	public const int OFF = 0, QUEUED = 1, DELAYING = 2, PLAYING = 3;
	public StitchSampleData Data;
	public SndVoice Voice = new SndVoice();
	public int State;
	public int LocalVol;
	public int LocalPitch;
	public int Pitch;
	public float Delay;
}

/// <summary>collision_sound.json (tools/make_collision_sound.py).</summary>
public sealed class CollisionSoundData
{
	public Dictionary<string, AudioImpactData> Impacts { get; set; } = new Dictionary<string, AudioImpactData>();
	public Dictionary<string, AudioScrapeData> Scrapes { get; set; } = new Dictionary<string, AudioScrapeData>();
	public Dictionary<string, StitchData> Stitches { get; set; } = new Dictionary<string, StitchData>();
	public List<SndSample> ScrapeBank { get; set; }
}

public sealed class AudioImpactData
{
	public int Description { get; set; }
	public List<int> Volumes { get; set; }
	public List<List<int>> Levels { get; set; }
}

public sealed class AudioScrapeData
{
	public int Description { get; set; }
	public string Csis { get; set; }
}

/// <summary>SND_Stich.</summary>
public sealed class StitchData
{
	public int Volume { get; set; }
	public int RndPitch { get; set; }
	public int RndVol { get; set; }
	public List<StitchSampleData> Samples { get; set; }
}

/// <summary>SND_SampleRef (Pitch 0x1000 = 1, Offset en ms) con la ruta del WAV.</summary>
public sealed class StitchSampleData
{
	public int Sample { get; set; }
	public int Volume { get; set; }
	public int Pitch { get; set; }
	public int Offset { get; set; }
	public int Az { get; set; }
	public int RndVol { get; set; }
	public int RndPitch { get; set; }
	public int Priority { get; set; }
	public string File { get; set; }
}
