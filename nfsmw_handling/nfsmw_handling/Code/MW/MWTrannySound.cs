using System;
using MWHandling;

/// <summary>
/// Silbido de la caja de cambios (CAR_TRANNY en CARSFX_GinsuEngine): solo para autos con engineaudio.Tranny
/// (tvr_cerb, el del M3 GTR, y for_mus_gt_a_tranny). El juego le pasa al módulo AEMS:
/// Magnitude = |velocidad| (m/s) · 15 (0..10000), VOL = salida 3 del mezclador del motor, y Single_Shot = 1
/// mientras SFXCTL_Shifting está activo.
/// APROXIMACIÓN: el módulo CAR_TRANNY (x86) no está portado. CAR_TRANNY.abk tiene 2 loops (uno por auto,
/// elegido por car_class dentro del módulo): <see cref="SampleIndex"/> elige cuál. El pitch es proporcional a
/// Magnitude (1 en <see cref="MagnitudeAtPitch1"/>), el volumen sube con el pitch hasta 1, y durante el cambio
/// (Single_Shot) el loop se apaga con <see cref="ShiftFadeMs"/>.
/// Mezclador: salidas del objeto del motor GINSU (CARSFX_DualGinsuEng = 2): VOL = 3, PITCH_OFFSET = 4 (multiplica el pitch).
/// </summary>
[Title( "MW Transmission Whine" )]
[Category( "NFSMW" )]
[Icon( "settings_input_component" )]
public sealed class MWTrannySound : MWCarSfx
{
	[Property] public int SampleIndex { get; set; } = 0;
	[Property] public float MagnitudeAtPitch1 { get; set; } = 600f;
	[Property] public float ShiftFadeMs { get; set; } = 60f;

	const float TRANNY_SCALER = 15f;

	PcmVoice _voice;
	bool _enabled;
	float _shiftGain = 1f;

	public int Magnitude { get; private set; }
	public bool IsEnabledForCar => _enabled;

	protected override int SfxObj => EngineSound?.GinsuSfxObj ?? MWMixer.eCARSFX_DUAL_GINSU;

	public int DMixVol { get; private set; }

	protected override void Init( MWEngineSound.SoundData data )
	{
		_enabled = data.P( "Tranny" ) != 0f && data.Tranny is { Count: > 0 };
		if ( !_enabled ) return;
		_voice = NewVoice();
		_voice.Play( PcmSample.Load( data.Tranny, Math.Clamp( SampleIndex, 0, data.Tranny.Count - 1 ) ), 0f, 1f, loop: true );
	}

	protected override void Tick( float t )
	{
		if ( !_enabled ) return;
		float speed = Vehicle?.Context?.AbsoluteSpeed ?? 0f;
		Magnitude = Math.Clamp( (int)(speed * TRANNY_SCALER), 0, 10000 );

		bool singleShot = EngineSound.ShiftingCtl.IsActive;
		float step = ShiftFadeMs > 0f ? t * 1000f / ShiftFadeMs : 1f;
		_shiftGain = Math.Clamp( _shiftGain + (singleShot ? -step : step), 0f, 1f );

		float pitch = Magnitude / Math.Max( MagnitudeAtPitch1, 1f );
		DMixVol = GetDMixOutput( 3 );
		float pitchOffset = GetDMixOutput( 4, NFSMixMap.DMX_PITCH ) / 4096f;
		_voice.Pitch = Math.Clamp( pitch * pitchOffset, 0.05f, 2f ); // SetPitch de AEMS: 0..0x1FFF (= 0..2)
		_voice.Volume = SndMath.Vol( DMixVol ) * Math.Min( pitch, 1f ) * _shiftGain * Volume;
	}
}
