using System;
using System.Collections.Generic;

namespace MWHandling;

// Controladores de sonido del auto del jugador (EAXSound/sfxctl): SFXCTL_Physics, SFXCTL_Shifting y SFXCTL_Engine.
// Corren una vez por cuadro de sonido, en el orden del juego: Physics -> Shifting -> Engine (-> HybridMotor en MWEngineSound).
// Las RPM de sonido van en la escala AEMS 1000..10000.

/// <summary>shiftpattern (attributes.bin), exportado por tools/make_sound.py.</summary>
public sealed class ShiftPatternData
{
	public sealed class Stage
	{
		public int RPM { get; set; }
		public int Time { get; set; }
		/// <summary>Matriz 4x4 (16 floats): filas = puntos de control del Bézier (x = tiempo 0..1, y = RPM -1..1).</summary>
		public float[] Curve { get; set; }
	}

	public string Collection { get; set; }
	public string BankName { get; set; }
	public float Down_Shift_Sound_Delay { get; set; }
	public float Up_Engaging_Attack_Vol { get; set; }
	public int LFO_RPM_Amp { get; set; }
	public int LFO_Vol_Amp { get; set; }
	public int Down_Engaging_Rise_T { get; set; }
	public int Up_Engaging_Attack_T { get; set; }
	public int LFO_RPM_Decay_Time { get; set; }
	public float Down_Reattach_Scale { get; set; }
	public int Down_Engaging_Fall_T { get; set; }
	public float Up_Shift_Sound_Delay { get; set; }
	public int Up_Vol_Shift { get; set; }
	public int Down_Disengage_Fall_T { get; set; }
	public int LFO_Vol_Freq { get; set; }
	public int Down_Disengage_Fall_RPM { get; set; }
	public int Down_Vol_Shift { get; set; }
	public int Down_Engaging_Rise_RPM { get; set; }
	public int Down_Engaging_Fall_RPM { get; set; }
	public int LFO_RPM_Freq { get; set; }
	public int LFO_Vol_Decay_Time { get; set; }
	public List<Stage> UpDisengageFall { get; set; } = new();
	public Stage UpEngage { get; set; }
	public List<SampleInfo> Bank { get; set; } = new();
}

/// <summary>SFXCTL_Physics::UpdateParams (auto del jugador).</summary>
public sealed class SfxPhysics
{
	public int CurGear = Gear.Neutral, LastGear = Gear.Neutral;
	/// <summary>Acelerador 0..100.</summary>
	public float Throttle;
	public float PhysTRQ;
	/// <summary>RPM en escala de sonido 1000..10000.</summary>
	public float PhysRPM = 1000f;
	public bool IsAccelerating;

	public void Update( EngineRacer engine, CarSpec spec, float[] rpmMap )
	{
		LastGear = CurGear;
		CurGear = engine.CurrentGear;

		Throttle = Math.Clamp( engine.Controls.Gas, 0f, 1f ) * 100f;
		if ( Throttle > 30f ) IsAccelerating = true;
		else if ( IsAccelerating ) IsAccelerating = false;

		PhysTRQ = SndMath.Smooth( PhysTRQ, Throttle, 100f );

		// SoundCar::OnService: % de RPM entre ralentí y corte; SFXCTL_Physics lo remapea con PhysicsRPM_Map
		float range = spec.Engine.RedLine - spec.Engine.Idle;
		float pct = range > 0f ? Math.Clamp( (engine.RPM - spec.Engine.Idle) / range, 0f, 1f ) : 0f;
		if ( rpmMap is { Length: 16 } ) pct = SndMath.ValueFromSpline( pct, rpmMap );
		PhysRPM = pct * 9000f + 1000f;
	}
}

public enum ShiftStage { None, UpDisengage, UpEngaging, UpLfo, DownDisengage, DownEngagingRise, DownEngagingFall, DownEngagingReattach }

/// <summary>SFXCTL_Shifting: curvas de RPM/torque/volumen del sonido durante el cambio y pedidos de sonidos.</summary>
public sealed class SfxShifting
{
	public const int AEMS_SHIFTING_DOWN = 0, AEMS_SHIFTING_UP = 1, AEMS_BREAKING = 2;

	const float DOWN_SHIFTING_REV_PERCENT = 100f;
	const int DOWN_SHIFTING_REV_RAMP_TIME = 215;
	static readonly float[] UP_SHIFTING_TRQ_ATTACH_INITIAL_PERCENT = { 1f, 1f, 1f, 1f };
	static readonly int[] UP_SHIFTING_TRQ_ATTACK_TIME = { 0, 0, 0, 0 };
	const float MIN_RPM_FOR_SHIFT_FX = 3000f;
	const int SPORT_SHIFT = -2;
	const float SECOND_GEAR_LFO_SCALE = 0.85f, THIRD_GEAR_LFO_SCALE = 0.7f, FOURTH_GEAR_LFO_SCALE = 0.55f, FIFTH_GEAR_LFO_SCALE = 0.3f;
	const int SIXTH_GEAR = Gear.First + 5;
	const int SECOND_GEAR = Gear.First + 1;

	readonly ShiftPatternData _p;
	readonly SfxPhysics _phys;
	SfxEngine _eng;

	/// <summary>Nivel de mejora de transmisión de audio (EAXCar::m_TransmissionUGL, AEMS_LEVEL0 en el auto de serie).</summary>
	public int UGL = 0;

	public bool NeedShiftGearSnd, NeedDisengageSnd, NeedEngageSnd, NeedAccelSnd, NeedDeccelSnd;
	public bool ShouldBeWhining, BrakePedalMashed;

	public ShiftStage State { get; private set; }
	public ShiftStage StageChanged { get; private set; }
	public int ShiftType { get; private set; } = AEMS_SHIFTING_UP;
	public float RPM_AtShift { get; private set; }

	public int VOL_LFO_AMP, VOL_LFO_FRQ, TRQ_LFO_AMP, TRQ_LFO_FRQ, RPM_LFO_AMP, RPM_LFO_FRQ;

	bool _pendingShiftSound;
	float _tShiftDelay;
	readonly InterpLine _shiftTorque = new(), _shiftRpm = new(), _shiftVol = new();
	public readonly InterpLine VisualRPM = new();
	Graph _rpmGraph;
	float _rpmGraphEndX;
	float _tCurStage;
	int _curStage;
	ushort _rpmOffset;
	float _timeBrakeLastMashed = -100f;
	float _prevBrake;
	readonly InterpLine _rpmAmpDecay = new(), _volAmpDecay = new();
	bool _lfoOn;

	public SfxShifting( ShiftPatternData pattern, SfxPhysics phys )
	{
		_p = pattern;
		_phys = phys;
	}

	public void Attach( SfxEngine eng ) => _eng = eng;

	public bool IsActive => State != ShiftStage.None;
	public bool IsUpshifting => State is ShiftStage.UpDisengage or ShiftStage.UpEngaging or ShiftStage.UpLfo;
	public bool IsDownShifting => State >= ShiftStage.DownDisengage && State <= ShiftStage.DownEngagingReattach;
	public float ShiftingRPM => _shiftRpm.Value;
	public float ShiftingTRQ => _shiftTorque.Value;
	public float ShiftingVOL => _shiftVol.Value;
	int CurGear => _phys.CurGear;
	int LastGear => _phys.LastGear;

	/// <param name="runningTime">SndBase::m_fRunningTime (segundos).</param>
	/// <param name="brake">Pedal de freno 0..1; <param name="speedMph">velocidad en mph (para el "pisotón" de freno).</param>
	public void UpdateParams( float t, float runningTime, float brake, float speedMph )
	{
		NeedDeccelSnd = NeedAccelSnd = NeedShiftGearSnd = NeedDisengageSnd = NeedEngageSnd = false;

		if ( CurGear > LastGear ) BeginUpShift( runningTime );
		else if ( CurGear < LastGear ) BeginDownShift( runningTime );

		UpdateGearShiftState( t, runningTime, brake, speedMph );
	}

	void SetupGraph( ShiftPatternData.Stage s )
	{
		var pts = SndMath.GraphFromSpline( s.Curve, 7, s.Time, s.RPM );
		_rpmGraph = new Graph( pts );
		_rpmGraphEndX = pts[6].x;
	}

	float GraphRpm() => Math.Clamp( _rpmOffset + _rpmGraph.GetValue( _tCurStage ), 1000f, 10000f );

	void UpdateGearShiftState( float t, float runningTime, float brake, float speedMph )
	{
		if ( runningTime > _tShiftDelay && _pendingShiftSound )
		{
			NeedShiftGearSnd = true;
			_pendingShiftSound = false;
		}

		ShouldBeWhining = CurGear == Gear.Reverse;

		// pisotón de freno (solo el auto local)
		float sinceMashed = runningTime - _timeBrakeLastMashed;
		if ( brake >= 1f && !BrakePedalMashed && sinceMashed > 1f && _prevBrake == 0f && speedMph > 5f )
			BrakePedalMashed = true;
		else if ( BrakePedalMashed )
		{
			_timeBrakeLastMashed = runningTime;
			if ( brake == 0f ) BrakePedalMashed = false;
		}
		_prevBrake = brake;

		StageChanged = ShiftStage.None;
		if ( State == ShiftStage.None ) return;

		UpdateRPM( t );
		UpdateTorque( t );
		_shiftVol.Update( t );
		PostShiftFX_Update( t );
		_tCurStage = t * 1000f + _tCurStage;

		switch ( State )
		{
			case ShiftStage.UpDisengage:
				if ( _tCurStage > _rpmGraphEndX )
				{
					_curStage++;
					if ( _curStage < _p.UpDisengageFall.Count )
					{
						SetupGraph( _p.UpDisengageFall[_curStage] );
						_tCurStage = t * 1000f;
						_rpmOffset = (ushort)(int)_shiftRpm.Value;
						float r = GraphRpm();
						_shiftRpm.Initialize( r, r, 0, SndCurve.Linear );
						break;
					}

					State = StageChanged = ShiftStage.UpEngaging;
					SetupGraph( _p.UpEngage );
					_tCurStage = 0f;
					_rpmOffset = (ushort)(int)_phys.PhysRPM;
					float rpm = GraphRpm();
					_shiftRpm.Initialize( rpm, rpm, 0, SndCurve.Linear );

					int g = Math.Clamp( _eng.CurGearForShift + SPORT_SHIFT, 0, 3 );
					_shiftTorque.Initialize( UP_SHIFTING_TRQ_ATTACH_INITIAL_PERCENT[g] * _phys.PhysTRQ, _phys.PhysTRQ, UP_SHIFTING_TRQ_ATTACK_TIME[g], SndCurve.Linear );
					_shiftVol.Initialize( _p.Up_Engaging_Attack_Vol, 0f, _p.Up_Engaging_Attack_T, SndCurve.Linear );

					PostShiftFX_Init();
					PostShiftFX_Update( t );
					NeedEngageSnd = true;
					return;
				}
				{
					float r = GraphRpm();
					_shiftRpm.Initialize( r, r, 0, SndCurve.Linear );
				}
				break;

			case ShiftStage.UpEngaging:
				if ( _tCurStage > _rpmGraphEndX )
				{
					State = StageChanged = ShiftStage.UpLfo;
					return;
				}
				{
					_rpmOffset = (ushort)(int)_phys.PhysRPM;
					float r = GraphRpm();
					_shiftRpm.Initialize( r, r, 0, SndCurve.Linear );
				}
				break;

			case ShiftStage.UpLfo:
				if ( (!_rpmAmpDecay.IsFinished || !_volAmpDecay.IsFinished) && _lfoOn ) return;
				CleanUpShiftFX();
				break;

			case ShiftStage.DownDisengage:
				if ( _shiftRpm.IsFinished )
				{
					State = StageChanged = ShiftStage.DownEngagingRise;
					int length = _p.Down_Engaging_Rise_T;
					if ( CurGear < SECOND_GEAR ) length = (int)(length * 0.7f);
					float low = _eng.EngRPM < 1500f ? 0f : 1f;
					float target = Math.Clamp( _phys.PhysRPM + _p.Down_Engaging_Rise_RPM * low, 1000f, 10000f );
					_shiftRpm.Initialize( _eng.EngRPM, target, length, SndCurve.EqPwrSq );
					_shiftTorque.Initialize( _eng.EngTorque, DOWN_SHIFTING_REV_PERCENT * low, DOWN_SHIFTING_REV_RAMP_TIME, SndCurve.Linear );
				}
				break;

			case ShiftStage.DownEngagingRise:
				if ( _shiftRpm.IsFinished )
				{
					State = StageChanged = ShiftStage.DownEngagingFall;
					int length = _p.Down_Engaging_Fall_T;
					if ( CurGear < SECOND_GEAR && UGL <= 1 ) length = (int)(length * 0.7f);
					float low = _eng.EngRPM < 1500f ? 0f : 1f;
					_shiftRpm.Initialize( _eng.EngRPM, _eng.EngRPM - _p.Down_Engaging_Fall_RPM * low, length, SndCurve.Linear );
					_shiftTorque.Initialize( DOWN_SHIFTING_REV_PERCENT * low, 0f, DOWN_SHIFTING_REV_RAMP_TIME, SndCurve.Linear );
				}
				break;

			case ShiftStage.DownEngagingFall:
				if ( _shiftRpm.IsFinished )
				{
					State = StageChanged = ShiftStage.DownEngagingReattach;
					float attach = Math.Clamp( MathF.Abs( (_eng.EngRPM - _phys.PhysRPM) * _p.Down_Reattach_Scale ), 0f, 800f );
					_shiftRpm.Initialize( _eng.EngRPM, _phys.PhysRPM, (int)attach, SndCurve.EqPwrSq );
					_shiftTorque.Initialize( 0f, _phys.PhysTRQ, 60, SndCurve.Linear );
				}
				break;

			case ShiftStage.DownEngagingReattach:
				if ( _shiftRpm.IsFinished ) CleanUpShiftFX();
				break;
		}
	}

	void UpdateTorque( float t )
	{
		switch ( State )
		{
			case ShiftStage.UpDisengage:
			case ShiftStage.DownDisengage:
			case ShiftStage.DownEngagingRise:
			case ShiftStage.DownEngagingFall:
				_shiftTorque.Update( t ); break;
			case ShiftStage.UpEngaging:
			case ShiftStage.UpLfo:
			case ShiftStage.DownEngagingReattach:
				_shiftTorque.Update( t, _phys.PhysTRQ ); break;
		}
	}

	void UpdateRPM( float t )
	{
		if ( !VisualRPM.IsFinished ) VisualRPM.Update( t, _phys.PhysRPM );
		switch ( State )
		{
			case ShiftStage.UpDisengage:
			case ShiftStage.UpEngaging:
			case ShiftStage.DownDisengage:
			case ShiftStage.DownEngagingRise:
			case ShiftStage.DownEngagingFall:
				_shiftRpm.Update( t ); break;
			case ShiftStage.UpLfo:
			case ShiftStage.DownEngagingReattach:
				_shiftRpm.Update( t, _phys.PhysRPM ); break;
		}
	}

	void BeginUpShift( float runningTime )
	{
		CleanUpShiftFX();
		if ( 3000f > _phys.PhysRPM ) return;
		if ( _p.UpDisengageFall.Count == 0 || _p.UpEngage is null ) return;

		State = StageChanged = ShiftStage.UpDisengage;
		RPM_AtShift = _eng.PrevRPM;
		_eng.SetEngRPM( RPM_AtShift );

		SetupGraph( _p.UpDisengageFall[0] );
		_curStage = 0;
		_tCurStage = 0f;
		_rpmOffset = (ushort)(int)RPM_AtShift;

		_shiftRpm.Initialize( RPM_AtShift, RPM_AtShift, 0, SndCurve.Linear );
		_shiftVol.Initialize( 0f, 0f, 1, SndCurve.Linear );
		_shiftTorque.Initialize( _phys.PhysTRQ, 0f, 100, SndCurve.Linear );

		float total = _p.UpDisengageFall.Count == 1 ? _p.UpDisengageFall[0].Time : _p.UpDisengageFall[0].Time + _p.UpDisengageFall[1].Time;
		total += _p.UpEngage.Time;
		VisualRPM.Initialize( RPM_AtShift, RPM_AtShift - 1200f, (int)total, SndCurve.EqPwrSq );

		_tShiftDelay = runningTime + _p.Up_Shift_Sound_Delay;
		_pendingShiftSound = true;
		ShiftType = AEMS_SHIFTING_UP;
		NeedDisengageSnd = true;
	}

	void BeginDownShift( float runningTime )
	{
		if ( CurGear == Gear.Neutral ) return;

		CleanUpShiftFX();
		State = StageChanged = ShiftStage.DownDisengage;
		RPM_AtShift = _eng.PrevRPM;
		_eng.SetEngRPM( RPM_AtShift );

		_shiftTorque.Initialize( _phys.PhysTRQ, 0f, 50, SndCurve.Linear );
		float target = Math.Clamp( RPM_AtShift - _p.Down_Disengage_Fall_RPM, 1000f, 10000f );
		_shiftRpm.Initialize( RPM_AtShift, target, _p.Down_Disengage_Fall_T, SndCurve.Linear );
		_shiftVol.Initialize( 0f, 0f, 1, SndCurve.Linear );

		_tShiftDelay = runningTime + _p.Down_Shift_Sound_Delay;
		if ( MIN_RPM_FOR_SHIFT_FX < _phys.PhysRPM ) _pendingShiftSound = true;
		ShiftType = AEMS_SHIFTING_DOWN;
	}

	void PostShiftFX_Update( float t )
	{
		if ( !_lfoOn ) return;
		_rpmAmpDecay.Update( t );
		_volAmpDecay.Update( t );
		if ( _rpmAmpDecay.IsFinished ) { CleanUpShiftFX(); return; }
		RPM_LFO_AMP = (int)_rpmAmpDecay.Value;
		RPM_LFO_FRQ = _p.LFO_RPM_Freq;
		VOL_LFO_AMP = (int)_volAmpDecay.Value;
		VOL_LFO_FRQ = _p.LFO_Vol_Freq;
	}

	void PostShiftFX_End()
	{
		_lfoOn = false;
		VOL_LFO_AMP = VOL_LFO_FRQ = TRQ_LFO_AMP = TRQ_LFO_FRQ = RPM_LFO_AMP = RPM_LFO_FRQ = 0;
	}

	void PostShiftFX_Init()
	{
		if ( CurGear >= SIXTH_GEAR ) return;
		float scale = 1f;
		if ( CurGear == Gear.First + 1 ) scale = SECOND_GEAR_LFO_SCALE;
		if ( CurGear == Gear.First + 2 ) scale = THIRD_GEAR_LFO_SCALE;
		if ( CurGear == Gear.First + 3 ) scale = FOURTH_GEAR_LFO_SCALE;
		if ( CurGear == Gear.First + 4 ) scale = FIFTH_GEAR_LFO_SCALE;
		_lfoOn = true;
		_rpmAmpDecay.Initialize( _p.LFO_RPM_Amp * scale, 0f, _p.LFO_RPM_Decay_Time, SndCurve.Linear );
		_volAmpDecay.Initialize( _p.LFO_Vol_Amp, 0f, _p.LFO_Vol_Decay_Time, SndCurve.Linear );
	}

	void CleanUpShiftFX()
	{
		PostShiftFX_End();
		State = StageChanged = ShiftStage.None;
	}
}

/// <summary>SFXCTL_Engine::UpdateParams: RPM, torque y volumen "del sonido" del motor.</summary>
public sealed class SfxEngine
{
	const float CLUTCH_MODEL_RPM_DELTA = 60f, CLUTCH_MODEL_RPM_THRESHOLD = 2500f;
	const float MIN_COMPRESSION_RPM = 25f, MAX_COMPRESSION_RPM = 100f;
	const int MIN_COMPRESSION_DURATION = 25, MAX_COMPRESSION_DURATION = 100;
	static readonly float[] REDLINE_ENG_FADE = { 450f, 50f };
	static readonly float[] REDLINE_REDSAMP_FADE = { 50f, 120f };
	const float REDLINING_MIX_PERCENT = 0.85f;
	const float REDLINING_RPM = 9800f;
	static readonly SndSlope RedLineDelayPerGear = new( 1f, 5f, 1f, 5f );

	readonly SfxPhysics _phys;
	readonly SfxShifting _shift;
	readonly SndAverage _trq = new( 3 ), _visRpmAvg = new( 2 );
	readonly PathLine _compressionRpm = new();
	readonly Random _rnd = new();

	public float EngRPM, PrevRPM, SmoothedEngRPM;
	public float EngTorque, SmoothedEngTorque;
	public int EngineVol = 0x7FFF;
	public float VOL_LFO, RPM_LFO, TRQ_LFO;
	int _aglVol, _aglRpm, _aglTrq;
	public bool ClutchStateOn, IsRedlining, WasRedlining, PlayCompression = true;
	bool _redliningBounce;
	float _redlineVisualOffset;
	public readonly InterpLine RedLineEngFactor = new(), RedLineSampFactor = new();

	/// <summary>Valor de EAXCar::SetFinalAudioRPM (0..1): la aguja del tacómetro en el juego.</summary>
	public float FinalAudioRPM { get; private set; }

	/// <summary>EAXCar::GetCurGear (para la tabla de torque al enganchar).</summary>
	public int CurGearForShift => _phys.CurGear;

	public SfxEngine( SfxPhysics phys, SfxShifting shift )
	{
		_phys = phys;
		_shift = shift;
		RedLineEngFactor.Initialize( 1f, 1f, 1, SndCurve.Linear );
		RedLineSampFactor.Initialize( 0f, 0f, 1, SndCurve.Linear );
		_compressionRpm.Initialize( 0f, 0f, 1 );
		_trq.Flush( 0f );
		_visRpmAvg.Flush( 0f );
	}

	public void SetEngRPM( float rpm )
	{
		PrevRPM = EngRPM;
		EngRPM = rpm;
		SmoothedEngRPM = SmoothedEngRPM * 0.95f + rpm * 0.05f;
	}

	void SetEngTorque( float trq )
	{
		trq += TRQ_LFO;
		EngTorque = trq;
		SmoothedEngTorque = SmoothedEngTorque * 0.95f + trq * 0.05f;
	}

	public void UpdateParams( float t )
	{
		ClutchStateOn = EngRPM <= CLUTCH_MODEL_RPM_THRESHOLD; // ShouldTurnOnClutch (jugador local, sin AccelTrans)
		UpdateEngineLFO_FX( t );
		UpdateCompression( t );
		UpdateRPM( t );
		UpdateTorque();
		UpdateVolume();
		UpdateRedlining( t );
	}

	void UpdateCompression( float t )
	{
		_compressionRpm.Update( t );
		if ( !PlayCompression ) return;
		int dur = _rnd.Next( MAX_COMPRESSION_DURATION ) + MIN_COMPRESSION_DURATION;
		float delta = (float)_rnd.NextDouble() * MAX_COMPRESSION_RPM + MIN_COMPRESSION_RPM;
		_compressionRpm.ClearStages();
		_compressionRpm.AddStage( 0f, delta, dur, SndCurve.EqPwrSq );
		_compressionRpm.AddStage( delta, 0f, dur, SndCurve.EqPwrSq );
		PlayCompression = false;
	}

	void UpdateRedlining( float t )
	{
		WasRedlining = IsRedlining;
		if ( !IsRedlining )
		{
			if ( !_shift.IsActive && EngRPM > REDLINING_RPM )
			{
				IsRedlining = true;
				float scale = RedLineDelayPerGear.GetValue( _phys.CurGear );
				RedLineEngFactor.Initialize( RedLineEngFactor.Value, 1f - REDLINING_MIX_PERCENT,
					(int)(REDLINE_ENG_FADE[0] * RedLineEngFactor.Value * scale), SndCurve.Linear );
				RedLineSampFactor.Initialize( RedLineSampFactor.Value, REDLINING_MIX_PERCENT,
					(int)(REDLINE_REDSAMP_FADE[1] * (1f - RedLineSampFactor.Value) * scale), SndCurve.Linear );
				_redliningBounce = true;
				_redlineVisualOffset = 0f;
			}
		}
		else if ( EngRPM < REDLINING_RPM || _shift.IsActive )
		{
			IsRedlining = false;
			RedLineEngFactor.Initialize( RedLineEngFactor.Value, 1f, (int)(REDLINE_ENG_FADE[1] * (1f - RedLineEngFactor.Value)), SndCurve.Linear );
			RedLineSampFactor.Initialize( RedLineSampFactor.Value, 0f, (int)(REDLINE_REDSAMP_FADE[0] * RedLineSampFactor.Value), SndCurve.Linear );
		}
		RedLineEngFactor.Update( t );
		RedLineSampFactor.Update( t );
	}

	void UpdateVolume()
	{
		EngineVol = 0x7FFF;
		if ( _shift.IsActive ) EngineVol += (int)(EngineVol * _shift.ShiftingVOL);
		EngineVol += (int)VOL_LFO;
	}

	void UpdateRPM( float t )
	{
		// APROXIMACIÓN: SFXCTL_AccelTrans (transición de aceleración) no está portado; se toma siempre inactivo.
		float cur = _shift.IsActive ? _shift.ShiftingRPM : _phys.PhysRPM;

		// smooth de 4 argumentos: sube hasta 999 y baja hasta 60 por cuadro
		if ( ClutchStateOn && !_shift.IsActive )
		{
			float target = _phys.PhysRPM;
			cur = target > EngRPM + 999f ? EngRPM + 999f : target < EngRPM - CLUTCH_MODEL_RPM_DELTA ? EngRPM - CLUTCH_MODEL_RPM_DELTA : target;
		}

		float visual = cur;
		float normal = visual + RPM_LFO + _compressionRpm.Value;
		SetEngRPM( normal + RPM_LFO );

		if ( _shift.State is ShiftStage.UpDisengage or ShiftStage.UpEngaging )
			visual = _shift.VisualRPM.Value;
		else if ( IsRedlining )
		{
			const float target = 200f;
			if ( _redliningBounce )
			{
				_redlineVisualOffset = SndMath.Smooth( _redlineVisualOffset, target, 50f );
				if ( _redlineVisualOffset == target ) _redliningBounce = false;
			}
			else
			{
				_redlineVisualOffset = SndMath.Smooth( _redlineVisualOffset, 0f, 50f );
				if ( _redlineVisualOffset == 0f ) _redliningBounce = true;
			}
			visual -= _redlineVisualOffset;
		}

		_visRpmAvg.Record( visual );
		_visRpmAvg.Recalculate();
		FinalAudioRPM = (_visRpmAvg.Value - 1000f) / 9000f;
	}

	void UpdateTorque()
	{
		if ( _shift.IsActive ) _trq.Flush( _shift.ShiftingTRQ );
		else _trq.Record( _phys.PhysTRQ );
		_trq.Recalculate();
		SetEngTorque( _trq.Value );
	}

	void UpdateEngineLFO_FX( float t )
	{
		int volAmp = 0, volFrq = 0, trqAmp = 0, trqFrq = 0, rpmAmp = 0, rpmFrq = 0;
		if ( _shift.IsActive )
		{
			volAmp = _shift.VOL_LFO_AMP; volFrq = _shift.VOL_LFO_FRQ;
			trqAmp = _shift.TRQ_LFO_AMP; trqFrq = _shift.TRQ_LFO_FRQ;
			rpmAmp = _shift.RPM_LFO_AMP; rpmFrq = _shift.RPM_LFO_FRQ;
		}
		else
		{
			VOL_LFO = 0f; _aglVol = 16535;
			RPM_LFO = 0f; _aglRpm = 16535;
			TRQ_LFO = 0f; _aglTrq = 16535;
		}
		rpmFrq = Math.Clamp( rpmFrq, 1, 10000 );
		trqFrq = Math.Clamp( trqFrq, 1, 10000 );
		volFrq = Math.Clamp( volFrq, 1, 10000 );

		// la frecuencia es en realidad el período en ms: el ángulo avanza t/(frq/1000) vueltas
		if ( rpmAmp != 0 )
		{
			_aglRpm = (ushort)(_aglRpm + (int)(t / (rpmFrq / 1000f) * 65535f)) % 0xFFFF;
			RPM_LFO = rpmAmp * SndMath.BSin( _aglRpm );
		}
		if ( trqAmp != 0 )
		{
			_aglTrq = (ushort)(_aglTrq + (int)(t / (trqFrq / 1000f) * 65535f)) % 0xFFFF;
			TRQ_LFO = trqAmp * SndMath.BSin( _aglTrq );
		}
		if ( volAmp != 0 )
		{
			_aglVol = (ushort)(_aglVol + (int)(t / (volFrq / 1000f) * 65535f)) % 0xFFFF;
			VOL_LFO = volAmp * SndMath.BSin( _aglVol );
		}
	}
}
