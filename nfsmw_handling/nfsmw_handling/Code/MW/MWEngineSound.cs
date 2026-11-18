using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Sonido de motor de NFS:MW con GINSU (síntesis granular sobre la grabación real del motor).
/// Cada cuadro corre los controladores del juego en su orden: SFXCTL_Physics -> SFXCTL_Shifting -> SFXCTL_Engine
/// -> SFXCTL_HybridMotor::UpdateDualMixEng (mezcla aceleración/desaceleración). Falta la capa AEMS del juego.
/// Los demás sonidos del auto (cambios, turbo, nitro) leen los controladores de aquí.
/// </summary>
[Title( "MW Engine Sound" )]
[Category( "NFSMW" )]
[Icon( "graphic_eq" )]
public sealed class MWEngineSound : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public string SoundFile { get; set; } = "data/sound/engine_bmwm3gtre46.json";
	[Property, Range( 0, 2 )] public float Volume { get; set; } = 1f;

	/// <summary>Milisegundos de audio que se mantienen en cola.</summary>
	[Property] public float BufferMs { get; set; } = 100f;

	/// <summary>Sonido 3D de s&box (atenuación, reverb, HRTF). El juego solo panea el motor del jugador.</summary>
	[Property] public bool Spatial { get; set; } = false;

	public sealed class SoundData
	{
		public string EngineAudio { get; set; }
		public string GinsuAccel { get; set; }
		public string GinsuDecel { get; set; }
		public Dictionary<string, float> Params { get; set; } = new();
		public float[] PhysicsRPM_Map { get; set; }
		public ShiftPatternData Shift { get; set; }
		public List<SampleInfo> Sweeteners { get; set; } = new();
		public List<SampleInfo> Whine { get; set; } = new();
		public TurboData Turbo { get; set; }
		public List<List<SampleInfo>> Nitrous { get; set; } = new();
		public List<List<SampleInfo>> Wind { get; set; } = new();
		public List<SampleInfo> RoadNoise { get; set; } = new();
		public List<SampleInfo> Tranny { get; set; } = new();
		public Dictionary<string, int> SurfaceRoadNoiseLoop { get; set; } = new();
		public float P( string k, float def = 0f ) => Params.TryGetValue( k, out var v ) ? v : def;
	}

	sealed class Voice
	{
		public GinsuSynth Synth;
		public SincResampler Resampler;
		public SoundStream Stream;
		public SoundHandle Handle;
		public short[] Out = new short[480];
	}

	// SFXCTL_HybridMotor
	const float SMOOTHNESS_FACTOR = 0.2f;
	const int MAX_VOL_CHANGE = 7000;
	const float DELTA_RPM_OFFSET = 10f;
	const float TRQ_THRESHOLD = 35f;
	static readonly SndSlope TrqThreshold = new( 0f, 1f, 0f, TRQ_THRESHOLD );

	SoundData _snd;
	Voice _accel, _decel;
	Graph _decelCrossfade;
	readonly SndAverage _avgDeltaRpm = new( 4 );
	float _prevPhysRpm;
	float _mixAccelGinsu, _mixDecelGinsu;
	int _volAccelGinsu, _volDecelGinsu;
	float _tSteadyDuration;
	int _steadyFrameCnt;
	readonly Random _rnd = new();

	public SoundData Data => _snd;
	public SfxPhysics PhysicsCtl { get; private set; }
	public SfxShifting ShiftingCtl { get; private set; }
	public SfxEngine EngineCtl { get; private set; }
	/// <summary>SndBase::m_fRunningTime.</summary>
	public float RunningTime { get; private set; }

	protected override void OnStart()
	{
		Vehicle ??= Components.Get<MWVehicle>();
		_snd = FileSystem.Mounted.ReadJson<SoundData>( SoundFile );
		if ( _snd is null ) { Log.Warning( $"MWEngineSound: no se pudo leer {SoundFile}" ); return; }

		_accel = MakeVoice( _snd.GinsuAccel );
		_decel = MakeVoice( _snd.GinsuDecel );

		// SFXCTL_HybridMotor::SetupSFX: ventana de RPM donde suena la grabación de desaceleración
		float min = _snd.P( "GINSU_Decel_MinRPM" ), max = _snd.P( "GINSU_Decel_MaxRPM" );
		float diff = max - min;
		_decelCrossfade = new Graph( (0f, 0f), (min, 0f), (min + diff * _snd.P( "GINSU_DECEL_FADE_OUT" ), 1f),
			(max - diff * _snd.P( "GINSU_DECEL_FADE_IN" ), 1f), (max, 0f) );

		PhysicsCtl = new SfxPhysics();
		ShiftingCtl = new SfxShifting( _snd.Shift ?? new ShiftPatternData(), PhysicsCtl );
		EngineCtl = new SfxEngine( PhysicsCtl, ShiftingCtl );
		ShiftingCtl.Attach( EngineCtl );
		_avgDeltaRpm.Flush( 0f );

		// mezclador dinámico (SOUND/MIXMAPS): componente local, se crea si la escena no lo tiene
		if ( UseMixer ) Mixer = Components.GetOrCreate<MWMixer>();
	}

	/// <summary>Usa el mezclador dinámico del juego (MWMixer). Sin él, las salidas se toman como 0x7FFF (lo de antes).</summary>
	[Property] public bool UseMixer { get; set; } = true;
	public MWMixer Mixer { get; private set; }

	/// <summary>EAXCar::GetEngineUpgradeLevel (AEMS_LEVEL0..3): auto de serie = 0. Entrada 0 de SFXCTL_Engine.</summary>
	[Property] public int EngineUpgradeLevel { get; set; } = 0;
	/// <summary>SFXCTL_Engine::UpdateCompression arrancó una compresión en este paso (entrada 1 del mezclador).</summary>
	public bool CompressionStarted { get; private set; }
	/// <summary>Entradas 0 y 1 de SFXCTL_HybridMotor (UpdateMixerOutputs): crucero estable y ΔRPM respecto del umbral.</summary>
	public int HybridMixOut0 { get; private set; }
	public int HybridMixOut1 { get; private set; }
	int _prevDeltaRpmMix;
	/// <summary>Salidas de CARSFX_*GinsuEng (obj. 1 o 2) para depurar: volumen (2) y pitch (4, 0x1000 = 1).</summary>
	public int GinsuDMixVol { get; private set; } = 0x7FFF;
	public int GinsuDMixPitch { get; private set; } = 0x1000;

	/// <summary>Objeto SFX del motor GINSU en el mezclador: CARSFX_DualGinsuEng (2) si hay grabación de desaceleración.</summary>
	public int GinsuSfxObj => string.IsNullOrEmpty( _snd?.GinsuDecel ) ? MWMixer.eCARSFX_SINGLE_GINSU : MWMixer.eCARSFX_DUAL_GINSU;

	Voice MakeVoice( string file )
	{
		if ( string.IsNullOrEmpty( file ) ) return null;
		var data = GinsuData.Load( FileSystem.Mounted.ReadAllBytes( file ).ToArray() );
		var v = new Voice { Synth = new GinsuSynth( data, data.MinFrequency ) };
		v.Resampler = new SincResampler( data.SampleRate, buf => v.Synth.NextPacket( buf ) );
		v.Stream = new SoundStream( SincResampler.OutputRate, 1 );
		return v;
	}

	protected override void OnDestroy()
	{
		foreach ( var v in new[] { _accel, _decel } )
		{
			if ( v is null ) continue;
			v.Handle?.Stop( 0f );
			v.Stream?.Dispose();
		}
	}

	/// <summary>
	/// Paso fijo de los controladores. APROXIMACIÓN: el juego los corre una vez por cuadro (sus smooth() y cargas
	/// son "por cuadro"); aquí se fija a 60 Hz para que no dependa de los FPS de s&box.
	/// </summary>
	public const float TickRate = 60f;

	/// <summary>Fase 2 de cada paso, después del mezclador: CARSFX_*::ProcessUpdate (leen GetDMixOutput).</summary>
	public event Action<float> SoundTick;

	float _tickAcc;
	float _ginsuRpm;

	protected override void OnUpdate()
	{
		if ( _snd is null || Vehicle?.Engine is null ) return;
		_tickAcc = Math.Min( _tickAcc + Time.Delta, 0.25f );
		const float step = 1f / TickRate;
		while ( _tickAcc >= step )
		{
			_tickAcc -= step;
			Tick( step );
		}

		// CARSFX_DualGinsuEng::SetGinsuParams: volumen = m_EngVol*Ginsu · GetDMixOutput(2) >> 15, pitch × GetDMixOutput(4).
		// Sin mezclador, Master_Vol (engineaudio) se aplica directo (es lo que el mapa hace con "Attrib Mast Vol").
		float pitchMult = 1f;
		int accel, decel;
		if ( Mixer is { IsReady: true } )
		{
			GinsuDMixVol = Mixer.GetDMixOutput( GinsuSfxObj, 2, NFSMixMap.DMX_VOL );
			GinsuDMixPitch = Mixer.GetDMixOutput( GinsuSfxObj, 4, NFSMixMap.DMX_PITCH );
			accel = _volAccelGinsu * GinsuDMixVol >> 15;
			decel = _volDecelGinsu * GinsuDMixVol >> 15;
			pitchMult = GinsuDMixPitch / 4096f;
		}
		else
		{
			float master = _snd.P( "Master_Vol", 32767f ) / 32767f;
			accel = (int)(_volAccelGinsu * master);
			decel = (int)(_volDecelGinsu * master);
		}
		Feed( _accel, _ginsuRpm, SndMath.Vol( accel ) * Volume, pitchMult );
		Feed( _decel, _ginsuRpm, SndMath.Vol( decel ) * Volume, pitchMult );
	}

	/// <summary>Velocidad en mph (GetVelocityMagnitudeMPH).</summary>
	public float SpeedMph => (Vehicle?.Context?.AbsoluteSpeed ?? 0f) * 2.23693629f;

	void Tick( float t )
	{
		RunningTime += t;
		var engine = Vehicle.Engine;

		// controladores, en el orden del juego
		PhysicsCtl.Update( engine, Vehicle.Spec, _snd.PhysicsRPM_Map );
		float speedMph = SpeedMph;
		ShiftingCtl.UpdateParams( t, RunningTime, Math.Clamp( engine.Controls.Brake, 0f, 1f ), speedMph );
		bool compression = EngineCtl.PlayCompression; // UpdateCompression consume la bandera y arranca la compresión
		EngineCtl.UpdateParams( t );
		CompressionStarted = compression;

		UpdateDeltaRPM();
		float aemsRpm = Math.Clamp( EngineCtl.EngRPM, 1000f, 10000f );
		_ginsuRpm = (aemsRpm - 1000f) / 9000f * (_snd.P( "MaxRPM" ) - _snd.P( "MinRPM" )) + _snd.P( "MinRPM" );
		UpdateDualMixEng( _ginsuRpm );
		UpdateVolumeRedlining();
		UpdateMixerOutputs( speedMph );

		// orden de EAXSound::Update: UpdateParams/UpdateMixerOutputs de todos -> ProcessMixMap -> ProcessUpdate
		SoundUpdate?.Invoke( t );
		if ( Mixer is { IsReady: true } ) Mixer.Process( t );
		SoundTick?.Invoke( t );
	}

	/// <summary>Fase 1 de cada paso: CARSFX_*::UpdateParams + UpdateMixerOutputs (entradas del mezclador).</summary>
	public event Action<float> SoundUpdate;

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
			else if ( sh.State is ShiftStage.UpEngaging or ShiftStage.UpLfo ) _avgDeltaRpm.Record( MathF.Abs( audDelta ) );
			else _avgDeltaRpm.Record( audDelta );
		}
		else _avgDeltaRpm.Record( phyDelta );
		_avgDeltaRpm.Recalculate();
	}

	/// <summary>SFXCTL_HybridMotor::UpdateDualMixEng (solo las capas GINSU; la AEMS no está portada).</summary>
	void UpdateDualMixEng( float ginsuRpm )
	{
		float accelDecelMix = TrqThreshold.GetValue( EngineCtl.EngTorque );
		bool smoothing = !(ShiftingCtl.IsActive && ShiftingCtl.State == ShiftStage.UpEngaging);

		float dRpm = _avgDeltaRpm.Value;
		float adt = _snd.P( "AccelDeltaRPMThreshold", 100f );
		float ddt = _snd.P( "DecelDeltaRPMThreshold", 100f );
		float pctAccel = Math.Clamp( 1f - (adt - MathF.Abs( dRpm + DELTA_RPM_OFFSET )) / adt, 0f, 1f );
		float pctDecel = Math.Clamp( 1f - (ddt - MathF.Abs( dRpm + DELTA_RPM_OFFSET )) / ddt, 0f, 1f );

		float accelGinsuA = pctAccel * (_snd.P( "GINSUMix_L_RPM" ) - _snd.P( "GINSUMix_S_RPM" )) + _snd.P( "GINSUMix_S_RPM" );
		float decelGinsuD = pctDecel * (_snd.P( "DECEL_GINSUMix_L_RPM" ) - _snd.P( "DECEL_GINSUMix_S_RPM" )) + _snd.P( "DECEL_GINSUMix_S_RPM" );
		decelGinsuD *= _decelCrossfade.GetValue( ginsuRpm );
		float accelGinsuD = _snd.P( "Ginsu_ACL_Neg_S_RPM" ); // el juego resta L - L (siempre 0): queda solo S

		float newAccel = U.Lerp( accelGinsuD, accelGinsuA, accelDecelMix );
		float newDecel = U.Lerp( decelGinsuD, 0f, accelDecelMix );
		if ( smoothing )
		{
			_mixAccelGinsu = SndMath.Smooth( _mixAccelGinsu, newAccel, SMOOTHNESS_FACTOR );
			_mixDecelGinsu = SndMath.Smooth( _mixDecelGinsu, newDecel, SMOOTHNESS_FACTOR );
		}
		else
		{
			_mixAccelGinsu = newAccel;
			_mixDecelGinsu = newDecel;
		}

		float volFactor = EngineCtl.EngineVol / 32767f;
		int volA = (int)(_mixAccelGinsu * _snd.P( "GINSUAccelVol", 32767f ) * volFactor);
		int volD = (int)(_mixDecelGinsu * _snd.P( "GinsuDecelVol", 32767f ) * volFactor);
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

	/// <summary>
	/// SFXCTL_HybridMotor::UpdateVolumeRedlining. En el corte el juego baja GINSU a 0,15 y sube la muestra de corte
	/// de la capa AEMS (m_EngVolRedLine). APROXIMACIÓN: sin la capa AEMS eso dejaría el motor casi mudo, así que solo
	/// se aplica si <see cref="RedlineDuck"/> está activo.
	/// </summary>
	[Property] public bool RedlineDuck { get; set; } = false;

	void UpdateVolumeRedlining()
	{
		if ( !RedlineDuck ) return;
		_volAccelGinsu = (int)(_volAccelGinsu * EngineCtl.RedLineEngFactor.Value);
		_volDecelGinsu = (int)(_volDecelGinsu * EngineCtl.RedLineEngFactor.Value);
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
		HybridMixOut0 = SmoothI( HybridMixOut0, on ? 0x7FFF : 0, 983, 196 );
		float adt = _snd.P( "AccelDeltaRPMThreshold", 100f );
		float pct = Math.Clamp( 1f - (adt - MathF.Abs( _avgDeltaRpm.LastRecorded )) / adt, 0f, 1f );
		int output = SmoothI( HybridMixOut1, (int)(pct * 32767f), 3000, 3000 );
		if ( !EngineCtl.WasRedlining && EngineCtl.IsRedlining ) _prevDeltaRpmMix = output / 2;
		if ( !ShiftingCtl.IsActive && WheelsOnGround() > 0 ) HybridMixOut1 = output;
		if ( EngineCtl.IsRedlining ) HybridMixOut1 = _prevDeltaRpmMix;
	}

	int WheelsOnGround()
	{
		int n = 0;
		var tires = Vehicle?.Suspension?.Tires;
		if ( tires is not null ) foreach ( var w in tires ) if ( w.IsOnGround ) n++;
		return n;
	}

	/// <summary>smooth(curr, target, deltaUp, deltaDown) de OldSoundTemplates.hpp, en enteros.</summary>
	static int SmoothI( int curr, int target, int deltaUp, int deltaDown )
	{
		if ( target > curr + deltaUp ) return curr + deltaUp;
		if ( target < curr - deltaDown ) return curr - deltaDown;
		return target;
	}

	void Feed( Voice v, float freq, float volume, float pitchMult )
	{
		if ( v is null ) return;
		var data = v.Synth.Data;

		// CARSFX_DualGinsuEng::SetGinsuParams: por debajo de la grabación se baja el pitch
		float pitch = 1f;
		if ( freq < data.MinFrequency )
		{
			pitch = freq / data.MinFrequency;
			freq = data.MinFrequency;
		}
		v.Synth.UpdateFrequency( freq, 60f );

		// el pitch (por debajo de la grabación) se aplica al remuestrear: a s&box le llega a 48 kHz y pitch 1
		int target = (int)(BufferMs * 0.001f * SincResampler.OutputRate);
		int guard = 0;
		while ( v.Stream.QueuedSampleCount < target && guard++ < 64 )
		{
			v.Resampler.Process( v.Out, pitch * pitchMult );
			v.Stream.WriteData( new ReadOnlySpan<short>( v.Out ) );
		}

		if ( v.Handle is null || !v.Handle.IsValid() )
		{
			v.Handle = v.Stream.Play( volume, 1f );
			MWAudio.Configure( v.Handle, Spatial );
		}
		v.Handle.Volume = volume;
		v.Handle.Position = WorldPosition;
	}
}
