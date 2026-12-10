using System;
using System.Collections.Generic;

// Sonidos del auto (CARSFX_*) de NFS:MW para el addon (tarea 02). Port de nfsmw_handling/Code/MW/MW*Sound.cs a .csx.
// Allá cada uno era un componente sobre la base abstracta MWCarSfx con voces PcmVoice (SoundStream propio); en .csx no
// hay SoundStream ni clases abstractas, y la herencia entre clases de script falló (00_COMUN.md), así que aquí son
// clases sueltas que MWCarSound crea y llama en orden: UpdateParams (antes del mezclador) y ProcessUpdate (después).
// APROXIMACIÓN (común): cada módulo AEMS (código x86 dentro del .abk) se reemplaza por "id = índice de muestra,
// pitch 0x1000 = 1", y las voces son SoundHandle de s&box (Sound.PlayFile) con WAV a 48 kHz y Pitch de s&box.

/// <summary>Una voz: SoundHandle con volumen/pitch que MWCarSound aplica cada cuadro (posición, 2D/3D).</summary>
public sealed class MWSndVoice
{
	SoundHandle _h;
	public float Volume;
	public float Pitch = 1f;
	public string File { get; private set; }

	public bool IsPlaying => _h != null && _h.IsValid && !_h.IsStopped && !_h.Finished;

	public void Play( string file, float volume, float pitch )
	{
		Stop();
		Volume = volume;
		Pitch = pitch;
		File = file;
		if ( string.IsNullOrEmpty( file ) ) return;
		_h = Sound.PlayFile( SoundFile.Load( file ), MathF.Max( volume, 0f ), Math.Clamp( pitch, 0.05f, 4f ) );
	}

	public void Stop() { StopFade( 0.01f ); }

	public void StopFade( float fade )
	{
		if ( _h != null && _h.IsValid ) _h.Stop( fade );
		_h = null;
	}

	public void Apply( Vector3 position, bool spatial, float master ) { Apply( position, spatial, spatial, master ); }

	/// <param name="attenuate">atenuación por distancia de s&amp;box (multijugador 07: apagada cuando la hace el mezclador).</param>
	public void Apply( Vector3 position, bool spatial, bool attenuate, float master )
	{
		if ( _h == null || !_h.IsValid ) return;
		_h.Volume = MathF.Max( Volume * master, 0f );
		_h.Pitch = Math.Clamp( Pitch, 0.05f, 4f );
		_h.Position = position;
		_h.SpacialBlend = spatial ? 1f : 0f;
		_h.DistanceAttenuation = attenuate;
	}
}

/// <summary>
/// Una grabación GINSU como bucles a RPM fijas (tools/make_engine_loops.py). GINSU (ginsusynth.cpp) toca la grabación a
/// velocidad nativa en la posición de la RPM pedida; por debajo de la grabación baja el pitch (SetGinsuParams).
/// APROXIMACIÓN: suenan los dos bucles más cercanos con fundido de igual potencia y pitch = rpm / rpm del bucle
/// (corrección ≤ ±1,5 %), en vez de recorrer la grabación muestra a muestra.
/// </summary>
public sealed class MWGinsuLoopBank
{
	MWGinsuLoopSet _set;
	MWSndVoice[] _voices;

	public MWGinsuLoopBank( MWGinsuLoopSet set )
	{
		_set = set;
		_voices = new MWSndVoice[set != null && set.Loops != null ? set.Loops.Count : 0];
	}

	public bool IsValid => _voices.Length > 0;

	public void Update( float rpm, float volume, float pitchMult )
	{
		int n = _voices.Length;
		if ( n == 0 ) return;
		var loops = _set.Loops;
		int lo = 0;
		for ( int i = 0; i < n; i++ ) if ( loops[i].Rpm <= rpm ) lo = i;
		int hi = Math.Min( lo + 1, n - 1 );
		float x = 0f;
		if ( rpm <= loops[0].Rpm ) { lo = 0; hi = 0; }
		else if ( hi != lo ) x = Math.Clamp( (rpm - loops[lo].Rpm) / (loops[hi].Rpm - loops[lo].Rpm), 0f, 1f );

		// por encima del último bucle GINSU se queda al final de la grabación (pitch 1)
		float playRpm = MathF.Min( rpm, loops[n - 1].Rpm );
		bool silent = volume <= 0.0001f;
		for ( int i = 0; i < n; i++ )
		{
			float w = 0f;
			if ( i == lo ) w = hi == lo ? 1f : MathF.Cos( x * MWU.PI * 0.5f );
			else if ( i == hi ) w = MathF.Sin( x * MWU.PI * 0.5f );
			var v = _voices[i];
			if ( w <= 0.001f || silent )
			{
				if ( v != null && v.IsPlaying ) v.StopFade( 0.03f );
				continue;
			}
			if ( v == null ) { v = new MWSndVoice(); _voices[i] = v; }
			float pitch = playRpm / loops[i].Rpm * pitchMult;
			if ( !v.IsPlaying ) v.Play( loops[i].File, 0f, pitch );
			v.Volume = volume * w;
			v.Pitch = pitch;
		}
	}

	public void Apply( Vector3 pos, bool spatial, float master ) { Apply( pos, spatial, spatial, master ); }

	public void Apply( Vector3 pos, bool spatial, bool attenuate, float master )
	{
		foreach ( var v in _voices ) if ( v != null ) v.Apply( pos, spatial, attenuate, master );
	}

	public void StopAll()
	{
		foreach ( var v in _voices ) if ( v != null ) v.Stop();
	}
}

/// <summary>
/// CARSFX_Shift (CARSFX_Shifting.cpp, PC 004f33b0 y siguientes): golpe del cambio y pisotón de freno (FX_SHIFTING_01 del
/// banco del shiftpattern), sweeteners al soltar/enganchar a altas RPM (CAR_SWTN, SweetBank[0]) y whine de reversa
/// (CAR_WHINE, SweetBank[1]). Cada `new Csis::Clase` es una instancia nueva del módulo AEMS real (<see cref="MWAemsRuntime"/>);
/// `delete` la libera (destructor de clase) y GetRefCount() &lt; 2 es <see cref="MWAemsRuntime.Finished"/>.
/// Mezclador (eCARSFX_SHIFTS = 3): entrada 7 = soltando al subir; salidas 1/2 = golpe arriba/abajo, 3 = sweetener al
/// enganchar, 4 = al soltar, 8 = whine, 10 = freno.
/// </summary>
public sealed class MWCarSfxShift
{
	// CARSFX_Shifting.cpp
	static readonly MWSndSlope ShiftingAttackVolSlope = new MWSndSlope( 26000f, 32767f, 4000f, 7000f );
	const float VOL_SHIFT_MAX_RPM_FOR_SCALE = 8000f;
	const float VOL_SHIFT_MIN_RPM_FOR_SCALE = 1500f;
	const float VOL_SHIFT_MIN_SCALE = 0.1f;
	const int Obj = 3;

	MWCarSound _c;
	MWAemsRuntime _shiftGear;
	MWAemsRuntime _brakePedal;
	MWAemsRuntime _disengage;
	MWAemsRuntime _engage;
	MWAemsRuntime _whine;
	List<MWAemsRuntime> _live = new List<MWAemsRuntime>();
	int _volShiftSweets = 25000;

	public string LastShift { get; private set; } = "";
	public MWAemsRuntime Whine => _whine;

	public MWCarSfxShift( MWCarSound c )
	{
		_c = c;
		_volShiftSweets = (int)c.Data.P( "Vol_ShiftSweets", 25000f );
	}

	MWAemsRuntime New( string role, List<MWSndSample> bank )
	{
		var r = _c.NewModule( role, bank );
		if ( r != null ) _live.Add( r );
		return r;
	}

	static void Delete( MWAemsRuntime r ) { if ( r != null ) r.Release(); }

	static bool Gone( MWAemsRuntime r ) => r != null && r.Finished; // GetRefCount() < 2

	/// <summary>CARSFX_Shift::UpdateMixerOutputs + UpdateParams (antes del mezclador: usa sus salidas del paso anterior).</summary>
	public void UpdateParams( float t )
	{
		var sh = _c.ShiftingCtl;
		var phys = _c.PhysicsCtl;
		_c.SetDMIX_Input( Obj, 7, sh.State == MWShiftStage.UpDisengage ? 0x7FFF : 0 );

		if ( Gone( _disengage ) ) _disengage = null;
		if ( Gone( _engage ) ) _engage = null;

		if ( sh.NeedShiftGearSnd ) PlayShiftSnd( sh, phys );
		if ( sh.NeedDisengageSnd ) PlayDisengageSnd( phys );
		if ( sh.NeedEngageSnd ) PlayEngageSnd( sh, phys );
		// APROXIMACIÓN: SFXCTL_AccelTrans no está portado, así que PlayAccelSnd / PlayDecelSnd nunca se piden

		if ( sh.ShouldBeWhining ) PlayGearWhine( phys );
		else if ( _whine != null ) { Delete( _whine ); _whine = null; }

		if ( sh.BrakePedalMashed ) PlayBrakesMashed();
		else if ( _brakePedal != null ) { Delete( _brakePedal ); _brakePedal = null; }
	}

	/// <summary>El temporizador de AEMS de cada instancia viva (las que el juego soltó siguen hasta destruirse solas).</summary>
	public void ProcessUpdate( float t )
	{
		for ( int i = _live.Count - 1; i >= 0; i-- )
		{
			_live[i].Update( t );
			if ( _live[i].Finished ) _live.RemoveAt( i );
		}
	}

	void PlayShiftSnd( MWSfxShifting sh, MWSfxPhysics phys )
	{
		bool up = sh.IsUpshifting;
		var p = _c.Data.Shift;
		int vol = up ? p.Up_Vol_Shift : p.Down_Vol_Shift;
		float scale = ((int)phys.PhysRPM - VOL_SHIFT_MIN_RPM_FOR_SCALE) / (VOL_SHIFT_MAX_RPM_FOR_SCALE - VOL_SHIFT_MIN_RPM_FOR_SCALE);
		scale = Math.Clamp( scale, 0f, 1f ) * 0.9f + VOL_SHIFT_MIN_SCALE;
		vol = vol * MWNFSMixShape.g_nArrayCosTable[(int)(512f - scale * 512f)] >> 15;
		vol = vol * _c.GetDMixOutput( Obj, up ? 1 : 2, MWNFSMixMap.DMX_VOL ) >> 15;

		if ( _shiftGear != null ) { Delete( _shiftGear ); _shiftGear = null; }
		int id = up ? MWSfxShifting.AEMS_SHIFTING_UP : MWSfxShifting.AEMS_SHIFTING_DOWN;
		_shiftGear = New( "Shift", p.Bank );
		SetShifting( _shiftGear, id, vol );
		LastShift = (up ? "up" : "down") + " vol " + vol;
	}

	void PlayBrakesMashed()
	{
		if ( _brakePedal != null ) return;
		_brakePedal = New( "Shift", _c.Data.Shift.Bank );
		SetShifting( _brakePedal, MWSfxShifting.AEMS_BREAKING, _c.GetDMixOutput( Obj, 10, MWNFSMixMap.DMX_VOL ) );
	}

	/// <summary>Csis::FX_SHIFTING_01(id, volume, pitch 0x1000, azimuth, FXSHIFTING01TYPETYPE_SHIFT, cAM = POV paragolpes).</summary>
	void SetShifting( MWAemsRuntime r, int id, int vol )
	{
		if ( r == null ) return;
		r.SetClass( 0, Math.Clamp( id, 0, 2 ) );
		r.SetClass( 1, Math.Clamp( vol, 0, 0x7FFF ) );
		r.SetClass( 2, 0x1000 );
		r.SetClass( 3, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
		r.SetClass( 4, 0 );
		r.SetClass( 5, _c.Mixer != null && _c.Mixer.POV == 0 ? 1 : 0 );
	}

	void PlayDisengageSnd( MWSfxPhysics phys )
	{
		float rpm = phys.PhysRPM;
		if ( rpm < 7000f ) return;
		int vol = _volShiftSweets * (int)ShiftingAttackVolSlope.GetValue( rpm ) >> 15;
		vol = vol * _c.GetDMixOutput( Obj, 4, MWNFSMixMap.DMX_VOL ) >> 15;
		_disengage = New( "Sweet", _c.Data.Sweeteners );
		SetSweetener( _disengage, 0, phys, vol );
	}

	void PlayEngageSnd( MWSfxShifting sh, MWSfxPhysics phys )
	{
		float rpm = sh.RPM_AtShift;
		if ( rpm < 7000f ) return;
		int vol = _volShiftSweets * (int)ShiftingAttackVolSlope.GetValue( rpm ) >> 15;
		vol = vol * _c.GetDMixOutput( Obj, 3, MWNFSMixMap.DMX_VOL ) >> 15;
		_engage = New( "Sweet", _c.Data.Sweeteners );
		SetSweetener( _engage, 1, phys, vol );
	}

	/// <summary>Csis::CAR_SWTN(id, CarID, RPM de sonido, vol, azimuth, 0, 0).</summary>
	void SetSweetener( MWAemsRuntime r, int id, MWSfxPhysics phys, int vol )
	{
		if ( r == null ) return;
		r.SetClass( 0, id );
		r.SetClass( 1, Math.Clamp( (int)_c.Data.P( "CarID", 0f ), 0, 100 ) );
		r.SetClass( 2, Math.Clamp( (int)phys.PhysRPM, 0, 10000 ) );
		r.SetClass( 3, Math.Clamp( vol, 0, 0x8013 ) );
		r.SetClass( 4, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
	}

	/// <summary>Csis::CAR_WHINE(0, 0, 0, 0, 0, 0, 25000, 0, 0x7FFF); cada paso VOL, AZIMUTH y RPM.</summary>
	void PlayGearWhine( MWSfxPhysics phys )
	{
		if ( _whine == null )
		{
			_whine = New( "Whine", _c.Data.Whine );
			if ( _whine == null ) return;
			_whine.SetClass( 6, 25000 );
			_whine.SetClass( 8, 0x7FFF );
		}
		float maxRpm = _c.Vehicle.Spec.Engine.MaxRpm; // GetPhysCar()->GetMaxRPM()
		float vol = _c.GetDMixOutput( Obj, 8, MWNFSMixMap.DMX_VOL );
		vol = maxRpm > 0f ? vol * phys.PhysRPM / maxRpm : 0f;
		_whine.SetClass( 2, Math.Clamp( (int)vol, 0, 0x8013 ) );
		_whine.SetClass( 3, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
		_whine.SetClass( 1, Math.Clamp( (int)phys.PhysRPM, 0, 10000 ) );
	}
}

/// <summary>turbosfx (attributes.bin), exportado por tools/make_sound.py. Vacío si el auto no tiene turbo (p. ej. el M3 GTR).</summary>
public sealed class MWTurboData
{
	public string Collection { get; set; }
	public string BankName { get; set; }
	public bool Forced { get; set; }
	public float Vol_Blowoff1 { get; set; }
	public float Vol_Blowoff2 { get; set; }
	public float ChargeTime { get; set; }
	public float Vol_Spool { get; set; }
	public float Leak_Rate { get; set; }
	public List<MWSndSample> Bank { get; set; }
}

/// <summary>
/// CARSFX_Turbo: silbido (spool) que se carga con el torque y blow-off al soltar. Un auto sin turbo (p. ej. el M3 GTR: TurboSND =
/// default → CARSFX_Turbo::InitSFX se desactiva). APROXIMACIÓN: volumen del silbido × carga y pitch 0,7–1,2 según la
/// carga (lo hace el módulo FX_TURBO_01). Mezclador (eCARSFX_TURBOS = 4): 1 silbido, 2/3 blow-off.
/// </summary>
public sealed class MWCarSfxTurbo
{
	public float SpoolPitchMin = 0.7f;
	public float SpoolPitchMax = 1.2f;

	const int T_TURBO_DUCK_POWER_DROP = 2000;
	const int T_TURBO_SUSTAIN = 1000;
	const int TURBO_PEAK_LIMIT_MIN_RPM = 1000;
	const float MIN_TORQUE_FOR_BLOWOFF = 20f;
	const int Obj = 4;
	const int StateNone = 0;
	const int StateSpooling = 1;
	const int StateBlowoff = 2;

	MWCarSound _c;
	MWTurboData _d;
	MWSndVoice _spl = new MWSndVoice();
	MWSndVoice _blowoff = new MWSndVoice();
	bool _enabled;
	int _state;
	float _fTurbo;
	float _spoolCharge;
	bool _reachedPeak;
	MWPathLine _spoolDuck = new MWPathLine();
	MWInterpLine _blowoffRampDown = new MWInterpLine();
	bool _blowoffActive;
	int _blowoffId;
	int _blowoffVol;
	int _volSpool;
	Random _rnd = new Random();

	public float SpoolPercent { get; private set; }
	public bool IsEnabledForCar => _enabled;

	public MWCarSfxTurbo( MWCarSound c )
	{
		_c = c;
		_d = c.CurrentTurboData; // tarea 18: el turbo del nivel de inducción actual
		_enabled = _d != null && _d.Bank != null && _d.Bank.Count > 0 && _d.ChargeTime > 0f;
		if ( !_enabled ) return;
		c.AddVoice( _spl ); c.AddVoice( _blowoff );
		_spl.Play( MWCarSound.At( _d.Bank, 0 ), 0f, 1f ); // PlaySpl(0, 0, ...)
		_blowoffRampDown.Initialize( 1f, 1f, 1, MWSndCurve.Linear );
	}

	public void UpdateParams( float t ) { }

	/// <summary>Tarea 18: suelta las voces antes de rehacer el turbo con otro banco (cambió la mejora de inducción).</summary>
	public void Dispose()
	{
		if ( !_enabled ) return;
		_spl.Stop(); _blowoff.Stop();
		_c.RemoveVoice( _spl ); _c.RemoveVoice( _blowoff );
		_enabled = false;
	}

	public void ProcessUpdate( float t )
	{
		if ( !_enabled ) return;
		var eng = _c.EngineCtl;
		_fTurbo = eng.EngTorque > MIN_TORQUE_FOR_BLOWOFF ? eng.EngTorque * 0.01f : 0f;
		UpdateBlowOff( t );
		UpdateSpool( t );

		if ( _state == StateNone )
		{
			if ( eng.EngTorque > MIN_TORQUE_FOR_BLOWOFF ) _state = StateSpooling;
		}
		else if ( _state == StateSpooling )
		{
			if ( eng.EngTorque < MIN_TORQUE_FOR_BLOWOFF )
			{
				_state = StateBlowoff;
				PlayBlowoff();
				_spoolCharge = 0f; // ResetSpool
				UpdateSpool( t );
			}
		}
		else if ( IsBlowOffDone() ) _state = StateNone;

		if ( _blowoffActive )
		{
			int v = _blowoffVol * _c.GetDMixOutput( Obj, _blowoffId == 1 ? 2 : 3, MWNFSMixMap.DMX_VOL ) >> 15;
			_blowoff.Volume = MWSndMath.Vol( v * _blowoffRampDown.Value );
		}
		int vs = _volSpool * _c.GetDMixOutput( Obj, 1, MWNFSMixMap.DMX_VOL ) >> 15;
		_spl.Volume = MWSndMath.Vol( vs * SpoolPercent );
		_spl.Pitch = SpoolPitchMin + (SpoolPitchMax - SpoolPitchMin) * SpoolPercent;
	}

	void PlayBlowoff()
	{
		if ( _blowoffActive ) return;
		_blowoffId = 1;
		if ( SpoolPercent > 0.75f ) _blowoffId = _rnd.Next( 2 ) + 2;
		_blowoffVol = (int)((_blowoffId == 1 ? _d.Vol_Blowoff1 : _d.Vol_Blowoff2) * SpoolPercent);
		_blowoffActive = true;
		_blowoff.Play( MWCarSound.At( _d.Bank, _blowoffId ), 0f, 1f );
		_blowoffRampDown.Initialize( 1f, 1f, 1, MWSndCurve.Linear );
	}

	bool IsBlowOffDone() => !_blowoffActive || !_blowoff.IsPlaying || _blowoffRampDown.Value == 0f;

	void UpdateBlowOff( float t )
	{
		if ( !_blowoffActive ) return;
		_blowoffRampDown.Update( t );
		// el juego compara GetThrottle() (0..100) con MIN_TORQUE_FOR_BLOWOFF
		if ( _c.PhysicsCtl.Throttle > MIN_TORQUE_FOR_BLOWOFF && _blowoffRampDown.Value == 1f && !_c.ShiftingCtl.IsActive )
			_blowoffRampDown.Initialize( 1f, 0f, 150, MWSndCurve.Linear );
		if ( IsBlowOffDone() )
		{
			_blowoff.Stop();
			_blowoffActive = false;
		}
	}

	void UpdateSpool( float t )
	{
		if ( _fTurbo > 0.01f ) _spoolCharge += _fTurbo;
		else _spoolCharge -= _d.Leak_Rate;
		_spoolCharge = Math.Clamp( _spoolCharge, 0f, _d.ChargeTime );

		int rpm = (int)_c.PhysicsCtl.PhysRPM - TURBO_PEAK_LIMIT_MIN_RPM;
		float rpmScale = Math.Clamp( rpm * 0.01f, 0f, 1f ) * 0.6f + 0.4f;
		_spoolCharge = Math.Clamp( _spoolCharge, 0f, _d.ChargeTime * rpmScale );

		if ( _spoolCharge == _d.ChargeTime * rpmScale && !_reachedPeak )
		{
			_reachedPeak = true;
			_spoolDuck.ClearStages();
			_spoolDuck.AddStage( 0f, 0f, T_TURBO_SUSTAIN, MWSndCurve.Linear );
			_spoolDuck.AddStage( 0f, 307.2f, T_TURBO_DUCK_POWER_DROP, MWSndCurve.Linear );
		}
		else if ( _spoolCharge != _d.ChargeTime && _reachedPeak ) _reachedPeak = false;

		SpoolPercent = _spoolCharge / _d.ChargeTime;
		_volSpool = (int)_d.Vol_Spool;
		if ( _reachedPeak )
		{
			_spoolDuck.Update( t );
			_volSpool = _volSpool * MWNFSMixShape.g_nArrayCosTable[Math.Clamp( (int)_spoolDuck.Value, 0, 512 )] >> 15;
		}
	}
}

/// <summary>
/// CARSFX_Nitrous (CARSFX_Nitrous.cpp): FX_NITROUS mientras el NOS está activo (Play crea la instancia, Stop pone
/// NIT_STOP = 1 y el módulo hace la cola y se destruye solo) y FX_PURGE al vaciarse el tanque. Los dos del banco que
/// carga SetupLoadData (de serie Nitrous_00_MB). Mezclador (eCARSFX_NITRO = 5): entradas 1 (activo) y 2 (purga);
/// salidas 1 volumen, 2 purga, 3 pitch, 4 pasa bajos.
/// APROXIMACIÓN: GetNosEmptyFlag se toma como el momento en que la capacidad llega a 0.
/// </summary>
public sealed class MWCarSfxNitrous
{
	const int Obj = 5;

	MWCarSound _c;
	MWAemsRuntime _control;
	MWAemsRuntime _purge;
	List<MWAemsRuntime> _live = new List<MWAemsRuntime>();
	bool _on;
	bool _emptyFlag;
	bool _prevEmpty;
	MWInterpLine _pitchBoost = new MWInterpLine();

	public float PitchBoost => _pitchBoost.Value;
	public bool IsOn => _on;
	public int DMixVol { get; private set; }
	public int DMixPitch { get; private set; } = 0x1000;
	public MWAemsRuntime Control => _control;

	public MWCarSfxNitrous( MWCarSound c )
	{
		_c = c;
		_pitchBoost.Initialize( 0f, 0f, 1, MWSndCurve.Linear );
	}

	List<MWSndSample> Bank => _c.Data.Nitrous != null && _c.Data.Nitrous.Count > 0 ? _c.Data.Nitrous[0] : null;

	/// <summary>CARSFX_Nitrous::UpdateParams.</summary>
	public void UpdateParams( float t )
	{
		var engine = _c.Vehicle.Engine;
		_pitchBoost.Update( t );
		bool flag = engine.IsNOSEngaged;
		if ( !_on && flag )
		{
			_on = true;
			Play();
			_pitchBoost.Initialize( 0f, 1f, 400, MWSndCurve.Linear );
		}
		else if ( _on && !flag )
		{
			if ( _control != null ) Stop();
			_pitchBoost.Initialize( _pitchBoost.Value, 0f, 1000, MWSndCurve.Linear );
			_on = false;
		}

		bool empty = engine.HasNOS && engine.NOSCapacity <= 0f;
		if ( empty && !_prevEmpty ) _emptyFlag = true;
		_prevEmpty = empty;
		if ( _emptyFlag && _purge == null ) PlayPurge();
	}

	void Play()
	{
		int vol = _c.GetDMixOutput( Obj, 1, MWNFSMixMap.DMX_VOL );
		if ( _control != null ) { _control.Release(); _control = null; }
		// Csis::FX_NITROUS(type 0, vol, azimuth, NIT_STOP 0, pitch 0, 25000, 0, 0x7FFF, 0)
		_control = _c.NewModule( "Nitrous", Bank );
		if ( _control != null )
		{
			_live.Add( _control );
			_control.SetClass( 1, Math.Clamp( vol, 0, 0x7FFF ) );
			_control.SetClass( 2, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
			_control.SetClass( 5, 25000 );
			_control.SetClass( 7, 0x7FFF );
		}
		_c.SetDMIX_Input( Obj, 1, 0x7FFF );
	}

	void Stop()
	{
		_c.SetDMIX_Input( Obj, 1, 0 );
		_control.SetClass( 3, 1 ); // NIT_STOP
	}

	void PlayPurge()
	{
		_emptyFlag = false; // SetNosEmptyFlag(false)
		if ( _purge != null ) { _purge.Release(); _purge = null; }
		// Csis::FX_PURGE(0, 0, 0, 0, 25000, 0, 0x7FFF, 0)
		_purge = _c.NewModule( "Purge", Bank );
		if ( _purge != null )
		{
			_live.Add( _purge );
			_purge.SetClass( 4, 25000 );
			_purge.SetClass( 6, 0x7FFF );
		}
		_c.SetDMIX_Input( Obj, 2, 0x7FFF );
	}

	/// <summary>CARSFX_Nitrous::ProcessUpdate.</summary>
	public void ProcessUpdate( float t )
	{
		if ( _control != null )
		{
			if ( _control.Finished ) _control = null;
			else
			{
				DMixVol = _c.GetDMixOutput( Obj, 1, MWNFSMixMap.DMX_VOL );
				DMixPitch = _c.GetDMixOutput( Obj, 3, MWNFSMixMap.DMX_PITCH );
				_control.SetClass( 1, Math.Clamp( DMixVol, 0, 0x7FFF ) );
				_control.SetClass( 2, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
				_control.SetClass( 4, Math.Clamp( DMixPitch, 0, 0x4000 ) );
				_control.SetClass( 5, Math.Clamp( _c.GetDMixOutput( Obj, 4, MWNFSMixMap.DMX_FREQ ), 0, 25000 ) );
			}
		}
		if ( _purge != null )
		{
			if ( _purge.Finished ) _purge = null;
			else
			{
				_purge.SetClass( 0, Math.Clamp( _c.GetDMixOutput( Obj, 2, MWNFSMixMap.DMX_VOL ), 0, 0x7FFF ) );
				_purge.SetClass( 1, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
				_purge.SetClass( 3, 0x1000 );
			}
		}
		for ( int i = _live.Count - 1; i >= 0; i-- )
		{
			_live[i].Update( t );
			if ( _live[i].Finished ) _live.RemoveAt( i );
		}
	}
}

/// <summary>
/// CARSFX_WindNoise: volumen = velocidad / 40 m/s, intensidad 0..1040 y fuentes izquierda/derecha en un círculo de radio
/// (1 − v/40)·65 m (para el mezclador 3D). Csis::FX_WIND(0x1000, 0, 0, 0, 0, 0, 0, 0, 0, 25000, 0, 0x7FFF, 0, 0xF) del
/// banco AEMS_WNBanks[0] corre en <see cref="MWAemsRuntime"/>; UpdateCSISParams le pasa volúmenes, rumble, pitch,
/// azimuts e intensidad. Mezclador (eCARSFX_WINDNZ = 9): 2/3/4 izquierda/derecha/rumble, 5 pitch, 0/1 azimuts.
/// </summary>
public sealed class MWCarSfxWind
{
	const float gfCarWindRadius = 65f;
	const float gfWindNoiseStartVelocity = 2f;
	const float gfWindNoiseMaxVelocity = 40f;
	const int gnWindNoiseMinSepAngle = 1280;
	const float gfMinWindRadiusScale = 1.01f;
	const float SphereRadius = 0f;
	const int Obj = 9;

	MWCarSound _c;
	MWAemsRuntime _wind;

	public int VelocityWeightedVolume { get; private set; }
	public int CrossFadeWeight { get; private set; }
	public int VolLeft { get; private set; }
	public int VolRight { get; private set; }
	public int VolRumble { get; private set; }
	public MWAemsRuntime Module => _wind;

	public MWCarSfxWind( MWCarSound c )
	{
		_c = c;
		_wind = c.NewModule( "Wind", c.Data.Wind != null && c.Data.Wind.Count > 0 ? c.Data.Wind[0] : null );
		if ( _wind == null ) return;
		_wind.SetClass( 0, 0x1000 );
		_wind.SetClass( 9, 25000 );
		_wind.SetClass( 11, 0x7FFF );
		_wind.SetClass( 13, 0xF );
	}

	public void UpdateParams( float t )
	{
		float vel = _c.Vehicle.Context.AbsoluteSpeed;
		if ( vel < gfWindNoiseStartVelocity ) vel = gfWindNoiseStartVelocity;
		else if ( vel > gfWindNoiseMaxVelocity ) vel = gfWindNoiseMaxVelocity - 0.05f;
		float ratio = vel / gfWindNoiseMaxVelocity;
		CrossFadeWeight = (int)(ratio * 1040f);
		int nAngleSep = (int)(ratio * 12288f) + gnWindNoiseMinSepAngle;
		VelocityWeightedVolume = (int)(ratio * 32767f);
		float radius = (1f - ratio) * gfCarWindRadius;
		if ( radius < SphereRadius ) radius = SphereRadius * gfMinWindRadiusScale;

		var mixer = _c.Mixer;
		if ( mixer == null ) return;
		var fwd = _c.WorldRotation.Forward;
		var pos = _c.WorldPosition * MWSpace.InchesToMeters;
		mixer.HasWindPos = true;
		mixer.WindLeftPos = pos + Rotate( fwd, nAngleSep ) * radius;
		mixer.WindRightPos = pos + Rotate( fwd, ~nAngleSep & 0xFFFF ) * radius;
	}

	static Vector3 Rotate( Vector3 dir, int angle )
	{
		float a = (angle & 0xFFFF) * (MWU.PI * 2f / 65536f);
		float c = MathF.Cos( a ), s = MathF.Sin( a );
		return new Vector3( c * dir.x - s * dir.y, s * dir.x + c * dir.y, 0f );
	}

	/// <summary>CARSFX_WindNoise::UpdateCSISParams.</summary>
	public void ProcessUpdate( float t )
	{
		if ( _wind == null ) return;
		VolLeft = _c.GetDMixOutput( Obj, 2, MWNFSMixMap.DMX_VOL ) * VelocityWeightedVolume >> 15;
		VolRight = _c.GetDMixOutput( Obj, 3, MWNFSMixMap.DMX_VOL ) * VelocityWeightedVolume >> 15;
		VolRumble = _c.GetDMixOutput( Obj, 4, MWNFSMixMap.DMX_VOL ) * VelocityWeightedVolume >> 15;
		_wind.SetClass( 1, Math.Clamp( VolLeft, 0, 0x7FFF ) );
		_wind.SetClass( 2, Math.Clamp( VolRight, 0, 0x7FFF ) );
		_wind.SetClass( 8, Math.Clamp( VolRumble, 0, 0x7FFF ) );
		_wind.SetClass( 0, Math.Clamp( _c.GetDMixOutput( Obj, 5, MWNFSMixMap.DMX_PITCH ), 0, 0x4000 ) );
		_wind.SetClass( 3, Math.Clamp( _c.GetDMixOutput( Obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
		_wind.SetClass( 4, Math.Clamp( _c.GetDMixOutput( Obj, 1, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
		_wind.SetClass( 5, Math.Clamp( CrossFadeWeight, 0, 0x410 ) );
		_wind.SetClass( 11, 0x7FFF );
		_wind.Update( t );
	}
}

/// <summary>
/// CARSFX_RoadNoise: un FX_ROADNOISE (banco AEMS_RNBanks) por lado del auto, con el loop de la superficie
/// (simsurface.Aud_Roadnoise_LOOP); volumen según la velocidad (RoadNoiseVolGraph) y pitch según velocidad,
/// deslizamiento y tracción (GenerateRoadNoise). El módulo AEMS real corre en <see cref="MWAemsRuntime"/>.
/// APROXIMACIÓN: superficie fija (asfalto) hasta que MWSimSurface tenga nombre; sin transiciones (FX_ROADNOISE_TRANS),
/// sin piso mojado ni cStitchLoop (loops &gt; METAL). Mezclador (eCARSFX_ROADNZ = 8): volumen según el loop (asfalto 10),
/// azimut 0/1, reverb 15.
/// </summary>
public sealed class MWCarSfxRoadNoise
{
	public string Surface = "asphalt";
	const int Obj = 8;
	const int FXROADNOISE_LOOP_METAL = 7;

	static readonly MWGraph RoadNoiseVolGraph = new MWGraph( new float[] { 0f, 0f, 60f, 28000f, 100f, 32500f, 150f, 24500f, 175f, 18000f } );
	static readonly MWSndSlope RoadNoiseSpeedToPitch = new MWSndSlope( 1500f, 4500f, 0f, 100f );

	MWCarSound _c;
	MWAemsRuntime[] _side = new MWAemsRuntime[2];
	int _loopId = -1;

	public int LeftVolume { get; private set; }
	public int RightVolume { get; private set; }
	public int LeftPitch { get; private set; }
	public int RightPitch { get; private set; }
	public int DMixVol { get; private set; }
	public MWAemsRuntime LeftModule => _side[0];

	static int MapLoopToVolume( int loop )
	{
		if ( loop == 0 ) return 5; // GRAVEL00
		if ( loop == 1 ) return 6; // SIDEWALK
		if ( loop == 2 ) return 7; // COBBLESTONE00
		if ( loop == 3 ) return 8; // DEEPWATER
		if ( loop == 4 ) return 9; // WETROAD
		if ( loop == 7 ) return 11; // METAL
		if ( loop == 8 ) return 12; // STITCH_LOOP
		return 10; // NONE, ASHPHALT00/01
	}

	public MWCarSfxRoadNoise( MWCarSound c )
	{
		_c = c;
		var map = c.Data.SurfaceRoadNoiseLoop;
		_loopId = map != null && map.ContainsKey( Surface ) ? map[Surface] : 5;
		if ( _loopId >= 0 && _loopId <= FXROADNOISE_LOOP_METAL )
			for ( int n = 0; n < 2; n++ ) _side[n] = Play( _loopId );
	}

	/// <summary>CARSFX_RoadNoise::Play: Csis::FX_ROADNOISE(ID, 0, 0x1000, 0, FXROADNOISETYPETYPE_LOOP, 0, 0, 25000, 0, 0x7FFF, 0).</summary>
	MWAemsRuntime Play( int id )
	{
		var r = _c.NewModule( "RoadNoise", _c.Data.RoadNoise );
		if ( r == null ) return null;
		r.SetClass( 0, Math.Clamp( id, 0, 0xF ) );
		r.SetClass( 2, 0x1000 );
		r.SetClass( 7, 25000 );
		r.SetClass( 9, 0x7FFF );
		return r;
	}

	public void UpdateParams( float t ) { }

	public void ProcessUpdate( float t )
	{
		GenerateRoadNoise();
		_c.SetDMIX_Input( Obj, 0, 0 );
		DMixVol = _c.GetDMixOutput( Obj, MapLoopToVolume( _loopId ), MWNFSMixMap.DMX_VOL );
		for ( int n = 0; n < 2; n++ )
		{
			bool ground = n == 0 ? _c.WheelOnGround( 0 ) || _c.WheelOnGround( 3 ) : _c.WheelOnGround( 1 ) || _c.WheelOnGround( 2 );
			int vol = (n == 0 ? LeftVolume : RightVolume) * DMixVol >> 15;
			if ( !ground ) vol = 0;
			var r = _side[n];
			if ( r == null ) continue;
			r.SetClass( 1, Math.Clamp( vol, 0, 0x7FFF ) );
			r.SetClass( 2, Math.Clamp( n == 0 ? LeftPitch : RightPitch, 0, 0x1FFF ) );
			r.SetClass( 3, Math.Clamp( _c.GetDMixOutput( Obj, n, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) ); // eAZI_ROADNOISE_LEFT/RIGHT_AZ
			r.SetClass( 10, Math.Clamp( _c.GetDMixOutput( Obj, 15, MWNFSMixMap.DMX_VOL ), 0, 0x7FFF ) ); // eVRB_ROADNOISE_VERB
			r.Update( t );
		}
	}

	void GenerateRoadNoise()
	{
		float speed = _c.SpeedMph;

		// SFXCTL_Wheel::UpdateTireParams: deslizamiento total por lado y tracción por rueda
		var slipL = Vector2.Zero;
		var slipR = Vector2.Zero;
		var trac = new float[4];
		for ( int i = 0; i < 4; i++ )
		{
			trac[i] = MathF.Abs( _c.WheelTraction( i ) );
			if ( !_c.WheelOnGround( i ) ) continue;
			var s = _c.WheelSlip( i );
			if ( i == 1 || i == 2 ) slipR += s;
			else slipL += s;
		}

		float leftVol = (int)RoadNoiseVolGraph.GetValue( speed ) * 0x7FFF >> 15;
		float tmp = MathF.Min( slipR.Length * 0.01f, 0.15f );
		float rightVol = leftVol + leftVol * tmp;
		rightVol += rightVol * 0.1f;
		tmp = MathF.Min( slipL.Length * 0.01f, 0.15f );
		leftVol += leftVol * tmp;
		tmp = MathF.Min( (trac[0] + trac[3]) / 2f * 0.1f, 0.1f );
		leftVol += leftVol * tmp;
		leftVol = MathF.Min( leftVol, 32000f );
		rightVol = MathF.Min( rightVol, 32000f );

		float rightPitch = RoadNoiseSpeedToPitch.GetValue( speed );
		float leftPitch = rightPitch;
		tmp = MathF.Min( slipL.Length * 0.01f, 0.2f );
		leftPitch += leftPitch * tmp;
		tmp = MathF.Min( (trac[0] + trac[3]) / 2f * 0.15f, 0.15f );
		leftPitch += leftPitch * tmp;
		leftPitch = MathF.Min( leftPitch, 6000f );
		tmp = MathF.Min( slipR.Length * 0.01f, 0.2f );
		rightPitch += rightPitch * tmp;
		tmp = MathF.Min( (trac[1] + trac[2]) / 2f * 0.15f, 0.15f );
		rightPitch += rightPitch * tmp;
		rightPitch = MathF.Min( rightPitch, 6000f );

		LeftVolume = (int)leftVol;
		RightVolume = (int)rightVol;
		LeftPitch = (int)leftPitch;
		RightPitch = (int)rightPitch;
	}
}

/// <summary>
/// CARSFX_Skids + SFXCTL_Wheel: Csis::FX_SKID(0, 0, 0, 0, SkidType 0, ..., 25000, 0, 0x7FFF, 0) del banco
/// AEMS_SkidBanks[clamp(UGL, 0, 1)] corre en <see cref="MWAemsRuntime"/>. ProcessUpdate le pasa VOL_Fwd/Side/Back
/// (salidas 5/7/6), reverb (9), PITCH_OFFSET (8), azimut (1), superficie (simsurface.Aud_Skid_Type), SPEED (mph),
/// sub/sobreviraje (Chassis) y el deslizamiento y la carga por eje (×200/×81 → ±1023, 4000..10000 N → 0..1023).
/// UpdateMixerOutputs (antes del mezclador) usa los valores de FX_SKID del paso anterior, como el juego.
/// APROXIMACIÓN: superficie fija (Surface) hasta que MWSimSurface tenga nombre.
/// </summary>
public sealed class MWCarSfxSkids
{
	public string Surface = "asphalt";
	const int Obj = 7;

	static readonly float[] gWheelSlipSensitivity = new float[] { 200f, 81f };
	static readonly MWSndSlope g_WheelLoadSlope = new MWSndSlope( 0f, 1023f, 4000f, 10000f );
	const float MinForwardSpeedForSteer = 1f; // APROXIMACIÓN: MinForwardSpeedFor(Under|Over)steer no está en el decomp

	MWCarSound _c;
	MWAemsRuntime _skid;

	public int FrontFB { get; private set; }
	public int FrontLR { get; private set; }
	public int FrontLoad { get; private set; }
	public int BackFB { get; private set; }
	public int BackLR { get; private set; }
	public int BackLoad { get; private set; }
	public int Understeer { get; private set; }
	public int Oversteer { get; private set; }
	public int VolFwd { get; private set; }
	public int VolBack { get; private set; }
	public int VolSide { get; private set; }
	public int PitchOffset { get; private set; }
	public MWAemsRuntime Module => _skid;

	public MWCarSfxSkids( MWCarSound c )
	{
		_c = c;
		_skid = c.NewModule( "Skid", c.SkidBank );
		if ( _skid == null ) return;
		_skid.SetClass( 4, 0 ); // SkidType: 1 solo en carreras de drift
		_skid.SetClass( 18, 25000 );
		_skid.SetClass( 20, 0x7FFF );
	}

	/// <summary>CARSFX_Skids::UpdateMixerOutputs.</summary>
	public void UpdateParams( float t )
	{
		if ( _skid == null ) return;
		int fwdval = Math.Clamp( Math.Max( Math.Abs( FrontFB ), Math.Abs( BackFB ) ) << 5, 0, 0x7FFF );
		_c.SetDMIX_Input( Obj, 0, fwdval );
		_c.SetDMIX_Input( Obj, 2, fwdval );
		int sideval = Math.Clamp( Math.Max( Math.Abs( FrontLR ), Math.Abs( BackLR ) ) << 5, 0, 0x7FFF );
		_c.SetDMIX_Input( Obj, 1, MWSndMath.SmoothI( _c.GetDMIX_InputValue( Obj, 1 ), sideval, 500, 500 ) );
		int loadval = Math.Max( fwdval, sideval );
		_c.SetDMIX_Input( Obj, 3, MWSndMath.SmoothI( _c.GetDMIX_InputValue( Obj, 3 ), loadval, 3000, 3000 ) );
	}

	/// <summary>CARSFX_Skids::ProcessUpdate.</summary>
	public void ProcessUpdate( float t )
	{
		if ( _skid == null ) return;
		var susp = _c.Vehicle.Suspension;
		VolFwd = _c.GetDMixOutput( Obj, 5, MWNFSMixMap.DMX_VOL );
		VolSide = _c.GetDMixOutput( Obj, 7, MWNFSMixMap.DMX_VOL );
		VolBack = _c.GetDMixOutput( Obj, 6, MWNFSMixMap.DMX_VOL );
		PitchOffset = _c.GetDMixOutput( Obj, 8, MWNFSMixMap.DMX_PITCH );
		_skid.SetClass( 0, Math.Clamp( VolFwd, 0, 0x7FFF ) );
		_skid.SetClass( 1, Math.Clamp( VolSide, 0, 0x7FFF ) );
		_skid.SetClass( 2, Math.Clamp( VolBack, 0, 0x7FFF ) );
		_skid.SetClass( 21, Math.Clamp( _c.GetDMixOutput( Obj, 9, MWNFSMixMap.DMX_VOL ), 0, 0x7FFF ) );
		_skid.SetClass( 5, Math.Clamp( PitchOffset, -0x4000, 0x4000 ) );
		_skid.SetClass( 3, Math.Clamp( _c.GetDMixOutput( Obj, 1, MWNFSMixMap.DMX_AZIM ), 0, 0xFFFF ) );
		var st = _c.Data.SurfaceSkidType;
		_skid.SetClass( 11, Math.Clamp( st != null && st.ContainsKey( Surface ) ? st[Surface] : 0, 0, 5 ) );
		_skid.SetClass( 7, Math.Clamp( (int)_c.SpeedMph, 0, 1000 ) );
		Understeer = (int)CalculateUndersteerFactor( susp );
		Oversteer = (int)CalculateOversteerFactor( susp );
		_skid.SetClass( 9, Math.Clamp( Understeer, 0, 0x3FF ) );
		_skid.SetClass( 10, Math.Clamp( Oversteer, 0, 0x3FF ) );

		// SFXCTL_Wheel::UpdateTireParams (índices de sonido: 0 FL, 1 FR, 2 RR, 3 RL)
		var normX = new float[4];
		var normY = new float[4];
		var load = new float[4];
		bool left = _c.WheelOnGround( 0 ) || _c.WheelOnGround( 3 );
		bool right = _c.WheelOnGround( 1 ) || _c.WheelOnGround( 2 );
		for ( int i = 0; i < 4; i++ )
		{
			var s = _c.WheelSlip( i );
			normX[i] = Math.Clamp( s.x * gWheelSlipSensitivity[0], -1023f, 1023f );
			normY[i] = Math.Clamp( s.y * gWheelSlipSensitivity[1], -1023f, 1023f );
			load[i] = g_WheelLoadSlope.GetValue( susp.Tires[MWCarSound.SoundToPhysWheel[i]].Load );
		}
		if ( left || right )
		{
			FrontFB = (int)((normX[1] + normX[0]) * 0.5f);
			FrontLR = (int)((normY[1] + normY[0]) * 0.5f);
			FrontLoad = (int)((load[1] + load[0]) * 0.5f);
			BackFB = (int)((normX[3] + normX[2]) * 0.5f);
			BackLR = (int)((normY[3] + normY[2]) * 0.5f);
			BackLoad = (int)((load[3] + load[2]) * 0.5f);
		}
		else { FrontFB = 0; FrontLR = 0; FrontLoad = 0; BackFB = 0; BackLR = 0; BackLoad = 0; }
		FrontFB = Math.Clamp( FrontFB, -0x3FF, 0x3FF );
		FrontLR = Math.Clamp( FrontLR, -0x3FF, 0x3FF );
		BackFB = Math.Clamp( BackFB, -0x3FF, 0x3FF );
		BackLR = Math.Clamp( BackLR, -0x3FF, 0x3FF );
		_skid.SetClass( 12, FrontFB );
		_skid.SetClass( 13, FrontLR );
		_skid.SetClass( 14, Math.Clamp( FrontLoad, 0, 0x3FF ) );
		_skid.SetClass( 15, BackFB );
		_skid.SetClass( 16, BackLR );
		_skid.SetClass( 17, Math.Clamp( BackLoad, 0, 0x3FF ) );
		_skid.Update( t );
	}

	/// <summary>Chassis::CalculateUndersteerFactor.</summary>
	float CalculateUndersteerFactor( MWSuspensionRacer s )
	{
		float slipAvg = (s.Tires[0].LateralSpeed + s.Tires[1].LateralSpeed) / 2f;
		float steer = (s.GetWheelSteerDegrees( 0 ) + s.GetWheelSteerDegrees( 1 )) / 2f;
		var ctx = _c.Vehicle.Context;
		float speed = ctx.AbsoluteSpeed;
		float m = 0f;
		if ( ctx.Speed > 0f && speed > MinForwardSpeedForSteer && steer * slipAvg < 0f ) m = MathF.Abs( slipAvg ) / speed;
		return MathF.Min( m, 1f );
	}

	/// <summary>Chassis::CalculateOversteerFactor (ruedas traseras de la física: 2 y 3).</summary>
	float CalculateOversteerFactor( MWSuspensionRacer s )
	{
		var ctx = _c.Vehicle.Context;
		float speed = ctx.AbsoluteSpeed;
		float m = 0f;
		if ( ctx.Speed > 0f && speed > MinForwardSpeedForSteer )
			m = MathF.Abs( (s.Tires[3].LateralSpeed + s.Tires[2].LateralSpeed) * 0.5f ) / speed;
		return MathF.Min( m, 1f );
	}
}

/// <summary>
/// Silbido de la caja recta (CAR_TRANNY en CARSFX_GinsuEngine): solo autos con engineaudio.Tranny (p. ej. el M3 GTR).
/// Entradas como SetEngineParams de PC (004ee3e0): car_class = CarID, Magnitude = velocidad hacia adelante (m/s) · 15
/// (0..10000), VOL = salida 3 del mezclador del motor, AZIMUTH = salida 0, PITCH_OFFSET = salida 4 (multiplicador de
/// pitch, 4096 = neutro), LoPass = salida 5, seco/húmedo AEMS de SFXCTL_Tunnel y Single_Shot = 1 mientras
/// SFXCTL_Shifting está activo. El módulo CAR_TRANNY (x86 del .abk) corre tal cual en <see cref="MWAemsRuntime"/>
/// (tools/aems_sim.py): mezcla las dos muestras del banco según la velocidad y con Single_Shot hace una caída con
/// oscilación de ~1,5 s (no silencia).
/// </summary>
public sealed class MWCarSfxTranny
{
	const float TRANNY_SCALER = 15f;

	MWCarSound _c;
	MWAemsRuntime _aems;
	bool _enabled;

	public int Magnitude { get; private set; }
	public bool IsEnabledForCar => _enabled;
	public int DMixVol { get; private set; }
	public MWAemsRuntime Module => _aems;

	public MWCarSfxTranny( MWCarSound c )
	{
		_c = c;
		if ( c.Data.P( "Tranny", 0f ) == 0f ) return; // CARSFX_GinsuEngine::InitializeEngine: solo con engineaudio.Tranny
		_aems = c.NewModule( "Tranny", c.Data.Tranny );
		_enabled = _aems != null;
	}

	public void UpdateParams( float t ) { }

	public void ProcessUpdate( float t )
	{
		if ( !_enabled ) return;
		int obj = _c.GinsuSfxObj;
		Magnitude = Math.Clamp( (int)(_c.Vehicle.Context.Speed * TRANNY_SCALER), 0, 10000 ); // GetForwardSpeed
		DMixVol = _c.GetDMixOutput( obj, 3, MWNFSMixMap.DMX_VOL );
		_aems.SetClass( 0, Math.Clamp( (int)_c.Data.P( "CarID", 0f ), 0, 60 ) );
		_aems.SetClass( 1, Magnitude );
		_aems.SetClass( 2, Math.Clamp( DMixVol, 0, 0x8013 ) );
		_aems.SetClass( 3, Math.Clamp( _c.GetDMixOutput( obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
		_aems.SetClass( 4, Math.Clamp( _c.GetDMixOutput( obj, 4, MWNFSMixMap.DMX_PITCH ), -0x3FFF, 0x3FFF ) );
		_aems.SetClass( 5, Math.Clamp( _c.GetDMixOutput( obj, 5, MWNFSMixMap.DMX_FREQ ), 0, 25000 ) );
		_aems.SetClass( 6, _c.AemsWetVol );
		_aems.SetClass( 7, _c.AemsDryVol );
		_aems.SetClass( 8, _c.ShiftingCtl.IsActive ? 1 : 0 );
		_aems.Update( t );
	}
}

/// <summary>
/// Capa AEMS del motor (Csis::CAR de CARSFX_GinsuEngine): el módulo del banco engineaudio.BankName_mainRAM
/// (p. ej. CAR_66_ENG_MB_EE en el M3 GTR, SPU_or_EE = 1) corre tal cual en <see cref="MWAemsRuntime"/>. Entradas como
/// SetEngineParams de PC (004ee3e0): VOL_ENG = VOL_EXH = (m_EngVolAEMS · salida 1 del motor >> 15) − 0x7FFF,
/// MAX_RPM = m_EngVolRedLine · salida 1 >> 15 (muestra de corte), RPM = RPM de GINSU, TORQUE = torque · 10,24 (0..0x400),
/// PITCH_OFFSET = (salida 4 / 4096) · 16383 − 0x3FFF, ROTATION = 150 (SFXCTL_Engine::InitSFX, nadie lo cambia),
/// AZIMUTH = salida 0, FX_DRY = seco − 0x7FFF, FX_AMOUNT = húmedo · salida 1 >> 15, FILTER = salida 5.
/// El módulo elige muestra, pitch y volumen: acelerando las muestras 4/5/6 por bandas de RPM, soltando 0..3, corte 7.
/// </summary>
public sealed class MWCarSfxAemsEngine
{
	MWCarSound _c;
	MWAemsRuntime _aems;
	bool _enabled;

	public MWAemsRuntime Module => _aems;
	public bool IsEnabledForCar => _enabled;

	public MWCarSfxAemsEngine( MWCarSound c )
	{
		_c = c;
		_aems = c.NewModule( "Engine", c.Data.AemsEngine );
		_enabled = _aems != null;
		if ( !_enabled ) return;
		_aems.SetClass( 0, Math.Clamp( (int)c.Data.P( "CarID", 0f ), 0, 99 ) );
		_aems.SetClass( 12, 1 ); // SPU_or_EE (CARSFX_DualGinsuEng::SetupLoadData)
	}

	public void UpdateParams( float t ) { }

	public void ProcessUpdate( float t )
	{
		if ( !_enabled ) return;
		int obj = _c.GinsuSfxObj;
		int dmix = _c.GetDMixOutput( obj, 1, MWNFSMixMap.DMX_VOL );
		int vol = ((_c.EngVolAEMS * dmix >> 15) * 0x7FFF >> 15) - 0x7FFF;
		float pitchMult = _c.GetDMixOutput( obj, 4, MWNFSMixMap.DMX_PITCH ) / 4096f;
		int wet = _c.AemsWetVol;
		int dry = _c.AemsDryVol;
		_aems.SetClass( 1, Math.Clamp( (int)_c.GinsuRpm, 0, 10000 ) );
		_aems.SetClass( 3, Math.Clamp( (int)(_c.EngineCtl.EngTorque * 10.24f), 0, 0x400 ) );
		_aems.SetClass( 4, Math.Clamp( vol, -0x7FFF, 0 ) );
		_aems.SetClass( 5, Math.Clamp( vol, -0x7FFF, 0 ) );
		_aems.SetClass( 13, Math.Clamp( dry - 0x7FFF, -0x7FFF, 0 ) );
		_aems.SetClass( 14, Math.Clamp( wet * dmix >> 15, 0, 0x7FFF ) );
		_aems.SetClass( 15, Math.Clamp( _c.GetDMixOutput( obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
		_aems.SetClass( 16, Math.Clamp( (int)(pitchMult * 16383f) - 0x3FFF, -0x3FFF, 0x3FFF ) );
		_aems.SetClass( 17, 150 );
		_aems.SetClass( 21, Math.Clamp( _c.GetDMixOutput( obj, 5, MWNFSMixMap.DMX_FREQ ), 0, 25000 ) );
		_aems.SetClass( 25, Math.Clamp( _c.EngVolRedLine * dmix >> 15, 0, 0x7FFF ) );
		_aems.Update( t );
	}
}

/// <summary>
/// Multijugador 07: CARSFX_AEMSEngine (motor de un auto de IA sin GINSU, CSTATEMGR_AICar con más de 2 rivales): solo el
/// módulo Csis::CAR del banco del motor (el mismo de la capa AEMS). Entradas como SetEngineParams de PC (004edd90):
/// RPM = (RPM de sonido − 1000)·(MaxRPM − MinRPM)/9000 + MinRPM, VOL_ENG = VOL_EXH = (m_iEngineVol · salida 1 >> 15) −
/// 0x7FFF (y la salida 1 vuelve como entrada 1), PITCH_OFFSET = (16000 + desplazamiento por auto)·salida 4/4096 − 16000,
/// TORQUE = torque · 10,24, ROTATION = 150, AZIMUTH = salida 0, FILTER = salida 5. Seco/húmedo y MAX_RPM no se tocan.
/// APROXIMACIÓN: FILTER es min(salida 5, m_DistanceFltr de SFXCTL_Engine::UpdateFilterFX), que no está portado.
/// </summary>
public sealed class MWCarSfxAiAemsEngine
{
	MWCarSound _c;
	MWAemsRuntime _aems;
	bool _enabled;
	int _pitchOffset;

	public MWAemsRuntime Module => _aems;
	public bool IsEnabledForCar => _enabled;
	public int ScaledRpm { get; private set; }

	public MWCarSfxAiAemsEngine( MWCarSound c, int pitchOffset )
	{
		_c = c;
		_pitchOffset = pitchOffset;
		_aems = c.NewModule( "Engine", c.Data.AemsEngine );
		_enabled = _aems != null;
		if ( !_enabled ) return;
		_aems.SetClass( 0, Math.Clamp( (int)c.Data.P( "CarID", 0f ), 0, 99 ) );
		_aems.SetClass( 12, 1 ); // SPU_or_EE (CARSFX_AEMSEngine::SetupLoadData)
	}

	public void ProcessUpdate( float t )
	{
		if ( !_enabled ) return;
		const int obj = 0; // MWMixer.eCARSFX_AEMS_ENGINE
		var eng = _c.EngineCtl;
		float maxRpm = _c.Data.P( "MaxRPM", 0f ), minRpm = _c.Data.P( "MinRPM", 0f );
		ScaledRpm = (int)((eng.EngRPM - 1000f) * ((maxRpm - minRpm) / 9000f) + minRpm);
		float pitchMult = _c.GetDMixOutput( obj, 4, MWNFSMixMap.DMX_PITCH ) / 4096f;
		int curPitch = (int)((_pitchOffset + 16000) * pitchMult - 16000f);
		int dmix = _c.GetDMixOutput( obj, 1, MWNFSMixMap.DMX_VOL );
		_c.SetDMIX_Input( obj, 1, dmix );
		int vol = ((eng.EngineVol * dmix >> 15) * 0x7FFF >> 15) - 0x7FFF;
		_aems.SetClass( 4, Math.Clamp( vol, -0x7FFF, 0 ) );
		_aems.SetClass( 5, Math.Clamp( vol, -0x7FFF, 0 ) );
		_aems.SetClass( 1, Math.Clamp( ScaledRpm, 0, 10000 ) );
		_aems.SetClass( 16, Math.Clamp( curPitch, -0x3FFF, 0x3FFF ) );
		_aems.SetClass( 3, Math.Clamp( (int)(eng.EngTorque * 10.24f), 0, 0x400 ) );
		_aems.SetClass( 17, 150 );
		_aems.SetClass( 15, Math.Clamp( _c.GetDMixOutput( obj, 0, MWNFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
		_aems.SetClass( 21, Math.Clamp( _c.GetDMixOutput( obj, 5, MWNFSMixMap.DMX_FREQ ), 0, 25000 ) );
		_aems.Update( t );
	}
}
