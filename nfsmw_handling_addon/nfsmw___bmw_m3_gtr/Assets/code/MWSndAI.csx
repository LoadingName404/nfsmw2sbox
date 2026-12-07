using System;
using System.Collections.Generic;

// Sonido de los autos ajenos como los autos de IA de MW (multijugador 07). En MW todo auto sin conductor humano local
// (también el rival online, DRIVER_REMOTE) es Sound::CONTEXT_AIRACER (SoundRacer::Construct) y lo suena un
// EAXAITunerCar de CSTATEMGR_AICar con SFXCTL_AIPhysics: la RPM y la marcha del sonido NO son las del motor, se
// inventan con la velocidad, su variación y la dirección (MWSndAIStateManager). Port desde el código de PC
// (re/speed_decomp: MWSndAITrigger 004b1040, MWSndAIStateManager 004c4380/004ba7b0/004b14e0/004b1340,
// SFXCTL_AIPhysics 004c8b40 y siguientes), que difiere del decomp en UpdateRPM y UpdateGear.
// Las tablas son constantes del exe (leídas con tools/read_pc_consts.py: coinciden con el decomp).

/// <summary>SND_AI_STATE (EAXAIUtils.hpp).</summary>
public static class MWSndAIState
{
	public const int Unknown = 0;
	public const int PreRace = 1;
	public const int Idle = 2;
	public const int Accel = 3;
	public const int Decel = 4;
	public const int CornerLeft = 5;
	public const int CornerRight = 6;
}

/// <summary>MWSndAITrigger (EAXAIUtils.cpp, PC 004b1040): promedio de una señal con umbral, disparo forzado y tiempos.</summary>
public sealed class MWSndAITrigger
{
	public float Threshold;
	public float AutoTrigger;
	public float Sustain;
	public float TriggerLength;
	public float Sign = 1f;
	public MWSndAverage AvgMonitor;
	public bool IsTriggering { get; private set; }
	float _curSustain = -1f;
	float _curTriggerLength = -1f;

	public MWSndAITrigger( float threshold, float autoTrigger, float sustain, float triggerLength, float sign, int avgSize )
	{
		Threshold = threshold;
		AutoTrigger = autoTrigger;
		Sustain = sustain;
		TriggerLength = triggerLength;
		Sign = sign;
		AvgMonitor = new MWSndAverage( avgSize );
		AvgMonitor.Flush( 0f ); // Average::Init + Reset( 0 )
		_curSustain = Sustain;
	}

	public void Update( float value, float t )
	{
		AvgMonitor.Record( value );
		AvgMonitor.Recalculate();
		float f = AvgMonitor.Value * Sign;
		if ( !IsTriggering )
		{
			if ( f > AutoTrigger * Sign ) { IsTriggering = true; _curTriggerLength = TriggerLength; return; }
			if ( f > Threshold * Sign )
			{
				_curSustain -= t;
				if ( _curSustain < 0f ) { IsTriggering = true; _curTriggerLength = TriggerLength; }
				return;
			}
			_curSustain = Sustain;
			return;
		}
		if ( f > Threshold * Sign ) { _curTriggerLength = TriggerLength; return; }
		_curTriggerLength -= t;
		if ( _curTriggerLength < 0f ) { IsTriggering = false; _curSustain = Sustain; }
	}
}

/// <summary>MWSndAIStateManager (PC 004b1340 Initialize, 004c4380 Update, 004ba7b0 UpdateState).</summary>
public sealed class MWSndAIStateManager
{
	// MIN_StateSustainTime (PC 008963ec); UpdateState usa 1,0 fijo para ACCEL y 0,5 fijo para DECEL
	// .csx: arreglos de instancia (un static readonly en una clase de script falló al recargar: "Unexported static initializers")
	float[] MIN_StateSustainTime = new float[] { 1f, 1f, 1f, 1f, 0.5f, 0.5f, 0.5f };

	// TWK_SND_*Monitor: umbral, disparo forzado, sostén, largo del disparo, signo, tamaño del promedio
	public MWSndAITrigger SteeringMonitorLeft = new MWSndAITrigger( 1f, 3f, 0.5f, 0.5f, 1f, 15 );
	public MWSndAITrigger SteeringMonitorRight = new MWSndAITrigger( -1f, -3f, 0.5f, 0.5f, -1f, 15 );
	public MWSndAITrigger AccelMonitor = new MWSndAITrigger( 0f, 1f, 0.4f, 0.5f, 1f, 3 );
	public MWSndAITrigger DeccelMonitor = new MWSndAITrigger( -0.1f, -1f, 0.1f, 0.5f, -1f, 3 );
	public MWSndAITrigger ThrottleMonitor = new MWSndAITrigger( 80f, 30f, 0.2f, 0.5f, -1f, 2 );

	public int CurState { get; private set; } = MWSndAIState.Unknown;
	public int PrevState { get; private set; } = MWSndAIState.Unknown;
	float _tLastSwitch;

	/// <param name="steeringDeg">EAX_CarState::mSteering en grados: bRadToAng( fSteering ) · 360/65536 (el control
	/// −1..1 tomado como radianes), pasado a −180..180.</param>
	/// <param name="speed">|velocidad| (m/s) de este paso; <paramref name="oldSpeed"/> la del paso anterior.</param>
	/// <param name="throttle">SFXCTL_Physics::m_fThrottle (0 o 100 en la IA).</param>
	public void Update( float t, float runningTime, float steeringDeg, float speed, float oldSpeed, float throttle )
	{
		SteeringMonitorLeft.Update( steeringDeg, t );
		SteeringMonitorRight.Update( steeringDeg, t );
		AccelMonitor.Update( speed - oldSpeed, t );
		DeccelMonitor.Update( speed - oldSpeed, t );
		ThrottleMonitor.Update( throttle, t );
		UpdateState( runningTime, speed );
	}

	void SwitchState( int s, float runningTime )
	{
		_tLastSwitch = runningTime;
		PrevState = CurState;
		CurState = s;
	}

	void UpdateState( float rt, float speed )
	{
		// GeneratePotentialStates
		bool idle = speed * 2.23699f < 5f;
		bool accel = AccelMonitor.IsTriggering;
		bool decel = DeccelMonitor.IsTriggering;
		bool left = decel && SteeringMonitorLeft.IsTriggering;
		bool right = decel && SteeringMonitorRight.IsTriggering;

		switch ( CurState )
		{
			case MWSndAIState.Unknown:
			case MWSndAIState.PreRace:
				SwitchState( MWSndAIState.Accel, rt ); // PRERACE nunca es posible
				break;
			case MWSndAIState.Idle:
				if ( accel ) SwitchState( MWSndAIState.Accel, rt );
				break;
			case MWSndAIState.Accel:
				if ( rt - 1f < _tLastSwitch ) break;
				if ( left ) SwitchState( MWSndAIState.CornerLeft, rt );
				else if ( right ) SwitchState( MWSndAIState.CornerRight, rt );
				else if ( decel ) SwitchState( MWSndAIState.Decel, rt );
				else if ( idle ) SwitchState( MWSndAIState.Idle, rt );
				break;
			case MWSndAIState.Decel:
				if ( _tLastSwitch > rt - 0.5f ) break;
				if ( left ) SwitchState( MWSndAIState.CornerLeft, rt );
				else if ( right ) SwitchState( MWSndAIState.CornerRight, rt );
				else if ( accel && !decel ) SwitchState( MWSndAIState.Accel, rt );
				break;
			case MWSndAIState.CornerLeft:
			case MWSndAIState.CornerRight:
				if ( rt - MIN_StateSustainTime[CurState] < _tLastSwitch ) break;
				if ( accel ) SwitchState( decel ? MWSndAIState.Decel : MWSndAIState.Accel, rt );
				else if ( decel ) SwitchState( MWSndAIState.Decel, rt );
				break;
		}
	}
}

/// <summary>
/// SFXCTL_AIPhysics (PC 004c8b40 UpdateParams): escribe en el <see cref="MWSfxPhysics"/> que leen SFXCTL_Shifting
/// (SFXCTL_AIShifting no cambia nada) y SFXCTL_Engine. Composición y no herencia: en .csx la herencia entre clases de
/// script con tipos de script en las firmas falla (00_COMUN.md).
/// Datos de EAX_CarState que usa: GetTheoreticalTopSpeed = 100 m/s y GetShiftDownRPM = 3000 (fijos en el juego),
/// mTopGear = largo de la tabla de relaciones − 1, mMaxRPM del motor, nitro, marcha (solo para ver si es reversa),
/// dirección y velocidad.
/// </summary>
public sealed class MWSfxAIPhysics
{
	float[] SND_AI_RPM_Lengths_FINE = new float[] { 40f, 40f, 40.5f, 21f, 12f, 6.5f, 3.6f, 2f, 1f };
	const float SND_AI_RPM_Lengths_COARSE = 3.02f;
	const float SND_AI_DELTARPM_CRUISE_FACTOR = 2.5f;
	float[] SND_AI_DOWNSHIFT_RPMS = new float[] { 6000f, 6000f, 5700f, 6200f, 6650f, 7000f, 7300f, 7400f, 7500f };
	const float SND_AI_GearSpread = 1.22f;
	const float TheoreticalTopSpeed = 100f;
	const float ShiftDownRPM = 3000f;
	const float DeltaRPM_LFO_Amp = 15f;

	MWSfxPhysics _p;
	MWSfxShifting _shift;
	Random _rnd = new Random();

	public MWSndAIStateManager AIState = new MWSndAIStateManager();
	public float SteadyVelocityFactor;
	public float TargetRPMOffset;
	public float DeltaRPM;
	public bool IsCornering;
	public int UpShiftSameGearCount;
	public int DownShiftSameGearCount;
	int _angleLfo;
	public float DeltaRPM_LFO_Offset;
	float _maxPhysRPM;
	int _topGear;
	float _oldSpeed = -1f;

	public MWSfxAIPhysics( MWSfxPhysics p, float maxPhysRpm, int topGear )
	{
		_p = p;
		_maxPhysRPM = maxPhysRpm;
		_topGear = topGear;
		// SFXCTL_AIPhysics::SFXCTL_AIPhysics: m_CurGear = m_LastGear = FIRST_GEAR
		_p.CurGear = MWGear.First;
		_p.LastGear = MWGear.First;
	}

	public void Attach( MWSfxShifting shift ) { _shift = shift; }

	int ShiftState => _shift != null ? (int)_shift.State : 0;

	/// <param name="speed">|velocidad| en m/s (EAX_CarState::mVel0).</param>
	/// <param name="steering">control de dirección −1..1.</param>
	/// <param name="physGear">marcha del auto (solo importa si es reversa).</param>
	public void UpdateParams( float t, float runningTime, float speed, float steering, bool nitro, int physGear )
	{
		if ( _oldSpeed < 0f ) _oldSpeed = speed;
		float steerDeg = steering * 57.29578f; // bRadToAng(fSteering)·0,005493248
		steerDeg = ((steerDeg % 360f) + 360f) % 360f;
		if ( steerDeg > 180f ) steerDeg -= 360f;
		AIState.Update( t, runningTime, steerDeg, speed, _oldSpeed, _p.Throttle );
		_oldSpeed = speed;
		IsCornering = AIState.CurState == MWSndAIState.CornerLeft || AIState.CurState == MWSndAIState.CornerRight;
		DeltaRPM = GenDeltaRPM( t );
		UpdateAccel( nitro );
		_p.Throttle = _p.IsAccelerating ? 100f : 0f;
		UpdateRPM( speed );
		UpdateTorque();
		_p.LastGear = _p.CurGear;
		UpdateGear( speed, physGear );
		_p.LastGear = _p.CurGear;
		UpdateGear( speed, physGear );
	}

	float GenDeltaRPM( float t )
	{
		int g = Math.Clamp( _p.CurGear, 0, SND_AI_RPM_Lengths_FINE.Length - 1 );
		float scale = SND_AI_RPM_Lengths_FINE[g] * SND_AI_RPM_Lengths_COARSE;
		scale *= _p.IsAccelerating ? 1f : SND_AI_DELTARPM_CRUISE_FACTOR;
		if ( _p.CurGear < 5 )
		{
			// m_AngleDeltaRPM_LFO (no lo usa nadie más que el desplazamiento de abajo, que tampoco se lee)
			_angleLfo = ((_angleLfo - (int)(t * 43689.996f)) & 0xFFFF) % 0xFFFF;
			DeltaRPM_LFO_Offset = MWSndMath.BSin( _angleLfo ) * DeltaRPM_LFO_Amp;
			scale *= SteadyVelocityFactor;
		}
		return t * 33.333336f * scale;
	}

	void UpdateAccel( bool nitro )
	{
		SteadyVelocityFactor = Math.Clamp( MathF.Abs( AIState.AccelMonitor.AvgMonitor.Value ) * 5.5555553f, 0.1f, 1f );
		if ( ShiftState != 0 ) return;
		_p.IsAccelerating = nitro || AIState.CurState == MWSndAIState.Accel;
	}

	void UpdateRPM( float speed )
	{
		float mph = speed * 2.23693629f; // EAXCar::GetVelocityMagnitudeMPH
		int s = ShiftState;
		if ( s == 0 )
		{
			if ( !_p.IsAccelerating )
			{
				_p.PhysRPM = mph >= 3f ? MWSndMath.Smooth( _p.PhysRPM, 4000f, DeltaRPM ) : MWSndMath.Smooth( _p.PhysRPM, 1000f, 50f );
				return;
			}
			if ( AIState.AccelMonitor.AvgMonitor.Value < 1f && mph < 5f )
			{
				_p.PhysRPM = MWSndMath.Smooth( _p.PhysRPM, 9000f, DeltaRPM );
				return;
			}
			_p.PhysRPM = MWSndMath.Smooth( _p.PhysRPM, 10000f, DeltaRPM );
			return;
		}
		if ( s >= 4 ) { _p.PhysRPM = 8000f; return; } // bajando
		if ( _maxPhysRPM == 0f ) return;
		_p.PhysRPM = ShiftDownRPM / _maxPhysRPM * 10000f + TargetRPMOffset + 100f; // PC: 3000 fijo, no la marcha
	}

	void UpdateTorque()
	{
		_p.PhysTRQ = MWSndMath.Smooth( _p.PhysTRQ, _p.IsAccelerating ? 100f : 0f, 50f );
	}

	int SuggestGear( float speed )
	{
		int g = (int)(speed / TheoreticalTopSpeed * SND_AI_GearSpread * 8f);
		if ( g < MWGear.First ) g = MWGear.First;
		if ( _topGear < g ) g = _topGear;
		return g;
	}

	void UpdateGear( float speed, int physGear )
	{
		if ( physGear == MWGear.Reverse ) { _p.CurGear = MWGear.First; return; }
		int sugg = SuggestGear( speed );
		int diff = _p.CurGear - sugg;
		if ( diff > 1 || diff < -1 ) { _p.CurGear = sugg; _p.LastGear = sugg; }

		if ( _p.PhysRPM > 9300f )
		{
			_p.CurGear = Math.Clamp( SuggestGear( speed ), 3, 7 ); // SECOND_GEAR..SIXTH_GEAR
			TargetRPMOffset = (float)_rnd.NextDouble() * 700f; // bRandom(700.0)
			UpShiftSameGearCount = 0;
			_p.LastGear = _p.CurGear - 1;
			return;
		}
		int g = Math.Clamp( _p.CurGear, 0, SND_AI_DOWNSHIFT_RPMS.Length - 1 );
		if ( _p.PhysRPM < SND_AI_DOWNSHIFT_RPMS[g] && _p.CurGear > 2 )
		{
			_p.CurGear = SuggestGear( speed );
			if ( _p.CurGear == _p.LastGear ) DownShiftSameGearCount++;
			else DownShiftSameGearCount = 0;
			if ( _p.CurGear == MWGear.First && speed * 2.23693629f > 10f ) _p.CurGear = 3;
			_p.LastGear = _p.CurGear + 1;
		}
	}
}
