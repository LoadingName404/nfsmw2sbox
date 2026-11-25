using System;
using System.Collections.Generic;

// Sonidos del auto (CARSFX_*) de NFS:MW para el addon (tarea 02). Port de nfsmw_handling/Code/MW/MW*Sound.cs a .csx.
// Allá cada uno era un componente sobre la base abstracta MWCarSfx con voces PcmVoice (SoundStream propio); en .csx no
// hay SoundStream ni clases abstractas, y la herencia entre clases de script falló (00_COMUN.md), así que aquí son
// clases sueltas que MWCarSound crea y llama en orden: UpdateParams (antes del mezclador) y ProcessUpdate (después).
// APROXIMACIÓN (común): cada módulo AEMS (código x86 dentro del .abk) se reemplaza por "id = índice de muestra,
// pitch 0x1000 = 1", y las voces son SoundHandle de s&box (Sound.PlayFile) con WAV a 48 kHz y Pitch de s&box.

/// <summary>Una voz: SoundHandle con volumen/pitch que MWCarSound aplica cada cuadro (posición, 2D/3D).</summary>
public sealed class SndVoice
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

	public void Apply( Vector3 position, bool spatial, float master )
	{
		if ( _h == null || !_h.IsValid ) return;
		_h.Volume = MathF.Max( Volume * master, 0f );
		_h.Pitch = Math.Clamp( Pitch, 0.05f, 4f );
		_h.Position = position;
		_h.SpacialBlend = spatial ? 1f : 0f;
		_h.DistanceAttenuation = spatial;
	}
}

/// <summary>
/// Una grabación GINSU como bucles a RPM fijas (tools/make_engine_loops.py). GINSU (ginsusynth.cpp) toca la grabación a
/// velocidad nativa en la posición de la RPM pedida; por debajo de la grabación baja el pitch (SetGinsuParams).
/// APROXIMACIÓN: suenan los dos bucles más cercanos con fundido de igual potencia y pitch = rpm / rpm del bucle
/// (corrección ≤ ±1,5 %), en vez de recorrer la grabación muestra a muestra.
/// </summary>
public sealed class GinsuLoopBank
{
	GinsuLoopSet _set;
	SndVoice[] _voices;

	public GinsuLoopBank( GinsuLoopSet set )
	{
		_set = set;
		_voices = new SndVoice[set != null && set.Loops != null ? set.Loops.Count : 0];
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
			if ( i == lo ) w = hi == lo ? 1f : MathF.Cos( x * MathF.PI * 0.5f );
			else if ( i == hi ) w = MathF.Sin( x * MathF.PI * 0.5f );
			var v = _voices[i];
			if ( w <= 0.001f || silent )
			{
				if ( v != null && v.IsPlaying ) v.StopFade( 0.03f );
				continue;
			}
			if ( v == null ) { v = new SndVoice(); _voices[i] = v; }
			float pitch = playRpm / loops[i].Rpm * pitchMult;
			if ( !v.IsPlaying ) v.Play( loops[i].File, 0f, pitch );
			v.Volume = volume * w;
			v.Pitch = pitch;
		}
	}

	public void Apply( Vector3 pos, bool spatial, float master )
	{
		foreach ( var v in _voices ) if ( v != null ) v.Apply( pos, spatial, master );
	}

	public void StopAll()
	{
		foreach ( var v in _voices ) if ( v != null ) v.Stop();
	}
}

/// <summary>
/// CARSFX_Shift: golpe del cambio (GEAR_*.abk del shiftpattern), sweeteners al soltar/enganchar a altas RPM (SWTN_CAR_xx),
/// whine de reversa (CAR_WHINE_xx) y pisotón de freno. Mezclador (eCARSFX_SHIFTS = 3): entrada 7 = soltando al subir;
/// salidas 1/2 = golpe arriba/abajo, 3 = sweetener al enganchar, 4 = al soltar, 8 = whine, 10 = freno.
/// </summary>
public sealed class CarSfxShift
{
	/// <summary>APROXIMACIÓN: pitch del whine de reversa a 1000 y 10000 RPM de sonido (lo decide el módulo CAR_WHINE).</summary>
	public float WhinePitchMin = 0.6f;
	public float WhinePitchMax = 1.6f;

	// CARSFX_Shifting.cpp
	static readonly SndSlope ShiftingAttackVolSlope = new SndSlope( 26000f, 32767f, 4000f, 7000f );
	const float VOL_SHIFT_MAX_RPM_FOR_SCALE = 8000f;
	const float VOL_SHIFT_MIN_RPM_FOR_SCALE = 1500f;
	const float VOL_SHIFT_MIN_SCALE = 0.1f;
	const int Obj = 3;

	MWCarSound _c;
	SndVoice _shiftGear = new SndVoice();
	SndVoice _brakePedal = new SndVoice();
	SndVoice _disengage = new SndVoice();
	SndVoice _engage = new SndVoice();
	SndVoice _whine = new SndVoice();
	int _volShiftSweets = 25000;
	bool _brakeActive; // m_BrakePedal != nullptr

	public string LastShift { get; private set; } = "";

	public CarSfxShift( MWCarSound c )
	{
		_c = c;
		_volShiftSweets = (int)c.Data.P( "Vol_ShiftSweets", 25000f );
		c.AddVoice( _shiftGear ); c.AddVoice( _brakePedal ); c.AddVoice( _disengage ); c.AddVoice( _engage ); c.AddVoice( _whine );
	}

	string Gear( int i ) => _c.Data.Shift != null ? MWCarSound.At( _c.Data.Shift.Bank, i ) : "";

	/// <summary>CARSFX_Shift::UpdateMixerOutputs.</summary>
	public void UpdateParams( float t )
	{
		_c.SetDMIX_Input( Obj, 7, _c.ShiftingCtl.State == ShiftStage.UpDisengage ? 0x7FFF : 0 );
	}

	/// <summary>CARSFX_Shift::UpdateParams (pide los sonidos con las salidas del mezclador).</summary>
	public void ProcessUpdate( float t )
	{
		var sh = _c.ShiftingCtl;
		var phys = _c.PhysicsCtl;

		if ( sh.NeedShiftGearSnd ) PlayShiftSnd( sh, phys );
		if ( sh.NeedDisengageSnd ) PlayDisengageSnd( phys );
		if ( sh.NeedEngageSnd ) PlayEngageSnd( sh );

		if ( sh.ShouldBeWhining ) PlayGearWhine( phys );
		else if ( _whine.IsPlaying ) _whine.Stop();

		if ( sh.BrakePedalMashed ) PlayBrakesMashed();
		else if ( _brakeActive ) { _brakePedal.Stop(); _brakeActive = false; }
	}

	void PlayShiftSnd( SfxShifting sh, SfxPhysics phys )
	{
		bool up = sh.IsUpshifting;
		var p = _c.Data.Shift;
		int vol = up ? p.Up_Vol_Shift : p.Down_Vol_Shift;

		float scale = ((int)phys.PhysRPM - VOL_SHIFT_MIN_RPM_FOR_SCALE) / (VOL_SHIFT_MAX_RPM_FOR_SCALE - VOL_SHIFT_MIN_RPM_FOR_SCALE);
		scale = Math.Clamp( scale, 0f, 1f ) * 0.9f + VOL_SHIFT_MIN_SCALE;
		vol = vol * NFSMixShape.g_nArrayCosTable[(int)(512f - scale * 512f)] >> 15;
		vol = vol * _c.GetDMixOutput( Obj, up ? 1 : 2, NFSMixMap.DMX_VOL ) >> 15;

		// el juego decide la muestra con IsUpshifting() en el momento de sonar
		int id = up ? SfxShifting.AEMS_SHIFTING_UP : SfxShifting.AEMS_SHIFTING_DOWN;
		_shiftGear.Play( Gear( id ), SndMath.Vol( vol ), 1f );
		LastShift = (up ? "up" : "down") + " vol " + vol;
	}

	void PlayDisengageSnd( SfxPhysics phys )
	{
		float rpm = phys.PhysRPM;
		if ( rpm < 7000f ) return;
		int vol = _volShiftSweets * (int)ShiftingAttackVolSlope.GetValue( rpm ) >> 15;
		vol = vol * _c.GetDMixOutput( Obj, 4, NFSMixMap.DMX_VOL ) >> 15;
		_disengage.Play( MWCarSound.At( _c.Data.Sweeteners, 0 ), SndMath.Vol( vol ), 1f );
	}

	void PlayEngageSnd( SfxShifting sh )
	{
		float rpm = sh.RPM_AtShift;
		if ( rpm < 7000f ) return;
		int vol = _volShiftSweets * (int)ShiftingAttackVolSlope.GetValue( rpm ) >> 15;
		vol = vol * _c.GetDMixOutput( Obj, 3, NFSMixMap.DMX_VOL ) >> 15;
		_engage.Play( MWCarSound.At( _c.Data.Sweeteners, 1 ), SndMath.Vol( vol ), 1f );
	}

	void PlayGearWhine( SfxPhysics phys )
	{
		if ( !_whine.IsPlaying ) _whine.Play( MWCarSound.At( _c.Data.Whine, 0 ), 0f, 1f );
		float maxRpm = _c.Vehicle.Spec.Engine.MaxRpm;
		float vol = _c.GetDMixOutput( Obj, 8, NFSMixMap.DMX_VOL );
		vol = maxRpm > 0f ? vol * phys.PhysRPM / maxRpm : 0f;
		_whine.Volume = SndMath.Vol( vol );
		float k = Math.Clamp( (phys.PhysRPM - 1000f) / 9000f, 0f, 1f );
		_whine.Pitch = WhinePitchMin + (WhinePitchMax - WhinePitchMin) * k;
	}

	void PlayBrakesMashed()
	{
		if ( _brakeActive ) return;
		_brakeActive = true;
		_brakePedal.Play( Gear( SfxShifting.AEMS_BREAKING ), SndMath.Vol( _c.GetDMixOutput( Obj, 10, NFSMixMap.DMX_VOL ) ), 1f );
	}
}

/// <summary>turbosfx (attributes.bin), exportado por tools/make_sound.py. Vacío si el auto no tiene turbo (M3 GTR).</summary>
public sealed class TurboData
{
	public string Collection { get; set; }
	public string BankName { get; set; }
	public bool Forced { get; set; }
	public float Vol_Blowoff1 { get; set; }
	public float Vol_Blowoff2 { get; set; }
	public float ChargeTime { get; set; }
	public float Vol_Spool { get; set; }
	public float Leak_Rate { get; set; }
	public List<SndSample> Bank { get; set; }
}

/// <summary>
/// CARSFX_Turbo: silbido (spool) que se carga con el torque y blow-off al soltar. El M3 GTR no tiene turbo (TurboSND =
/// default → CARSFX_Turbo::InitSFX se desactiva). APROXIMACIÓN: volumen del silbido × carga y pitch 0,7–1,2 según la
/// carga (lo hace el módulo FX_TURBO_01). Mezclador (eCARSFX_TURBOS = 4): 1 silbido, 2/3 blow-off.
/// </summary>
public sealed class CarSfxTurbo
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
	TurboData _d;
	SndVoice _spl = new SndVoice();
	SndVoice _blowoff = new SndVoice();
	bool _enabled;
	int _state;
	float _fTurbo;
	float _spoolCharge;
	bool _reachedPeak;
	PathLine _spoolDuck = new PathLine();
	InterpLine _blowoffRampDown = new InterpLine();
	bool _blowoffActive;
	int _blowoffId;
	int _blowoffVol;
	int _volSpool;
	Random _rnd = new Random();

	public float SpoolPercent { get; private set; }
	public bool IsEnabledForCar => _enabled;

	public CarSfxTurbo( MWCarSound c )
	{
		_c = c;
		_d = c.Data.Turbo;
		_enabled = _d != null && _d.Bank != null && _d.Bank.Count > 0 && _d.ChargeTime > 0f;
		if ( !_enabled ) return;
		c.AddVoice( _spl ); c.AddVoice( _blowoff );
		_spl.Play( MWCarSound.At( _d.Bank, 0 ), 0f, 1f ); // PlaySpl(0, 0, ...)
		_blowoffRampDown.Initialize( 1f, 1f, 1, SndCurve.Linear );
	}

	public void UpdateParams( float t ) { }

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
			int v = _blowoffVol * _c.GetDMixOutput( Obj, _blowoffId == 1 ? 2 : 3, NFSMixMap.DMX_VOL ) >> 15;
			_blowoff.Volume = SndMath.Vol( v * _blowoffRampDown.Value );
		}
		int vs = _volSpool * _c.GetDMixOutput( Obj, 1, NFSMixMap.DMX_VOL ) >> 15;
		_spl.Volume = SndMath.Vol( vs * SpoolPercent );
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
		_blowoffRampDown.Initialize( 1f, 1f, 1, SndCurve.Linear );
	}

	bool IsBlowOffDone() => !_blowoffActive || !_blowoff.IsPlaying || _blowoffRampDown.Value == 0f;

	void UpdateBlowOff( float t )
	{
		if ( !_blowoffActive ) return;
		_blowoffRampDown.Update( t );
		// el juego compara GetThrottle() (0..100) con MIN_TORQUE_FOR_BLOWOFF
		if ( _c.PhysicsCtl.Throttle > MIN_TORQUE_FOR_BLOWOFF && _blowoffRampDown.Value == 1f && !_c.ShiftingCtl.IsActive )
			_blowoffRampDown.Initialize( 1f, 0f, 150, SndCurve.Linear );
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
			_spoolDuck.AddStage( 0f, 0f, T_TURBO_SUSTAIN, SndCurve.Linear );
			_spoolDuck.AddStage( 0f, 307.2f, T_TURBO_DUCK_POWER_DROP, SndCurve.Linear );
		}
		else if ( _spoolCharge != _d.ChargeTime && _reachedPeak ) _reachedPeak = false;

		SpoolPercent = _spoolCharge / _d.ChargeTime;
		_volSpool = (int)_d.Vol_Spool;
		if ( _reachedPeak )
		{
			_spoolDuck.Update( t );
			_volSpool = _volSpool * NFSMixShape.g_nArrayCosTable[Math.Clamp( (int)_spoolDuck.Value, 0, 512 )] >> 15;
		}
	}
}

/// <summary>
/// CARSFX_Nitrous: suena mientras el NOS está activo. APROXIMACIÓN (módulo FX_NITROUS): por la forma de las muestras de
/// Nitrous_00, 1 = arranque, 0 = loop, 2 = cola; el purge (tanque vacío) usa la muestra 1 de Nitrous_01.
/// Mezclador (eCARSFX_NITRO = 5): entradas 1 (activo) y 2 (purge); salidas 1 volumen, 2 purge, 3 pitch.
/// </summary>
public sealed class CarSfxNitrous
{
	public int StartSample = 1;
	public int LoopSample = 0;
	public int StopSample = 2;
	public int PurgeSample = 1;
	const int Obj = 5;

	MWCarSound _c;
	SndVoice _start = new SndVoice();
	SndVoice _loop = new SndVoice();
	SndVoice _stop = new SndVoice();
	SndVoice _purge = new SndVoice();
	bool _on;
	bool _prevEmpty;
	InterpLine _pitchBoost = new InterpLine();

	public float PitchBoost => _pitchBoost.Value;
	public bool IsOn => _on;
	public int DMixVol { get; private set; }
	public int DMixPitch { get; private set; } = 0x1000;

	public CarSfxNitrous( MWCarSound c )
	{
		_c = c;
		c.AddVoice( _start ); c.AddVoice( _loop ); c.AddVoice( _stop ); c.AddVoice( _purge );
		_pitchBoost.Initialize( 0f, 0f, 1, SndCurve.Linear );
	}

	string Nos( int bank, int i ) => _c.Data.Nitrous != null && bank < _c.Data.Nitrous.Count ? MWCarSound.At( _c.Data.Nitrous[bank], i ) : "";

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
			_pitchBoost.Initialize( 0f, 1f, 400, SndCurve.Linear );
		}
		else if ( _on && !flag )
		{
			Stop();
			_pitchBoost.Initialize( _pitchBoost.Value, 0f, 1000, SndCurve.Linear );
			_on = false;
		}

		// GetNosEmptyFlag: APROXIMACIÓN, se toma como el momento en que la capacidad llega a 0
		bool empty = engine.HasNOS && engine.NOSCapacity <= 0f;
		if ( empty && !_prevEmpty )
		{
			_purge.Play( Nos( 1, PurgeSample ), SndMath.Vol( _c.GetDMixOutput( Obj, 2, NFSMixMap.DMX_VOL ) ), 1f );
			_c.SetDMIX_Input( Obj, 2, 0x7FFF );
		}
		_prevEmpty = empty;
	}

	/// <summary>CARSFX_Nitrous::ProcessUpdate: volumen = salida 1, pitch = salida 3, purge = salida 2.</summary>
	public void ProcessUpdate( float t )
	{
		DMixVol = _c.GetDMixOutput( Obj, 1, NFSMixMap.DMX_VOL );
		DMixPitch = _c.GetDMixOutput( Obj, 3, NFSMixMap.DMX_PITCH );
		float vol = SndMath.Vol( DMixVol );
		float pitch = DMixPitch / 4096f;
		_loop.Volume = vol; _loop.Pitch = pitch;
		_start.Volume = vol; _start.Pitch = pitch;
		_stop.Volume = vol; _stop.Pitch = pitch; // el módulo sigue recibiendo SetNIT_volume
		_purge.Volume = SndMath.Vol( _c.GetDMixOutput( Obj, 2, NFSMixMap.DMX_VOL ) );
	}

	void Play()
	{
		// el juego crea FX_NITROUS con GetDMixOutput(1) del paso anterior y luego pone la entrada 1 en 0x7FFF
		float vol = SndMath.Vol( _c.GetDMixOutput( Obj, 1, NFSMixMap.DMX_VOL ) );
		_stop.Stop();
		_start.Play( Nos( 0, StartSample ), vol, 1f );
		_loop.Play( Nos( 0, LoopSample ), vol, 1f );
		_c.SetDMIX_Input( Obj, 1, 0x7FFF );
	}

	void Stop()
	{
		_c.SetDMIX_Input( Obj, 1, 0 );
		_loop.Stop();
		_start.Stop();
		// APROXIMACIÓN: la cola es parte del módulo FX_NITROUS (NIT_STOP), que sigue con el volumen de la salida 1
		_stop.Play( Nos( 0, StopSample ), SndMath.Vol( _c.GetDMixOutput( Obj, 1, NFSMixMap.DMX_VOL ) ), 1f );
	}
}

/// <summary>
/// CARSFX_WindNoise: volumen = velocidad / 40 m/s, intensidad 0..1040 y fuentes izquierda/derecha en un círculo de radio
/// (1 − v/40)·65 m (para el mezclador 3D). Banco WIND_00_MB (5 loops). APROXIMACIÓN (módulo FX_WIND): 0/1 suaves,
/// 2/3 fuertes (fundido de igual potencia según la intensidad), 4 = rumble; los lados se suman en mono.
/// Mezclador (eCARSFX_WINDNZ = 9): 2/3/4 izquierda/derecha/rumble, 5 pitch.
/// </summary>
public sealed class CarSfxWind
{
	const float gfCarWindRadius = 65f;
	const float gfWindNoiseStartVelocity = 2f;
	const float gfWindNoiseMaxVelocity = 40f;
	const int gnWindNoiseMinSepAngle = 1280;
	const float gfMinWindRadiusScale = 1.01f;
	const float SphereRadius = 0f;
	const int Obj = 9;

	MWCarSound _c;
	SndVoice[] _layers = new SndVoice[5];

	public int VelocityWeightedVolume { get; private set; }
	public int CrossFadeWeight { get; private set; }
	public int VolLeft { get; private set; }
	public int VolRight { get; private set; }
	public int VolRumble { get; private set; }

	public CarSfxWind( MWCarSound c )
	{
		_c = c;
		var bank = c.Data.Wind != null && c.Data.Wind.Count > 0 ? c.Data.Wind[0] : null;
		for ( int i = 0; i < 5; i++ )
		{
			_layers[i] = new SndVoice();
			c.AddVoice( _layers[i] );
			_layers[i].Play( MWCarSound.At( bank, i ), 0f, 1f );
		}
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

		// posiciones izquierda/derecha: dirección del auto rotada ±nAngleSep (bAngle) en el plano, en metros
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
		float a = (angle & 0xFFFF) * (MathF.PI * 2f / 65536f);
		float c = MathF.Cos( a ), s = MathF.Sin( a );
		return new Vector3( c * dir.x - s * dir.y, s * dir.x + c * dir.y, 0f );
	}

	/// <summary>CARSFX_WindNoise::UpdateCSISParams.</summary>
	public void ProcessUpdate( float t )
	{
		int left = _c.GetDMixOutput( Obj, 2, NFSMixMap.DMX_VOL ) * VelocityWeightedVolume >> 15;
		int right = _c.GetDMixOutput( Obj, 3, NFSMixMap.DMX_VOL ) * VelocityWeightedVolume >> 15;
		int rumble = _c.GetDMixOutput( Obj, 4, NFSMixMap.DMX_VOL ) * VelocityWeightedVolume >> 15;
		float pitch = _c.GetDMixOutput( Obj, 5, NFSMixMap.DMX_PITCH ) / 4096f;
		VolLeft = left;
		VolRight = right;
		VolRumble = rumble;

		float x = Math.Clamp( CrossFadeWeight / 1040f, 0f, 1f );
		float soft = MathF.Cos( x * MathF.PI * 0.5f ), hard = MathF.Sin( x * MathF.PI * 0.5f );
		float mono = 0.7071f;
		_layers[0].Volume = SndMath.Vol( left ) * soft * mono;
		_layers[1].Volume = SndMath.Vol( right ) * soft * mono;
		_layers[2].Volume = SndMath.Vol( left ) * hard * mono;
		_layers[3].Volume = SndMath.Vol( right ) * hard * mono;
		_layers[4].Volume = SndMath.Vol( rumble );
		for ( int i = 0; i < 5; i++ ) _layers[i].Pitch = pitch;
	}
}

/// <summary>
/// CARSFX_RoadNoise: un loop por lado (ruedas izquierdas / derechas) con volumen según la velocidad (RoadNoiseVolGraph) y
/// pitch según velocidad, deslizamiento y tracción (GenerateRoadNoise). El loop sale de simsurface.Aud_Roadnoise_LOOP.
/// APROXIMACIÓN: superficie fija (asfalto) hasta que SimSurface tenga nombre; sin transiciones ni piso mojado; los dos
/// lados se suman en mono. Mezclador (eCARSFX_ROADNZ = 8): salida según el loop (asfalto = 10).
/// </summary>
public sealed class CarSfxRoadNoise
{
	public string Surface = "asphalt";
	const int Obj = 8;

	static readonly Graph RoadNoiseVolGraph = new Graph( new float[] { 0f, 0f, 60f, 28000f, 100f, 32500f, 150f, 24500f, 175f, 18000f } );
	static readonly SndSlope RoadNoiseSpeedToPitch = new SndSlope( 1500f, 4500f, 0f, 100f );

	MWCarSound _c;
	SndVoice[] _side = new SndVoice[2];
	int _loopId = -1;

	public int LeftVolume { get; private set; }
	public int RightVolume { get; private set; }
	public int LeftPitch { get; private set; }
	public int RightPitch { get; private set; }
	public int DMixVol { get; private set; }

	/// <summary>FXROADNOISE_LOOP → eVOL_ROADNOISE_* (salida del mezclador).</summary>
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

	public CarSfxRoadNoise( MWCarSound c )
	{
		_c = c;
		var map = c.Data.SurfaceRoadNoiseLoop;
		_loopId = map != null && map.ContainsKey( Surface ) ? map[Surface] : 5;
		for ( int n = 0; n < 2; n++ )
		{
			_side[n] = new SndVoice();
			c.AddVoice( _side[n] );
			if ( _loopId >= 0 ) _side[n].Play( MWCarSound.At( c.Data.RoadNoise, _loopId ), 0f, 1f );
		}
	}

	public void UpdateParams( float t ) { }

	public void ProcessUpdate( float t )
	{
		GenerateRoadNoise();
		_c.SetDMIX_Input( Obj, 0, 0 );
		DMixVol = _c.GetDMixOutput( Obj, MapLoopToVolume( _loopId ), NFSMixMap.DMX_VOL );
		for ( int n = 0; n < 2; n++ )
		{
			// LeftSideTouchingGround = rueda 0 o 3 en el suelo (índices de sonido)
			bool ground = n == 0 ? _c.WheelOnGround( 0 ) || _c.WheelOnGround( 3 ) : _c.WheelOnGround( 1 ) || _c.WheelOnGround( 2 );
			int vol = n == 0 ? LeftVolume : RightVolume;
			int tempVol = vol * DMixVol >> 15;
			if ( !ground ) tempVol = 0;
			// mono: dos fuentes no correlacionadas sumadas, -3 dB cada una
			_side[n].Volume = SndMath.Vol( tempVol ) * 0.7071f;
			_side[n].Pitch = SndMath.Pitch( n == 0 ? LeftPitch : RightPitch );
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
/// CARSFX_Skids + SFXCTL_Wheel: entradas exactas (slip por eje ×200/×81 → ±1023, carga 4000..10000 N → 0..1023,
/// sub/sobreviraje de Chassis, entradas del mezclador). APROXIMACIÓN (módulo FX_SKID): loops SKID_BIG_MB 3 (lateral) y
/// 0 (longitudinal) con ganancia = intensidad × VOL del mezclador (VOL_Side 7; max(VOL_Fwd 5, VOL_Back 6)); pitch
/// 0,9–1,1 según velocidad × PITCH_OFFSET (8). Mezclador: eCARSFX_SKIDS = 7.
/// </summary>
public sealed class CarSfxSkids
{
	public int SideSample = 3;
	public int ForwardSample = 0;
	public float SpeedPitchMin = 0.9f;
	public float SpeedPitchMax = 1.1f;
	const int Obj = 7;

	static readonly float[] gWheelSlipSensitivity = new float[] { 200f, 81f };
	static readonly SndSlope g_WheelLoadSlope = new SndSlope( 0f, 1023f, 4000f, 10000f );
	const float MinForwardSpeedForSteer = 1f; // APROXIMACIÓN: MinForwardSpeedFor(Under|Over)steer no está en el decomp

	MWCarSound _c;
	SndVoice _side = new SndVoice();
	SndVoice _fwd = new SndVoice();
	int _dmixSide;
	int _dmixLoad;

	public int FrontFB { get; private set; }
	public int FrontLR { get; private set; }
	public int FrontLoad { get; private set; }
	public int BackFB { get; private set; }
	public int BackLR { get; private set; }
	public int BackLoad { get; private set; }
	public int Understeer { get; private set; }
	public int Oversteer { get; private set; }
	public int DMixFwd { get; private set; }
	public int DMixSide => _dmixSide;
	public int DMixLoad => _dmixLoad;
	public int VolFwd { get; private set; }
	public int VolBack { get; private set; }
	public int VolSide { get; private set; }
	public int PitchOffset { get; private set; }

	public CarSfxSkids( MWCarSound c )
	{
		_c = c;
		c.AddVoice( _side ); c.AddVoice( _fwd );
		_side.Play( StrAt( c.Data.Skids, SideSample ), 0f, 1f );
		_fwd.Play( StrAt( c.Data.Skids, ForwardSample ), 0f, 1f );
	}

	static string StrAt( List<string> l, int i ) => l != null && i >= 0 && i < l.Count ? l[i] : "";

	public void UpdateParams( float t )
	{
		var susp = _c.Vehicle.Suspension;

		// SFXCTL_Wheel::UpdateTireParams (índices de sonido: 0 FL, 1 FR, 2 RR, 3 RL)
		var normX = new float[4];
		var normY = new float[4];
		var load = new float[4];
		bool anyGround = false;
		for ( int i = 0; i < 4; i++ )
		{
			anyGround |= _c.WheelOnGround( i );
			var s = _c.WheelSlip( i );
			normX[i] = Math.Clamp( s.x * gWheelSlipSensitivity[0], -1023f, 1023f );
			normY[i] = Math.Clamp( s.y * gWheelSlipSensitivity[1], -1023f, 1023f );
			load[i] = g_WheelLoadSlope.GetValue( susp.Tires[MWCarSound.SoundToPhysWheel[i]].Load );
		}

		// CARSFX_Skids::ProcessUpdate
		if ( anyGround )
		{
			FrontFB = (int)((normX[1] + normX[0]) * 0.5f);
			FrontLR = (int)((normY[1] + normY[0]) * 0.5f);
			FrontLoad = (int)((load[1] + load[0]) * 0.5f);
			BackFB = (int)((normX[3] + normX[2]) * 0.5f);
			BackLR = (int)((normY[3] + normY[2]) * 0.5f);
			BackLoad = (int)((load[3] + load[2]) * 0.5f);
		}
		else { FrontFB = 0; FrontLR = 0; FrontLoad = 0; BackFB = 0; BackLR = 0; BackLoad = 0; }

		Understeer = (int)CalculateUndersteerFactor( susp );
		Oversteer = (int)CalculateOversteerFactor( susp );

		// CARSFX_Skids::UpdateMixerOutputs
		int fwdval = Math.Clamp( Math.Max( Math.Abs( FrontFB ), Math.Abs( BackFB ) ) << 5, 0, 0x7FFF );
		DMixFwd = fwdval;
		int sideval = Math.Clamp( Math.Max( Math.Abs( FrontLR ), Math.Abs( BackLR ) ) << 5, 0, 0x7FFF );
		_dmixSide = (int)SndMath.Smooth( _dmixSide, sideval, 500 );
		_dmixLoad = (int)SndMath.Smooth( _dmixLoad, Math.Max( fwdval, sideval ), 3000 );
		_c.SetDMIX_Input( Obj, 0, fwdval );
		_c.SetDMIX_Input( Obj, 2, fwdval );
		_c.SetDMIX_Input( Obj, 1, _dmixSide );
		_c.SetDMIX_Input( Obj, 3, _dmixLoad );
	}

	public void ProcessUpdate( float t )
	{
		VolFwd = _c.GetDMixOutput( Obj, 5, NFSMixMap.DMX_VOL );
		VolSide = _c.GetDMixOutput( Obj, 7, NFSMixMap.DMX_VOL );
		VolBack = _c.GetDMixOutput( Obj, 6, NFSMixMap.DMX_VOL );
		PitchOffset = _c.GetDMixOutput( Obj, 8, NFSMixMap.DMX_PITCH );

		float k = Math.Clamp( _c.SpeedMph / 100f, 0f, 1f );
		float pitch = (SpeedPitchMin + (SpeedPitchMax - SpeedPitchMin) * k) * PitchOffset / 4096f;
		_side.Volume = SndMath.Vol( _dmixSide ) * SndMath.Vol( VolSide );
		_fwd.Volume = SndMath.Vol( DMixFwd ) * SndMath.Vol( Math.Max( VolFwd, VolBack ) );
		_side.Pitch = pitch;
		_fwd.Pitch = pitch;
	}

	/// <summary>Chassis::CalculateUndersteerFactor.</summary>
	float CalculateUndersteerFactor( SuspensionRacer s )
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
	float CalculateOversteerFactor( SuspensionRacer s )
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
/// Silbido de la caja recta (CAR_TRANNY en CARSFX_GinsuEngine): solo autos con engineaudio.Tranny (el del M3 GTR).
/// Entradas como SetEngineParams de PC (004ee3e0): car_class = CarID, Magnitude = velocidad hacia adelante (m/s) · 15
/// (0..10000), VOL = salida 3 del mezclador del motor, AZIMUTH = salida 0, PITCH_OFFSET = salida 4 (multiplicador de
/// pitch, 4096 = neutro), LoPass = salida 5, seco/húmedo AEMS de SFXCTL_Tunnel y Single_Shot = 1 mientras
/// SFXCTL_Shifting está activo. El módulo CAR_TRANNY (x86 del .abk) corre tal cual en <see cref="AemsRuntime"/>
/// (tools/aems_sim.py): mezcla las dos muestras del banco según la velocidad y con Single_Shot hace una caída con
/// oscilación de ~1,5 s (no silencia).
/// </summary>
public sealed class CarSfxTranny
{
	const float TRANNY_SCALER = 15f;

	MWCarSound _c;
	AemsRuntime _aems;
	bool _enabled;

	public int Magnitude { get; private set; }
	public bool IsEnabledForCar => _enabled;
	public int DMixVol { get; private set; }
	public AemsRuntime Module => _aems;

	public CarSfxTranny( MWCarSound c, AemsModuleData module )
	{
		_c = c;
		_enabled = c.Data.P( "Tranny", 0f ) != 0f && c.Data.Tranny != null && c.Data.Tranny.Count > 0 && module != null;
		if ( !_enabled ) return;
		_aems = new AemsRuntime( module, c.Data.Tranny, c );
	}

	public void UpdateParams( float t ) { }

	public void ProcessUpdate( float t )
	{
		if ( !_enabled ) return;
		int obj = _c.GinsuSfxObj;
		Magnitude = Math.Clamp( (int)(_c.Vehicle.Context.Speed * TRANNY_SCALER), 0, 10000 ); // GetForwardSpeed
		DMixVol = _c.GetDMixOutput( obj, 3, NFSMixMap.DMX_VOL );
		_aems.SetClass( 0, Math.Clamp( (int)_c.Data.P( "CarID", 0f ), 0, 60 ) );
		_aems.SetClass( 1, Magnitude );
		_aems.SetClass( 2, Math.Clamp( DMixVol, 0, 0x8013 ) );
		_aems.SetClass( 3, Math.Clamp( _c.GetDMixOutput( obj, 0, NFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
		_aems.SetClass( 4, Math.Clamp( _c.GetDMixOutput( obj, 4, NFSMixMap.DMX_PITCH ), -0x3FFF, 0x3FFF ) );
		_aems.SetClass( 5, Math.Clamp( _c.GetDMixOutput( obj, 5, NFSMixMap.DMX_FREQ ), 0, 25000 ) );
		_aems.SetClass( 6, _c.Mixer != null ? _c.Mixer.AEMSWetVol : 0 );
		_aems.SetClass( 7, _c.Mixer != null ? _c.Mixer.AEMSDryVol : 0x7FFF );
		_aems.SetClass( 8, _c.ShiftingCtl.IsActive ? 1 : 0 );
		_aems.Update( t );
	}
}

/// <summary>
/// Capa AEMS del motor (Csis::CAR de CARSFX_GinsuEngine): el módulo del banco engineaudio.BankName_mainRAM
/// (CAR_66_ENG_MB_EE en el M3 GTR, SPU_or_EE = 1) corre tal cual en <see cref="AemsRuntime"/>. Entradas como
/// SetEngineParams de PC (004ee3e0): VOL_ENG = VOL_EXH = (m_EngVolAEMS · salida 1 del motor >> 15) − 0x7FFF,
/// MAX_RPM = m_EngVolRedLine · salida 1 >> 15 (muestra de corte), RPM = RPM de GINSU, TORQUE = torque · 10,24 (0..0x400),
/// PITCH_OFFSET = (salida 4 / 4096) · 16383 − 0x3FFF, ROTATION = 150 (SFXCTL_Engine::InitSFX, nadie lo cambia),
/// AZIMUTH = salida 0, FX_DRY = seco − 0x7FFF, FX_AMOUNT = húmedo · salida 1 >> 15, FILTER = salida 5.
/// El módulo elige muestra, pitch y volumen: acelerando las muestras 4/5/6 por bandas de RPM, soltando 0..3, corte 7.
/// </summary>
public sealed class CarSfxAemsEngine
{
	MWCarSound _c;
	AemsRuntime _aems;
	bool _enabled;

	public AemsRuntime Module => _aems;
	public bool IsEnabledForCar => _enabled;

	public CarSfxAemsEngine( MWCarSound c, AemsModuleData module )
	{
		_c = c;
		_enabled = module != null && c.Data.AemsEngine != null && c.Data.AemsEngine.Count > 0;
		if ( !_enabled ) return;
		_aems = new AemsRuntime( module, c.Data.AemsEngine, c );
		_aems.SetClass( 0, Math.Clamp( (int)c.Data.P( "CarID", 0f ), 0, 99 ) );
		_aems.SetClass( 12, 1 ); // SPU_or_EE (CARSFX_DualGinsuEng::SetupLoadData)
	}

	public void UpdateParams( float t ) { }

	public void ProcessUpdate( float t )
	{
		if ( !_enabled ) return;
		int obj = _c.GinsuSfxObj;
		int dmix = _c.GetDMixOutput( obj, 1, NFSMixMap.DMX_VOL );
		int vol = ((_c.EngVolAEMS * dmix >> 15) * 0x7FFF >> 15) - 0x7FFF;
		float pitchMult = _c.GetDMixOutput( obj, 4, NFSMixMap.DMX_PITCH ) / 4096f;
		int wet = _c.Mixer != null ? _c.Mixer.AEMSWetVol : 0;
		int dry = _c.Mixer != null ? _c.Mixer.AEMSDryVol : 0x7FFF;
		_aems.SetClass( 1, Math.Clamp( (int)_c.GinsuRpm, 0, 10000 ) );
		_aems.SetClass( 3, Math.Clamp( (int)(_c.EngineCtl.EngTorque * 10.24f), 0, 0x400 ) );
		_aems.SetClass( 4, Math.Clamp( vol, -0x7FFF, 0 ) );
		_aems.SetClass( 5, Math.Clamp( vol, -0x7FFF, 0 ) );
		_aems.SetClass( 13, Math.Clamp( dry - 0x7FFF, -0x7FFF, 0 ) );
		_aems.SetClass( 14, Math.Clamp( wet * dmix >> 15, 0, 0x7FFF ) );
		_aems.SetClass( 15, Math.Clamp( _c.GetDMixOutput( obj, 0, NFSMixMap.DMX_AZIM ), 0, 0x10000 ) );
		_aems.SetClass( 16, Math.Clamp( (int)(pitchMult * 16383f) - 0x3FFF, -0x3FFF, 0x3FFF ) );
		_aems.SetClass( 17, 150 );
		_aems.SetClass( 21, Math.Clamp( _c.GetDMixOutput( obj, 5, NFSMixMap.DMX_FREQ ), 0, 25000 ) );
		_aems.SetClass( 25, Math.Clamp( _c.EngVolRedLine * dmix >> 15, 0, 0x7FFF ) );
		_aems.Update( t );
	}
}
