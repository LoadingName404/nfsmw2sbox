using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Nitro (CARSFX_Nitrous): suena mientras EngineRacer tiene el NOS activo (GetNitroFlag) y se corta con NIT_STOP.
/// Bancos de audiosystem/mostwanted.AEMS_NOSBanks (Nitrous_00_MB, Nitrous_01_MB).
/// APROXIMACIÓN: el módulo AEMS FX_NITROUS (x86) no está portado. Por la forma de las muestras de Nitrous_00:
/// 1 = arranque (sube), 0 = loop, 2 = cola (cae). Al activar suenan arranque + loop; al soltar se corta el loop
/// y suena la cola. El "purge" (FX_PURGE, al vaciarse el tanque) usa <see cref="PurgeSample"/> de Nitrous_01.
/// Mezclador (objeto eCARSFX_NITRO = 5): Play pone la entrada 1 en 0x7FFF y Stop en 0; PlayPurge la entrada 2 en 0x7FFF
/// (el juego nunca la vuelve a 0). ProcessUpdate: volumen = salida 1, purge = salida 2, pitch = salida 3.
/// </summary>
[Title( "MW Nitrous Sound" )]
[Category( "NFSMW" )]
[Icon( "local_fire_department" )]
public sealed class MWNitrousSound : MWCarSfx
{
	[Property] public int StartSample { get; set; } = 1;
	[Property] public int LoopSample { get; set; } = 0;
	[Property] public int StopSample { get; set; } = 2;
	[Property] public int PurgeSample { get; set; } = 1;

	List<PcmSample> _nos, _purge;
	PcmVoice _start, _loop, _stop, _purgeVoice;
	bool _on;
	bool _prevEmpty;
	readonly InterpLine _pitchBoost = new();

	/// <summary>m_NitrousPitchBoost (0..1): en el juego alimenta el pitch del mezclador; aquí solo se expone.</summary>
	public float PitchBoost => _pitchBoost.Value;
	public bool IsOn => _on;

	protected override int SfxObj => MWMixer.eCARSFX_NITRO;

	public int DMixVol { get; private set; }
	public int DMixPitch { get; private set; } = 0x1000;

	protected override void Init( MWEngineSound.SoundData data )
	{
		_nos = data.Nitrous.Count > 0 ? LoadBank( data.Nitrous[0] ) : new();
		_purge = data.Nitrous.Count > 1 ? LoadBank( data.Nitrous[1] ) : new();
		_start = NewVoice();
		_loop = NewVoice();
		_stop = NewVoice();
		_purgeVoice = NewVoice();
		_pitchBoost.Initialize( 0f, 0f, 1, SndCurve.Linear );
	}

	/// <summary>CARSFX_Nitrous::UpdateParams.</summary>
	protected override void UpdateParams( float t )
	{
		var engine = Vehicle?.Engine;
		if ( engine is null || _start is null ) return;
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
			// PlayPurge
			_purgeVoice.Play( At( _purge, PurgeSample ), SndMath.Vol( GetDMixOutput( 2 ) ) * Volume, 1f, loop: false );
			SetDMIX_Input( 2, 0x7FFF );
		}
		_prevEmpty = empty;
	}

	/// <summary>CARSFX_Nitrous::ProcessUpdate: SetNIT_volume(GetDMixOutput(1)), SetPitch(GetDMixOutput(3)), purge = salida 2.</summary>
	protected override void Tick( float t )
	{
		if ( _start is null ) return;
		DMixVol = GetDMixOutput( 1 );
		DMixPitch = GetDMixOutput( 3, NFSMixMap.DMX_PITCH );
		float vol = SndMath.Vol( DMixVol ) * Volume;
		float pitch = DMixPitch / 4096f;
		if ( _loop.IsPlaying ) { _loop.Volume = vol; _loop.Pitch = pitch; }
		if ( _start.IsPlaying ) { _start.Volume = vol; _start.Pitch = pitch; }
		if ( _stop.IsPlaying ) { _stop.Volume = vol; _stop.Pitch = pitch; } // el módulo sigue recibiendo SetNIT_volume
		if ( _purgeVoice.IsPlaying ) _purgeVoice.Volume = SndMath.Vol( GetDMixOutput( 2 ) ) * Volume;
	}

	void Play()
	{
		// el juego crea FX_NITROUS con GetDMixOutput(1) del paso anterior y luego pone la entrada 1 en 0x7FFF
		float vol = SndMath.Vol( GetDMixOutput( 1 ) ) * Volume;
		_stop.Stop();
		_start.Play( At( _nos, StartSample ), vol, 1f, loop: false );
		_loop.Play( At( _nos, LoopSample ), vol, 1f, loop: true );
		SetDMIX_Input( 1, 0x7FFF );
	}

	void Stop()
	{
		SetDMIX_Input( 1, 0 );
		_loop.Stop();
		_start.Stop();
		// APROXIMACIÓN: la cola es parte del módulo FX_NITROUS (NIT_STOP), que sigue con el volumen de la salida 1
		_stop.Play( At( _nos, StopSample ), SndMath.Vol( GetDMixOutput( 1 ) ) * Volume, 1f, loop: false );
	}
}
