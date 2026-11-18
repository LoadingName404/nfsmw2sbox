using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>turbosfx (attributes.bin), exportado por tools/make_sound.py.</summary>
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
	public List<SampleInfo> Bank { get; set; } = new();
}

/// <summary>
/// Turbo (CARSFX_Turbo): carga del turbo según el torque del sonido, silbido mientras carga y blow-off al soltar.
/// Si el auto no tiene turbosfx propio (TurboSND = default, como el M3 GTR) el juego desactiva este sonido.
/// Para probarlo: <c>python -I tools/make_sound.py ... --turbo turbo_sml1_00</c>.
/// APROXIMACIÓN: el módulo AEMS FX_TURBO_01 (x86 dentro del .abk) recibe PSI/RPM/rotación y no está portado:
/// el silbido es el loop 0 del banco, con volumen × carga y pitch según la carga (<see cref="SpoolPitchRange"/>);
/// el blow-off es la muestra BlowoffID (1, 2 o 3) a pitch 1.
/// Mezclador (objeto eCARSFX_TURBOS = 4): silbido = salida 1, blow-off = salida 2 (BlowoffID 1) o 3 (los otros).
/// </summary>
[Title( "MW Turbo Sound" )]
[Category( "NFSMW" )]
[Icon( "air" )]
public sealed class MWTurboSound : MWCarSfx
{
	[Property] public Vector2 SpoolPitchRange { get; set; } = new( 0.7f, 1.2f );

	// CARSFX_Turbo.cpp
	const int T_TURBO_DUCK_POWER_DROP = 2000;
	const int T_TURBO_SUSTAIN = 1000;
	const int TURBO_PEAK_LIMIT_MIN_RPM = 1000;
	const float MIN_TORQUE_FOR_BLOWOFF = 20f;

	enum TurboState { None, Spooling, Blowoff }

	TurboData _d;
	List<PcmSample> _bank;
	PcmVoice _spl, _blowoff;
	bool _enabled;
	TurboState _state;
	float _fTurbo, _spoolCharge;
	bool _reachedPeak;
	readonly PathLine _spoolDuck = new();
	readonly InterpLine _blowoffRampDown = new();
	bool _blowoffActive;
	int _blowoffId, _blowoffVol, _volSpool;
	readonly Random _rnd = new();

	public float SpoolPercent { get; private set; }
	public bool IsEnabledForCar => _enabled;

	protected override int SfxObj => MWMixer.eCARSFX_TURBOS;

	protected override void Init( MWEngineSound.SoundData data )
	{
		_d = data.Turbo;
		// CARSFX_Turbo::InitSFX: con turbosfx = default se desactiva
		_enabled = _d is { Bank.Count: > 0 } && _d.ChargeTime > 0f;
		if ( !_enabled ) return;
		_bank = LoadBank( _d.Bank );
		_spl = NewVoice();
		_blowoff = NewVoice();
		_spl.Play( At( _bank, 0 ), 0f, 1f, loop: true ); // PlaySpl(0, 0, ...)
		_blowoffRampDown.Initialize( 1f, 1f, 1, SndCurve.Linear );
	}

	protected override void Tick( float t )
	{
		if ( !_enabled ) return;
		var eng = EngineSound.EngineCtl;

		_fTurbo = eng.EngTorque > MIN_TORQUE_FOR_BLOWOFF ? eng.EngTorque * 0.01f : 0f;
		UpdateBlowOff( t );
		UpdateSpool( t );

		switch ( _state )
		{
			case TurboState.None:
				if ( eng.EngTorque > MIN_TORQUE_FOR_BLOWOFF ) _state = TurboState.Spooling;
				break;
			case TurboState.Spooling:
				if ( eng.EngTorque < MIN_TORQUE_FOR_BLOWOFF )
				{
					_state = TurboState.Blowoff;
					PlayBlowoff();
					_spoolCharge = 0f; // ResetSpool
					UpdateSpool( t );
				}
				break;
			case TurboState.Blowoff:
				if ( IsBlowOffDone ) _state = TurboState.None;
				break;
		}

		ProcessUpdate();
	}

	void ProcessUpdate()
	{
		if ( _blowoffActive )
		{
			int v = _blowoffVol * GetDMixOutput( _blowoffId == 1 ? 2 : 3 ) >> 15;
			_blowoff.Volume = SndMath.Vol( v * _blowoffRampDown.Value ) * Volume;
		}
		int vs = _volSpool * GetDMixOutput( 1 ) >> 15;
		_spl.Volume = SndMath.Vol( vs * SpoolPercent ) * Volume;
		_spl.Pitch = SpoolPitchRange.x + (SpoolPitchRange.y - SpoolPitchRange.x) * SpoolPercent;
	}

	void PlayBlowoff()
	{
		if ( _blowoffActive ) return;
		_blowoffId = 1;
		if ( SpoolPercent > 0.75f ) _blowoffId = _rnd.Next( 2 ) + 2;
		_blowoffVol = (int)((_blowoffId == 1 ? _d.Vol_Blowoff1 : _d.Vol_Blowoff2) * SpoolPercent);
		_blowoffActive = true;
		_blowoff.Play( At( _bank, _blowoffId ), 0f, 1f, loop: false );
		_blowoffRampDown.Initialize( 1f, 1f, 1, SndCurve.Linear );
	}

	bool IsBlowOffDone => !_blowoffActive || !_blowoff.IsPlaying || _blowoffRampDown.Value == 0f;

	void UpdateBlowOff( float t )
	{
		if ( !_blowoffActive ) return;
		_blowoffRampDown.Update( t );
		// el juego compara GetThrottle() (0..100) con MIN_TORQUE_FOR_BLOWOFF
		if ( EngineSound.PhysicsCtl.Throttle > MIN_TORQUE_FOR_BLOWOFF && _blowoffRampDown.Value == 1f && !EngineSound.ShiftingCtl.IsActive )
			_blowoffRampDown.Initialize( 1f, 0f, 150, SndCurve.Linear );
		if ( IsBlowOffDone )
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

		int rpm = (int)EngineSound.PhysicsCtl.PhysRPM - TURBO_PEAK_LIMIT_MIN_RPM;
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
			_volSpool = _volSpool * MixShape.CosTable[Math.Clamp( (int)_spoolDuck.Value, 0, 512 )] >> 15;
		}
	}
}
