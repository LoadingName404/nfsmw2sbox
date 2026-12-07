using System;

// Utilidades del sonido de NFS:MW (tarea 02), port de nfsmw_handling/Code/MW/MWSndUtil.cs a .csx.

/// <summary>eCURVETYPE (SFXObj_EnumAttributes.hpp).</summary>
public enum MWSndCurve { Linear = 0, Parabolic = 1, InvParabolic = 2, Sinusoid = 3, Power = 4, EqPwrSq = 5 }

/// <summary>cInterpLine (EAXSndUtil.cpp): interpolación de Start a Finish en Length milisegundos.</summary>
public sealed class MWInterpLine
{
	float _elapsed;
	float _length;
	float _start;
	float _finish;
	MWSndCurve _curve;

	public float Value { get; private set; }
	public bool IsFinished { get; private set; } = true;

	public void Initialize( float start, float finish, int lengthMs, MWSndCurve curve )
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
		Value = MWSndMath.CurveValue( _curve, _start, _finish, t, _length );
	}
}

/// <summary>cPathLine (EAXSndUtil.cpp): hasta 5 etapas de interpolación encadenadas.</summary>
public sealed class MWPathLine
{
	const int MaxStages = 6;
	float[] _len = new float[6];
	float[] _start = new float[6];
	float[] _finish = new float[6];
	MWSndCurve[] _curve = new MWSndCurve[6];
	float _elapsed;
	int _num;
	int _cur;

	public float Value { get; private set; }
	public bool IsFinished { get; private set; }

	public void Initialize( float start, float finish, int lengthMs )
	{
		ClearStages();
		AddStage( start, finish, lengthMs, MWSndCurve.Linear );
		Value = start;
	}

	public void ClearStages()
	{
		Value = 0f; _elapsed = 0f; _cur = 0; _num = 0;
		for ( int i = 0; i < MaxStages; i++ ) { _len[i] = 0f; _start[i] = 0f; _finish[i] = 0f; _curve[i] = MWSndCurve.Linear; }
		IsFinished = false;
	}

	public void AddStage( float start, float finish, int lengthMs, MWSndCurve curve )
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
		Value = MWSndMath.CurveValue( _curve[_cur], _start[_cur], _finish[_cur], t, _len[_cur] );
	}
}

/// <summary>Average (Misc/Table.cpp): promedio de los últimos N valores registrados.</summary>
public sealed class MWSndAverage
{
	float[] _data;
	int _samples;
	int _slot;
	float _total;

	public float Value { get; private set; }

	public MWSndAverage( int slots ) { _data = new float[slots]; }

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
		for ( int i = 0; i < _data.Length; i++ ) _data[i] = v;
		_total = v * _data.Length;
		_samples = _data.Length;
		Value = v;
	}

	public void Recalculate()
	{
		_total = 0f;
		for ( int i = 0; i < _data.Length; i++ ) _total += _data[i];
		Value = _total / Math.Max( 1, _samples );
	}

	public float LastRecorded() => _samples != 0 ? _data[(_slot - 1 + _data.Length) % _data.Length] : 0f;
}

/// <summary>Slope (EAXSndUtil.cpp): rampa lineal de Min a Max mientras la entrada va de Start a Finish.</summary>
public sealed class MWSndSlope
{
	float _min;
	float _max;
	float _start;
	float _finish;

	public MWSndSlope( float min, float max, float start, float finish )
	{
		_min = min; _max = max; _start = start;
		_finish = MathF.Abs( finish - start ) < 1e-6f ? finish + 1e-6f : finish;
	}

	public float GetValue( float input ) => Math.Clamp( (input - _start) / (_finish - _start), 0f, 1f ) * (_max - _min) + _min;
}

public static class MWSndMath
{
	/// <summary>Valor de cInterpLine/cPathLine para la curva dada a t segundos de length.</summary>
	public static float CurveValue( MWSndCurve curve, float start, float finish, float t, float length )
	{
		float d = finish - start;
		float r = t / length;
		if ( curve == MWSndCurve.Parabolic ) return d * r * r + start;
		if ( curve == MWSndCurve.InvParabolic ) return d * (-(r - 1f) * (r - 1f) + 1f) + start;
		if ( curve == MWSndCurve.EqPwrSq )
		{
			int delta = Math.Clamp( (int)(t * 32767f / length), 0, 0x7FFF );
			return d * (MWNFSMixShape.GetCurveOutput( MWNFSMixShape.SHAPE_UP_EQPWR_SQ, delta, false ) / 32767f) + start;
		}
		return d * r + start;
	}

	/// <summary>smooth (OldSoundTemplates.hpp): acerca curr a target como máximo delta por llamada.</summary>
	public static float Smooth( float curr, float target, float delta )
	{
		if ( target > curr + delta ) return curr + delta;
		if ( target < curr - delta ) return curr - delta;
		return target;
	}

	/// <summary>smooth(curr, target, deltaUp, deltaDown) en enteros.</summary>
	public static int SmoothI( int curr, int target, int deltaUp, int deltaDown )
	{
		if ( target > curr + deltaUp ) return curr + deltaUp;
		if ( target < curr - deltaDown ) return curr - deltaDown;
		return target;
	}

	/// <summary>bSin con ángulo de 16 bits (0..65535 = 0..2π).</summary>
	public static float BSin( int angle ) => MathF.Sin( (angle & 0xFFFF) * (MathF.PI * 2f / 65536f) );

	/// <summary>Volumen 0..32767 de AEMS a ganancia lineal.</summary>
	public static float Vol( float v ) => Math.Clamp( v, 0f, 32767f ) / 32767f;

	/// <summary>Pitch de AEMS: 0x1000 = 1.0 (SetPitch limita a 0..0x1FFF).</summary>
	public static float Pitch( float p ) => Math.Clamp( p, 0f, 8191f ) / 4096f;

	/// <summary>UBezierLite::Evaluate: Bézier cúbico con las filas de la matriz como puntos de control (x, y).</summary>
	public static Vector2 Bezier( float[] m, float t )
	{
		float u = 1f - t;
		float b0 = u * u * u, b1 = 3f * t * u * u, b2 = 3f * t * t * u, b3 = t * t * t;
		return new Vector2( b0 * m[0] + b1 * m[4] + b2 * m[8] + b3 * m[12], b0 * m[1] + b1 * m[5] + b2 * m[9] + b3 * m[13] );
	}

	/// <summary>GetValueFromSpline (World/VisualTreatment.cpp): solo la Y del Bézier, con el parámetro como t.</summary>
	public static float ValueFromSpline( float value, float[] m )
	{
		float u = 1f - value;
		return u * u * u * m[1] + 3f * value * u * u * m[5] + 3f * value * value * u * m[9] + value * value * value * m[13];
	}

	/// <summary>FillGraphFromSpline (SFXCTL_Shifting.cpp): n puntos (x, y intercalados) del Bézier escalados.</summary>
	public static float[] GraphFromSpline( float[] m, int n, float xScale, float yScale )
	{
		var pts = new float[n * 2];
		for ( int i = 0; i < n; i++ )
		{
			var p = Bezier( m, (float)i / (n - 1) );
			pts[i * 2] = p.x * xScale;
			pts[i * 2 + 1] = p.y * yScale;
		}
		return pts;
	}
}
