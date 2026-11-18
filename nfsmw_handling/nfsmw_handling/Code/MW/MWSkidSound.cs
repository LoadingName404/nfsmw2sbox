using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Chirrido de neumáticos (CARSFX_Skids + SFXCTL_Wheel), banco SKID_BIG_MB (audiosystem.AEMS_SkidBanks[0]; el
/// juego carga el índice clamp(UGL, 0, 1) y SKID_SML_MB tiene las mismas 5 muestras).
/// Portado exacto: lo que el juego le pasa al módulo AEMS FX_SKID por eje (Front/Back: FB = slip longitudinal·200,
/// LR = -velocidad lateral·81, ambos limitados a ±1023; Load = g_WheelLoadSlope 4000..10000 N → 0..1023), SPEED,
/// UNDERSTEER/OVERSTEER (Chassis::Calculate*Factor), y las entradas del mezclador de UpdateMixerOutputs
/// (fwd = max|FB|·32, side = smooth(max|LR|·32, 500), load = smooth(max, 3000)).
/// Mezclador: entradas 0..3 (UpdateMixerOutputs) y salidas VOL_Fwd (5), VOL_Back (6), VOL_Side (7), PITCH_OFFSET (8)
/// del objeto eCARSFX_SKIDS (7), como CARSFX_Skids::ProcessUpdate.
/// APROXIMACIÓN: el módulo FX_SKID (x86) no está portado: recibe las intensidades (FB/LR/carga) y los volúmenes del
/// mezclador y elige/mezcla las muestras por dentro. Aquí cada intensidad suena con un loop del banco
/// (<see cref="ForwardSample"/>, <see cref="SideSample"/>) con ganancia = intensidad × VOL del mezclador (lateral: VOL_Side;
/// longitudinal: el mayor de VOL_Fwd/VOL_Back), pitch según la velocidad (<see cref="SpeedPitchRange"/>) × PITCH_OFFSET.
/// </summary>
[Title( "MW Skid Sound" )]
[Category( "NFSMW" )]
[Icon( "surround_sound" )]
public sealed class MWSkidSound : MWCarSfx
{
	[Property] public int SideSample { get; set; } = 3;
	[Property] public int ForwardSample { get; set; } = 0;
	/// <summary>APROXIMACIÓN: pitch a 0 y a 100 mph.</summary>
	[Property] public Vector2 SpeedPitchRange { get; set; } = new( 0.9f, 1.1f );

	// SFXCTL_Wheel.cpp
	static readonly float[] gWheelSlipSensitivity = { 200f, 81f };
	static readonly SndSlope g_WheelLoadSlope = new( 0f, 1023f, 4000f, 10000f );
	const float MinForwardSpeedForSteer = 1f; // APROXIMACIÓN: MinForwardSpeedFor(Under|Over)steer no está en el decomp

	List<PcmSample> _bank;
	PcmVoice _side, _fwd;
	int _dmixSide, _dmixLoad;

	// FX_SKID (para depurar)
	public int FrontFB { get; private set; }
	public int FrontLR { get; private set; }
	public int FrontLoad { get; private set; }
	public int BackFB { get; private set; }
	public int BackLR { get; private set; }
	public int BackLoad { get; private set; }
	public int Understeer { get; private set; }
	public int Oversteer { get; private set; }
	/// <summary>Entradas 0 (=2), 1 y 3 del mezclador de skids (0..0x7FFF).</summary>
	public int DMixFwd { get; private set; }
	public int DMixSide => _dmixSide;
	public int DMixLoad => _dmixLoad;

	protected override int SfxObj => MWMixer.eCARSFX_SKIDS;

	/// <summary>Salidas del mezclador (VOL_Fwd, VOL_Back, VOL_Side, PITCH_OFFSET) para depurar.</summary>
	public int VolFwd { get; private set; }
	public int VolBack { get; private set; }
	public int VolSide { get; private set; }
	public int PitchOffset { get; private set; }

	protected override void Init( MWEngineSound.SoundData data )
	{
		_bank = new List<PcmSample>();
		var skids = FileSystem.Mounted.ReadJson<SkidFiles>( EngineSound.SoundFile );
		if ( skids?.Skids is not null )
			foreach ( var f in skids.Skids ) _bank.Add( PcmSample.LoadWav( f ) is { } s ? Looped( s ) : null );
		_side = NewVoice();
		_fwd = NewVoice();
		_side.Play( At( _bank, SideSample ), 0f, 1f, loop: true );
		_fwd.Play( At( _bank, ForwardSample ), 0f, 1f, loop: true );
	}

	sealed class SkidFiles { public List<string> Skids { get; set; } }

	/// <summary>Las 5 muestras de SKID_BIG_MB son loops completos (etiqueta 0x86 = 0, 0x87 = última).</summary>
	static PcmSample Looped( PcmSample s )
	{
		s.LoopStart = 0;
		s.LoopEnd = s.Pcm.Length - 1;
		return s;
	}

	/// <summary>CARSFX_Skids::UpdateParams (vía SFXCTL_Wheel) + UpdateMixerOutputs.</summary>
	protected override void UpdateParams( float t )
	{
		var susp = Vehicle?.Suspension;
		if ( susp is null ) return;

		// SFXCTL_Wheel::UpdateTireParams (índices de sonido: 0 FL, 1 FR, 2 RR, 3 RL)
		var norm = new Vector2[4];
		var load = new float[4];
		bool anyGround = false;
		for ( int i = 0; i < 4; i++ )
		{
			var w = WheelForSound( i );
			anyGround |= w.onGround;
			norm[i] = new Vector2( Math.Clamp( w.slip.x * gWheelSlipSensitivity[0], -1023f, 1023f ),
				Math.Clamp( w.slip.y * gWheelSlipSensitivity[1], -1023f, 1023f ) );
			load[i] = g_WheelLoadSlope.GetValue( susp.Tires[SoundToPhysWheel[i]].Load );
		}

		// CARSFX_Skids::ProcessUpdate
		if ( anyGround )
		{
			FrontFB = (int)((norm[1].x + norm[0].x) * 0.5f);
			FrontLR = (int)((norm[1].y + norm[0].y) * 0.5f);
			FrontLoad = (int)((load[1] + load[0]) * 0.5f);
			BackFB = (int)((norm[3].x + norm[2].x) * 0.5f);
			BackLR = (int)((norm[3].y + norm[2].y) * 0.5f);
			BackLoad = (int)((load[3] + load[2]) * 0.5f);
		}
		else FrontFB = FrontLR = FrontLoad = BackFB = BackLR = BackLoad = 0;

		Understeer = (int)CalculateUndersteerFactor( susp );
		Oversteer = (int)CalculateOversteerFactor( susp );

		// CARSFX_Skids::UpdateMixerOutputs
		int fwdval = Math.Clamp( Math.Max( Math.Abs( FrontFB ), Math.Abs( BackFB ) ) << 5, 0, 0x7FFF );
		DMixFwd = fwdval;
		int sideval = Math.Clamp( Math.Max( Math.Abs( FrontLR ), Math.Abs( BackLR ) ) << 5, 0, 0x7FFF );
		_dmixSide = (int)SndMath.Smooth( _dmixSide, sideval, 500 );
		_dmixLoad = (int)SndMath.Smooth( _dmixLoad, Math.Max( fwdval, sideval ), 3000 );
		SetDMIX_Input( 0, fwdval );
		SetDMIX_Input( 2, fwdval );
		SetDMIX_Input( 1, _dmixSide );
		SetDMIX_Input( 3, _dmixLoad );
	}

	/// <summary>CARSFX_Skids::ProcessUpdate.</summary>
	protected override void Tick( float t )
	{
		if ( _side is null ) return;
		VolFwd = GetDMixOutput( 5 );
		VolSide = GetDMixOutput( 7 );
		VolBack = GetDMixOutput( 6 );
		PitchOffset = GetDMixOutput( 8, NFSMixMap.DMX_PITCH );

		float speed = EngineSound.SpeedMph;
		float k = Math.Clamp( speed / 100f, 0f, 1f );
		float pitch = (SpeedPitchRange.x + (SpeedPitchRange.y - SpeedPitchRange.x) * k) * PitchOffset / 4096f;
		_side.Volume = SndMath.Vol( _dmixSide ) * SndMath.Vol( VolSide ) * Volume;
		_fwd.Volume = SndMath.Vol( DMixFwd ) * SndMath.Vol( Math.Max( VolFwd, VolBack ) ) * Volume;
		_side.Pitch = pitch;
		_fwd.Pitch = pitch;
	}

	/// <summary>Chassis::CalculateUndersteerFactor.</summary>
	float CalculateUndersteerFactor( SuspensionRacer s )
	{
		float slipAvg = (s.Tires[0].LateralSpeed + s.Tires[1].LateralSpeed) / 2f;
		float steer = (s.GetWheelSteerDegrees( 0 ) + s.GetWheelSteerDegrees( 1 )) / 2f;
		float speed = Vehicle.Context.AbsoluteSpeed;
		float m = 0f;
		if ( Vehicle.Context.Speed > 0f && speed > MinForwardSpeedForSteer && steer * slipAvg < 0f ) m = MathF.Abs( slipAvg ) / speed;
		return MathF.Min( m, 1f );
	}

	/// <summary>Chassis::CalculateOversteerFactor (ruedas traseras de la física: 2 y 3).</summary>
	float CalculateOversteerFactor( SuspensionRacer s )
	{
		float speed = Vehicle.Context.AbsoluteSpeed;
		float m = 0f;
		if ( Vehicle.Context.Speed > 0f && speed > MinForwardSpeedForSteer )
			m = MathF.Abs( (s.Tires[3].LateralSpeed + s.Tires[2].LateralSpeed) * 0.5f ) / speed;
		return MathF.Min( m, 1f );
	}
}
