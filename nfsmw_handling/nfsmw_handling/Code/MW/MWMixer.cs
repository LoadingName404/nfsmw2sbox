using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Mezclador dinámico de NFS:MW para un auto (NFSMixMaster + los callbacks de EAXSound + los controladores SFXCTL que
/// solo alimentan al mezclador). Carga el mapa del juego (SOUND/MIXMAPS/MAPOUTPUT.mxb, exportado por tools/mixmap.py)
/// y lo corre en el paso fijo de sonido de <see cref="MWEngineSound"/>:
///   1. SFXCTL/SFXOBJ UpdateParams + UpdateMixerOutputs (SetDMIX_Input) — evento MWEngineSound.SoundUpdate,
///   2. NFSMixMaster::ProcessMixMap — <see cref="Process"/>,
///   3. SFXOBJ ProcessUpdate (GetDMixOutput) — evento MWEngineSound.SoundTick.
/// Cada sonido escribe sus entradas y lee sus salidas (VOL/PITCH/FREQ/AZIM) por número de objeto SFX del grupo del auto
/// del jugador (eSFXOBJ_PLAYER_TYPES), igual que SndBase::SetDMIX_Input / SndBase::GetDMixOutput.
///
/// Estados del mapa: eMM_MAIN (sliders de volumen, estados del juego) y eMM_PLAYERCAR con 1 instancia; el resto con 0
/// (no hay IA/tráfico/música/ambiente en el port: sus entradas a los canales se descartan como en el juego cuando no hay
/// objetos de ese estado). El sonido es local: cada cliente mezcla cada auto como si fuera el suyo (APROXIMACIÓN: el
/// juego mezcla los autos de otros con el estado eMM_AIRACECAR).
/// </summary>
[Title( "MW Mixer" )]
[Category( "NFSMW" )]
[Icon( "tune" )]
public sealed class MWMixer : Component, IMixHost
{
	[Property] public MWEngineSound EngineSound { get; set; }
	/// <summary>szMixMapFiles[eRACETYPE]: mapoutput (circuito / libre), mapoutputdrg (drag), mapoutput2cr/2dr (pantalla dividida).</summary>
	[Property] public string MixMapFile { get; set; } = "data/sound/mixmap_mapoutput.json";
	/// <summary>
	/// EAXCar::GetPOV (POVTypes): 0 paragolpes, 1 capó, 2 afuera cerca, 3 afuera lejos... La cámara del port (MWChaseCamera)
	/// es de afuera: 2 (POV_OUTSIDE_CLOSE). Cambia "Camera View Duck" (SFXCTL_Physics entrada 6) y el estado de cámara.
	/// </summary>
	[Property] public int POV { get; set; } = 2;

	// eMAINMAPSTATES
	const int eMM_MAIN = 0, eMM_PLAYERCAR = 2;
	// eSFXOBJ_PLAYER_TYPES / DEFINE_CREATABLE(0x20xx0, SFXCTL_*)
	public const int eCARSFX_SINGLE_GINSU = 1, eCARSFX_DUAL_GINSU = 2, eCARSFX_SHIFTS = 3, eCARSFX_TURBOS = 4, eCARSFX_NITRO = 5,
		eCARSFX_SKIDS = 7, eCARSFX_ROADNZ = 8, eCARSFX_WINDNZ = 9;
	const int SFXCTL_PHYSICS = 0, SFXCTL_WHEEL = 1, SFXCTL_SHIFTING = 2, SFXCTL_ENGINE = 4, SFXCTL_HYBRIDMOTOR = 5,
		SFXCTL_TUNNEL = 6, SFXCTL_3DCARPOS = 7, SFXCTL_3DREARPOS = 8, SFXCTL_3DRIGHTWHEELPOS = 0xB, SFXCTL_3DLEFTWHEELPOS = 0xC,
		SFXCTL_3DLEFTWINDPOS = 0xD, SFXCTL_3DRIGHTWINDPOS = 0xE;
	const int SFXCTL_MASTERVOL = 0, SFXCTL_GAMESTATE = 1;

	/// <summary>Un objeto SndBase: su bloque de entradas al mezclador (m_pOutPutBlock) y de salidas (m_pInputBlock).</summary>
	sealed class SndObj
	{
		public int[] OutPutBlock;
		public int[] InputBlock;
	}

	readonly Dictionary<int, SndObj> _objs = new();
	NFSMixMap _map;
	public NFSMixMap Map => _map;
	public bool IsReady => _map is { IsMapReady: true };
	public string LoadError { get; private set; }

	sealed class MixMapFileData { public List<int> Words { get; set; } }

	static int Key( int type, int state, int num ) => type | (state << 16) | (num << 4);
	static int KeyOf( int sfxid ) => sfxid & unchecked((int)0xE0FFFFF0);

	protected override void OnStart()
	{
		EngineSound ??= Components.Get<MWEngineSound>();
		var data = FileSystem.Mounted.ReadJson<MixMapFileData>( MixMapFile );
		if ( data?.Words is null || data.Words.Count < 4 )
		{
			LoadError = $"no se pudo leer {MixMapFile} (regenerar con tools/mixmap.py)";
			Log.Warning( $"MWMixer: {LoadError}" );
			return;
		}

		// objetos que existen en el port (EAXSound::GetSndBase_Object); los demás reciben g_DMIX_DummyInputBlock
		_objs[Key( 0x60000000, eMM_MAIN, SFXCTL_MASTERVOL )] = new();
		_objs[Key( 0x60000000, eMM_MAIN, SFXCTL_GAMESTATE )] = new();
		bool dual = !string.IsNullOrEmpty( EngineSound?.Data?.GinsuDecel );
		foreach ( int o in new[] { dual ? eCARSFX_DUAL_GINSU : eCARSFX_SINGLE_GINSU, eCARSFX_SHIFTS, eCARSFX_TURBOS, eCARSFX_NITRO,
			eCARSFX_SKIDS, eCARSFX_ROADNZ, eCARSFX_WINDNZ } )
			_objs[Key( 0x40000000, eMM_PLAYERCAR, o )] = new();
		foreach ( int c in new[] { SFXCTL_PHYSICS, SFXCTL_WHEEL, SFXCTL_SHIFTING, SFXCTL_ENGINE, SFXCTL_HYBRIDMOTOR, SFXCTL_TUNNEL,
			SFXCTL_3DCARPOS, SFXCTL_3DREARPOS, SFXCTL_3DRIGHTWHEELPOS, SFXCTL_3DLEFTWHEELPOS, SFXCTL_3DLEFTWINDPOS, SFXCTL_3DRIGHTWINDPOS } )
			_objs[Key( 0x60000000, eMM_PLAYERCAR, c )] = new();

		_map = new NFSMixMap( data.Words.ToArray(), this );
		_map.InitMixMap();

		// EAXSound::MixMapReadyCallback -> SafeConnectOrphanObjects: los objetos sin bloque reciben los ficticios.
		// SetInputsPtr(g_DMIX_DummyInputBlock) pone su [15] en 1 (y ese mismo bloque es el que reciben las referencias a
		// objetos que no existen: sus controles 3D quedan activos a distancia 0, como en el juego).
		NFSMixMap.g_DMIX_DummyInputBlock[15] = 1;
		foreach ( var o in _objs.Values )
		{
			o.OutPutBlock ??= new int[16];
			if ( o.InputBlock is null ) { o.InputBlock = new int[16]; o.InputBlock[15] = 1; }
		}
		InitControllers();
	}

	// ---------------------------------------------------------------- IMixHost (callbacks de EAXSound)

	int[] IMixHost.GetPointerCallback( int nid ) =>
		_objs.TryGetValue( KeyOf( nid ), out var o ) ? o.OutPutBlock : NFSMixMap.g_DMIX_DummyInputBlock;

	void IMixHost.SetSFXOutCallback( int nid, int[] ptr )
	{
		if ( _objs.TryGetValue( KeyOf( nid ), out var o ) ) o.OutPutBlock = ptr;
		for ( int n = 0; n < 15; n++ ) ptr[n] = 0;
	}

	bool IMixHost.SetSFXInputCallback( int nid, int[] ptr )
	{
		if ( !_objs.TryGetValue( KeyOf( nid ), out var o ) ) return false;
		o.InputBlock = ptr; // SndBase::SetInputsPtr
		ptr[15] = 1;
		return true; // GetStateBase()->IsAttached(): el auto siempre está conectado
	}

	int IMixHost.GetStateRefCount( int nstate ) => nstate is eMM_MAIN or eMM_PLAYERCAR ? 1 : 0;

	// ---------------------------------------------------------------- API para los sonidos (SndBase)

	SndObj Obj( int type, int state, int num ) => _objs.TryGetValue( Key( type, state, num ), out var o ) ? o : null;

	/// <summary>SndBase::SetDMIX_Input de un SFXOBJ del auto (eSFXOBJ_PLAYER_TYPES).</summary>
	public void SetDMIX_Input( int sfxObj, int index, int value )
	{
		var o = Obj( 0x40000000, eMM_PLAYERCAR, sfxObj );
		if ( o?.OutPutBlock is not null ) o.OutPutBlock[index] = value;
	}

	public int GetDMIX_InputValue( int sfxObj, int index ) => Obj( 0x40000000, eMM_PLAYERCAR, sfxObj )?.OutPutBlock?[index] ?? 0;

	/// <summary>SndBase::GetDMixOutput de un SFXOBJ del auto. type: NFSMixMap.DMX_VOL/PITCH/FREQ/AZIM/DEPTH.</summary>
	public int GetDMixOutput( int sfxObj, int idx, int type ) => GetDMixOutput( Obj( 0x40000000, eMM_PLAYERCAR, sfxObj )?.InputBlock, idx, type );

	/// <summary>AudioSettings::AudioMode (en PC, 1 por defecto): con 0 el juego no devuelve azimut.</summary>
	const int AudioMode = 1;

	static int GetDMixOutput( int[] block, int idx, int type )
	{
		if ( block is null ) return 0;
		int shift = (idx & 1) << 4;
		int outv = block[idx >> 1];
		switch ( type )
		{
			case NFSMixMap.DMX_PITCH: return NFSMixShape.GetIntPitchMultFromCents( (outv >> shift) & 0xFFFF );
			case NFSMixMap.DMX_AZIM: return AudioMode != 0 ? (outv >> shift) & 0xFFFF : 0;
			case NFSMixMap.DMX_VOL:
			case NFSMixMap.DMX_FREQ:
			case NFSMixMap.DMX_DEPTH: return (outv >> shift) & 0x7FFF;
			default: return 0;
		}
	}

	void SetCtl( int state, int ctl, int index, int value )
	{
		var o = Obj( 0x60000000, state, ctl );
		if ( o?.OutPutBlock is not null ) o.OutPutBlock[index] = value;
	}

	int GetCtl( int state, int ctl, int index ) => Obj( 0x60000000, state, ctl )?.OutPutBlock?[index] ?? 0;

	// ---------------------------------------------------------------- paso del mezclador

	/// <summary>Estado de cámara del mezclador (SndCamera::GetCurCamState).</summary>
	public int CamState => POV switch { 0 => NFSMixMap.DMIX_NFS_BUMPER_CAM, 1 => NFSMixMap.DMIX_NFS_INCAR_CAM, _ => NFSMixMap.DMIX_DEFAULT_CAM };

	/// <summary>Posiciones (metros, plano XY de s&box) de las fuentes de viento: CARSFX_WindNoise::UpdateParams las fija.</summary>
	public Vector3? WindLeftPos { get; set; }
	public Vector3? WindRightPos { get; set; }

	/// <summary>
	/// SFXCTL que solo alimentan al mezclador + NFSMixMaster::ProcessMixMap. Lo llama MWEngineSound después de
	/// SoundUpdate y antes de SoundTick.
	/// </summary>
	public void Process( float t )
	{
		if ( !IsReady || EngineSound is null ) return;
		UpdateCamera( t );
		UpdateMasterVol();
		UpdatePhysicsMixerOutputs();
		UpdateShiftingMixerOutputs();
		UpdateEngineMixerOutputs();
		UpdateHybridMixerOutputs();
		UpdateTunnelMixerOutputs();
		Update3DPositions( t );
		_map.ProcessMixMap( t, CamState );
	}

	// -------- SFXCTL_MasterVol (eMM_MAIN #0). Por defecto AudioSettings::Default (FEDatabase.cpp); son las opciones de audio
	// del menú del juego (0..1).
	[Property, Group( "Opciones de audio" )] public float MasterVol { get; set; } = 1.0f;
	[Property, Group( "Opciones de audio" )] public float SpeechVol { get; set; } = 1.0f;
	[Property, Group( "Opciones de audio" )] public float FEMusicVol { get; set; } = 0.8f;
	[Property, Group( "Opciones de audio" )] public float IGMusicVol { get; set; } = 0.8f;
	[Property, Group( "Opciones de audio" )] public float SoundEffectsVol { get; set; } = 1.0f;
	[Property, Group( "Opciones de audio" )] public float CarVol { get; set; } = 1.0f;

	void UpdateMasterVol()
	{
		int nvolindex = (int)(MasterVol * 32767.0f);
		int nmastervol = NFSMixShape.GetCurveOutput( NFSMixShape.SHAPE_UP_EQPWR, nvolindex, false );
		float fvol = nmastervol / 32767.0f;
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 0, (int)((1.0f - MasterVol * FEMusicVol * fvol) * 32767.0f) );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 1, (int)((1.0f - MasterVol * IGMusicVol * fvol) * 32767.0f) );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 2, (int)((1.0f - MasterVol * SpeechVol * fvol) * 32767.0f) );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 3, (int)((1.0f - MasterVol * SoundEffectsVol * fvol) * 32767.0f) );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 4, (int)((1.0f - MasterVol * CarVol * fvol) * 32767.0f) );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 5, (int)((1.0f - MasterVol * CarVol * fvol) * 32767.0f) );
		// 6 pausa, 7 película, 8 pursuit breaker, 9 cámara de salto: nada de eso existe en el port
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 6, 0 );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 7, 0 );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 8, 0 );
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 9, CamState == NFSMixMap.DMIX_NFS_JUMP_CAM ? 0x7FFF : 0 );
		// APROXIMACIÓN: RadarDetector::mStaticRange (detector de radar del HUD) = 0
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 10, 0 );
		// SFXCTL_GameState (eMM_MAIN #1): APROXIMACIÓN, g_ActiveSFXStates = 0 (sin persecución, NIS, etc.); quedan en 0
	}

	// -------- SFXCTL_Physics::UpdateMixerOutputs
	void UpdatePhysicsMixerOutputs()
	{
		var es = EngineSound;
		float mph = MathF.Abs( es.SpeedMph );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 0, Math.Clamp( (int)(mph * 1092.2334f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 1, Math.Clamp( (int)(mph * 546.1167f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 2, Math.Clamp( (int)(mph * 327.66998f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 3, Math.Clamp( (int)(mph * 234.05f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 4, Math.Clamp( (int)((10000.0f - es.PhysicsCtl.PhysRPM) * 3.6407778f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 10, es.PhysicsCtl.IsAccelerating ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 5, (int)(WheelsOnGround() * 32767.0f) );

		int target = POV switch { 0 => 0, 1 => 4000, >= 2 and <= 6 => 0x7FFF, _ => 0 };
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 6, SmoothI( GetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 6 ), target, 0x3FFF, 0x3FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 8, 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 7, 0 );
		// 11 = TruckSndFX (solo camiones): 0
	}

	int WheelsOnGround()
	{
		var tires = EngineSound.Vehicle?.Suspension?.Tires;
		if ( tires is null ) return 0;
		int n = 0;
		foreach ( var t in tires ) if ( t.IsOnGround ) n++;
		return n;
	}

	// -------- SFXCTL_Shifting::UpdateMixerOutputs
	void UpdateShiftingMixerOutputs()
	{
		var sh = EngineSound.ShiftingCtl;
		SetCtl( eMM_PLAYERCAR, SFXCTL_SHIFTING, 0, sh.State == ShiftStage.UpDisengage ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_SHIFTING, 1, sh.StageChanged == ShiftStage.UpEngaging ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_SHIFTING, 2, sh.IsDownShifting ? 0x7FFF : 0 );
	}

	// -------- SFXCTL_Engine: 0 = nivel de motor (UGL), 1 = compresión (UpdateCompression), 2 = Master_Vol de engineaudio
	void UpdateEngineMixerOutputs()
	{
		var es = EngineSound;
		SetCtl( eMM_PLAYERCAR, SFXCTL_ENGINE, 0, es.EngineUpgradeLevel switch { 1 => 10922, 2 => 21844, 3 => 0x7FFF, _ => 0 } );
		SetCtl( eMM_PLAYERCAR, SFXCTL_ENGINE, 1, es.CompressionStarted ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_ENGINE, 2, (int)es.Data.P( "Master_Vol", 32767f ) );
	}

	// -------- SFXCTL_HybridMotor::UpdateMixerOutputs (lo calcula MWEngineSound)
	void UpdateHybridMixerOutputs()
	{
		SetCtl( eMM_PLAYERCAR, SFXCTL_HYBRIDMOTOR, 0, EngineSound.HybridMixOut0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_HYBRIDMOTOR, 1, EngineSound.HybridMixOut1 );
	}

	/// <summary>
	/// eREVERBFX activo (SFXCTL_Tunnel::UpdateCityVerb). En el juego sale de la zona de reverb del circuito bajo el auto
	/// (ReverbAccessor + ReverbZoneCrossMap); sin zona válida usa 9 = RVRB_CITYOPEN, que es lo que da manejando por la
	/// ciudad (verificado con tools/mw_live.py: seco 32767, húmedo 11612/11613).
	/// </summary>
	[Property, Group( "Reverb" )] public int ReverbType { get; set; } = 9;
	/// <summary>m_ReverbOffset (centésimas de dB, dato 2 de la zona). 0 fuera de zonas.</summary>
	[Property, Group( "Reverb" )] public int ReverbOffset { get; set; } = 0;

	sealed class ReverbModule { public int GinsuWet { get; set; } public int GinsuDry { get; set; } public int AemsWet { get; set; } public int AemsDry { get; set; } }
	sealed class ReverbFile { public List<ReverbModule> Modules { get; set; } }
	List<ReverbModule> _reverb;
	bool _reverbToggle;

	/// <summary>Volúmenes AEMS seco/húmedo de SFXCTL_Tunnel (entradas 5 y 6), para depurar.</summary>
	public int AEMSDryVol { get; private set; }
	public int AEMSWetVol { get; private set; }

	/// <summary>
	/// SFXCTL_Tunnel::UpdateReflectionParams (PC 004beb40) en estado estable: g_REVERBFXMODULES (data/sound/reverbfx.json)
	/// → GetFloatFromHundredthsdB → ·32767. PC suma 1 al húmedo AEMS en cuadros alternos (bandera +0xD4).
	/// APROXIMACIÓN: sin zonas no hay cambios de tipo, así que no se portan las rampas de fundido entre tipos (ReflRamp).
	/// </summary>
	void UpdateReverb()
	{
		_reverb ??= FileSystem.Mounted.ReadJson<ReverbFile>( "data/sound/reverbfx.json" )?.Modules ?? new();
		if ( _reverb.Count == 0 ) return;
		var m = _reverb[Math.Clamp( ReverbType, 0, _reverb.Count - 1 )];
		int wetDb = Math.Clamp( m.AemsWet + ReverbOffset, -10000, 0 );
		AEMSDryVol = (int)(NFSMixShape.GetFloatFromHundredthsdB( m.AemsDry ) * 32767.0f);
		int wet = (int)(NFSMixShape.GetFloatFromHundredthsdB( wetDb ) * 32767.0f);
		if ( _reverbToggle ) wet = Math.Clamp( wet + 1, 0, 0x7FFF );
		_reverbToggle = !_reverbToggle;
		AEMSWetVol = wet;
	}

	// -------- SFXCTL_Tunnel::UpdateMixerOutputs (PC 004b5690)
	void UpdateTunnelMixerOutputs()
	{
		UpdateReverb();
		// APROXIMACIÓN: sin túneles ni oclusión (TrackPath y WCollisionMgr no portados): entradas 0..4 = 0.
		for ( int i = 0; i <= 4; i++ ) SetCtl( eMM_PLAYERCAR, SFXCTL_TUNNEL, i, 0 );
		// el juego solo las escribe para el auto del jugador (contexto 0)
		SetCtl( eMM_PLAYERCAR, SFXCTL_TUNNEL, 5, AEMSDryVol );
		SetCtl( eMM_PLAYERCAR, SFXCTL_TUNNEL, 6, AEMSWetVol );
	}

	// ---------------------------------------------------------------- SFXCTL_3DObjPos y derivados

	sealed class Pos3D
	{
		public int Ctl;
		public Vector3? Pos, Vel; // metros, m/s
		public bool HasDir;
		public float[,] DistToRef = new float[2, 2];
		public float[] VelCar = new float[2], VelCam = new float[2];
	}

	readonly Dictionary<int, Pos3D> _pos3d = new();
	Vector3 _carPos, _carFwd, _carLeft, _carVel, _camPos, _camVel, _camDir;
	Vector3? _prevCar, _prevCam;

	void InitControllers()
	{
		foreach ( int c in new[] { SFXCTL_3DCARPOS, SFXCTL_3DREARPOS, SFXCTL_3DRIGHTWHEELPOS, SFXCTL_3DLEFTWHEELPOS,
			SFXCTL_3DLEFTWINDPOS, SFXCTL_3DRIGHTWINDPOS } )
			_pos3d[c] = new Pos3D { Ctl = c };
	}

	/// <summary>SndCamera::UpdateCameras (posiciones en metros; s&box ya tiene Z arriba como el mundo de MW).</summary>
	void UpdateCamera( float t )
	{
		var car = EngineSound.Vehicle;
		if ( car is null ) return;
		_carPos = car.WorldPosition * MWSpace.InchesToMeters;
		_carFwd = car.WorldRotation.Forward;
		_carLeft = car.WorldRotation.Left;
		_carVel = _prevCar is { } pc && t > 0f ? (_carPos - pc) / t : Vector3.Zero;
		_prevCar = _carPos;

		var cam = Scene.Camera;
		if ( cam is null ) { _camPos = _carPos; _camDir = _carFwd; return; }
		_camPos = cam.WorldPosition * MWSpace.InchesToMeters;
		_camDir = cam.WorldRotation.Forward;
		_camVel = _prevCam is { } pk && t > 0f ? (_camPos - pk) / t : Vector3.Zero;
		_prevCam = _camPos;
	}

	void Update3DPositions( float t )
	{
		// SFXCTL_Engine::UpdateParams: posición del motor = auto + adelante·0,2 (2,0 con la cámara del capó)
		var p = _pos3d[SFXCTL_3DCARPOS];
		p.Pos = _carPos + _carFwd * (POV != 1 ? 0.2f : 2.0f);
		p.Vel = _carVel;
		p.HasDir = true;

		// SFXCTL_3DRearPos::UpdateParams: escape, 2 m atrás (más cerca si la cámara está detrás)
		float offset = 2.0f;
		if ( POV != 0 && POV != 1 ) offset = MathF.Min( offset, Dist2D( _carPos, _camPos ) - 1.0f );
		p = _pos3d[SFXCTL_3DREARPOS];
		p.Pos = _carPos - _carFwd * offset;
		p.HasDir = true;

		// SFXCTL_Wheel::GenerateWheelPosition (gfTireOffsetDist = 5, gfTireFwdOffsetDist = 3)
		const float gfTireOffsetDist = 5.0f, gfTireFwdOffsetDist = 3.0f;
		_pos3d[SFXCTL_3DLEFTWHEELPOS].Pos = _carPos + _carLeft * gfTireOffsetDist + _carFwd * gfTireFwdOffsetDist;
		_pos3d[SFXCTL_3DRIGHTWHEELPOS].Pos = _carPos - _carLeft * gfTireOffsetDist + _carFwd * gfTireFwdOffsetDist;

		// CARSFX_WindNoise (si no hay MWWindSound quedan sin posición, como un objeto sin asignar)
		_pos3d[SFXCTL_3DLEFTWINDPOS].Pos = WindLeftPos;
		_pos3d[SFXCTL_3DRIGHTWINDPOS].Pos = WindRightPos;

		foreach ( var c in _pos3d.Values ) UpdateParams3D( c );
	}

	static float Dist2D( Vector3 a, Vector3 b ) => MathF.Sqrt( (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) );

	/// <summary>SFXCTL_3DObjPos::UpdateParams + GenerateSinglePlayerMix + UpdateDoppler.</summary>
	void UpdateParams3D( Pos3D c )
	{
		int ctl = c.Ctl;
		if ( c.Pos is not { } obj )
		{
			SetCtl( eMM_PLAYERCAR, ctl, NFSMixMap.DMX_AZIM, 0 );
			SetCtl( eMM_PLAYERCAR, ctl, NFSMixMap.DMX_PITCH, -1 );
			SetCtl( eMM_PLAYERCAR, ctl, NFSMixMap.DMX_FREQ, 0 );
			SetCtl( eMM_PLAYERCAR, ctl, NFSMixMap.DMX_VOL, -1 );
			SetCtl( eMM_PLAYERCAR, ctl, 15, GetCtl( eMM_PLAYERCAR, ctl, 15 ) & ~1 );
			return;
		}
		SetCtl( eMM_PLAYERCAR, ctl, 15, GetCtl( eMM_PLAYERCAR, ctl, 15 ) | 1 );
		SetCtl( eMM_PLAYERCAR, ctl, 11, 0 ); // m_PlayerRef

		// GenerateSinglePlayerMix (SINGLE_PLAYER)
		var camDir2 = Norm2( _camDir );
		SetCtl( eMM_PLAYERCAR, ctl, 3, CameraAngle( obj, _camPos, camDir2 ) );
		SetCtl( eMM_PLAYERCAR, ctl, 1, (int)(Dist2D( obj, _camPos ) * 100.0f) );
		var carDir2 = Norm2( _carFwd );
		SetCtl( eMM_PLAYERCAR, ctl, 2, CameraAngle( obj, _carPos, carDir2 ) );
		SetCtl( eMM_PLAYERCAR, ctl, 0, (int)(Dist2D( obj, _carPos ) * 100.0f) );
		if ( !c.HasDir )
		{
			SetCtl( eMM_PLAYERCAR, ctl, 5, 0 );
			SetCtl( eMM_PLAYERCAR, ctl, 6, 0 );
			SetCtl( eMM_PLAYERCAR, ctl, 10, 0 );
		}

		// UpdateDoppler
		if ( c.Vel is not { } vel ) return;
		var velToCar = vel - _carVel;
		var velToCam = vel - _camVel;
		c.DistToRef[0, 1] = c.DistToRef[0, 0];
		c.DistToRef[1, 1] = c.DistToRef[1, 0];
		c.DistToRef[0, 0] = _carPos.Distance( obj );
		c.DistToRef[1, 0] = _camPos.Distance( obj );
		c.VelCar[1] = c.VelCar[0];
		c.VelCar[0] = velToCar.Length;
		c.VelCam[1] = c.VelCam[0];
		c.VelCam[0] = velToCam.Length;
		if ( c.DistToRef[0, 1] > c.DistToRef[0, 0] ) c.VelCar[0] = -c.VelCar[0];
		if ( c.DistToRef[1, 1] > c.DistToRef[1, 0] ) c.VelCam[0] = -c.VelCam[0];
		if ( (c.VelCar[1] < 0f && 0f < c.VelCar[0]) || (0f < c.VelCar[1] && c.VelCar[0] < 0f) )
			SetCtl( eMM_PLAYERCAR, ctl, 15, GetCtl( eMM_PLAYERCAR, ctl, 15 ) | unchecked((int)0x80000000) );
		if ( (c.VelCam[1] < 0f && 0f < c.VelCam[0]) || (0f < c.VelCam[1] && c.VelCam[0] < 0f) )
			SetCtl( eMM_PLAYERCAR, ctl, 15, GetCtl( eMM_PLAYERCAR, ctl, 15 ) | 0x40000000 );
		SetCtl( eMM_PLAYERCAR, ctl, 13, (int)(c.VelCar[0] * 100.0f) );
		SetCtl( eMM_PLAYERCAR, ctl, 14, (int)(c.VelCam[0] * 100.0f) );
	}

	static Vector2 Norm2( Vector3 v )
	{
		var d = new Vector2( v.x, v.y );
		float l = d.Length;
		return l > 0f ? d / l : Vector2.Zero;
	}

	/// <summary>
	/// SFXCTL_3DObjPos::SetCameraAngle (PC 004b5d70): ángulo = 0x4000 − bASin(dot), y ~ángulo si el producto cruz es
	/// negativo. Las posiciones son del mundo de render de MW (X, Y en el piso, Z arriba), que tiene los mismos ejes que
	/// s&box (ver MWSpace.Dir), así que el signo izquierda/derecha es el del juego.
	/// </summary>
	static int CameraAngle( Vector3 obj, Vector3 refPos, Vector2 refDir )
	{
		var v = new Vector2( obj.x - refPos.x, obj.y - refPos.y );
		float l = v.Length;
		var n = l > 0f ? v / l : Vector2.Zero; // bNormalize
		int angle = (0x4000 - BASin( n.x * refDir.x + n.y * refDir.y )) & 0xFFFF;
		if ( n.x * refDir.y - n.y * refDir.x < 0.0f ) angle = (-1 - angle) & 0xFFFF;
		return angle;
	}

	sealed class BASinFile { public List<float[]> Table { get; set; } }
	static float[][] _bASinTable;

	/// <summary>bASin (bWare/bMath, PC 0045dd10): tabla bASinTable del exe (data/sound/basin_table.json).</summary>
	static int BASin( float x )
	{
		_bASinTable ??= FileSystem.Mounted.ReadJson<BASinFile>( "data/sound/basin_table.json" )?.Table?.ToArray() ?? Array.Empty<float[]>();
		bool negative = false;
		if ( x < 0.0f ) { x = -x; negative = true; }
		if ( x >= 1.0f ) return negative ? 0xC000 : 0x4000;
		if ( _bASinTable.Length == 0 ) return 0;

		int fix_x = (int)(x * 65536.0f);
		int table_number = 0, table_size = 0x8000, table_top = 0x8000;
		while ( fix_x >= table_top && table_number < 11 )
		{
			table_size >>= 1;
			table_number++;
			table_top += table_size;
		}
		int table_bottom = table_top - table_size;
		int table_index = (fix_x - table_bottom) >> (11 - table_number);
		int table_spacing = Math.Min( table_number * 16 + table_index, _bASinTable.Length - 1 );
		float table_x = (table_bottom + table_index * (table_size >> 4)) * 1.52587890625e-05f;
		float remainder_x = x - table_x;
		int a = ((int)_bASinTable[table_spacing][0] - (int)(remainder_x * _bASinTable[table_spacing][1] * -65536.0f)) & 0xFFFF;
		return negative ? (0x10000 - a) & 0xFFFF : a;
	}

	static int SmoothI( int curr, int target, int deltaUp, int deltaDown )
	{
		if ( target > curr + deltaUp ) return curr + deltaUp;
		if ( target < curr - deltaDown ) return curr - deltaDown;
		return target;
	}

	// ---------------------------------------------------------------- depuración

	/// <summary>Texto con las salidas de un SFXOBJ (para consola / run_csharp).</summary>
	public string DebugOutputs( int sfxObj )
	{
		var o = Obj( 0x40000000, eMM_PLAYERCAR, sfxObj );
		if ( o?.InputBlock is null ) return "(sin bloque)";
		var parts = new List<string>();
		for ( int i = 0; i < 30; i++ ) parts.Add( $"{i}:{(short)((o.InputBlock[i >> 1] >> ((i & 1) << 4)) & 0xFFFF)}" );
		return $"conectado={o.InputBlock[15] & 1} " + string.Join( " ", parts );
	}

	public string DebugInputs( int sfxObj, bool ctl = false, int state = eMM_PLAYERCAR )
	{
		var o = Obj( ctl ? 0x60000000 : 0x40000000, state, sfxObj );
		return o?.OutPutBlock is null ? "(sin bloque)" : string.Join( " ", o.OutPutBlock );
	}
}
