using System;

namespace MWHandling;

/// <summary>eCURVETYPE (SFXObj_EnumAttributes.hpp).</summary>
public enum SndCurve { Linear = 0, Parabolic = 1, InvParabolic = 2, Sinusoid = 3, Power = 4, EqPwrSq = 5 }

/// <summary>cInterpLine (EAXSndUtil.cpp): interpolación de Start a Finish en Length milisegundos.</summary>
public sealed class InterpLine
{
	float _elapsed, _length, _start, _finish;
	SndCurve _curve;

	public float Value { get; private set; }
	public bool IsFinished { get; private set; } = true;

	public void Initialize( float start, float finish, int lengthMs, SndCurve curve )
	{
		_length = lengthMs / 1000f;
		if ( _length <= 0f ) _length = 0.01f;
		_finish = finish;
		_start = start;
		_curve = curve;
		IsFinished = false;
		Value = start;
		_elapsed = 0f;
	}

	public void Update( float dt, float newFinish )
	{
		_finish = newFinish;
		Update( dt );
		if ( IsFinished ) Value = newFinish;
	}

	public void Update( float dt )
	{
		if ( IsFinished ) return;
		_elapsed += dt;
		float t = _elapsed;
		if ( t > _length )
		{
			IsFinished = true;
			Value = _finish;
			return;
		}

		float d = _finish - _start;
		float r = t / _length;
		switch ( _curve )
		{
			case SndCurve.Parabolic: Value = d * r * r + _start; break;
			case SndCurve.InvParabolic: Value = d * (-(r - 1f) * (r - 1f) + 1f) + _start; break;
			case SndCurve.EqPwrSq:
				{
					int delta = Math.Clamp( (int)(t * 32767f / _length), 0, 0x7FFF );
					Value = d * (MixShape.GetCurveOutput( MixShape.Table.UpEqPwrSq, delta ) / 32767f) + _start;
					break;
				}
			default: Value = d * r + _start; break;
		}
	}
}

/// <summary>cPathLine (EAXSndUtil.cpp): hasta 5 etapas de interpolación encadenadas.</summary>
public sealed class PathLine
{
	const int MaxStages = 6;
	readonly float[] _len = new float[MaxStages], _start = new float[MaxStages], _finish = new float[MaxStages];
	readonly SndCurve[] _curve = new SndCurve[MaxStages];
	float _elapsed;
	int _num, _cur;

	public float Value { get; private set; }
	public bool IsFinished { get; private set; }

	public void Initialize( float start, float finish, int lengthMs )
	{
		ClearStages();
		AddStage( start, finish, lengthMs, SndCurve.Linear );
		Value = start;
	}

	public void ClearStages()
	{
		Value = 0f; _elapsed = 0f; _cur = 0; _num = 0;
		Array.Clear( _len ); Array.Clear( _start ); Array.Clear( _finish ); Array.Clear( _curve );
		IsFinished = false;
	}

	public void AddStage( float start, float finish, int lengthMs, SndCurve curve )
	{
		if ( _num == MaxStages - 1 ) return;
		_len[_num] = lengthMs / 1000f;
		if ( _len[_num] <= 0f ) _len[_num] = 0.01f;
		_finish[_num] = finish;
		_start[_num] = start;
		_curve[_num] = curve;
		IsFinished = false;
		if ( _num == 0 ) Value = start;
		_num++;
	}

	public void Update( float dt )
	{
		if ( IsFinished || _num == 0 ) return;
		_elapsed += dt;
		float t = _elapsed;
		if ( t > _len[_cur] )
		{
			Value = _finish[_cur];
			if ( _cur < _num - 1 )
			{
				_elapsed = t - _len[_cur];
				_cur++;
			}
			else IsFinished = true;
			return;
		}

		float d = _finish[_cur] - _start[_cur];
		float r = t / _len[_cur];
		switch ( _curve[_cur] )
		{
			case SndCurve.Parabolic: Value = d * r * r + _start[_cur]; break;
			case SndCurve.InvParabolic: Value = d * (-(r - 1f) * (r - 1f) + 1f) + _start[_cur]; break;
			case SndCurve.EqPwrSq:
				{
					int delta = Math.Clamp( (int)(t * 32767f / _len[_cur]), 0, 0x7FFF );
					Value = d * (MixShape.GetCurveOutput( MixShape.Table.UpEqPwrSq, delta ) / 32767f) + _start[_cur];
					break;
				}
			default: Value = _start[_cur] + d * r; break;
		}
	}
}

/// <summary>Average (Misc/Table.cpp): promedio de los últimos N valores registrados.</summary>
public sealed class SndAverage
{
	readonly float[] _data;
	int _samples, _slot;
	float _total;

	public float Value { get; private set; }

	public SndAverage( int slots ) => _data = new float[slots];

	public void Record( float v )
	{
		if ( _samples < _data.Length ) _samples++;
		_total += v - _data[_slot];
		_data[_slot] = v;
		_slot++;
		Value = _total / _samples;
		if ( _slot >= _data.Length ) _slot = 0;
	}

	public void Flush( float v )
	{
		Array.Fill( _data, v );
		_total = v * _data.Length;
		_samples = _data.Length;
		Value = v;
	}

	public void Recalculate()
	{
		_total = 0f;
		foreach ( var d in _data ) _total += d;
		Value = _total / Math.Max( 1, _samples );
	}

	public float LastRecorded => _samples != 0 ? _data[(_slot - 1 + _data.Length) % _data.Length] : 0f;
}

/// <summary>Slope (EAXSndUtil.cpp): rampa lineal de Min a Max mientras la entrada va de Start a Finish.</summary>
public readonly struct SndSlope
{
	readonly float _min, _max, _start, _finish;

	public SndSlope( float min, float max, float start, float finish )
	{
		_min = min; _max = max; _start = start;
		_finish = MathF.Abs( finish - start ) < 1e-6f ? finish + 1e-6f : finish;
	}

	public float GetValue( float input ) => Math.Clamp( (input - _start) / (_finish - _start), 0f, 1f ) * (_max - _min) + _min;
}

/// <summary>Curvas del mezclador dinámico (Dynamic_Mixer/NFSMixShape.cpp), en Q15 (0..0x7FFF).</summary>
public static class MixShape
{
	public enum Table { DwnEqPwr = 0, UpEqPwr = 1, DwnEqPwrSq = 2, UpEqPwrSq = 3, DwnLinear = 8 }

	/// <summary>
	/// g_nArrayCosTable[513]. Coincide entrada por entrada con la tabla del decomp (verificado):
	/// (int)(32767·cos(i·π/1022)) para i &lt; 512, y 0 en la última.
	/// </summary>
	public static readonly int[] CosTable = BuildCos();

	static int[] BuildCos()
	{
		var t = new int[513];
		for ( int i = 0; i < 512; i++ ) t[i] = (int)(32767.0 * Math.Cos( i * Math.PI / 1022.0 ));
		t[512] = 0;
		return t;
	}

	public static int GetCurveOutput( Table table, int q15 )
	{
		switch ( table )
		{
			case Table.DwnLinear: return 0x7FFF - q15;
			case Table.DwnEqPwr:
				{
					int nrem = ((q15 & 0x1F) << 9) | 0x3FF;
					int idx = q15 >> 6;
					int main = CosTable[idx];
					int diff = ((CosTable[idx + 1] - main) * nrem) >> 15;
					if ( main != 0 ) main += diff;
					return main;
				}
			case Table.DwnEqPwrSq:
				{
					int o = GetCurveOutput( Table.DwnEqPwr, q15 );
					return (o * o) >> 15;
				}
			case Table.UpEqPwr: return GetCurveOutput( Table.DwnEqPwr, 0x7FFF - q15 );
			case Table.UpEqPwrSq: return GetCurveOutput( Table.DwnEqPwrSq, 0x7FFF - q15 );
			default: return 0;
		}
	}
}

public static class SndMath
{
	/// <summary>smooth (OldSoundTemplates.hpp): acerca curr a target como máximo delta por llamada.</summary>
	public static float Smooth( float curr, float target, float delta )
	{
		if ( target > curr + delta ) return curr + delta;
		if ( target < curr - delta ) return curr - delta;
		return target;
	}

	/// <summary>bSin con ángulo de 16 bits (0..65535 = 0..2π).</summary>
	public static float BSin( int angle ) => MathF.Sin( (angle & 0xFFFF) * (MathF.PI * 2f / 65536f) );

	/// <summary>Volumen 0..32767 de AEMS a ganancia lineal.</summary>
	public static float Vol( float v ) => Math.Clamp( v, 0f, 32767f ) / 32767f;

	/// <summary>Pitch de AEMS: 0x1000 = 1.0 (SetPitch limita a 0..0x1FFF).</summary>
	public static float Pitch( float p ) => Math.Clamp( p, 0f, 0x1FFF ) / 4096f;

	/// <summary>UBezierLite::Evaluate: Bézier cúbico con las filas de la matriz como puntos de control (x, y).</summary>
	public static (float x, float y) Bezier( float[] m, float t )
	{
		float u = 1f - t;
		float b0 = u * u * u, b1 = 3f * t * u * u, b2 = 3f * t * t * u, b3 = t * t * t;
		return (b0 * m[0] + b1 * m[4] + b2 * m[8] + b3 * m[12],
			b0 * m[1] + b1 * m[5] + b2 * m[9] + b3 * m[13]);
	}

	/// <summary>GetValueFromSpline (World/VisualTreatment.cpp): solo la Y del Bézier, con el parámetro como t.</summary>
	public static float ValueFromSpline( float value, float[] m )
	{
		float u = 1f - value;
		return u * u * u * m[1] + 3f * value * u * u * m[5] + 3f * value * value * u * m[9] + value * value * value * m[13];
	}

	/// <summary>FillGraphFromSpline (SFXCTL_Shifting.cpp): n puntos del Bézier escalados.</summary>
	public static (float x, float y)[] GraphFromSpline( float[] m, int n, float xScale, float yScale )
	{
		var pts = new (float x, float y)[n];
		for ( int i = 0; i < n; i++ )
		{
			var p = Bezier( m, (float)i / (n - 1) );
			pts[i] = (p.x * xScale, p.y * yScale);
		}
		return pts;
	}
}
