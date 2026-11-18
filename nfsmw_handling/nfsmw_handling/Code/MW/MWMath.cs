using System;

namespace MWHandling;

/// <summary>
/// Vector 3D en el espacio de Most Wanted: X = derecha, Y = arriba, Z = adelante, metros.
/// Se mantiene separado del Vector3 de s&box a propósito: la física completa corre en ejes de MW
/// y solo se convierte en el borde (ver <see cref="MWSpace"/>).
/// </summary>
public struct V3
{
	public float x, y, z;

	public V3( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; }

	public static readonly V3 Zero = new( 0, 0, 0 );

	public static V3 operator +( V3 a, V3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static V3 operator -( V3 a, V3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
	public static V3 operator -( V3 a ) => new( -a.x, -a.y, -a.z );
	public static V3 operator *( V3 a, float s ) => new( a.x * s, a.y * s, a.z * s );
	public static V3 operator *( float s, V3 a ) => new( a.x * s, a.y * s, a.z * s );

	public static float Dot( V3 a, V3 b ) => a.x * b.x + a.y * b.y + a.z * b.z;

	/// <summary>UMath::Cross.</summary>
	public static V3 Cross( V3 a, V3 b ) => new( a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x );

	/// <summary>UMath::UnitCross.</summary>
	public static V3 UnitCross( V3 a, V3 b ) => Cross( a, b ).Normalized;

	/// <summary>UMath::Scale(a, b) componente a componente.</summary>
	public static V3 Scale( V3 a, V3 b ) => new( a.x * b.x, a.y * b.y, a.z * b.z );

	public float Length => MathF.Sqrt( x * x + y * y + z * z );
	public float LengthSquared => x * x + y * y + z * z;
	public float LengthXZ => MathF.Sqrt( x * x + z * z );

	public V3 Normalized
	{
		get
		{
			float l = Length;
			return l > 0f ? this * (1f / l) : Zero;
		}
	}

	public override string ToString() => $"({x:0.###}, {y:0.###}, {z:0.###})";
}

/// <summary>
/// Orientación + posición de un cuerpo (las filas v0..v3 de la UMath::Matrix4 de MW).
/// </summary>
public struct Basis
{
	public V3 Right;   // v0
	public V3 Up;      // v1
	public V3 Forward; // v2
	public V3 Position; // v3

	/// <summary>UMath::Rotate: local -> mundo (sin traslación).</summary>
	public readonly V3 Rotate( V3 v ) => Right * v.x + Up * v.y + Forward * v.z;

	/// <summary>UMath::RotateTranslate: local -> mundo (con traslación).</summary>
	public readonly V3 RotateTranslate( V3 v ) => Rotate( v ) + Position;

	/// <summary>ConvertWorldToLocal sin traslación.</summary>
	public readonly V3 InvRotate( V3 v ) => new( V3.Dot( v, Right ), V3.Dot( v, Up ), V3.Dot( v, Forward ) );
}

/// <summary>
/// Funciones y conversiones de unidades del juego (ConversionUtil.hpp, UMath.h, UTil.h).
/// Los valores de las constantes se copian tal cual del decomp.
/// </summary>
public static class U
{
	public const float Epsilon = 0.000001f;
	public const float PI = MathF.PI;
	public const float TWOPI = MathF.PI * 2f;

	public static float MPS2MPH( float mps ) => mps * 2.23699f;
	public static float MPS2KPH( float mps ) => mps * 3.6f;
	public static float MPH2MPS( float mph ) => mph * 0.44703001f;
	public static float DEG2ANGLE( float deg ) => deg / 360f;
	public static float ANGLE2DEG( float arc ) => arc * 360f;
	public static float RAD2ANGLE( float rad ) => rad / TWOPI;
	public static float ANGLE2RAD( float arc ) => arc * TWOPI;
	public static float DEG2RAD( float deg ) => deg * 0.017453f;
	public static float RAD2DEG( float rad ) => rad * (180f / PI);
	public static float INCH2METERS( float inches ) => inches * 0.0254f;
	public static float RPS2RPM( float rps ) => rps * 9.549296f;
	public static float RPM2RPS( float rpm ) => rpm / 9.5492958f;
	public static float LBIN2NM( float lbin ) => lbin * 175.1268f;
	public static float FTLB2NM( float ftlb ) => ftlb * 1.3558f;
	public static float FTLB2HP( float ftlb, float rpm ) => (ftlb * rpm) / 5252f;
	public static float NM2HP( float nm, float rpm ) => nm * 0.7376f * rpm / 5252f;

	public static float Min( float a, float b ) => a < b ? a : b;
	public static float Max( float a, float b ) => a > b ? a : b;
	public static float Abs( float a ) => MathF.Abs( a );
	public static float Clamp( float a, float lo, float hi ) => a < lo ? lo : (a > hi ? hi : a);
	public static float Lerp( float a, float b, float t ) => a + (b - a) * t;
	public static float Sqrt( float a ) => MathF.Sqrt( a );
	public static float Pow( float a, float b ) => MathF.Pow( a, b );

	/// <summary>UMath::Ramp.</summary>
	public static float Ramp( float a, float amin, float amax )
	{
		float arange = amax - amin;
		return arange > Epsilon ? Max( 0f, Min( (a - amin) / arange, 1f ) ) : 0f;
	}

	/// <summary>UMath::Limit: limita a hacia l solo si tienen el mismo signo.</summary>
	public static float Limit( float a, float l )
	{
		if ( a * l <= 0f ) return a;
		return a > 0f ? Min( a, l ) : Max( a, l );
	}

	/// <summary>UMath::Bound: clamp simétrico.</summary>
	public static float Bound( float a, float l ) => Clamp( a, -l, l );

	/// <summary>UMath::Atan2a: resultado en "Angle" (vueltas, 1.0 = 360°).</summary>
	public static float Atan2a( float o, float a ) => MathF.Atan2( o, a ) / TWOPI;

	/// <summary>UMath::Atan2d: resultado en grados.</summary>
	public static float Atan2d( float o, float a ) => ANGLE2DEG( Atan2a( o, a ) );

	/// <summary>UMath::Sina: seno de un "Angle" (vueltas).</summary>
	public static float Sina( float a ) => MathF.Sin( a * TWOPI );

	/// <summary>UTIL_InterprolateIndex.</summary>
	public static int InterpolateIndex( int lastIndex, float value, float limitMin, float limitMax, out float ratio )
	{
		float range = limitMax - limitMin;
		float offset = value - limitMin;
		ratio = lastIndex * offset / range;
		int index1 = (int)ratio;
		ratio -= index1;
		return index1;
	}
}

/// <summary>Table (Misc/Table.cpp): tabla de valores equiespaciados entre MinArg y MaxArg.</summary>
public sealed class Table
{
	readonly float[] _data;
	readonly float _min;
	readonly float _indexMultiplier;

	public Table( float[] data, float min, float max )
	{
		_data = data;
		_min = min;
		_indexMultiplier = (data.Length - 1) / (max - min);
	}

	public float GetValue( float arg )
	{
		int entries = _data.Length;
		float normarg = _indexMultiplier * (arg - _min);
		int index = (int)normarg;

		if ( index < 0 || normarg < 0f ) return _data[0];
		if ( index >= entries - 1 ) return _data[entries - 1];

		float ind = index;
		if ( ind > normarg ) ind -= 1f;

		float delta = normarg - ind;
		return (1f - delta) * _data[index] + delta * _data[index + 1];
	}
}

/// <summary>Graph / tGraph&lt;float&gt; (Misc/Table.cpp): curva por puntos (x, y).</summary>
public sealed class Graph
{
	readonly float[] _x;
	readonly float[] _y;

	public Graph( params (float x, float y)[] points )
	{
		_x = new float[points.Length];
		_y = new float[points.Length];
		for ( int i = 0; i < points.Length; i++ )
		{
			_x[i] = points[i].x;
			_y[i] = points[i].y;
		}
	}

	public float GetValue( float x )
	{
		int n = _x.Length;
		if ( n > 1 )
		{
			if ( x <= _x[0] ) return _y[0];
			if ( x >= _x[n - 1] ) return _y[n - 1];
			for ( int i = 0; i < n - 1; i++ )
			{
				if ( x >= _x[i] && x < _x[i + 1] )
				{
					float dy = _y[i + 1] - _y[i];
					float dx = _x[i + 1] - _x[i];
					if ( MathF.Abs( dx ) > 1e-6f )
						return (x - _x[i]) / dx * dy + _y[i];
					return dy * 0.5f + _y[i];
				}
			}
		}
		return _y[0];
	}
}

/// <summary>AverageWindow (Misc/Table.cpp): promedio de los valores registrados en una ventana de tiempo.</summary>
public sealed class AverageWindow
{
	readonly float _timeWindow;
	readonly float[] _data;
	readonly float[] _time;
	int _samples;
	int _current;
	int _oldest;
	float _total;
	float _average;

	public AverageWindow( float timeWindow, float frequency )
	{
		_timeWindow = timeWindow;
		int slots = (int)(timeWindow * frequency + 0.5f);
		_data = new float[slots];
		_time = new float[slots];
	}

	public float GetValue() => _average;

	public void Reset( float value )
	{
		for ( int i = 0; i < _data.Length; i++ )
		{
			_data[i] = value;
			_time[i] = 0f;
		}
		_total = value * _data.Length;
		_average = 0f;
		_samples = 0;
		_oldest = 0;
		_current = 0;
	}

	public void Record( float value, float timeNow )
	{
		if ( _data[_current] == 0f && _time[_current] == 0f )
			_samples++;
		else
			_total -= _data[_current];

		_total += value;
		_data[_current] = value;
		_time[_current] = timeNow;

		while ( timeNow - _time[_oldest] > _timeWindow )
		{
			if ( _time[_oldest] > 0f )
			{
				_total -= _data[_oldest];
				_data[_oldest] = 0f;
				_time[_oldest] = 0f;
				_samples--;
			}
			_oldest++;
			if ( _oldest >= _data.Length ) _oldest = 0;
		}

		_current++;
		_average = _total / _samples;
		if ( _current >= _data.Length ) _current = 0;
	}
}
