using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Rodadura (CARSFX_RoadNoise): un loop por lado del auto (ruedas izquierdas / derechas) con volumen según la
/// velocidad (RoadNoiseVolGraph) y pitch según velocidad, deslizamiento y tracción (GenerateRoadNoise).
/// El loop sale de simsurface.Aud_Roadnoise_LOOP (exportado en SurfaceRoadNoiseLoop) y es la muestra con ese
/// índice en ROADNOISE_00_MB (los 7 loops del banco coinciden con FXROADNOISE_LOOP 0..6).
/// APROXIMACIÓN: SimSurface no tiene nombre todavía (tarea de superficies), así que se usa el loop de "asphalt";
/// sin transiciones de superficie, sin piso mojado, y los dos lados se suman en mono (el juego los panea).
/// Mezclador (objeto eCARSFX_ROADNZ = 8): volumen = generado × salida MapLoopToVolume(loop) (asfalto = 10);
/// entrada 0 = transición de superficie (0 cada paso; 0x7FFF al cambiar de loop, que aquí no ocurre).
/// </summary>
[Title( "MW Road Noise Sound" )]
[Category( "NFSMW" )]
[Icon( "edit_road" )]
public sealed class MWRoadNoiseSound : MWCarSfx
{
	/// <summary>Superficie (colección simsurface) cuyo loop se usa.</summary>
	[Property] public string Surface { get; set; } = "asphalt";

	// CARSFX_Roadnoise.cpp
	static readonly Graph RoadNoiseVolGraph = new( (0f, 0f), (60f, 28000f), (100f, 32500f), (150f, 24500f), (175f, 18000f) );
	static readonly SndSlope RoadNoiseSpeedToPitch = new( 1500f, 4500f, 0f, 100f );

	List<PcmSample> _bank;
	readonly PcmVoice[] _side = new PcmVoice[2];
	int _loopId = -1;

	public int LeftVolume { get; private set; }
	public int RightVolume { get; private set; }
	public int LeftPitch { get; private set; }
	public int RightPitch { get; private set; }

	protected override int SfxObj => MWMixer.eCARSFX_ROADNZ;

	/// <summary>CARSFX_RoadNoise::MapLoopToVolume (FXROADNOISE_LOOP -> eVOL_ROADNOISE).</summary>
	static int MapLoopToVolume( int loop ) => loop switch
	{
		0 => 5, // GRAVEL00 -> eVOL_ROADNOISE_GRAVEL
		1 => 6, // SIDEWALK
		2 => 7, // COBBLESTONE00
		3 => 8, // DEEPWATER
		4 => 9, // WETROAD
		7 => 11, // METAL
		8 => 12, // STITCH_LOOP
		_ => 10, // NONE, ASHPHALT00/01 -> eVOL_ROADNOISE_ASHPHALT
	};

	public int DMixVol { get; private set; }

	protected override void Init( MWEngineSound.SoundData data )
	{
		_bank = LoadBank( data.RoadNoise );
		_side[0] = NewVoice();
		_side[1] = NewVoice();
		_loopId = data.SurfaceRoadNoiseLoop.TryGetValue( Surface, out var id ) ? id : 5;
		if ( _loopId >= 0 )
			for ( int n = 0; n < 2; n++ ) _side[n].Play( At( _bank, _loopId ), 0f, 1f, loop: true );
	}

	protected override void Tick( float t )
	{
		GenerateRoadNoise();

		// ProcessUpdate
		SetDMIX_Input( 0, 0 );
		DMixVol = GetDMixOutput( MapLoopToVolume( _loopId ) );
		for ( int n = 0; n < 2; n++ )
		{
			// LeftSideTouchingGround = rueda 0 o 3 en el suelo (índices de sonido)
			bool ground = n == 0 ? WheelForSound( 0 ).onGround || WheelForSound( 3 ).onGround
				: WheelForSound( 1 ).onGround || WheelForSound( 2 ).onGround;
			int vol = n == 0 ? LeftVolume : RightVolume;
			int tempVol = vol * DMixVol >> 15;
			if ( !ground ) tempVol = 0;
			// mono: dos fuentes no correlacionadas sumadas, -3 dB cada una
			_side[n].Volume = SndMath.Vol( tempVol ) * 0.7071f * Volume;
			_side[n].Pitch = SndMath.Pitch( n == 0 ? LeftPitch : RightPitch );
		}
	}

	void GenerateRoadNoise()
	{
		float speed = EngineSound.SpeedMph;

		// SFXCTL_Wheel::UpdateTireParams: deslizamiento total por lado y tracción por rueda
		Vector2 slipL = default, slipR = default;
		var trac = new float[4];
		for ( int i = 0; i < 4; i++ )
		{
			var w = WheelForSound( i );
			trac[i] = MathF.Abs( w.traction );
			if ( !w.onGround ) continue;
			if ( i == 1 || i == 2 ) slipR += w.slip;
			else slipL += w.slip;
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
