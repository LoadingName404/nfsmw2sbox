using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Sonidos de la transmisión (CARSFX_Shift): golpe del cambio (banco SOUND/SHIFTING/GEAR_*.abk que indica el
/// shiftpattern del auto), "sweeteners" al soltar/enganchar a altas RPM (SWTN_CAR_xx), whine de reversa
/// (CAR_WHINE_xx) y pisotón de freno. Los pedidos los genera SfxShifting (en MWEngineSound).
/// APROXIMACIÓN: lo que hace cada módulo AEMS (FX_SHIFTING_01, CAR_SWTN, CAR_WHINE) es código x86 dentro del .abk;
/// aquí cada "id" reproduce la muestra con ese índice a pitch 0x1000 (= 1).
/// Mezclador (objeto eCARSFX_SHIFTS = 3): entrada 7 = soltando el embrague al subir (UpdateMixerOutputs); salidas
/// 1/2 = golpe de cambio arriba/abajo, 3 = sweetener al enganchar, 4 = al soltar, 8 = whine, 10 = pisotón de freno.
/// </summary>
[Title( "MW Shift Sound" )]
[Category( "NFSMW" )]
[Icon( "settings" )]
public sealed class MWShiftSound : MWCarSfx
{
	/// <summary>APROXIMACIÓN: pitch del whine de reversa en 1000 y 10000 RPM de sonido (lo decide el módulo CAR_WHINE).</summary>
	[Property] public Vector2 WhinePitchRange { get; set; } = new( 0.6f, 1.6f );

	// CARSFX_Shifting.cpp
	static readonly SndSlope ShiftingAttackVolSlope = new( 26000f, 32767f, 4000f, 7000f );
	const float VOL_SHIFT_MAX_RPM_FOR_SCALE = 8000f;
	const float VOL_SHIFT_MIN_RPM_FOR_SCALE = 1500f;
	const float VOL_SHIFT_MIN_SCALE = 0.1f;

	List<PcmSample> _gear, _swtn;
	PcmSample _whineSample;
	PcmVoice _shiftGear, _brakePedal, _disengage, _engage, _whine;
	int _volShiftSweets = 25000;
	float _maxRpm;
	bool _brakeActive; // m_BrakePedal != nullptr

	/// <summary>Último cambio pedido (para depurar): "up"/"down" y volumen 0..32767.</summary>
	public string LastShift { get; private set; } = "";

	protected override int SfxObj => MWMixer.eCARSFX_SHIFTS;

	/// <summary>CARSFX_Shift::UpdateMixerOutputs.</summary>
	protected override void UpdateParams( float t )
	{
		var sh = EngineSound?.ShiftingCtl;
		if ( sh is null ) return;
		SetDMIX_Input( 7, sh.State == ShiftStage.UpDisengage ? 0x7FFF : 0 );
	}

	protected override void Init( MWEngineSound.SoundData data )
	{
		_gear = LoadBank( data.Shift?.Bank );
		_swtn = LoadBank( data.Sweeteners );
		_whineSample = PcmSample.Load( data.Whine, 0 );
		_volShiftSweets = (int)data.P( "Vol_ShiftSweets", 25000f );

		_shiftGear = NewVoice();
		_brakePedal = NewVoice();
		_disengage = NewVoice();
		_engage = NewVoice();
		_whine = NewVoice();
	}

	/// <summary>CARSFX_Shift::UpdateParams.</summary>
	protected override void Tick( float t )
	{
		var sh = EngineSound.ShiftingCtl;
		var phys = EngineSound.PhysicsCtl;
		_maxRpm = Vehicle?.Spec?.Engine.MaxRpm ?? 0f;

		if ( sh.NeedShiftGearSnd ) PlayShiftSnd( sh, phys );
		if ( sh.NeedDisengageSnd ) PlayDisengageSnd( phys );
		if ( sh.NeedEngageSnd ) PlayEngageSnd( sh, phys );

		if ( sh.ShouldBeWhining ) PlayGearWhine( phys );
		else _whine.Stop();

		if ( sh.BrakePedalMashed ) PlayBrakesMashed();
		else if ( _brakeActive ) { _brakePedal.Stop(); _brakeActive = false; }
	}

	void PlayShiftSnd( SfxShifting sh, SfxPhysics phys )
	{
		bool up = sh.IsUpshifting;
		var p = EngineSound.Data.Shift;
		int vol = up ? p.Up_Vol_Shift : p.Down_Vol_Shift;

		float scale = ((int)phys.PhysRPM - VOL_SHIFT_MIN_RPM_FOR_SCALE) / (VOL_SHIFT_MAX_RPM_FOR_SCALE - VOL_SHIFT_MIN_RPM_FOR_SCALE);
		scale = Math.Clamp( scale, 0f, 1f ) * 0.9f + VOL_SHIFT_MIN_SCALE;
		vol = vol * MixShape.CosTable[(int)(512f - scale * 512f)] >> 15;
		vol = vol * GetDMixOutput( up ? 1 : 2 ) >> 15;

		// el juego decide la muestra con IsUpshifting() en el momento de sonar (no con ShiftType)
		int id = up ? SfxShifting.AEMS_SHIFTING_UP : SfxShifting.AEMS_SHIFTING_DOWN;
		_shiftGear.Stop();
		_shiftGear.Play( At( _gear, id ), SndMath.Vol( vol ) * Volume, 1f, loop: false );
		LastShift = $"{(up ? "up" : "down")} vol {vol}";
	}

	void PlayDisengageSnd( SfxPhysics phys )
	{
		float rpm = phys.PhysRPM;
		if ( rpm < 7000f ) return;
		int vol = _volShiftSweets * (int)ShiftingAttackVolSlope.GetValue( rpm ) >> 15;
		vol = vol * GetDMixOutput( 4 ) >> 15;
		_disengage.Play( At( _swtn, 0 ), SndMath.Vol( vol ) * Volume, 1f, loop: false );
	}

	void PlayEngageSnd( SfxShifting sh, SfxPhysics phys )
	{
		float rpm = sh.RPM_AtShift;
		if ( rpm < 7000f ) return;
		int vol = _volShiftSweets * (int)ShiftingAttackVolSlope.GetValue( rpm ) >> 15;
		vol = vol * GetDMixOutput( 3 ) >> 15;
		_engage.Play( At( _swtn, 1 ), SndMath.Vol( vol ) * Volume, 1f, loop: false );
	}

	void PlayGearWhine( SfxPhysics phys )
	{
		if ( !_whine.IsPlaying ) _whine.Play( _whineSample, 0f, 1f, loop: true );
		float vol = GetDMixOutput( 8 );
		vol = _maxRpm > 0f ? vol * phys.PhysRPM / _maxRpm : 0f;
		_whine.Volume = SndMath.Vol( vol ) * Volume;
		float k = Math.Clamp( (phys.PhysRPM - 1000f) / 9000f, 0f, 1f );
		_whine.Pitch = WhinePitchRange.x + (WhinePitchRange.y - WhinePitchRange.x) * k;
	}

	void PlayBrakesMashed()
	{
		if ( _brakeActive ) return;
		_brakeActive = true;
		_brakePedal.Play( At( _gear, SfxShifting.AEMS_BREAKING ), SndMath.Vol( GetDMixOutput( 10 ) ) * Volume, 1f, loop: false );
	}
}
