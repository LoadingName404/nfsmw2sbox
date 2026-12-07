using System;
using System.Collections.Generic;

// Controladores de sonido del auto del jugador (EAXSound/sfxctl): SFXCTL_Physics, SFXCTL_Shifting y SFXCTL_Engine.
// Port de nfsmw_handling/Code/MW/MWSfxCtl.cs a .csx (tarea 02). Corren en el paso fijo de MWCarSound, en el orden del
// juego: Physics -> Shifting -> Engine (-> HybridMotor en MWCarSound). RPM de sonido en la escala AEMS 1000..10000.

/// <summary>Muestra de un banco AEMS ya convertida a WAV de 48 kHz (tools/make_engine_loops.py).</summary>
public sealed class MWSndSample
{
	public string File { get; set; }
	public int Rate { get; set; }
	public int LoopStart { get; set; }
	public int LoopEnd { get; set; }
}

/// <summary>Etapa de un shiftpattern: matriz 4x4 (16 floats; filas = puntos de control x = tiempo 0..1, y = RPM -1..1).</summary>
public sealed class MWShiftStageData
{
	public int RPM { get; set; }
	public int Time { get; set; }
	public float[] Curve { get; set; }
}

/// <summary>shiftpattern (attributes.bin), exportado por tools/make_sound.py.</summary>
public sealed class MWShiftPatternData
{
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
	public List<MWShiftStageData> UpDisengageFall { get; set; }
	public MWShiftStageData UpEngage { get; set; }
	public List<MWSndSample> Bank { get; set; }
}

/// <summary>SFXCTL_Physics::UpdateParams (auto del jugador).</summary>
public sealed class MWSfxPhysics
{
	public int CurGear = MWGear.Neutral;
	public int LastGear = MWGear.Neutral;
	/// <summary>Acelerador 0..100.</summary>
	public float Throttle;
	public float PhysTRQ;
	/// <summary>RPM en escala de sonido 1000..10000.</summary>
	public float PhysRPM = 1000f;
	public bool IsAccelerating;

	public void Update( MWEngineRacer engine, MWCarSpec spec, float[] rpmMap )
	{
		LastGear = CurGear;
		CurGear = engine.CurrentGear;

		float gas = engine.Controls != null ? engine.Controls.Gas : 0f;
		Throttle = Math.Clamp( gas, 0f, 1f ) * 100f;
		if ( Throttle > 30f ) IsAccelerating = true;
		else if ( IsAccelerating ) IsAccelerating = false;

		PhysTRQ = MWSndMath.Smooth( PhysTRQ, Throttle, 100f );

		// SoundCar::OnService: % de RPM entre ralentí y corte; SFXCTL_Physics lo remapea con PhysicsRPM_Map
		float range = spec.Engine.RedLine - spec.Engine.Idle;
		float pct = range > 0f ? Math.Clamp( (engine.RPM - spec.Engine.Idle) / range, 0f, 1f ) : 0f;
		if ( rpmMap != null && rpmMap.Length == 16 ) pct = MWSndMath.ValueFromSpline( pct, rpmMap );
		PhysRPM = pct * 9000f + 1000f;
	}
}

public enum MWShiftStage { None, UpDisengage, UpEngaging, UpLfo, DownDisengage, DownEngagingRise, DownEngagingFall, DownEngagingReattach }

/// <summary>SFXCTL_Shifting: curvas de RPM/torque/volumen del sonido durante el cambio y pedidos de sonidos.</summary>
public sealed class MWSfxShifting
{
	public const int AEMS_SHIFTING_DOWN = 0;
	public const int AEMS_SHIFTING_UP = 1;
	public const int AEMS_BREAKING = 2;

	const float DOWN_SHIFTING_REV_PERCENT = 100f;
	const int DOWN_SHIFTING_REV_RAMP_TIME = 215;
	static readonly float[] UP_SHIFTING_TRQ_ATTACH_INITIAL_PERCENT = new float[] { 1f, 1f, 1f, 1f };
	static readonly int[] UP_SHIFTING_TRQ_ATTACK_TIME = new int[] { 0, 0, 0, 0 };
	const float MIN_RPM_FOR_SHIFT_FX = 3000f;
	const int SPORT_SHIFT = -2;
	const float SECOND_GEAR_LFO_SCALE = 0.85f;
	const float THIRD_GEAR_LFO_SCALE = 0.7f;
	const float FOURTH_GEAR_LFO_SCALE = 0.55f;
	const float FIFTH_GEAR_LFO_SCALE = 0.3f;

	MWShiftPatternData _p;
	MWSfxPhysics _phys;
	MWSfxEngine _eng;

	/// <summary>Nivel de mejora de transmisión de audio (EAXCar::m_TransmissionUGL, AEMS_LEVEL0 en el auto de serie).</summary>
	public int UGL = 0;

	public bool NeedShiftGearSnd;
	public bool NeedDisengageSnd;
	public bool NeedEngageSnd;
	public bool ShouldBeWhining;
	public bool BrakePedalMashed;

	public MWShiftStage State { get; private set; }
	public MWShiftStage StageChanged { get; private set; }
	public int ShiftType { get; private set; } = 1;
	public float RPM_AtShift { get; private set; }

	public int VOL_LFO_AMP;
	public int VOL_LFO_FRQ;
	public int TRQ_LFO_AMP;
	public int TRQ_LFO_FRQ;
	public int RPM_LFO_AMP;
	public int RPM_LFO_FRQ;

	bool _pendingShiftSound;
	float _tShiftDelay;
	MWInterpLine _shiftTorque = new MWInterpLine();
	MWInterpLine _shiftRpm = new MWInterpLine();
	MWInterpLine _shiftVol = new MWInterpLine();
	public MWInterpLine VisualRPM = new MWInterpLine();
	MWGraph _rpmGraph;
	float _rpmGraphEndX;
	float _tCurStage;
	int _curStage;
	int _rpmOffset; // unsigned short en el juego
	float _timeBrakeLastMashed = -100f;
	float _prevBrake;
	MWInterpLine _rpmAmpDecay = new MWInterpLine();
	MWInterpLine _volAmpDecay = new MWInterpLine();
	bool _lfoOn;

	public MWSfxShifting( MWShiftPatternData pattern, MWSfxPhysics phys )
	{
		_p = pattern;
		_phys = phys;
	}

	public void Attach( MWSfxEngine eng ) { _eng = eng; }

	public bool IsActive => State != MWShiftStage.None;
	public bool IsUpshifting => State == MWShiftStage.UpDisengage || State == MWShiftStage.UpEngaging || State == MWShiftStage.UpLfo;
	public bool IsDownShifting => (int)State >= (int)MWShiftStage.DownDisengage && (int)State <= (int)MWShiftStage.DownEngagingReattach;
	public float ShiftingRPM => _shiftRpm.Value;
	public float ShiftingTRQ => _shiftTorque.Value;
	public float ShiftingVOL => _shiftVol.Value;
	int CurGear => _phys.CurGear;
	int LastGear => _phys.LastGear;

	bool HasPattern => _p != null && _p.UpDisengageFall != null && _p.UpDisengageFall.Count > 0 && _p.UpEngage != null;

	/// <param name="runningTime">SndBase::m_fRunningTime (segundos).</param>
	public void UpdateParams( float t, float runningTime, float brake, float speedMph )
	{
		NeedShiftGearSnd = false;
		NeedDisengageSnd = false;
		NeedEngageSnd = false;

		if ( CurGear > LastGear ) BeginUpShift( runningTime );
		else if ( CurGear < LastGear ) BeginDownShift( runningTime );

		UpdateGearShiftState( t, runningTime, brake, speedMph );
	}

	void SetupGraph( MWShiftStageData s )
	{
		var pts = MWSndMath.GraphFromSpline( s.Curve, 7, s.Time, s.RPM );
		_rpmGraph = new MWGraph( pts );
		_rpmGraphEndX = pts[12];
	}

	float GraphRpm() => Math.Clamp( _rpmOffset + _rpmGraph.GetValue( _tCurStage ), 1000f, 10000f );

	void SetShiftRpm( float r ) { _shiftRpm.Initialize( r, r, 0, MWSndCurve.Linear ); }

	void UpdateGearShiftState( float t, float runningTime, float brake, float speedMph )
	{
		if ( runningTime > _tShiftDelay && _pendingShiftSound )
		{
			NeedShiftGearSnd = true;
			_pendingShiftSound = false;
		}

		ShouldBeWhining = CurGear == MWGear.Reverse;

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

		StageChanged = MWShiftStage.None;
		if ( State == MWShiftStage.None ) return;

		UpdateRPM( t );
		UpdateTorque( t );
		_shiftVol.Update( t );
		PostShiftFX_Update( t );
		_tCurStage = t * 1000f + _tCurStage;

		if ( State == MWShiftStage.UpDisengage )
		{
			if ( _tCurStage > _rpmGraphEndX )
			{
				_curStage++;
				if ( _curStage < _p.UpDisengageFall.Count )
				{
					SetupGraph( _p.UpDisengageFall[_curStage] );
					_tCurStage = t * 1000f;
					_rpmOffset = (int)_shiftRpm.Value & 0xFFFF;
					SetShiftRpm( GraphRpm() );
					return;
				}

				State = MWShiftStage.UpEngaging;
				StageChanged = MWShiftStage.UpEngaging;
				SetupGraph( _p.UpEngage );
				_tCurStage = 0f;
				_rpmOffset = (int)_phys.PhysRPM & 0xFFFF;
				SetShiftRpm( GraphRpm() );

				int g = Math.Clamp( _eng.CurGearForShift + SPORT_SHIFT, 0, 3 );
				_shiftTorque.Initialize( UP_SHIFTING_TRQ_ATTACH_INITIAL_PERCENT[g] * _phys.PhysTRQ, _phys.PhysTRQ, UP_SHIFTING_TRQ_ATTACK_TIME[g], MWSndCurve.Linear );
				_shiftVol.Initialize( _p.Up_Engaging_Attack_Vol, 0f, _p.Up_Engaging_Attack_T, MWSndCurve.Linear );

				PostShiftFX_Init();
				PostShiftFX_Update( t );
				NeedEngageSnd = true;
				return;
			}
			SetShiftRpm( GraphRpm() );
		}
		else if ( State == MWShiftStage.UpEngaging )
		{
			if ( _tCurStage > _rpmGraphEndX )
			{
				State = MWShiftStage.UpLfo;
				StageChanged = MWShiftStage.UpLfo;
				return;
			}
			_rpmOffset = (int)_phys.PhysRPM & 0xFFFF;
			SetShiftRpm( GraphRpm() );
		}
		else if ( State == MWShiftStage.UpLfo )
		{
			if ( (!_rpmAmpDecay.IsFinished || !_volAmpDecay.IsFinished) && _lfoOn ) return;
			CleanUpShiftFX();
		}
		else if ( State == MWShiftStage.DownDisengage )
		{
			if ( _shiftRpm.IsFinished )
			{
				State = MWShiftStage.DownEngagingRise;
				StageChanged = MWShiftStage.DownEngagingRise;
				int length = _p.Down_Engaging_Rise_T;
				if ( CurGear < MWGear.First + 1 ) length = (int)(length * 0.7f);
				float low = _eng.EngRPM < 1500f ? 0f : 1f;
				float target = Math.Clamp( _phys.PhysRPM + _p.Down_Engaging_Rise_RPM * low, 1000f, 10000f );
				_shiftRpm.Initialize( _eng.EngRPM, target, length, MWSndCurve.EqPwrSq );
				_shiftTorque.Initialize( _eng.EngTorque, DOWN_SHIFTING_REV_PERCENT * low, DOWN_SHIFTING_REV_RAMP_TIME, MWSndCurve.Linear );
			}
		}
		else if ( State == MWShiftStage.DownEngagingRise )
		{
			if ( _shiftRpm.IsFinished )
			{
				State = MWShiftStage.DownEngagingFall;
				StageChanged = MWShiftStage.DownEngagingFall;
				int length = _p.Down_Engaging_Fall_T;
				if ( CurGear < MWGear.First + 1 && UGL <= 1 ) length = (int)(length * 0.7f);
				float low = _eng.EngRPM < 1500f ? 0f : 1f;
				_shiftRpm.Initialize( _eng.EngRPM, _eng.EngRPM - _p.Down_Engaging_Fall_RPM * low, length, MWSndCurve.Linear );
				_shiftTorque.Initialize( DOWN_SHIFTING_REV_PERCENT * low, 0f, DOWN_SHIFTING_REV_RAMP_TIME, MWSndCurve.Linear );
			}
		}
		else if ( State == MWShiftStage.DownEngagingFall )
		{
			if ( _shiftRpm.IsFinished )
			{
				State = MWShiftStage.DownEngagingReattach;
				StageChanged = MWShiftStage.DownEngagingReattach;
				float attach = Math.Clamp( MathF.Abs( (_eng.EngRPM - _phys.PhysRPM) * _p.Down_Reattach_Scale ), 0f, 800f );
				_shiftRpm.Initialize( _eng.EngRPM, _phys.PhysRPM, (int)attach, MWSndCurve.EqPwrSq );
				_shiftTorque.Initialize( 0f, _phys.PhysTRQ, 60, MWSndCurve.Linear );
			}
		}
		else if ( State == MWShiftStage.DownEngagingReattach )
		{
			if ( _shiftRpm.IsFinished ) CleanUpShiftFX();
		}
	}

	void UpdateTorque( float t )
	{
		if ( State == MWShiftStage.UpDisengage || State == MWShiftStage.DownDisengage || State == MWShiftStage.DownEngagingRise || State == MWShiftStage.DownEngagingFall )
			_shiftTorque.Update( t );
		else if ( State == MWShiftStage.UpEngaging || State == MWShiftStage.UpLfo || State == MWShiftStage.DownEngagingReattach )
			_shiftTorque.Update( t, _phys.PhysTRQ );
	}

	void UpdateRPM( float t )
	{
		if ( !VisualRPM.IsFinished ) VisualRPM.Update( t, _phys.PhysRPM );
		if ( State == MWShiftStage.UpLfo || State == MWShiftStage.DownEngagingReattach ) _shiftRpm.Update( t, _phys.PhysRPM );
		else if ( State != MWShiftStage.None ) _shiftRpm.Update( t );
	}

	void BeginUpShift( float runningTime )
	{
		CleanUpShiftFX();
		if ( 3000f > _phys.PhysRPM ) return;
		if ( !HasPattern ) return;

		State = MWShiftStage.UpDisengage;
		StageChanged = MWShiftStage.UpDisengage;
		RPM_AtShift = _eng.PrevRPM;
		_eng.SetEngRPM( RPM_AtShift );

		SetupGraph( _p.UpDisengageFall[0] );
		_curStage = 0;
		_tCurStage = 0f;
		_rpmOffset = (int)RPM_AtShift & 0xFFFF;

		SetShiftRpm( RPM_AtShift );
		_shiftVol.Initialize( 0f, 0f, 1, MWSndCurve.Linear );
		_shiftTorque.Initialize( _phys.PhysTRQ, 0f, 100, MWSndCurve.Linear );

		float total = _p.UpDisengageFall.Count == 1 ? _p.UpDisengageFall[0].Time : _p.UpDisengageFall[0].Time + _p.UpDisengageFall[1].Time;
		total += _p.UpEngage.Time;
		VisualRPM.Initialize( RPM_AtShift, RPM_AtShift - 1200f, (int)total, MWSndCurve.EqPwrSq );

		_tShiftDelay = runningTime + _p.Up_Shift_Sound_Delay;
		_pendingShiftSound = true;
		ShiftType = AEMS_SHIFTING_UP;
		NeedDisengageSnd = true;
	}

	void BeginDownShift( float runningTime )
	{
		if ( CurGear == MWGear.Neutral ) return;
		if ( _p == null ) return;

		CleanUpShiftFX();
		State = MWShiftStage.DownDisengage;
		StageChanged = MWShiftStage.DownDisengage;
		RPM_AtShift = _eng.PrevRPM;
		_eng.SetEngRPM( RPM_AtShift );

		_shiftTorque.Initialize( _phys.PhysTRQ, 0f, 50, MWSndCurve.Linear );
		float target = Math.Clamp( RPM_AtShift - _p.Down_Disengage_Fall_RPM, 1000f, 10000f );
		_shiftRpm.Initialize( RPM_AtShift, target, _p.Down_Disengage_Fall_T, MWSndCurve.Linear );
		_shiftVol.Initialize( 0f, 0f, 1, MWSndCurve.Linear );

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
		VOL_LFO_AMP = 0; VOL_LFO_FRQ = 0; TRQ_LFO_AMP = 0; TRQ_LFO_FRQ = 0; RPM_LFO_AMP = 0; RPM_LFO_FRQ = 0;
	}

	void PostShiftFX_Init()
	{
		if ( CurGear >= MWGear.First + 5 ) return;
		float scale = 1f;
		if ( CurGear == MWGear.First + 1 ) scale = SECOND_GEAR_LFO_SCALE;
		if ( CurGear == MWGear.First + 2 ) scale = THIRD_GEAR_LFO_SCALE;
		if ( CurGear == MWGear.First + 3 ) scale = FOURTH_GEAR_LFO_SCALE;
		if ( CurGear == MWGear.First + 4 ) scale = FIFTH_GEAR_LFO_SCALE;
		_lfoOn = true;
		_rpmAmpDecay.Initialize( _p.LFO_RPM_Amp * scale, 0f, _p.LFO_RPM_Decay_Time, MWSndCurve.Linear );
		_volAmpDecay.Initialize( _p.LFO_Vol_Amp, 0f, _p.LFO_Vol_Decay_Time, MWSndCurve.Linear );
	}

	void CleanUpShiftFX()
	{
		PostShiftFX_End();
		State = MWShiftStage.None;
		StageChanged = MWShiftStage.None;
	}
}

/// <summary>SFXCTL_Engine::UpdateParams: RPM, torque y volumen "del sonido" del motor.</summary>
public sealed class MWSfxEngine
{
	const float CLUTCH_MODEL_RPM_DELTA = 60f;
	const float CLUTCH_MODEL_RPM_THRESHOLD = 2500f;
	const float MIN_COMPRESSION_RPM = 25f;
	const float MAX_COMPRESSION_RPM = 100f;
	const int MIN_COMPRESSION_DURATION = 25;
	const int MAX_COMPRESSION_DURATION = 100;
	static readonly float[] REDLINE_ENG_FADE = new float[] { 450f, 50f };
	static readonly float[] REDLINE_REDSAMP_FADE = new float[] { 50f, 120f };
	const float REDLINING_MIX_PERCENT = 0.85f;
	const float REDLINING_RPM = 9800f;
	static readonly MWSndSlope RedLineDelayPerGear = new MWSndSlope( 1f, 5f, 1f, 5f );

	MWSfxPhysics _phys;
	MWSfxShifting _shift;
	MWSndAverage _trq = new MWSndAverage( 3 );
	MWSndAverage _visRpmAvg = new MWSndAverage( 2 );
	MWPathLine _compressionRpm = new MWPathLine();
	Random _rnd = new Random();

	public float EngRPM;
	public float PrevRPM;
	public float SmoothedEngRPM;
	public float EngTorque;
	public float SmoothedEngTorque;
	public int EngineVol = 0x7FFF;
	public float VOL_LFO;
	public float RPM_LFO;
	public float TRQ_LFO;
	int _aglVol;
	int _aglRpm;
	int _aglTrq;
	public bool ClutchStateOn;
	public bool IsRedlining;
	public bool WasRedlining;
	public bool PlayCompression = true;
	bool _redliningBounce;
	float _redlineVisualOffset;
	public MWInterpLine RedLineEngFactor = new MWInterpLine();
	public MWInterpLine RedLineSampFactor = new MWInterpLine();

	/// <summary>Valor de EAXCar::SetFinalAudioRPM (0..1): la aguja del tacómetro en el juego.</summary>
	public float FinalAudioRPM { get; private set; }

	/// <summary>
	/// Estado de un auto de IA (eMM_AIRACECAR, multijugador 07): sin embrague (ShouldTurnOnClutch solo en
	/// CONTEXT_PLAYER, PC 004bc420) y sin corte de inyección (UpdateRedlining sale si el estado es eMM_AIRACECAR, PC 004bc6a0).
	/// </summary>
	public bool IsAI;

	/// <summary>EAXCar::GetCurGear (para la tabla de torque al enganchar).</summary>
	public int CurGearForShift => _phys.CurGear;

	public MWSfxEngine( MWSfxPhysics phys, MWSfxShifting shift )
	{
		_phys = phys;
		_shift = shift;
		RedLineEngFactor.Initialize( 1f, 1f, 1, MWSndCurve.Linear );
		RedLineSampFactor.Initialize( 0f, 0f, 1, MWSndCurve.Linear );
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
		ClutchStateOn = !IsAI && EngRPM <= CLUTCH_MODEL_RPM_THRESHOLD; // ShouldTurnOnClutch (jugador local, sin AccelTrans)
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
		_compressionRpm.AddStage( 0f, delta, dur, MWSndCurve.EqPwrSq );
		_compressionRpm.AddStage( delta, 0f, dur, MWSndCurve.EqPwrSq );
		PlayCompression = false;
	}

	void UpdateRedlining( float t )
	{
		WasRedlining = IsRedlining;
		if ( IsAI ) return;
		if ( !IsRedlining )
		{
			if ( !_shift.IsActive && EngRPM > REDLINING_RPM )
			{
				IsRedlining = true;
				float scale = RedLineDelayPerGear.GetValue( _phys.CurGear );
				RedLineEngFactor.Initialize( RedLineEngFactor.Value, 1f - REDLINING_MIX_PERCENT,
					(int)(REDLINE_ENG_FADE[0] * RedLineEngFactor.Value * scale), MWSndCurve.Linear );
				RedLineSampFactor.Initialize( RedLineSampFactor.Value, REDLINING_MIX_PERCENT,
					(int)(REDLINE_REDSAMP_FADE[1] * (1f - RedLineSampFactor.Value) * scale), MWSndCurve.Linear );
				_redliningBounce = true;
				_redlineVisualOffset = 0f;
			}
		}
		else if ( EngRPM < REDLINING_RPM || _shift.IsActive )
		{
			IsRedlining = false;
			RedLineEngFactor.Initialize( RedLineEngFactor.Value, 1f, (int)(REDLINE_ENG_FADE[1] * (1f - RedLineEngFactor.Value)), MWSndCurve.Linear );
			RedLineSampFactor.Initialize( RedLineSampFactor.Value, 0f, (int)(REDLINE_REDSAMP_FADE[0] * RedLineSampFactor.Value), MWSndCurve.Linear );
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
			if ( target > EngRPM + 999f ) cur = EngRPM + 999f;
			else if ( target < EngRPM - CLUTCH_MODEL_RPM_DELTA ) cur = EngRPM - CLUTCH_MODEL_RPM_DELTA;
			else cur = target;
		}

		float visual = cur;
		float normal = visual + RPM_LFO + _compressionRpm.Value;
		SetEngRPM( normal + RPM_LFO );

		if ( _shift.State == MWShiftStage.UpDisengage || _shift.State == MWShiftStage.UpEngaging )
			visual = _shift.VisualRPM.Value;
		else if ( IsRedlining )
		{
			float target = 200f;
			if ( _redliningBounce )
			{
				_redlineVisualOffset = MWSndMath.Smooth( _redlineVisualOffset, target, 50f );
				if ( _redlineVisualOffset == target ) _redliningBounce = false;
			}
			else
			{
				_redlineVisualOffset = MWSndMath.Smooth( _redlineVisualOffset, 0f, 50f );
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

	/// <summary>Avance del ángulo de un LFO: (unsigned short)(ángulo + t/(frq/1000)·65535) % 0xFFFF.</summary>
	static int LfoAngle( int angle, float t, int frq ) => ((angle + (int)(t / (frq / 1000f) * 65535f)) & 0xFFFF) % 0xFFFF;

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
			_aglRpm = LfoAngle( _aglRpm, t, rpmFrq );
			RPM_LFO = rpmAmp * MWSndMath.BSin( _aglRpm );
		}
		if ( trqAmp != 0 )
		{
			_aglTrq = LfoAngle( _aglTrq, t, trqFrq );
			TRQ_LFO = trqAmp * MWSndMath.BSin( _aglTrq );
		}
		if ( volAmp != 0 )
		{
			_aglVol = LfoAngle( _aglVol, t, volFrq );
			VOL_LFO = volAmp * MWSndMath.BSin( _aglVol );
		}
	}
}
