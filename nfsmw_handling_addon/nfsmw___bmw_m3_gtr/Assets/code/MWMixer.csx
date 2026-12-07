using System;
using System.Collections.Generic;

/// <summary>
/// Mezclador dinámico de NFS:MW para un auto (NFSMixMaster + los callbacks de EAXSound + los SFXCTL que solo alimentan
/// al mezclador). Port de nfsmw_handling/Code/MW/MWMixer.cs a .csx (tarea 02): allá era un componente; aquí es una clase
/// que crea y corre <see cref="MWCarSound"/> en su paso fijo:
///   1. CARSFX/SFXCTL UpdateParams + UpdateMixerOutputs (SetDMIX_Input),
///   2. NFSMixMaster::ProcessMixMap — <see cref="Process"/>,
///   3. CARSFX ProcessUpdate (GetDMixOutput).
/// Estados del mapa: eMM_MAIN y eMM_PLAYERCAR con 1 instancia; el resto con 0.
/// Multijugador 07: un segundo mezclador por cliente (<see cref="MWAiCarSound"/>) lleva los autos ajenos como el juego
/// lleva los de IA: eMM_MAIN + eMM_AIRACECAR con <see cref="AiInstances"/> instancias y sin eMM_PLAYERCAR.
/// APROXIMACIÓN: el juego tiene un solo mezclador para todo; aquí, si además manejas, eMM_MAIN se procesa dos veces
/// (los dos con las mismas entradas, así que dan lo mismo).
/// </summary>
public sealed class MWMixer
{
	// eMAINMAPSTATES
	const int eMM_MAIN = 0;
	const int eMM_PLAYERCAR = 2;
	/// <summary>Autos de IA (multijugador 07: autos de otros jugadores).</summary>
	public const int eMM_AIRACECAR = 3;
	/// <summary>CSTATEMGR_AICar::EnterWorld (PC 004f3000): min(rivales, 4) estados.</summary>
	public const int AiInstanceCount = 4;
	/// <summary>Estado de los choques (tarea 05): SFXObj_Collision + SFXCTL_3DColPos/3DScrapePos por instancia.</summary>
	public const int eMM_COLLISION = 7;
	/// <summary>CSTATEMGR_Collision::EnterWorld crea 10 estados.</summary>
	public const int CollisionInstances = 10;
	// eSFXOBJ_PLAYER_TYPES / DEFINE_CREATABLE(0x20xx0, SFXCTL_*)
	/// <summary>CARSFX_AEMSEngine: motor solo AEMS de los autos de IA (CSTATEMGR_AICar sin GINSU).</summary>
	public const int eCARSFX_AEMS_ENGINE = 0;
	public const int eCARSFX_SINGLE_GINSU = 1;
	public const int eCARSFX_DUAL_GINSU = 2;
	public const int eCARSFX_SHIFTS = 3;
	public const int eCARSFX_TURBOS = 4;
	public const int eCARSFX_NITRO = 5;
	public const int eCARSFX_SKIDS = 7;
	public const int eCARSFX_ROADNZ = 8;
	public const int eCARSFX_WINDNZ = 9;
	const int SFXCTL_PHYSICS = 0;
	const int SFXCTL_WHEEL = 1;
	const int SFXCTL_SHIFTING = 2;
	const int SFXCTL_ENGINE = 4;
	const int SFXCTL_HYBRIDMOTOR = 5;
	const int SFXCTL_TUNNEL = 6;
	const int SFXCTL_3DCARPOS = 7;
	const int SFXCTL_3DREARPOS = 8;
	const int SFXCTL_3DRIGHTWHEELPOS = 0xB;
	const int SFXCTL_3DLEFTWHEELPOS = 0xC;
	const int SFXCTL_3DLEFTWINDPOS = 0xD;
	const int SFXCTL_3DRIGHTWINDPOS = 0xE;
	const int SFXCTL_MASTERVOL = 0;
	const int SFXCTL_GAMESTATE = 1;

	MWCarSound _car;
	Dictionary<int, MWMixSndObj> _objs = new Dictionary<int, MWMixSndObj>();
	MWNFSMixMap _map;
	public MWNFSMixMap Map => _map;
	public bool IsReady => _map != null && _map.IsMapReady;

	/// <summary>EAXCar::GetPOV (POVTypes): 0 paragolpes, 1 capó, 2 afuera cerca... (lo escribe MWCarSound desde MWChaseCamera).</summary>
	public int POV = 2;

	// opciones de audio del juego (AudioSettings::Default, FEDatabase.cpp), 0..1
	public float MasterVol = 1.0f;
	public float SpeechVol = 1.0f;
	public float FEMusicVol = 0.8f;
	public float IGMusicVol = 0.8f;
	public float SoundEffectsVol = 1.0f;
	public float CarVol = 1.0f;

	static int Key( int type, int state, int num ) => type | (state << 16) | (num << 4);
	static int KeyOf( int sfxid ) => sfxid & -520093712; // 0xE0FFFFF0

	/// <summary>Mezclador del auto propio (eMM_PLAYERCAR + choques).</summary>
	public MWMixer( MWCarSound car, int[] words, List<MWReverbModule> reverb, float[][] basin )
	{
		Setup( car, 0, null, words, reverb, basin );
	}

	/// <summary>Multijugador 07: mezclador de los autos ajenos (eMM_AIRACECAR con <paramref name="aiInstances"/> instancias).</summary>
	public MWMixer( int aiInstances, Scene scene, int[] words, List<MWReverbModule> reverb, float[][] basin )
	{
		Setup( null, aiInstances, scene, words, reverb, basin );
	}

	/// <summary>Instancias de eMM_AIRACECAR (0 en el mezclador del auto propio).</summary>
	public int AiInstances { get; private set; }
	Scene _scene;
	/// <summary>
	/// Mezclador de autos ajenos: el "auto del jugador" de GenerateSinglePlayerMix (distancias y ángulos al auto). Lo
	/// pone MWAiCarSound: el auto que maneja este cliente; si va a pie, nulo (APROXIMACIÓN: se usa la cámara).
	/// </summary>
	public GameObject RefCar;

	void Setup( MWCarSound car, int aiInstances, Scene scene, int[] words, List<MWReverbModule> reverb, float[][] basin )
	{
		_car = car;
		AiInstances = aiInstances;
		_scene = car != null ? car.Scene : scene;
		_reverb = reverb != null ? reverb : new List<MWReverbModule>();
		_bASinTable = basin;

		// objetos que existen en el port (EAXSound::GetSndBase_Object); los demás reciben g_DMIX_DummyInputBlock
		AddObj( Key( 0x60000000, eMM_MAIN, SFXCTL_MASTERVOL ) );
		AddObj( Key( 0x60000000, eMM_MAIN, SFXCTL_GAMESTATE ) );
		if ( car != null ) SetupPlayerObjs( car );

		// multijugador 07: CSTATEMGR_AICar, EAXAITunerCar con SFX 0x91/0x92 (motor AEMS o GINSU simple, turbo, chirrido)
		// y controladores SFXCTL_AIPhysics..3DCarPos; la instancia va en los bits 11..15 como en los choques
		for ( int i = 0; i < aiInstances; i++ )
		{
			foreach ( int o in new int[] { eCARSFX_AEMS_ENGINE, eCARSFX_SINGLE_GINSU, eCARSFX_DUAL_GINSU, eCARSFX_TURBOS, eCARSFX_NITRO, eCARSFX_SKIDS } )
				AddObj( Key( 0x40000000, eMM_AIRACECAR, o ) | (i << 11) );
			for ( int c = 0; c <= SFXCTL_3DCARPOS; c++ ) AddObj( Key( 0x60000000, eMM_AIRACECAR, c ) | (i << 11) );
			_aiPos.Add( new MWMixPos3D { Ctl = SFXCTL_3DCARPOS, State = eMM_AIRACECAR, Inst = i } );
		}

		_map = new MWNFSMixMap( words, this );
		_map.InitMixMap();

		// EAXSound::MixMapReadyCallback -> SafeConnectOrphanObjects: los objetos sin bloque reciben los ficticios.
		MWNFSMixMap.g_DMIX_DummyInputBlock[15] = 1;
		foreach ( var o in _objs.Values )
		{
			if ( o.OutPutBlock == null ) o.OutPutBlock = new int[16];
			if ( o.InputBlock == null ) { o.InputBlock = new int[16]; o.InputBlock[15] = 1; }
		}
		if ( car != null )
			foreach ( int c in new int[] { SFXCTL_3DCARPOS, SFXCTL_3DREARPOS, SFXCTL_3DRIGHTWHEELPOS, SFXCTL_3DLEFTWHEELPOS, SFXCTL_3DLEFTWINDPOS, SFXCTL_3DRIGHTWINDPOS } )
				_pos3d[c] = new MWMixPos3D { Ctl = c };
	}

	void SetupPlayerObjs( MWCarSound car )
	{
		var sfx = new int[] { car.GinsuSfxObj, eCARSFX_SHIFTS, eCARSFX_TURBOS, eCARSFX_NITRO, eCARSFX_SKIDS, eCARSFX_ROADNZ, eCARSFX_WINDNZ };
		foreach ( int o in sfx ) AddObj( Key( 0x40000000, eMM_PLAYERCAR, o ) );
		var ctls = new int[] { SFXCTL_PHYSICS, SFXCTL_WHEEL, SFXCTL_SHIFTING, SFXCTL_ENGINE, SFXCTL_HYBRIDMOTOR, SFXCTL_TUNNEL,
			SFXCTL_3DCARPOS, SFXCTL_3DREARPOS, SFXCTL_3DRIGHTWHEELPOS, SFXCTL_3DLEFTWHEELPOS, SFXCTL_3DLEFTWINDPOS, SFXCTL_3DRIGHTWINDPOS };
		foreach ( int c in ctls ) AddObj( Key( 0x60000000, eMM_PLAYERCAR, c ) );

		// tarea 05: eMM_COLLISION; la instancia va en los bits 11..15 del id (m_ObjectIndex << 11)
		for ( int i = 0; i < CollisionInstances; i++ )
		{
			AddObj( Key( 0x40000000, eMM_COLLISION, 0 ) | (i << 11) );
			for ( int c = 0; c < 2; c++ )
			{
				AddObj( Key( 0x60000000, eMM_COLLISION, c ) | (i << 11) );
				_colPos.Add( new MWMixPos3D { Ctl = c, State = eMM_COLLISION, Inst = i } );
			}
		}
	}

	void AddObj( int key ) { _objs[key] = new MWMixSndObj(); }

	MWMixSndObj Find( int key ) => _objs.ContainsKey( key ) ? _objs[key] : null;

	// ---------------------------------------------------------------- callbacks de EAXSound (IMixHost en la versión .cs)

	/// <summary>EAXSound::GetPointerCallback.</summary>
	public int[] GetPointerCallback( int nid )
	{
		var o = Find( KeyOf( nid ) );
		return o != null ? o.OutPutBlock : MWNFSMixMap.g_DMIX_DummyInputBlock;
	}

	/// <summary>EAXSound::SetSFXOutCallback.</summary>
	public void SetSFXOutCallback( int nid, int[] ptr )
	{
		var o = Find( KeyOf( nid ) );
		if ( o != null ) o.OutPutBlock = ptr;
		for ( int n = 0; n < 15; n++ ) ptr[n] = 0;
	}

	/// <summary>EAXSound::SetSFXInputCallback.</summary>
	public bool SetSFXInputCallback( int nid, int[] ptr )
	{
		var o = Find( KeyOf( nid ) );
		if ( o == null ) return false;
		o.InputBlock = ptr; // SndBase::SetInputsPtr
		ptr[15] = 1;
		return true; // el auto siempre está conectado
	}

	/// <summary>EAXSound::GetStateRefCount.</summary>
	public int GetStateRefCount( int nstate )
	{
		if ( nstate == eMM_MAIN ) return 1;
		if ( nstate == eMM_PLAYERCAR ) return _car != null ? 1 : 0;
		if ( nstate == eMM_COLLISION ) return _car != null ? CollisionInstances : 0;
		if ( nstate == eMM_AIRACECAR ) return AiInstances;
		return 0;
	}

	// -------- tarea 05: SFXObj_Collision (eMM_COLLISION, instancia inst)
	List<MWMixPos3D> _colPos = new List<MWMixPos3D>();

	MWMixSndObj ColObj( int inst ) => Find( Key( 0x40000000, eMM_COLLISION, 0 ) | (inst << 11) );

	/// <summary>SndBase::SetDMIX_Input de la instancia inst de SFXObj_Collision.</summary>
	public void SetCollisionInput( int inst, int index, int value )
	{
		var o = ColObj( inst );
		if ( o != null && o.OutPutBlock != null ) o.OutPutBlock[index] = value;
	}

	/// <summary>SndBase::GetDMixOutput de la instancia inst de SFXObj_Collision (eVOL_COLLISION).</summary>
	public int GetCollisionOutput( int inst, int idx, int type )
	{
		var o = ColObj( inst );
		return BlockOutput( o != null ? o.InputBlock : null, idx, type );
	}

	/// <summary>
	/// SFXCTL_3DColPos (ctl 0) / SFXCTL_3DScrapePos (ctl 1) de la instancia inst: posición en metros (s&amp;box/39,37) y
	/// velocidad (m/s); has = false cuando la instancia está libre.
	/// </summary>
	public void SetCollisionPos( int inst, int ctl, bool has, Vector3 posMeters, Vector3 vel )
	{
		var c = _colPos[inst * 2 + ctl];
		c.HasPos = has;
		c.Pos = posMeters;
		c.HasVel = has;
		c.Vel = vel;
	}

	// -------- multijugador 07: EAXAITunerCar (eMM_AIRACECAR, instancia inst)
	List<MWMixPos3D> _aiPos = new List<MWMixPos3D>();

	MWMixSndObj AiObj( int inst, int sfxObj ) => Find( Key( 0x40000000, eMM_AIRACECAR, sfxObj ) | (inst << 11) );

	/// <summary>SndBase::SetDMIX_Input de un SFXOBJ del auto de IA inst.</summary>
	public void SetAiInput( int inst, int sfxObj, int index, int value )
	{
		var o = AiObj( inst, sfxObj );
		if ( o != null && o.OutPutBlock != null ) o.OutPutBlock[index] = value;
	}

	public int GetAiInputValue( int inst, int sfxObj, int index )
	{
		var o = AiObj( inst, sfxObj );
		return o != null && o.OutPutBlock != null ? o.OutPutBlock[index] : 0;
	}

	/// <summary>SndBase::GetDMixOutput de un SFXOBJ del auto de IA inst.</summary>
	public int GetAiOutput( int inst, int sfxObj, int idx, int type )
	{
		var o = AiObj( inst, sfxObj );
		return BlockOutput( o != null ? o.InputBlock : null, idx, type );
	}

	/// <summary>
	/// SFXCTL_3DCarPos del auto de IA inst (SFXCTL_Engine::UpdateParams: auto + adelante·0,2 m); has = false con la
	/// instancia libre (Detach). Posición en metros (s&amp;box/39,37) y velocidad en m/s.
	/// </summary>
	public void SetAiPos( int inst, bool has, Vector3 posMeters, Vector3 vel )
	{
		if ( inst < 0 || inst >= _aiPos.Count ) return;
		var c = _aiPos[inst];
		c.HasPos = has;
		c.Pos = posMeters;
		c.HasVel = has;
		c.Vel = vel;
		c.HasDir = has;
	}

	// ---------------------------------------------------------------- API para los sonidos (SndBase)

	MWMixSndObj Obj( int type, int state, int num ) => Find( Key( type, state, num ) );

	/// <summary>SndBase::SetDMIX_Input de un SFXOBJ del auto.</summary>
	public void SetDMIX_Input( int sfxObj, int index, int value )
	{
		var o = Obj( 0x40000000, eMM_PLAYERCAR, sfxObj );
		if ( o != null && o.OutPutBlock != null ) o.OutPutBlock[index] = value;
	}

	public int GetDMIX_InputValue( int sfxObj, int index )
	{
		var o = Obj( 0x40000000, eMM_PLAYERCAR, sfxObj );
		return o != null && o.OutPutBlock != null ? o.OutPutBlock[index] : 0;
	}

	/// <summary>SndBase::GetDMixOutput de un SFXOBJ del auto. type: MWNFSMixMap.DMX_VOL/PITCH/FREQ/AZIM/DEPTH.</summary>
	public int GetDMixOutput( int sfxObj, int idx, int type )
	{
		var o = Obj( 0x40000000, eMM_PLAYERCAR, sfxObj );
		return BlockOutput( o != null ? o.InputBlock : null, idx, type );
	}

	static int BlockOutput( int[] block, int idx, int type )
	{
		if ( block == null ) return 0;
		int shift = (idx & 1) << 4;
		int outv = block[idx >> 1];
		if ( type == MWNFSMixMap.DMX_PITCH ) return MWNFSMixShape.GetIntPitchMultFromCents( (outv >> shift) & 0xFFFF );
		if ( type == MWNFSMixMap.DMX_AZIM ) return (outv >> shift) & 0xFFFF; // AudioSettings::AudioMode = 1 en PC
		if ( type == MWNFSMixMap.DMX_VOL || type == MWNFSMixMap.DMX_FREQ || type == MWNFSMixMap.DMX_DEPTH ) return (outv >> shift) & 0x7FFF;
		return 0;
	}

	void SetCtl( int state, int ctl, int index, int value )
	{
		var o = Obj( 0x60000000, state, ctl );
		if ( o != null && o.OutPutBlock != null ) o.OutPutBlock[index] = value;
	}

	int GetCtl( int state, int ctl, int index )
	{
		var o = Obj( 0x60000000, state, ctl );
		return o != null && o.OutPutBlock != null ? o.OutPutBlock[index] : 0;
	}

	// ---------------------------------------------------------------- paso del mezclador

	/// <summary>Estado de cámara del mezclador (SndCamera::GetCurCamState).</summary>
	public int CamState => POV == 0 ? MWNFSMixMap.DMIX_NFS_BUMPER_CAM : (POV == 1 ? MWNFSMixMap.DMIX_NFS_INCAR_CAM : MWNFSMixMap.DMIX_DEFAULT_CAM);

	/// <summary>Posiciones (metros) de las fuentes de viento: CARSFX_WindNoise::UpdateParams las fija.</summary>
	public bool HasWindPos;
	public Vector3 WindLeftPos;
	public Vector3 WindRightPos;

	public void Process( float t )
	{
		if ( !IsReady ) return;
		UpdateCamera( t );
		UpdateMasterVol();
		if ( _car != null )
		{
			UpdatePhysicsMixerOutputs();
			UpdateShiftingMixerOutputs();
			UpdateEngineMixerOutputs();
			UpdateHybridMixerOutputs();
		}
		UpdateTunnelMixerOutputs();
		Update3DPositions( t );
		_map.ProcessMixMap( t, CamState );
	}

	// -------- SFXCTL_MasterVol (eMM_MAIN #0)
	void UpdateMasterVol()
	{
		int nvolindex = (int)(MasterVol * 32767.0f);
		int nmastervol = MWNFSMixShape.GetCurveOutput( MWNFSMixShape.SHAPE_UP_EQPWR, nvolindex, false );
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
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 9, CamState == MWNFSMixMap.DMIX_NFS_JUMP_CAM ? 0x7FFF : 0 );
		// APROXIMACIÓN: RadarDetector::mStaticRange = 0; SFXCTL_GameState: g_ActiveSFXStates = 0
		SetCtl( eMM_MAIN, SFXCTL_MASTERVOL, 10, 0 );
	}

	// -------- SFXCTL_Physics::UpdateMixerOutputs
	void UpdatePhysicsMixerOutputs()
	{
		float mph = MathF.Abs( _car.SpeedMph );
		float physRpm = _car.PhysicsCtl.PhysRPM;
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 0, Math.Clamp( (int)(mph * 1092.2334f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 1, Math.Clamp( (int)(mph * 546.1167f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 2, Math.Clamp( (int)(mph * 327.66998f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 3, Math.Clamp( (int)(mph * 234.05f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 4, Math.Clamp( (int)((10000.0f - physRpm) * 3.6407778f), 0, 0x7FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 10, _car.PhysicsCtl.IsAccelerating ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 5, (int)(_car.WheelsOnGround() * 32767.0f) );

		int target = 0;
		if ( POV == 1 ) target = 4000;
		else if ( POV >= 2 && POV <= 6 ) target = 0x7FFF;
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 6, MWSndMath.SmoothI( GetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 6 ), target, 0x3FFF, 0x3FFF ) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 8, 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_PHYSICS, 7, 0 );
	}

	// -------- SFXCTL_Shifting::UpdateMixerOutputs
	void UpdateShiftingMixerOutputs()
	{
		var sh = _car.ShiftingCtl;
		SetCtl( eMM_PLAYERCAR, SFXCTL_SHIFTING, 0, sh.State == MWShiftStage.UpDisengage ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_SHIFTING, 1, sh.StageChanged == MWShiftStage.UpEngaging ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_SHIFTING, 2, sh.IsDownShifting ? 0x7FFF : 0 );
	}

	// -------- SFXCTL_Engine: 0 = nivel de motor (UGL), 1 = compresión, 2 = Master_Vol de engineaudio
	void UpdateEngineMixerOutputs()
	{
		int ugl = _car.EngineUpgradeLevel;
		SetCtl( eMM_PLAYERCAR, SFXCTL_ENGINE, 0, ugl == 1 ? 10922 : (ugl == 2 ? 21844 : (ugl == 3 ? 0x7FFF : 0)) );
		SetCtl( eMM_PLAYERCAR, SFXCTL_ENGINE, 1, _car.CompressionStarted ? 0x7FFF : 0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_ENGINE, 2, (int)_car.Data.P( "Master_Vol", 32767f ) );
	}

	// -------- SFXCTL_HybridMotor::UpdateMixerOutputs (lo calcula MWCarSound)
	void UpdateHybridMixerOutputs()
	{
		SetCtl( eMM_PLAYERCAR, SFXCTL_HYBRIDMOTOR, 0, _car.HybridMixOut0 );
		SetCtl( eMM_PLAYERCAR, SFXCTL_HYBRIDMOTOR, 1, _car.HybridMixOut1 );
	}

	/// <summary>eREVERBFX activo (SFXCTL_Tunnel::UpdateCityVerb): sin zona de reverb el juego usa 9 = RVRB_CITYOPEN.</summary>
	public int ReverbType = 9;
	/// <summary>m_ReverbOffset (centésimas de dB). 0 fuera de zonas.</summary>
	public int ReverbOffset = 0;

	List<MWReverbModule> _reverb;
	bool _reverbToggle;

	public int AEMSDryVol { get; private set; }
	public int AEMSWetVol { get; private set; }

	/// <summary>
	/// SFXCTL_Tunnel::UpdateReflectionParams (PC 004beb40) en estado estable: g_REVERBFXMODULES → seco/húmedo AEMS.
	/// PC suma 1 al húmedo en cuadros alternos. APROXIMACIÓN: sin zonas no hay rampas de fundido entre tipos.
	/// </summary>
	void UpdateReverb()
	{
		if ( _reverb.Count == 0 ) return;
		var m = _reverb[Math.Clamp( ReverbType, 0, _reverb.Count - 1 )];
		int wetDb = Math.Clamp( m.AemsWet + ReverbOffset, -10000, 0 );
		AEMSDryVol = (int)(MWNFSMixShape.GetFloatFromHundredthsdB( m.AemsDry ) * 32767.0f);
		int wet = (int)(MWNFSMixShape.GetFloatFromHundredthsdB( wetDb ) * 32767.0f);
		if ( _reverbToggle ) wet = Math.Clamp( wet + 1, 0, 0x7FFF );
		_reverbToggle = !_reverbToggle;
		AEMSWetVol = wet;
	}

	// -------- SFXCTL_Tunnel::UpdateMixerOutputs (PC 004b5690)
	void UpdateTunnelMixerOutputs()
	{
		UpdateReverb();
		// APROXIMACIÓN: sin túneles ni oclusión: entradas 0..4 = 0.
		if ( _car != null )
		{
			for ( int i = 0; i <= 4; i++ ) SetCtl( eMM_PLAYERCAR, SFXCTL_TUNNEL, i, 0 );
			SetCtl( eMM_PLAYERCAR, SFXCTL_TUNNEL, 5, AEMSDryVol );
			SetCtl( eMM_PLAYERCAR, SFXCTL_TUNNEL, 6, AEMSWetVol );
		}
		// multijugador 07: SFXCTL_Tunnel de cada auto de IA (mismo seco/húmedo: no hay zonas de reverb)
		for ( int n = 0; n < AiInstances; n++ )
		{
			var o = Find( Key( 0x60000000, eMM_AIRACECAR, SFXCTL_TUNNEL ) | (n << 11) );
			if ( o == null || o.OutPutBlock == null ) continue;
			for ( int i = 0; i <= 4; i++ ) o.OutPutBlock[i] = 0;
			o.OutPutBlock[5] = AEMSDryVol;
			o.OutPutBlock[6] = AEMSWetVol;
		}
	}

	// ---------------------------------------------------------------- SFXCTL_3DObjPos y derivados

	Dictionary<int, MWMixPos3D> _pos3d = new Dictionary<int, MWMixPos3D>();
	Vector3 _carPos;
	Vector3 _carFwd;
	Vector3 _carLeft;
	Vector3 _carVel;
	Vector3 _camPos;
	Vector3 _camVel;
	Vector3 _camDir;
	Vector3 _prevCar;
	Vector3 _prevCam;
	bool _hasPrevCar;
	bool _hasPrevCam;

	/// <summary>SndCamera::UpdateCameras (posiciones en metros; s&box tiene Z arriba como el mundo de MW).</summary>
	void UpdateCamera( float t )
	{
		var cam = _scene != null ? _scene.Camera : null;
		// multijugador 07: en el mezclador de autos ajenos el "auto del jugador" es el que maneja este cliente; a pie,
		// la cámara (APROXIMACIÓN: en MW siempre hay auto del jugador)
		GameObject refObj = _car != null ? _car.GameObject : (RefCar.IsValid() ? RefCar : null);
		if ( refObj != null )
		{
			_carPos = refObj.WorldPosition * MWSpace.InchesToMeters;
			_carFwd = refObj.WorldRotation.Forward;
			_carLeft = refObj.WorldRotation.Left;
		}
		else if ( cam != null )
		{
			_carPos = cam.WorldPosition * MWSpace.InchesToMeters;
			_carFwd = cam.WorldRotation.Forward;
			_carLeft = cam.WorldRotation.Left;
		}
		_carVel = _hasPrevCar && t > 0f ? (_carPos - _prevCar) / t : Vector3.Zero;
		_prevCar = _carPos;
		_hasPrevCar = true;

		if ( cam == null ) { _camPos = _carPos; _camDir = _carFwd; return; }
		_camPos = cam.WorldPosition * MWSpace.InchesToMeters;
		_camDir = cam.WorldRotation.Forward;
		_camVel = _hasPrevCam && t > 0f ? (_camPos - _prevCam) / t : Vector3.Zero;
		_prevCam = _camPos;
		_hasPrevCam = true;
	}

	void Update3DPositions( float t )
	{
		foreach ( var c in _aiPos ) UpdateParams3D( c );
		if ( _car == null ) return;

		// SFXCTL_Engine::UpdateParams: posición del motor = auto + adelante·0,2 (2,0 con la cámara del capó)
		var p = _pos3d[SFXCTL_3DCARPOS];
		p.SetPos( _carPos + _carFwd * (POV != 1 ? 0.2f : 2.0f) );
		p.HasVel = true;
		p.Vel = _carVel;
		p.HasDir = true;

		// SFXCTL_3DRearPos::UpdateParams: escape, 2 m atrás (más cerca si la cámara está detrás)
		float offset = 2.0f;
		if ( POV != 0 && POV != 1 ) offset = MathF.Min( offset, Dist2D( _carPos, _camPos ) - 1.0f );
		p = _pos3d[SFXCTL_3DREARPOS];
		p.SetPos( _carPos - _carFwd * offset );
		p.HasDir = true;

		// SFXCTL_Wheel::GenerateWheelPosition (gfTireOffsetDist = 5, gfTireFwdOffsetDist = 3)
		_pos3d[SFXCTL_3DLEFTWHEELPOS].SetPos( _carPos + _carLeft * 5.0f + _carFwd * 3.0f );
		_pos3d[SFXCTL_3DRIGHTWHEELPOS].SetPos( _carPos - _carLeft * 5.0f + _carFwd * 3.0f );

		// CARSFX_WindNoise
		_pos3d[SFXCTL_3DLEFTWINDPOS].HasPos = HasWindPos;
		_pos3d[SFXCTL_3DLEFTWINDPOS].Pos = WindLeftPos;
		_pos3d[SFXCTL_3DRIGHTWINDPOS].HasPos = HasWindPos;
		_pos3d[SFXCTL_3DRIGHTWINDPOS].Pos = WindRightPos;

		foreach ( var c in _pos3d.Values ) UpdateParams3D( c );
		foreach ( var c in _colPos ) UpdateParams3D( c );
	}

	static float Dist2D( Vector3 a, Vector3 b ) => MathF.Sqrt( (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) );

	/// <summary>SFXCTL_3DObjPos::UpdateParams + GenerateSinglePlayerMix + UpdateDoppler.</summary>
	void UpdateParams3D( MWMixPos3D c )
	{
		if ( !c.HasPos )
		{
			SetC( c, MWNFSMixMap.DMX_AZIM, 0 );
			SetC( c, MWNFSMixMap.DMX_PITCH, -1 );
			SetC( c, MWNFSMixMap.DMX_FREQ, 0 );
			SetC( c, MWNFSMixMap.DMX_VOL, -1 );
			SetC( c, 15, GetC( c, 15 ) & ~1 );
			return;
		}
		var obj = c.Pos;
		SetC( c, 15, GetC( c, 15 ) | 1 );
		SetC( c, 11, 0 ); // m_PlayerRef

		// GenerateSinglePlayerMix (SINGLE_PLAYER)
		var camDir2 = Norm2( _camDir );
		SetC( c, 3, CameraAngle( obj, _camPos, camDir2 ) );
		SetC( c, 1, (int)(Dist2D( obj, _camPos ) * 100.0f) );
		var carDir2 = Norm2( _carFwd );
		SetC( c, 2, CameraAngle( obj, _carPos, carDir2 ) );
		SetC( c, 0, (int)(Dist2D( obj, _carPos ) * 100.0f) );
		if ( !c.HasDir )
		{
			SetC( c, 5, 0 );
			SetC( c, 6, 0 );
			SetC( c, 10, 0 );
		}

		// UpdateDoppler
		if ( !c.HasVel ) return;
		var velToCar = c.Vel - _carVel;
		var velToCam = c.Vel - _camVel;
		c.DistCar1 = c.DistCar0;
		c.DistCam1 = c.DistCam0;
		c.DistCar0 = _carPos.Distance( obj );
		c.DistCam0 = _camPos.Distance( obj );
		c.VelCar1 = c.VelCar0;
		c.VelCar0 = velToCar.Length;
		c.VelCam1 = c.VelCam0;
		c.VelCam0 = velToCam.Length;
		if ( c.DistCar1 > c.DistCar0 ) c.VelCar0 = -c.VelCar0;
		if ( c.DistCam1 > c.DistCam0 ) c.VelCam0 = -c.VelCam0;
		if ( (c.VelCar1 < 0f && 0f < c.VelCar0) || (0f < c.VelCar1 && c.VelCar0 < 0f) )
			SetC( c, 15, GetC( c, 15 ) | -2147483648 );
		if ( (c.VelCam1 < 0f && 0f < c.VelCam0) || (0f < c.VelCam1 && c.VelCam0 < 0f) )
			SetC( c, 15, GetC( c, 15 ) | 0x40000000 );
		SetC( c, 13, (int)(c.VelCar0 * 100.0f) );
		SetC( c, 14, (int)(c.VelCam0 * 100.0f) );
	}

	// SFXCTL del 3D: eMM_PLAYERCAR (instancia 0) o eMM_COLLISION (instancia c.Inst)
	void SetC( MWMixPos3D c, int index, int value )
	{
		var o = Find( Key( 0x60000000, c.State, c.Ctl ) | (c.Inst << 11) );
		if ( o != null && o.OutPutBlock != null ) o.OutPutBlock[index] = value;
	}

	int GetC( MWMixPos3D c, int index )
	{
		var o = Find( Key( 0x60000000, c.State, c.Ctl ) | (c.Inst << 11) );
		return o != null && o.OutPutBlock != null ? o.OutPutBlock[index] : 0;
	}

	static Vector2 Norm2( Vector3 v )
	{
		var d = new Vector2( v.x, v.y );
		float l = d.Length;
		return l > 0f ? d / l : Vector2.Zero;
	}

	/// <summary>SFXCTL_3DObjPos::SetCameraAngle (PC 004b5d70): ángulo = 0x4000 − bASin(dot), y ~ángulo si el cruz es negativo.</summary>
	int CameraAngle( Vector3 obj, Vector3 refPos, Vector2 refDir )
	{
		var v = new Vector2( obj.x - refPos.x, obj.y - refPos.y );
		float l = v.Length;
		var n = l > 0f ? v / l : Vector2.Zero; // bNormalize
		int angle = (0x4000 - BASin( n.x * refDir.x + n.y * refDir.y )) & 0xFFFF;
		if ( n.x * refDir.y - n.y * refDir.x < 0.0f ) angle = (-1 - angle) & 0xFFFF;
		return angle;
	}

	float[][] _bASinTable;

	/// <summary>bASin (bWare/bMath, PC 0045dd10): tabla bASinTable del exe (basin_table.json).</summary>
	int BASin( float x )
	{
		bool negative = false;
		if ( x < 0.0f ) { x = -x; negative = true; }
		if ( x >= 1.0f ) return negative ? 0xC000 : 0x4000;
		if ( _bASinTable == null || _bASinTable.Length == 0 ) return 0;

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
}

/// <summary>Un objeto SndBase: su bloque de entradas al mezclador (m_pOutPutBlock) y de salidas (m_pInputBlock).</summary>
public sealed class MWMixSndObj
{
	public int[] OutPutBlock;
	public int[] InputBlock;
}

/// <summary>Estado de un SFXCTL_3DObjPos (posición en metros, velocidad, historia del Doppler).</summary>
public sealed class MWMixPos3D
{
	public int Ctl;
	public int State = 2; // eMM_PLAYERCAR
	public int Inst;
	public bool HasPos;
	public Vector3 Pos;
	public bool HasVel;
	public Vector3 Vel;
	public bool HasDir;
	public float DistCar0;
	public float DistCar1;
	public float DistCam0;
	public float DistCam1;
	public float VelCar0;
	public float VelCar1;
	public float VelCam0;
	public float VelCam1;

	public void SetPos( Vector3 p ) { Pos = p; HasPos = true; }
}

/// <summary>g_REVERBFXMODULES (reverbfx.json, exportado del exe).</summary>
public sealed class MWReverbModule
{
	public int GinsuWet { get; set; }
	public int GinsuDry { get; set; }
	public int AemsWet { get; set; }
	public int AemsDry { get; set; }
}
