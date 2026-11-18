using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Viento (CARSFX_WindNoise): volumen = velocidad / 40 m/s (m_nVelocityWeightedVolume) e intensidad 0..1040
/// (nCrossFadeWeight) que el juego le pasa al módulo AEMS FX_WIND junto con volumen izquierdo/derecho y "rumble".
/// Banco: audiosystem/mostwanted.AEMS_WNBanks (WIND_00_MB, 5 loops).
/// APROXIMACIÓN: el módulo FX_WIND (x86) no está portado. Se supone: loops 0/1 = izquierda/derecha suaves,
/// 2/3 = izquierda/derecha fuertes (mezcla de igual potencia según la intensidad), 4 = rumble (12 kHz, grave).
/// Los lados se suman en mono (el juego los ubica a los costados del auto).
/// Mezclador (objeto eCARSFX_WINDNZ = 9): volúmenes izquierdo/derecho/rumble = salidas 2/3/4 × m_nVelocityWeightedVolume,
/// pitch = salida 5. Las fuentes de viento se ubican en un círculo de radio (1 − v/40)·65 m alrededor del auto
/// (SFXCTL_3DLeftWindPos / RightWindPos): el mapa atenúa con esa distancia (4..120 m).
/// </summary>
[Title( "MW Wind Sound" )]
[Category( "NFSMW" )]
[Icon( "wind_power" )]
public sealed class MWWindSound : MWCarSfx
{
	// CARSFX_WindNoise.cpp
	const float gfCarWindRadius = 65f;
	const float gfWindNoiseStartVelocity = 2f;
	const float gfWindNoiseMaxVelocity = 40f;
	const int gnWindNoiseMinSepAngle = 1280;
	const float gfMinWindRadiusScale = 1.01f;
	/// <summary>
	/// EAXCar::m_fSphereRadius (+0xA0 en PC). APROXIMACIÓN: en PC nadie lo escribe (ni el constructor de EAXCar ni
	/// EAXTunerCar::ProcessSoundSphere, que está vacía): vale lo que tenga la memoria reservada; tools/mw_live.py lo lee.
	/// Solo limita el radio cuando la velocidad pasa de ~39 m/s.
	/// </summary>
	const float SphereRadius = 0f;

	protected override int SfxObj => MWMixer.eCARSFX_WINDNZ;

	List<PcmSample> _bank;
	PcmVoice[] _layers;
	PcmVoice _rumble;

	public int VelocityWeightedVolume { get; private set; }
	public int CrossFadeWeight { get; private set; }

	protected override void Init( MWEngineSound.SoundData data )
	{
		_bank = data.Wind.Count > 0 ? LoadBank( data.Wind[0] ) : new();
		_layers = new PcmVoice[4];
		for ( int i = 0; i < 4; i++ )
		{
			_layers[i] = NewVoice();
			_layers[i].Play( At( _bank, i ), 0f, 1f, loop: true );
		}
		_rumble = NewVoice();
		_rumble.Play( At( _bank, 4 ), 0f, 1f, loop: true );
	}

	/// <summary>CARSFX_WindNoise::UpdateParams.</summary>
	protected override void UpdateParams( float t )
	{
		float vel = Vehicle?.Context?.AbsoluteSpeed ?? 0f;
		if ( vel < gfWindNoiseStartVelocity ) vel = gfWindNoiseStartVelocity;
		else if ( vel > gfWindNoiseMaxVelocity ) vel = gfWindNoiseMaxVelocity - 0.05f;
		float ratio = vel / gfWindNoiseMaxVelocity;
		CrossFadeWeight = (int)(ratio * 1040f);
		int nAngleSep = (int)(ratio * 12288f) + gnWindNoiseMinSepAngle;
		VelocityWeightedVolume = (int)(ratio * 32767f);
		float radius = (1f - ratio) * gfCarWindRadius;
		if ( radius < SphereRadius ) radius = SphereRadius * gfMinWindRadiusScale;

		// posiciones izquierda/derecha: dirección del auto rotada ±nAngleSep (bAngle) en el plano, en metros
		var mixer = Mixer;
		if ( mixer is null || Vehicle is null ) return;
		var fwd = Vehicle.WorldRotation.Forward;
		var pos = Vehicle.WorldPosition * MWSpace.InchesToMeters;
		mixer.WindLeftPos = pos + Rotate( fwd, nAngleSep ) * radius;
		mixer.WindRightPos = pos + Rotate( fwd, ~nAngleSep & 0xFFFF ) * radius;
	}

	static Vector3 Rotate( Vector3 dir, int angle )
	{
		float a = (angle & 0xFFFF) * (MathF.PI * 2f / 65536f);
		float c = MathF.Cos( a ), s = MathF.Sin( a );
		return new Vector3( c * dir.x - s * dir.y, s * dir.x + c * dir.y, 0f );
	}

	public int VolLeft { get; private set; }
	public int VolRight { get; private set; }
	public int VolRumble { get; private set; }

	/// <summary>CARSFX_WindNoise::ProcessUpdate -> UpdateCSISParams.</summary>
	protected override void Tick( float t )
	{
		if ( _layers is null ) return;
		int left = GetDMixOutput( 2 ) * VelocityWeightedVolume >> 15;
		int right = GetDMixOutput( 3 ) * VelocityWeightedVolume >> 15;
		int rumble = GetDMixOutput( 4 ) * VelocityWeightedVolume >> 15;
		float pitch = GetDMixOutput( 5, NFSMixMap.DMX_PITCH ) / 4096f;
		VolLeft = left;
		VolRight = right;
		VolRumble = rumble;

		float x = Math.Clamp( CrossFadeWeight / 1040f, 0f, 1f );
		float soft = MathF.Cos( x * MathF.PI * 0.5f ), hard = MathF.Sin( x * MathF.PI * 0.5f );
		const float mono = 0.7071f;
		_layers[0].Volume = SndMath.Vol( left ) * soft * mono * Volume;
		_layers[1].Volume = SndMath.Vol( right ) * soft * mono * Volume;
		_layers[2].Volume = SndMath.Vol( left ) * hard * mono * Volume;
		_layers[3].Volume = SndMath.Vol( right ) * hard * mono * Volume;
		_rumble.Volume = SndMath.Vol( rumble ) * Volume;
		foreach ( var l in _layers ) l.Pitch = pitch;
		_rumble.Pitch = pitch;
	}
}
