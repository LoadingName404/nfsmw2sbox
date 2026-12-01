using System;
using System.Collections.Generic;

/// <summary>
/// Sonido del auto de NFS:MW en el addon (tarea 02). Port de MWEngineSound + MWCarSfx + MWMixer de nfsmw_handling a .csx.
/// Corre los controladores del juego en un paso fijo de 60 Hz, en el orden de EAXSound::Update:
///   SFXCTL_Physics → SFXCTL_Shifting → SFXCTL_Engine → SFXCTL_HybridMotor (UpdateDeltaRPM, UpdateDualMixEng, mezcla),
///   CARSFX_*::UpdateParams (entradas del mezclador) → NFSMixMaster::ProcessMixMap → CARSFX_*::ProcessUpdate (salidas).
/// Motor: GINSU de aceleración y desaceleración (CARSFX_DualGinsuEng) con volúmenes de UpdateDualMixEng y la salida
/// del mezclador. APROXIMACIONES: en .csx no hay SoundStream, así que GINSU se toca con bucles precalculados
/// (<see cref="GinsuLoopBank"/>, tools/make_engine_loops.py) y SoundHandle.Pitch; falta la capa AEMS del motor (módulo x86).
/// 2D para quien maneja (como en MW), 3D para los demás.
/// Multijugador 07: los autos de otros jugadores suenan como los autos de IA de MW (EAXAITunerCar, ver MWSndAI.csx):
/// <see cref="MWAiCarSound"/> (CSTATEMGR_AICar) los conecta, corre su paso y su mezclador (eMM_AIRACECAR).
/// </summary>
[Title( "MW Car Sound" )]
[Category( "NFSMW" )]
[Icon( "graphic_eq" )]
public sealed class MWCarSound : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public MWSandboxCar SandboxCar { get; set; }
	[Property] public MWChaseCamera ChaseCamera { get; set; }
	[Property] public string SoundFile { get; set; } = "mw_addon/sound/sound_bmwm3gtre46.json";
	[Property] public ScriptResource SoundData { get; set; }
	[Property] public string MixMapFile { get; set; } = "mw_addon/sound/mixmap.json";
	[Property] public ScriptResource MixMapData { get; set; }
	/// <summary>Módulos AEMS de cada sonido (aems_modules_&lt;auto&gt;.json de tools/make_engine_loops.py + aems_sim.py).</summary>
	[Property] public string AemsModulesFile { get; set; } = "mw_addon/sound/aems_modules_bmwm3gtre46.json";
	[Property] public ScriptResource AemsModulesData { get; set; }
	[Property, Range( 0, 2 )] public float Volume { get; set; } = 1f;
	/// <summary>Usa el mezclador dinámico del juego. Sin él, sus salidas valen VOL 0x7FFF, PITCH 0x1000.</summary>
	[Property] public bool UseMixer { get; set; } = true;
	/// <summary>EAXCar::GetEngineUpgradeLevel (AEMS_LEVEL0..3): auto de serie = 0.</summary>
	[Property] public int EngineUpgradeLevel { get; set; } = 0;
	/// <summary>
	/// Multijugador 05. APROXIMACIÓN: distancia (m) a la cámara desde la que el sonido de un auto ajeno se apaga entero
	/// (vuelve a arrancar al 90 %). No es del juego: es para el costo de correr el sonido de varios autos en .csx.
	/// 0 = sin corte.
	/// </summary>
	[Property] public float RemoteMaxDistance { get; set; } = 150f;
	/// <summary>Tope de pasos de 60 Hz por cuadro (ver OnUpdate).</summary>
	[Property] public int MaxTicksPerUpdate { get; set; } = 3;
	/// <summary>
	/// Multijugador 07: el auto de otro jugador suena como un auto de IA de MW (EAXAITunerCar: RPM y marcha inventadas
	/// con la velocidad, solo motor, turbo y chirrido, mezclador eMM_AIRACECAR), que es lo que hace MW con los rivales
	/// online (SoundRacer::Construct: todo auto sin conductor humano local es CONTEXT_AIRACER). Apagado: el camino
	/// anterior (el sonido completo del jugador sin mezclador, multijugador 05) con <see cref="RemoteMaxDistance"/>.
	/// </summary>
	[Property] public bool RemoteAsAICar { get; set; } = true;

	public const float TickRate = 60f;

	// SFXCTL_HybridMotor
	const float SMOOTHNESS_FACTOR = 0.2f;
	const int MAX_VOL_CHANGE = 7000;
	const float DELTA_RPM_OFFSET = 10f;
	static readonly SndSlope TrqThreshold = new SndSlope( 0f, 1f, 0f, 35f );

	public CarSoundData Data { get; private set; }
	public SfxPhysics PhysicsCtl { get; private set; }
	public SfxShifting ShiftingCtl { get; private set; }
	public SfxEngine EngineCtl { get; private set; }
	public MWMixer Mixer { get; private set; }
	public float RunningTime { get; private set; }

	public CarSfxShift Shift { get; private set; }
	public CarSfxTurbo Turbo { get; private set; }
	public CarSfxNitrous Nitrous { get; private set; }
	public CarSfxSkids Skids { get; private set; }
	public CarSfxRoadNoise RoadNoise { get; private set; }
	public CarSfxWind Wind { get; private set; }
	public CarSfxTranny Tranny { get; private set; }
	public CarSfxAemsEngine AemsEngine { get; private set; }

	// multijugador 07: auto de IA (EAXAITunerCar)
	/// <summary>Este sonido corre como auto de IA, en el lugar <see cref="AiSlot"/> de <see cref="MWAiCarSound"/>.</summary>
	public bool IsAI { get; private set; }
	public int AiSlot { get; private set; } = -1;
	/// <summary>CSTATEMGR_AICar::bUsingGinsu: CARSFX_SingleGinsuEng (GINSU de aceleración + capa AEMS) o CARSFX_AEMSEngine.</summary>
	public bool AiUsingGinsu { get; private set; }
	public SfxAIPhysics AIPhysicsCtl { get; private set; }
	public CarSfxAiAemsEngine AiAemsEngine { get; private set; }
	MWMixer _aiMixer;
	MWAiCarSound _aiMgr;
	int _aiPitchOffset;

	GinsuLoopBank _accel;
	GinsuLoopBank _decel;
	Graph _decelCrossfade;
	SndAverage _avgDeltaRpm = new SndAverage( 4 );
	float _prevPhysRpm;
	float _mixAccelGinsu;
	float _mixDecelGinsu;
	int _volAccelGinsu;
	int _volDecelGinsu;
	float _tSteadyDuration;
	int _steadyFrameCnt;
	int _prevDeltaRpmMix;
	Random _rnd = new Random();
	float _tickAcc;
	List<SndVoice> _voices = new List<SndVoice>();
	bool _ready;
	bool _initLocal;
	MWNetState _net;

	/// <summary>Sound::DistanceToView en metros (cámara local).</summary>
	float DistanceToView()
	{
		var cam = Scene.Camera;
		if ( cam == null ) return 0f;
		return (cam.WorldPosition - WorldPosition).Length * MWSpace.InchesToMeters;
	}

	public float GinsuRpm { get; private set; }
	public bool CompressionStarted { get; private set; }
	public int HybridMixOut0 { get; private set; }
	public int HybridMixOut1 { get; private set; }
	public int GinsuDMixVol { get; private set; } = 0x7FFF;
	public int GinsuDMixPitch { get; private set; } = 0x1000;
	public int VolAccelGinsu => _volAccelGinsu;
	public int VolDecelGinsu => _volDecelGinsu;

	/// <summary>Objeto SFX del motor GINSU en el mezclador: CARSFX_DualGinsuEng (2) si hay grabación de desaceleración.
	/// El auto de IA usa CARSFX_SingleGinsuEng (1) o, sin GINSU, CARSFX_AEMSEngine (0).</summary>
	public int GinsuSfxObj
	{
		get
		{
			if ( IsAI ) return AiUsingGinsu ? MWMixer.eCARSFX_SINGLE_GINSU : MWMixer.eCARSFX_AEMS_ENGINE;
			return Data != null && !string.IsNullOrEmpty( Data.GinsuDecel ) ? MWMixer.eCARSFX_DUAL_GINSU : MWMixer.eCARSFX_SINGLE_GINSU;
		}
	}

	/// <summary>Velocidad en mph (GetVelocityMagnitudeMPH).</summary>
	public float SpeedMph => Vehicle != null && Vehicle.Context != null ? Vehicle.Context.AbsoluteSpeed * 2.23693629f : 0f;

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( SandboxCar == null ) SandboxCar = Components.Get<MWSandboxCar>();
		if ( ChaseCamera == null ) ChaseCamera = Components.GetInDescendants<MWChaseCamera>();
		_net = Components.Get<MWNetState>();
		Data =Json.Deserialize<CarSoundData>( MWData.Text( SoundData, SoundFile ) );
		if ( Data == null ) { Log.Warning( "MWCarSound: no se pudo leer " + SoundFile ); return; }
	}

	/// <summary>
	/// Arranque diferido: hace falta que MWVehicle ya tenga motor y suspensión. Multijugador 05: se vuelve a llamar cada
	/// vez que alguien se sube (después de <see cref="Shutdown"/>), así que deja todo el estado como recién creado.
	/// </summary>
	void Init( bool local )
	{
		_ready = true;
		_initLocal = local;
		RunningTime = 0f;
		_tickAcc = 0f;
		_prevPhysRpm = 0f;
		_mixAccelGinsu = 0f;
		_mixDecelGinsu = 0f;
		_mixAems = 0f;
		_volAccelGinsu = 0;
		_volDecelGinsu = 0;
		_tSteadyDuration = 0f;
		_steadyFrameCnt = 0;
		_prevDeltaRpmMix = 0;
		GinsuRpm = 0f;
		CompressionStarted = false;
		HybridMixOut0 = 0;
		HybridMixOut1 = 0;
		GinsuDMixVol = 0x7FFF;
		GinsuDMixPitch = 0x1000;
		EngVolAEMS = 0;
		EngVolRedLine = 0;
		_voices.Clear();
		bool ai = IsAI;
		if ( Data.Ginsu != null && (!ai || AiUsingGinsu) )
		{
			_accel = new GinsuLoopBank( Data.Ginsu.Accel );
			// CARSFX_SingleGinsuEng (IA): solo la grabación de aceleración
			if ( !ai ) _decel = new GinsuLoopBank( Data.Ginsu.Decel );
		}

		// SFXCTL_HybridMotor::SetupSFX: ventana de RPM donde suena la grabación de desaceleración
		float min = Data.P( "GINSU_Decel_MinRPM", 0f ), max = Data.P( "GINSU_Decel_MaxRPM", 0f );
		float diff = max - min;
		_decelCrossfade = new Graph( new float[] { 0f, 0f, min, 0f, min + diff * Data.P( "GINSU_DECEL_FADE_OUT", 0f ), 1f,
			max - diff * Data.P( "GINSU_DECEL_FADE_IN", 0f ), 1f, max, 0f } );

		PhysicsCtl = new SfxPhysics();
		ShiftingCtl = new SfxShifting( Data.Shift, PhysicsCtl ); // SFXCTL_AIShifting no cambia nada de SFXCTL_Shifting
		EngineCtl = new SfxEngine( PhysicsCtl, ShiftingCtl );
		EngineCtl.IsAI = ai;
		ShiftingCtl.Attach( EngineCtl );
		AIPhysicsCtl = null;
		if ( ai )
		{
			// SFXCTL_AIPhysics::InitSFX: fMaxPhysRPM = mMaxRPM del motor; tope de marchas = relaciones − 1 (EAX_CarState)
			AIPhysicsCtl = new SfxAIPhysics( PhysicsCtl, Vehicle.Spec != null ? Vehicle.Spec.Engine.MaxRpm : 0f, Vehicle.Engine.TopGear );
			AIPhysicsCtl.Attach( ShiftingCtl );
		}
		_avgDeltaRpm.Flush( 0f );

		// APROXIMACIÓN (multijugador 05): el mezclador portado es el del auto del jugador (canales eMM_PLAYERCAR, POV de
		// su cámara). En MW los otros autos son EAXAITunerCar, con otros SFX y sin ese mapa (no portado). Aquí un auto
		// ajeno corre los mismos controladores y CARSFX sin mezclador (salidas VOL 0x7FFF, PITCH 0x1000 y Master_Vol
		// directo): el mezclador es lo más caro del sonido en .csx (~4 veces el resto).
		if ( UseMixer && local && !ai ) CreateMixer();

		if ( Modules == null )
		{
			var mods = Json.Deserialize<AemsModulesFile>( MWData.Text( AemsModulesData, AemsModulesFile ) );
			Modules = mods != null && mods.Modules != null ? mods.Modules : new Dictionary<string, AemsModuleData>();
		}
		SkidBank = new List<SndSample>();
		if ( Data.Skids != null ) foreach ( var f in Data.Skids ) SkidBank.Add( new SndSample { File = f } );

		if ( ai )
		{
			// CSTATEMGR_AICar::EnterWorld: SFX 0x91 (CARSFX_AEMSEngine, Turbo, Skids) o 0x92 con GINSU (SingleGinsuEng).
			// Sin cambios, nitro, rodadura, viento ni caja (CAR_TRANNY solo en CONTEXT_PLAYER, InitializeEngine).
			if ( AiUsingGinsu ) AemsEngine = new CarSfxAemsEngine( this );
			else AiAemsEngine = new CarSfxAiAemsEngine( this, _aiPitchOffset );
			Turbo = new CarSfxTurbo( this );
			Skids = new CarSfxSkids( this );
			return;
		}
		Shift = new CarSfxShift( this );
		Turbo = new CarSfxTurbo( this );
		Nitrous = new CarSfxNitrous( this );
		Skids = new CarSfxSkids( this );
		RoadNoise = new CarSfxRoadNoise( this );
		Wind = new CarSfxWind( this );
		Tranny = new CarSfxTranny( this );
		AemsEngine = new CarSfxAemsEngine( this );
	}

	/// <summary>Mapa del mezclador (mixmap.json), leído una vez.</summary>
	public MixMapSoundData LoadMixMap()
	{
		if ( _mixMapData == null ) _mixMapData = Json.Deserialize<MixMapSoundData>( MWData.Text( MixMapData, MixMapFile ) );
		return _mixMapData;
	}

	/// <summary>
	/// Multijugador 07: <see cref="MWAiCarSound"/> quiere este auto como auto de IA: hay otro jugador al volante (no
	/// este cliente) y <see cref="RemoteAsAICar"/>.
	/// </summary>
	public bool WantsAiSound
	{
		get
		{
			if ( !Enabled || !RemoteAsAICar || Data == null || !Vehicle.IsValid() || Vehicle.Engine == null || Vehicle.Suspension == null ) return false;
			if ( !Vehicle.HasDriver ) return false;
			return SandboxCar.IsValid() && !SandboxCar.IsLocalDriver;
		}
	}

	/// <summary>EAXAITunerCar::Attach (CSTATEMGR_CarState::UpdateParams lo conecta a un estado libre).</summary>
	public void StartAi( MWMixer mixer, int slot, bool ginsu )
	{
		Shutdown();
		IsAI = true;
		AiSlot = slot;
		AiUsingGinsu = ginsu;
		_aiMixer = mixer;
		// CARSFX_AEMSEngine::CARSFX_AEMSEngine (PC 004f5c60): AI_ENGINE_PITCH_OFFSET = (+500) % 3000, −1500, por objeto
		// creado; CSTATEMGR_AICar::EnterWorld crea los estados en orden, así que va por lugar.
		_aiPitchOffset = ((slot + 1) * 500) % 3000 - 1500;
		Init( false );
	}

	/// <summary>EAXAITunerCar::Detach.</summary>
	public void StopAi()
	{
		if ( IsAI ) Shutdown();
	}

	MixMapSoundData _mixMapData;

	void CreateMixer()
	{
		var mm = LoadMixMap();
		if ( mm == null || mm.Words == null || mm.Words.Count < 4 ) { Log.Warning( "MWCarSound: no se pudo leer " + MixMapFile ); return; }
		float[][] basin = null;
		if ( mm.BASinTable != null ) basin = mm.BASinTable.ToArray();
		Mixer = new MWMixer( this, mm.Words.ToArray(), mm.Reverb, basin );
	}

	protected override void OnDestroy()
	{
		Shutdown();
	}

	/// <summary>El sonido corre (hay alguien al volante y ya arrancó). Multijugador 05.</summary>
	public bool IsRunning => _ready;

	/// <summary>
	/// Multijugador 05: el auto quedó sin conductor. Corta todas las voces (motor GINSU, CARSFX, capa AEMS, choques) y
	/// suelta los controladores y el mezclador; al volver a subirse <see cref="Init"/> arranca de cero, sin cola de
	/// sonidos viejos. No es del juego: en MW el auto del jugador siempre tiene conductor y su sonido no se apaga.
	/// </summary>
	void Shutdown()
	{
		foreach ( var v in _voices.ToArray() ) v.Stop();
		_voices.Clear();
		if ( _accel != null ) _accel.StopAll();
		if ( _decel != null ) _decel.StopAll();
		_accel = null;
		_decel = null;
		foreach ( var c in CollisionSounds ) if ( c.IsValid() ) c.StopAll();
		bool wasAi = IsAI;
		IsAI = false;
		AiSlot = -1;
		_aiMixer = null;
		AIPhysicsCtl = null;
		AiAemsEngine = null;
		if ( !_ready ) return;
		_ready = false;
		Mixer = null;
		PhysicsCtl = null;
		ShiftingCtl = null;
		EngineCtl = null;
		Shift = null;
		Turbo = null;
		Nitrous = null;
		Skids = null;
		RoadNoise = null;
		Wind = null;
		Tranny = null;
		AemsEngine = null;
	}

	public void AddVoice( SndVoice v ) { _voices.Add( v ); }
	public void RemoveVoice( SndVoice v ) { _voices.Remove( v ); }

	/// <summary>Módulos AEMS por papel (Engine, Tranny, Shift, Sweet, Whine, Nitrous, Purge, Wind, RoadNoise, Skid).</summary>
	public Dictionary<string, AemsModuleData> Modules { get; private set; }
	/// <summary>Muestras de SKID_BIG_MB (Data.Skids) como banco.</summary>
	public List<SndSample> SkidBank { get; private set; }

	/// <summary>`new Csis::Clase`: una instancia nueva del módulo AEMS del papel dado (null si no hay módulo o muestras).</summary>
	public AemsRuntime NewModule( string role, List<SndSample> bank )
	{
		if ( Modules == null || !Modules.ContainsKey( role ) || bank == null || bank.Count == 0 ) return null;
		return new AemsRuntime( Modules[role], bank, this );
	}

	/// <summary>SndBase::GetDMIX_InputValue.</summary>
	public int GetDMIX_InputValue( int sfxObj, int idx )
	{
		if ( IsAI ) return _aiMixer != null && _aiMixer.IsReady ? _aiMixer.GetAiInputValue( AiSlot, sfxObj, idx ) : 0;
		return Mixer != null && Mixer.IsReady ? Mixer.GetDMIX_InputValue( sfxObj, idx ) : 0;
	}

	/// <summary>
	/// Otros objetos de sonido (tarea 05: MWCollisionSound) que corren en este paso, en el orden de EAXSound::Update:
	/// UpdateParams antes del mezclador y ProcessUpdate después. Reciben el paso en segundos.
	/// .csx: referencias a componentes y no listas de Action: al recargar los scripts (guardar cualquier .csx) Breen no
	/// puede actualizar los delegados guardados ("Unable to upgrade delegate methods without declaring types") y cada
	/// Update lanzaba esa excepción.
	/// </summary>
	public List<MWCollisionSound> CollisionSounds = new List<MWCollisionSound>();

	protected override void OnUpdate()
	{
		if ( Data == null || !Vehicle.IsValid() || Vehicle.Engine == null || Vehicle.Suspension == null ) return;
		// multijugador 05: el sonido corre solo con alguien al volante (HasDriver lo pone MWSandboxCar en todos los clientes)
		if ( !Vehicle.HasDriver ) { if ( _ready || IsAI ) Shutdown(); return; }
		bool local = !SandboxCar.IsValid() || SandboxCar.IsLocalDriver;
		// multijugador 07: el auto de otro jugador es un auto de IA de MW; lo conecta y lo hace correr MWAiCarSound
		// (CSTATEMGR_AICar). Aquí solo se aplican las voces.
		if ( !local && RemoteAsAICar )
		{
			if ( _ready && !IsAI ) Shutdown();
			if ( !_aiMgr.IsValid() ) _aiMgr = MWAiCarSound.Ensure( this );
			if ( IsAI && _ready ) ApplyAudio();
			return;
		}
		if ( IsAI ) Shutdown();
		// auto ajeno lejos: apagado (con histéresis para no prender y apagar en el borde)
		if ( !local && RemoteMaxDistance > 0f )
		{
			float d = DistanceToView();
			if ( d > RemoteMaxDistance || (!_ready && d > RemoteMaxDistance * 0.9f) ) { if ( _ready ) Shutdown(); return; }
		}
		if ( _ready && local != _initLocal ) Shutdown(); // cambió quién lo escucha como propio: arranca de nuevo
		if ( !_ready ) Init( local );

		if ( Mixer != null && ChaseCamera.IsValid() ) Mixer.POV = ChaseCamera.CurrentPov;

		// APROXIMACIÓN: tope de pasos de 60 Hz por cuadro. Cada paso cuesta caro en .csx; con un cuadro lento el bucle
		// de recuperación (antes hasta 0,25 s = 15 pasos) alargaba el siguiente cuadro y se iba en espiral con varios
		// autos. Pasado el tope se descarta el atraso (el sonido corre un poco más lento en esos cuadros).
		_tickAcc = MathF.Min( _tickAcc + Time.Delta, 0.25f );
		float step = 1f / TickRate;
		int ticks = 0;
		while ( _tickAcc >= step && ticks < MaxTicksPerUpdate )
		{
			_tickAcc -= step;
			Tick( step );
			ticks++;
		}
		if ( ticks >= MaxTicksPerUpdate ) _tickAcc = MathF.Min( _tickAcc, step );
		ApplyAudio();
	}

	/// <summary>Voces de este cuadro: GINSU (SetGinsuParams) y los reproductores de los módulos AEMS.</summary>
	void ApplyAudio()
	{
		var pos = WorldPosition;
		if ( IsAI )
		{
			// multijugador 07: CARSFX_SingleGinsuEng::SetGinsuParams: volumen = m_EngVolAccelGinsu · salida 2 >> 15, pitch
			// × salida 4. El mezclador eMM_AIRACECAR ya baja el volumen con la distancia (3DMixCtl "AI Car Pos"), así que
			// s&box solo ubica el sonido (sin su propia atenuación). Sin mezclador, la atenuación de s&box.
			bool mixed = _aiMixer != null && _aiMixer.IsReady;
			if ( _accel != null )
			{
				GinsuDMixVol = GetDMixOutput( MWMixer.eCARSFX_SINGLE_GINSU, 2, NFSMixMap.DMX_VOL );
				GinsuDMixPitch = GetDMixOutput( MWMixer.eCARSFX_SINGLE_GINSU, 4, NFSMixMap.DMX_PITCH );
				_accel.Update( GinsuRpm, SndMath.Vol( _volAccelGinsu * GinsuDMixVol >> 15 ), GinsuDMixPitch / 4096f );
				_accel.Apply( pos, true, !mixed, Volume );
			}
			foreach ( var v in _voices ) v.Apply( pos, true, !mixed, Volume );
			return;
		}

		// CARSFX_DualGinsuEng::SetGinsuParams: volumen = m_EngVol*Ginsu · GetDMixOutput(2) >> 15, pitch × GetDMixOutput(4).
		// Sin mezclador, Master_Vol (engineaudio) se aplica directo (es lo que el mapa hace con "Attrib Mast Vol").
		float pitchMult = 1f;
		int accel, decel;
		if ( Mixer != null && Mixer.IsReady )
		{
			GinsuDMixVol = Mixer.GetDMixOutput( GinsuSfxObj, 2, NFSMixMap.DMX_VOL );
			GinsuDMixPitch = Mixer.GetDMixOutput( GinsuSfxObj, 4, NFSMixMap.DMX_PITCH );
			accel = _volAccelGinsu * GinsuDMixVol >> 15;
			decel = _volDecelGinsu * GinsuDMixVol >> 15;
			pitchMult = GinsuDMixPitch / 4096f;
		}
		else
		{
			float master = Data.P( "Master_Vol", 32767f ) / 32767f;
			accel = (int)(_volAccelGinsu * master);
			decel = (int)(_volDecelGinsu * master);
		}

		bool spatial = !(SandboxCar.IsValid() && SandboxCar.IsLocalDriver);
		if ( _accel != null ) { _accel.Update( GinsuRpm, SndMath.Vol( accel ), pitchMult ); _accel.Apply( pos, spatial, Volume ); }
		if ( _decel != null ) { _decel.Update( GinsuRpm, SndMath.Vol( decel ), pitchMult ); _decel.Apply( pos, spatial, Volume ); }
		foreach ( var v in _voices ) v.Apply( pos, spatial, Volume );
	}

	void Tick( float t )
	{
		RunningTime += t;
		var engine = Vehicle.Engine;

		// controladores, en el orden del juego
		PhysicsCtl.Update( engine, Vehicle.Spec, Data.PhysicsRPM_Map );
		float speedMph = SpeedMph;
		float brake = engine.Controls != null ? Math.Clamp( engine.Controls.Brake, 0f, 1f ) : 0f;
		ShiftingCtl.UpdateParams( t, RunningTime, brake, speedMph );
		bool compression = EngineCtl.PlayCompression; // UpdateCompression consume la bandera y arranca la compresión
		EngineCtl.UpdateParams( t );
		CompressionStarted = compression;

		UpdateDeltaRPM();
		float aemsRpm = Math.Clamp( EngineCtl.EngRPM, 1000f, 10000f );
		GinsuRpm = (aemsRpm - 1000f) / 9000f * (Data.P( "MaxRPM", 0f ) - Data.P( "MinRPM", 0f )) + Data.P( "MinRPM", 0f );
		UpdateDualMixEng( GinsuRpm );
		// SFXCTL_HybridMotor::UpdateVolumeRedlining: en el corte GINSU y la capa AEMS bajan y sube la muestra de corte
		EngVolRedLine = (int)(EngVolRedLine * EngineCtl.RedLineSampFactor.Value);
		EngVolAEMS = (int)(EngVolAEMS * EngineCtl.RedLineEngFactor.Value);
		_volAccelGinsu = (int)(_volAccelGinsu * EngineCtl.RedLineEngFactor.Value);
		_volDecelGinsu = (int)(_volDecelGinsu * EngineCtl.RedLineEngFactor.Value);
		UpdateMixerOutputs( speedMph );

		// EAXSound::Update: UpdateParams/UpdateMixerOutputs de todos -> ProcessMixMap -> ProcessUpdate
		Shift.UpdateParams( t );
		Turbo.UpdateParams( t );
		Nitrous.UpdateParams( t );
		Skids.UpdateParams( t );
		RoadNoise.UpdateParams( t );
		Wind.UpdateParams( t );
		Tranny.UpdateParams( t );
		AemsEngine.UpdateParams( t );
		foreach ( var c in CollisionSounds ) if ( c.IsValid() ) c.UpdateParams( t );
		if ( Mixer != null && Mixer.IsReady ) Mixer.Process( t );
		Shift.ProcessUpdate( t );
		Turbo.ProcessUpdate( t );
		Nitrous.ProcessUpdate( t );
		Skids.ProcessUpdate( t );
		RoadNoise.ProcessUpdate( t );
		Wind.ProcessUpdate( t );
		AemsEngine.ProcessUpdate( t ); // CARSFX_GinsuEngine::SetEngineParams: capa AEMS y luego la caja
		Tranny.ProcessUpdate( t );
		foreach ( var c in CollisionSounds ) if ( c.IsValid() ) c.ProcessUpdate( t );
	}

	/// <summary>
	/// Multijugador 07: EAXAITunerCar en EAXSound::Update, antes del mezclador: controladores (SFXCTL_AIPhysics,
	/// SFXCTL_AIShifting, SFXCTL_AccelTrans —sale enseguida en eMM_AIRACECAR—, SFXCTL_Engine, SFXCTL_HybridMotor solo con
	/// GINSU) y UpdateParams de los SFX. Lo llama <see cref="MWAiCarSound"/>.
	/// </summary>
	public void TickAiParams( float t )
	{
		if ( !IsAI || !_ready ) return;
		RunningTime += t;
		var engine = Vehicle.Engine;
		float speed = Vehicle.Context != null ? Vehicle.Context.AbsoluteSpeed : 0f;
		float steering = engine.Controls != null ? engine.Controls.Steering : 0f;
		AIPhysicsCtl.UpdateParams( t, RunningTime, speed, steering, engine.IsNOSEngaged, engine.CurrentGear );
		float speedMph = SpeedMph;
		float brake = engine.Controls != null ? Math.Clamp( engine.Controls.Brake, 0f, 1f ) : 0f;
		ShiftingCtl.UpdateParams( t, RunningTime, brake, speedMph );
		bool compression = EngineCtl.PlayCompression;
		EngineCtl.UpdateParams( t );
		CompressionStarted = compression;
		if ( AiUsingGinsu )
		{
			// SFXCTL_HybridMotor::UpdateParams (PC 004c5900) con m_EngineType = eGINSU_ENG_SINGLE
			UpdateDeltaRPM();
			float aemsRpm = Math.Clamp( EngineCtl.EngRPM, 1000f, 10000f );
			GinsuRpm = (aemsRpm - 1000f) / 9000f * (Data.P( "MaxRPM", 0f ) - Data.P( "MinRPM", 0f )) + Data.P( "MinRPM", 0f );
			UpdateSingleMixEng();
			EngVolRedLine = (int)(EngVolRedLine * EngineCtl.RedLineSampFactor.Value);
			EngVolAEMS = (int)(EngVolAEMS * EngineCtl.RedLineEngFactor.Value);
			_volAccelGinsu = (int)(_volAccelGinsu * EngineCtl.RedLineEngFactor.Value);
			_volDecelGinsu = (int)(_volDecelGinsu * EngineCtl.RedLineEngFactor.Value);
			UpdateMixerOutputs( speedMph );
		}
		Turbo.UpdateParams( t );
		Skids.UpdateParams( t );
	}

	/// <summary>Multijugador 07: ProcessUpdate de los SFX del auto de IA, después del mezclador (en orden de creación).</summary>
	public void TickAiProcess( float t )
	{
		if ( !IsAI || !_ready ) return;
		if ( AemsEngine != null ) AemsEngine.ProcessUpdate( t ); // CARSFX_GinsuEngine::SetEngineParams (capa AEMS)
		if ( AiAemsEngine != null ) AiAemsEngine.ProcessUpdate( t );
		Turbo.ProcessUpdate( t );
		Skids.ProcessUpdate( t );
	}

	/// <summary>
	/// SFXCTL_HybridMotor::UpdateSingleMixEng (decomp + PC 004bd160): como UpdateDualMixEng pero sin grabación de
	/// desaceleración ni su ventana, y las mezclas sin suavizar (el juego hace smooth(nueva, nueva)); los volúmenes sí
	/// se limitan a ±7000 por paso. Sin AccelTrans (en eMM_AIRACECAR no corre).
	/// </summary>
	void UpdateSingleMixEng()
	{
		float accelDecelMix = TrqThreshold.GetValue( EngineCtl.EngTorque );
		var sh = ShiftingCtl;
		bool smoothing = true;
		if ( sh.IsActive && (sh.State == ShiftStage.UpEngaging || (sh.State == ShiftStage.DownEngagingReattach && PhysicsCtl.IsAccelerating)) )
			smoothing = false;

		float dRpm = _avgDeltaRpm.Value;
		float adt = Data.P( "AccelDeltaRPMThreshold", 100f );
		float ddt = Data.P( "DecelDeltaRPMThreshold", 100f );
		float pctAccel = Math.Clamp( 1f - (adt - MathF.Abs( dRpm + DELTA_RPM_OFFSET )) / adt, 0f, 1f );
		float pctDecel = Math.Clamp( 1f - (ddt - MathF.Abs( dRpm + DELTA_RPM_OFFSET )) / ddt, 0f, 1f );

		float accelAems = pctAccel * (Data.P( "AEMSMix_L_RPM", 0f ) - Data.P( "AEMSMix_S_RPM", 0f )) + Data.P( "AEMSMix_S_RPM", 0f );
		float accelGinsu = pctAccel * (Data.P( "GINSUMix_L_RPM", 0f ) - Data.P( "GINSUMix_S_RPM", 0f )) + Data.P( "GINSUMix_S_RPM", 0f );
		float decelAems = pctDecel * (Data.P( "DECEL_AEMSMix_L_RPM", 0f ) - Data.P( "DECEL_AEMSMix_S_RPM", 0f )) + Data.P( "DECEL_AEMSMix_S_RPM", 0f );
		float decelGinsu = Data.P( "Ginsu_ACL_Neg_S_RPM", 0f ); // el juego resta L - L (siempre 0): queda solo S

		_mixAems = U.Lerp( decelAems, accelAems, accelDecelMix );
		_mixAccelGinsu = U.Lerp( decelGinsu, accelGinsu, accelDecelMix );
		_mixDecelGinsu = 0f;

		float volFactor = EngineCtl.EngineVol / 32767f;
		int volA = (int)(_mixAccelGinsu * Data.P( "GINSUAccelVol", 32767f ) * volFactor);
		int tempAemsVol = (int)U.Lerp( Data.P( "DECEL_AEMSVol", 0f ), Data.P( "AEMSVol", 0f ), accelDecelMix );
		int volAems = (int)(_mixAems * tempAemsVol * volFactor);
		if ( smoothing )
		{
			_volAccelGinsu = (int)SndMath.Smooth( _volAccelGinsu, volA, MAX_VOL_CHANGE );
			_volDecelGinsu = (int)SndMath.Smooth( _volDecelGinsu, 0, MAX_VOL_CHANGE );
			EngVolAEMS = (int)SndMath.Smooth( EngVolAEMS, volAems, MAX_VOL_CHANGE );
		}
		else
		{
			_volAccelGinsu = volA;
			_volDecelGinsu = 0;
			EngVolAEMS = volAems;
		}
		EngVolRedLine = (int)(Data.P( "AEMSVol", 0f ) * volFactor);
	}

	/// <summary>SFXCTL_Tunnel::m_AEMSWetVol / m_AEMSDryVol del mezclador de este auto (0 / 0x7FFF sin mezclador).</summary>
	public int AemsWetVol
	{
		get
		{
			var m = IsAI ? _aiMixer : Mixer;
			return m != null ? m.AEMSWetVol : 0;
		}
	}

	public int AemsDryVol
	{
		get
		{
			var m = IsAI ? _aiMixer : Mixer;
			return m != null ? m.AEMSDryVol : 0x7FFF;
		}
	}

	/// <summary>SFXCTL_HybridMotor::UpdateDeltaRPM (sin AccelTrans ni NIS).</summary>
	void UpdateDeltaRPM()
	{
		float phyDelta = PhysicsCtl.PhysRPM - _prevPhysRpm;
		float audDelta = EngineCtl.EngRPM - EngineCtl.PrevRPM;
		_prevPhysRpm = PhysicsCtl.PhysRPM;

		var sh = ShiftingCtl;
		if ( sh.IsActive )
		{
			if ( sh.State == ShiftStage.DownEngagingRise ) _avgDeltaRpm.Flush( audDelta );
			else if ( sh.StageChanged == ShiftStage.UpEngaging ) _avgDeltaRpm.Flush( MathF.Abs( phyDelta ) );
			else if ( sh.State == ShiftStage.UpEngaging || sh.State == ShiftStage.UpLfo ) _avgDeltaRpm.Record( MathF.Abs( audDelta ) );
			else _avgDeltaRpm.Record( audDelta );
		}
		else _avgDeltaRpm.Record( phyDelta );
		_avgDeltaRpm.Recalculate();
	}

	/// <summary>SFXCTL_HybridMotor::m_EngVolAEMS: volumen de la capa AEMS (0..32767).</summary>
	public int EngVolAEMS { get; private set; }
	/// <summary>SFXCTL_HybridMotor::m_EngVolRedLine: volumen de la muestra de corte (AEMSVol × factor de corte).</summary>
	public int EngVolRedLine { get; private set; }
	float _mixAems;

	/// <summary>SFXCTL_HybridMotor::UpdateDualMixEng (PC 004bd650): capas GINSU de aceleración/desaceleración y AEMS.</summary>
	void UpdateDualMixEng( float ginsuRpm )
	{
		float accelDecelMix = TrqThreshold.GetValue( EngineCtl.EngTorque );
		bool smoothing = !(ShiftingCtl.IsActive && ShiftingCtl.State == ShiftStage.UpEngaging);

		float dRpm = _avgDeltaRpm.Value;
		float adt = Data.P( "AccelDeltaRPMThreshold", 100f );
		float ddt = Data.P( "DecelDeltaRPMThreshold", 100f );
		float pctAccel = Math.Clamp( 1f - (adt - MathF.Abs( dRpm + DELTA_RPM_OFFSET )) / adt, 0f, 1f );
		float pctDecel = Math.Clamp( 1f - (ddt - MathF.Abs( dRpm + DELTA_RPM_OFFSET )) / ddt, 0f, 1f );

		float accelGinsuA = pctAccel * (Data.P( "GINSUMix_L_RPM", 0f ) - Data.P( "GINSUMix_S_RPM", 0f )) + Data.P( "GINSUMix_S_RPM", 0f );
		float decelGinsuD = pctDecel * (Data.P( "DECEL_GINSUMix_L_RPM", 0f ) - Data.P( "DECEL_GINSUMix_S_RPM", 0f )) + Data.P( "DECEL_GINSUMix_S_RPM", 0f );
		decelGinsuD *= _decelCrossfade.GetValue( ginsuRpm );
		float accelGinsuD = Data.P( "Ginsu_ACL_Neg_S_RPM", 0f ); // el juego resta L - L (siempre 0): queda solo S

		// AEMS: THRESHOLDMIX(AEMS) acelerando; desacelerando THRESHOLDMIX_DECEL con FILTER_SCALE de la ventana de desaceleración
		float accelAems = pctAccel * (Data.P( "AEMSMix_L_RPM", 0f ) - Data.P( "AEMSMix_S_RPM", 0f )) + Data.P( "AEMSMix_S_RPM", 0f );
		float decelAems = pctDecel * (Data.P( "DECEL_AEMSMix_L_RPM", 0f ) - Data.P( "DECEL_AEMSMix_S_RPM", 0f )) + Data.P( "DECEL_AEMSMix_S_RPM", 0f );
		float window = _decelCrossfade.GetValue( ginsuRpm );
		decelAems = (1f - window) + window * decelAems;

		float newAccel = U.Lerp( accelGinsuD, accelGinsuA, accelDecelMix );
		float newDecel = U.Lerp( decelGinsuD, 0f, accelDecelMix );
		float newAems = U.Lerp( decelAems, accelAems, accelDecelMix );
		if ( smoothing )
		{
			_mixAccelGinsu = SndMath.Smooth( _mixAccelGinsu, newAccel, SMOOTHNESS_FACTOR );
			_mixDecelGinsu = SndMath.Smooth( _mixDecelGinsu, newDecel, SMOOTHNESS_FACTOR );
			_mixAems = SndMath.Smooth( _mixAems, newAems, SMOOTHNESS_FACTOR );
		}
		else
		{
			_mixAccelGinsu = newAccel;
			_mixDecelGinsu = newDecel;
			_mixAems = newAems;
		}

		float volFactor = EngineCtl.EngineVol / 32767f;
		int volA = (int)(_mixAccelGinsu * Data.P( "GINSUAccelVol", 32767f ) * volFactor);
		int volD = (int)(_mixDecelGinsu * Data.P( "GinsuDecelVol", 32767f ) * volFactor);
		int tempAemsVol = (int)U.Lerp( Data.P( "DECEL_AEMSVol", 0f ), Data.P( "AEMSVol", 0f ), accelDecelMix );
		int volAems = (int)(_mixAems * tempAemsVol * volFactor);
		EngVolAEMS = smoothing ? (int)SndMath.Smooth( EngVolAEMS, volAems, MAX_VOL_CHANGE ) : volAems;
		EngVolRedLine = (int)(Data.P( "AEMSVol", 0f ) * volFactor);
		if ( smoothing )
		{
			_volAccelGinsu = (int)SndMath.Smooth( _volAccelGinsu, volA, MAX_VOL_CHANGE );
			_volDecelGinsu = (int)SndMath.Smooth( _volDecelGinsu, volD, MAX_VOL_CHANGE );
		}
		else
		{
			_volAccelGinsu = volA;
			_volDecelGinsu = volD;
		}
	}

	/// <summary>SFXCTL_HybridMotor::UpdateMixerOutputs: la "compresión" del motor en crucero estable.</summary>
	void UpdateMixerOutputs( float speedMph )
	{
		bool on = false;
		if ( speedMph > 30f && MathF.Abs( _avgDeltaRpm.Value ) < 30f ) on = RunningTime > _tSteadyDuration + 3f;
		else _tSteadyDuration = RunningTime;

		if ( on )
		{
			if ( _steadyFrameCnt == 0 )
			{
				_steadyFrameCnt = _rnd.Next( 150 ) + 60;
				EngineCtl.PlayCompression = true;
			}
			_steadyFrameCnt--;
		}
		else _tSteadyDuration = RunningTime;

		// entradas del mezclador
		HybridMixOut0 = SndMath.SmoothI( HybridMixOut0, on ? 0x7FFF : 0, 983, 196 );
		float adt = Data.P( "AccelDeltaRPMThreshold", 100f );
		float pct = Math.Clamp( 1f - (adt - MathF.Abs( _avgDeltaRpm.LastRecorded() )) / adt, 0f, 1f );
		int output = SndMath.SmoothI( HybridMixOut1, (int)(pct * 32767f), 3000, 3000 );
		if ( !EngineCtl.WasRedlining && EngineCtl.IsRedlining ) _prevDeltaRpmMix = output / 2;
		if ( !ShiftingCtl.IsActive && WheelsOnGround() > 0 ) HybridMixOut1 = output;
		if ( EngineCtl.IsRedlining ) HybridMixOut1 = _prevDeltaRpmMix;
	}

	// ---------------------------------------------------------------- ayudas para los CARSFX (SndBase)

	/// <summary>SndBase::GetDMixOutput. Sin mezclador: VOL 0x7FFF, PITCH 0x1000, FREQ 25000, AZIM 0.</summary>
	public int GetDMixOutput( int sfxObj, int idx, int type )
	{
		if ( IsAI )
		{
			if ( _aiMixer != null && _aiMixer.IsReady ) return _aiMixer.GetAiOutput( AiSlot, sfxObj, idx, type );
		}
		else if ( Mixer != null && Mixer.IsReady ) return Mixer.GetDMixOutput( sfxObj, idx, type );
		if ( type == NFSMixMap.DMX_PITCH ) return 0x1000;
		if ( type == NFSMixMap.DMX_FREQ ) return 25000;
		if ( type == NFSMixMap.DMX_AZIM ) return 0;
		return 0x7FFF;
	}

	/// <summary>SndBase::SetDMIX_Input.</summary>
	public void SetDMIX_Input( int sfxObj, int idx, int value )
	{
		if ( IsAI ) { if ( _aiMixer != null && _aiMixer.IsReady ) _aiMixer.SetAiInput( AiSlot, sfxObj, idx, value ); return; }
		if ( Mixer != null && Mixer.IsReady ) Mixer.SetDMIX_Input( sfxObj, idx, value );
	}

	public int WheelsOnGround()
	{
		int n = 0;
		foreach ( var w in Vehicle.Suspension.Tires ) if ( w.IsOnGround ) n++;
		return n;
	}

	/// <summary>Rueda de la física (FL, FR, RL, RR) para cada índice de sonido (Sound::EAX4WD_FL, FR, RR, RL).</summary>
	public static readonly int[] SoundToPhysWheel = new int[] { 0, 1, 3, 2 };

	Tire SoundTire( int soundIdx ) => Vehicle.Suspension.Tires[SoundToPhysWheel[soundIdx]];

	/// <summary>
	/// SoundCar::OnService -> mWheelSlip del índice de sonido: (slip longitudinal menos 0,2·MaxSlip de tolerancia,
	/// -velocidad lateral).
	/// </summary>
	public Vector2 WheelSlip( int soundIdx )
	{
		var t = SoundTire( soundIdx );
		float tol = t.MaxSlip * 0.2f; // Tweak_AudioSlipToleranceScale
		float slip = t.Slip;
		if ( slip > tol ) slip -= tol;
		else if ( slip < -tol ) slip += tol;
		else slip = 0f;
		return new Vector2( slip, -t.LateralSpeed );
	}

	/// <summary>
	/// Tracción de la rueda (rodadura). Multijugador 05: en un auto ajeno Tire.Traction queda en 0 (así
	/// GetWheelAngularVelocity devuelve el giro recibido), y la tracción real llega aparte en MWNetState.
	/// </summary>
	public float WheelTraction( int soundIdx )
	{
		if ( (Vehicle.IsProxy || Vehicle.DebugAsProxy) && _net.IsValid() ) return _net.WheelTraction( SoundToPhysWheel[soundIdx] );
		return SoundTire( soundIdx ).Traction;
	}
	public bool WheelOnGround( int soundIdx ) => SoundTire( soundIdx ).IsOnGround;

	public static string At( List<SndSample> l, int i ) => l != null && i >= 0 && i < l.Count && l[i] != null ? l[i].File : "";
}

/// <summary>aems_modules_&lt;auto&gt;.json.</summary>
public sealed class AemsModulesFile
{
	public Dictionary<string, AemsModuleData> Modules { get; set; }
}

/// <summary>sound_&lt;auto&gt;.json (tools/make_engine_loops.py desde engine_&lt;auto&gt;.json de make_sound.py).</summary>
public sealed class CarSoundData
{
	public string EngineAudio { get; set; }
	public string GinsuAccel { get; set; }
	public string GinsuDecel { get; set; }
	public Dictionary<string, float> Params { get; set; }
	public float[] PhysicsRPM_Map { get; set; }
	public ShiftPatternData Shift { get; set; }
	public List<SndSample> Sweeteners { get; set; }
	public List<SndSample> Whine { get; set; }
	public TurboData Turbo { get; set; }
	public List<List<SndSample>> Nitrous { get; set; }
	public List<List<SndSample>> Wind { get; set; }
	public List<SndSample> RoadNoise { get; set; }
	public List<SndSample> Tranny { get; set; }
	public string AemsEngineBank { get; set; }
	public List<SndSample> AemsEngine { get; set; }
	public List<string> Skids { get; set; }
	public Dictionary<string, int> SurfaceRoadNoiseLoop { get; set; }
	public Dictionary<string, int> SurfaceSkidType { get; set; }
	public GinsuLoopsData Ginsu { get; set; }

	public float P( string k, float def ) => Params != null && Params.ContainsKey( k ) ? Params[k] : def;
}

public sealed class GinsuLoopsData
{
	public GinsuLoopSet Accel { get; set; }
	public GinsuLoopSet Decel { get; set; }
}

public sealed class GinsuLoopSet
{
	public string Source { get; set; }
	public float MinRpm { get; set; }
	public float MaxRpm { get; set; }
	public List<GinsuLoop> Loops { get; set; }
}

public sealed class GinsuLoop
{
	public float Rpm { get; set; }
	public string File { get; set; }
}

/// <summary>mixmap.json (tools/make_engine_loops.py): palabras del .mxb, g_REVERBFXMODULES y bASinTable del exe.</summary>
public sealed class MixMapSoundData
{
	public string Source { get; set; }
	public List<int> Words { get; set; }
	public List<ReverbModule> Reverb { get; set; }
	public List<float[]> BASinTable { get; set; }
}
