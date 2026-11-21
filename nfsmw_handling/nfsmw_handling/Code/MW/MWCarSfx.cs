using System;
using System.Collections.Generic;
using MWHandling;

/// <summary>
/// Base de los sonidos del auto (CARSFX_*): se cuelga de MWEngineSound (que corre los controladores SFXCTL),
/// recibe su paso de sonido (UpdateParams) y mantiene sus voces (PcmVoice) alimentadas cada cuadro.
/// </summary>
public abstract class MWCarSfx : Component
{
	[Property] public MWEngineSound EngineSound { get; set; }
	[Property, Range( 0, 2 )] public float Volume { get; set; } = 1f;
	[Property] public bool Spatial { get; set; } = false;

	/// <summary>Número de objeto SFX del auto del jugador en el mezclador (eSFXOBJ_PLAYER_TYPES); -1 = no usa el mezclador.</summary>
	protected abstract int SfxObj { get; }

	public MWMixer Mixer => EngineSound?.Mixer;

	/// <summary>
	/// SndBase::GetDMixOutput: salida del mezclador dinámico (MWMixer, mapa SOUND/MIXMAPS). Sin mezclador (UseMixer apagado
	/// o mapa no cargado) devuelve el valor neutro de antes: VOL 0x7FFF, PITCH 0x1000, FREQ 25000, AZIM 0.
	/// </summary>
	protected int GetDMixOutput( int idx, int type = NFSMixMap.DMX_VOL )
	{
		if ( Mixer is { IsReady: true } m && SfxObj >= 0 ) return m.GetDMixOutput( SfxObj, idx, type );
		return type switch { NFSMixMap.DMX_PITCH => 0x1000, NFSMixMap.DMX_FREQ => 25000, NFSMixMap.DMX_AZIM => 0, _ => 0x7FFF };
	}

	/// <summary>SndBase::SetDMIX_Input.</summary>
	protected void SetDMIX_Input( int idx, int value )
	{
		if ( Mixer is { IsReady: true } m && SfxObj >= 0 ) m.SetDMIX_Input( SfxObj, idx, value );
	}

	/// <summary>SndBase::GetDMIX_InputValue.</summary>
	protected int GetDMIX_InputValue( int idx ) => Mixer is { IsReady: true } m && SfxObj >= 0 ? m.GetDMIX_InputValue( SfxObj, idx ) : 0;

	readonly List<PcmVoice> _voices = new();
	bool _init;

	public MWVehicle Vehicle => EngineSound?.Vehicle;

	protected override void OnStart()
	{
		EngineSound ??= Components.Get<MWEngineSound>();
	}

	protected PcmVoice NewVoice()
	{
		var v = new PcmVoice { Spatial = Spatial };
		_voices.Add( v );
		return v;
	}

	/// <summary>Carga muestras y crea voces (MWEngineSound.Data ya está disponible).</summary>
	protected abstract void Init( MWEngineSound.SoundData data );

	/// <summary>
	/// Fase 1 del paso fijo de sonido, antes del mezclador: CARSFX_*::UpdateParams + UpdateMixerOutputs (SetDMIX_Input).
	/// </summary>
	protected virtual void UpdateParams( float t ) { }

	/// <summary>Fase 2, después del mezclador: CARSFX_*::ProcessUpdate (GetDMixOutput). Algunos sonidos también hacen aquí su UpdateParams.</summary>
	protected abstract void Tick( float t );

	protected override void OnUpdate()
	{
		if ( !_init )
		{
			if ( EngineSound?.Data is null || EngineSound.ShiftingCtl is null ) return;
			_init = true;
			Init( EngineSound.Data );
			EngineSound.SoundUpdate += UpdateParams;
			EngineSound.SoundTick += Tick;
		}

		var pos = WorldPosition;
		foreach ( var v in _voices ) { v.Spatial = Spatial; v.Update( pos ); }
	}

	protected override void OnDestroy()
	{
		if ( _init && EngineSound is not null )
		{
			EngineSound.SoundUpdate -= UpdateParams;
			EngineSound.SoundTick -= Tick;
		}
		foreach ( var v in _voices ) v.Dispose();
		_voices.Clear();
	}

	/// <summary>Rueda de la física (FL, FR, RL, RR) para cada índice de sonido (Sound::EAX4WD_FL, FR, RR, RL).</summary>
	protected static readonly int[] SoundToPhysWheel = { 0, 1, 3, 2 };

	/// <summary>
	/// SoundCar::OnService -> mWheelSlip del índice de sonido: (slip longitudinal menos 0,2·MaxSlip de tolerancia,
	/// -velocidad lateral). Y la tracción usada (GetWheelTraction).
	/// </summary>
	protected (Vector2 slip, float traction, bool onGround) WheelForSound( int soundIdx )
	{
		var t = Vehicle?.Suspension?.Tires[SoundToPhysWheel[soundIdx]];
		if ( t is null ) return (default, 0f, false);
		const float Tweak_AudioSlipToleranceScale = 0.2f;
		float slip = t.Slip;
		float tol = t.MaxSlip * Tweak_AudioSlipToleranceScale;
		slip = slip > tol ? slip - tol : slip < -tol ? slip + tol : 0f;
		return (new Vector2( slip, -t.LateralSpeed ), t.Traction, t.IsOnGround);
	}

	protected static PcmSample At( List<PcmSample> l, int i ) => l is not null && i >= 0 && i < l.Count ? l[i] : null;

	protected static List<PcmSample> LoadBank( List<SampleInfo> bank )
	{
		var l = new List<PcmSample>();
		if ( bank is null ) return l;
		foreach ( var s in bank ) l.Add( PcmSample.Load( s ) );
		return l;
	}
}
