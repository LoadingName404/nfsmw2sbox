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
	/// <summary>Módulo AEMS CAR_TRANNY exportado por tools/aems_sim.py.</summary>
	[Property] public string TrannyModuleFile { get; set; } = "mw_addon/sound/aems_car_tranny.json";
	[Property] public ScriptResource TrannyModuleData { get; set; }
	[Property, Range( 0, 2 )] public float Volume { get; set; } = 1f;
	/// <summary>Usa el mezclador dinámico del juego. Sin él, sus salidas valen VOL 0x7FFF, PITCH 0x1000.</summary>
	[Property] public bool UseMixer { get; set; } = true;
	/// <summary>EAXCar::GetEngineUpgradeLevel (AEMS_LEVEL0..3): auto de serie = 0.</summary>
	[Property] public int EngineUpgradeLevel { get; set; } = 0;
	/// <summary>Módulo AEMS Csis::CAR del banco del motor (BankName_mainRAM), exportado por tools/aems_sim.py.</summary>
	[Property] public string AemsEngineModuleFile { get; set; } = "mw_addon/sound/aems_engine_bmwm3gtre46.json";
	[Property] public ScriptResource AemsEngineModuleData { get; set; }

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

	public float GinsuRpm { get; private set; }
	public bool CompressionStarted { get; private set; }
	public int HybridMixOut0 { get; private set; }
	public int HybridMixOut1 { get; private set; }
	public int GinsuDMixVol { get; private set; } = 0x7FFF;
	public int GinsuDMixPitch { get; private set; } = 0x1000;
	public int VolAccelGinsu => _volAccelGinsu;
	public int VolDecelGinsu => _volDecelGinsu;

	/// <summary>Objeto SFX del motor GINSU en el mezclador: CARSFX_DualGinsuEng (2) si hay grabación de desaceleración.</summary>
	public int GinsuSfxObj => Data != null && !string.IsNullOrEmpty( Data.GinsuDecel ) ? MWMixer.eCARSFX_DUAL_GINSU : MWMixer.eCARSFX_SINGLE_GINSU;

	/// <summary>Velocidad en mph (GetVelocityMagnitudeMPH).</summary>
	public float SpeedMph => Vehicle != null && Vehicle.Context != null ? Vehicle.Context.AbsoluteSpeed * 2.23693629f : 0f;

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( SandboxCar == null ) SandboxCar = Components.Get<MWSandboxCar>();
		if ( ChaseCamera == null ) ChaseCamera = Components.GetInDescendants<MWChaseCamera>();
		Data = Json.Deserialize<CarSoundData>( MWData.Text( SoundData, SoundFile ) );
		if ( Data == null ) { Log.Warning( "MWCarSound: no se pudo leer " + SoundFile ); return; }
	}

	/// <summary>Arranque diferido: hace falta que MWVehicle ya tenga motor y suspensión.</summary>
	void Init()
	{
		_ready = true;
		if ( Data.Ginsu != null )
		{
			_accel = new GinsuLoopBank( Data.Ginsu.Accel );
			_decel = new GinsuLoopBank( Data.Ginsu.Decel );
		}

		// SFXCTL_HybridMotor::SetupSFX: ventana de RPM donde suena la grabación de desaceleración
		float min = Data.P( "GINSU_Decel_MinRPM", 0f ), max = Data.P( "GINSU_Decel_MaxRPM", 0f );
		float diff = max - min;
		_decelCrossfade = new Graph( new float[] { 0f, 0f, min, 0f, min + diff * Data.P( "GINSU_DECEL_FADE_OUT", 0f ), 1f,
			max - diff * Data.P( "GINSU_DECEL_FADE_IN", 0f ), 1f, max, 0f } );

		PhysicsCtl = new SfxPhysics();
		ShiftingCtl = new SfxShifting( Data.Shift, PhysicsCtl );
		EngineCtl = new SfxEngine( PhysicsCtl, ShiftingCtl );
		ShiftingCtl.Attach( EngineCtl );
		_avgDeltaRpm.Flush( 0f );

		if ( UseMixer ) CreateMixer();

		Shift = new CarSfxShift( this );
		Turbo = new CarSfxTurbo( this );
		Nitrous = new CarSfxNitrous( this );
		Skids = new CarSfxSkids( this );
		RoadNoise = new CarSfxRoadNoise( this );
		Wind = new CarSfxWind( this );
		Tranny = new CarSfxTranny( this, Json.Deserialize<AemsModuleData>( MWData.Text( TrannyModuleData, TrannyModuleFile ) ) );
		AemsEngine = new CarSfxAemsEngine( this, Json.Deserialize<AemsModuleData>( MWData.Text( AemsEngineModuleData, AemsEngineModuleFile ) ) );
	}

	void CreateMixer()
	{
		var mm = Json.Deserialize<MixMapSoundData>( MWData.Text( MixMapData, MixMapFile ) );
		if ( mm == null || mm.Words == null || mm.Words.Count < 4 ) { Log.Warning( "MWCarSound: no se pudo leer " + MixMapFile ); return; }
		float[][] basin = null;
		if ( mm.BASinTable != null ) basin = mm.BASinTable.ToArray();
		Mixer = new MWMixer( this, mm.Words.ToArray(), mm.Reverb, basin );
	}

	protected override void OnDestroy()
	{
		foreach ( var v in _voices ) v.Stop();
		if ( _accel != null ) _accel.StopAll();
		if ( _decel != null ) _decel.StopAll();
	}

	public void AddVoice( SndVoice v ) { _voices.Add( v ); }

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
		if ( !_ready ) Init();

		if ( Mixer != null && ChaseCamera.IsValid() ) Mixer.POV = ChaseCamera.CurrentPov;

		_tickAcc = MathF.Min( _tickAcc + Time.Delta, 0.25f );
		float step = 1f / TickRate;
		while ( _tickAcc >= step )
		{
			_tickAcc -= step;
			Tick( step );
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
		var pos = WorldPosition;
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
		if ( Mixer != null && Mixer.IsReady ) return Mixer.GetDMixOutput( sfxObj, idx, type );
		if ( type == NFSMixMap.DMX_PITCH ) return 0x1000;
		if ( type == NFSMixMap.DMX_FREQ ) return 25000;
		if ( type == NFSMixMap.DMX_AZIM ) return 0;
		return 0x7FFF;
	}

	/// <summary>SndBase::SetDMIX_Input.</summary>
	public void SetDMIX_Input( int sfxObj, int idx, int value )
	{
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

	public float WheelTraction( int soundIdx ) => SoundTire( soundIdx ).Traction;
	public bool WheelOnGround( int soundIdx ) => SoundTire( soundIdx ).IsOnGround;

	public static string At( List<SndSample> l, int i ) => l != null && i >= 0 && i < l.Count && l[i] != null ? l[i].File : "";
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
