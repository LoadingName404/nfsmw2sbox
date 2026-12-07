using System;


/// <summary>
/// tCubic1D del juego (PC: tCubic1D::Update @ 006513c0, SetValDesired @ 00467a30, ClampDerivative @ 006512a0,
/// ClampSecondDerivative @ 006512f0). Curva cúbica de Hermite del valor actual (con su derivada) al deseado (con
/// derivada deseada) en <see cref="Duration"/> segundos. Con <see cref="Flags"/> ≠ 0 se vuelve a trazar en cada
/// Update mientras esté en estado 2 (lo que hace la cámara: pide un destino nuevo cada cuadro).
/// La derivada es respecto al parámetro t ∈ [0,1] de la curva, no por segundo (igual que el juego).
/// Layout PC: Val 0x0, dVal 0x4, ValDesired 0x8, dValDesired 0xC, A..D 0x10..0x1C, time 0x20, duration 0x24,
/// state 0x28, flags 0x2A.
/// </summary>
public sealed class MWCubic1D
{
	public float Val, dVal, ValDesired, dValDesired;
	float _a, _b, _c, _d;
	public float Time;
	public float Duration;
	public int State; // short en el juego (en .csx no hay conversión implícita de constantes a short)
	public int Flags;

	public MWCubic1D( int flags, float duration )
	{
		Flags = flags;
		Duration = duration;
	}

	public void SetValDesired( float v )
	{
		ValDesired = v;
		if ( v != Val ) State = 2;
	}

	/// <summary>Salta al destino (lo que el juego hace copiando ValDesired/dValDesired y poniendo el estado en 0).</summary>
	public void Snap()
	{
		Val = ValDesired;
		dVal = dValDesired;
		State = 0;
	}

	public void Update( float dT ) => Update( dT, 0f, 0f );

	public void Update( float dT, float maxD, float maxDD )
	{
		if ( State != 1 )
		{
			if ( State != 2 ) return;
			Time = 0f;
			if ( Flags == 0 ) State = 1;
			if ( maxD > 0f ) ClampDerivative( maxD );
			float diff = ValDesired - Val;
			_d = Val;
			_c = dVal;
			_a = (dValDesired + dVal) - (diff + diff);
			_b = (diff * 3f - dValDesired) - (dVal + dVal);
			if ( maxDD > 0f ) ClampSecondDerivative( maxDD );
		}

		if ( Duration <= 1e-05f ) Time = 1f;
		else Time = dT / Duration + Time;

		if ( Time > 1f )
		{
			Time = 1f;
			Val = ValDesired;
			dVal = dValDesired;
			State = 0;
		}

		float t = Time;
		Val = ((t * _a + _b) * t + _c) * t + _d;
		dVal = (_b + _b + t * _a * 3f) * t + _c;
	}

	void ClampDerivative( float max )
	{
		float inv = 1f / Duration;
		float t = inv * Duration;
		float d = ((_b + _b + t * _a * 3f) * t + _c) * inv;
		float ad = MathF.Abs( d );
		if ( max < ad ) dValDesired = (ad / d) * max * Duration;
	}

	void ClampSecondDerivative( float max )
	{
		float inv = 1f / Duration;
		float b2 = _b + _b;
		float d0 = (inv * 0f * _a * 6f + b2) * inv * inv;
		float ad0 = MathF.Abs( d0 );
		float d1 = (inv * Duration * _a * 6f + b2) * inv * inv;
		if ( max < ad0 ) d0 = (ad0 / d0) * max;
		if ( MathF.Abs( d1 ) <= max )
		{
			if ( ad0 <= max ) return;
		}
		else d1 = (MathF.Abs( d1 ) / d1) * max;
		float dd = Duration * Duration;
		d0 *= dd;
		_b = d0 * 0.5f;
		_a = (dd * d1 - d0) * 0.16666667f;
	}
}

/// <summary>tCubic3D: tres <see cref="MWCubic1D"/> (x en 0x0, y en 0x2C, z en 0x58).</summary>
public sealed class MWCubic3D
{
	public MWCubic1D X, Y, Z;

	public MWCubic3D( int flags, float duration )
	{
		X = new MWCubic1D( flags, duration );
		Y = new MWCubic1D( flags, duration );
		Z = new MWCubic1D( flags, duration );
	}

	public Vector3 Val => new Vector3( X.Val, Y.Val, Z.Val );

	/// <summary>FUN_00649cb0 (SetValDesired de los tres ejes).</summary>
	public void SetValDesired( Vector3 v )
	{
		X.SetValDesired( v.x );
		Y.SetValDesired( v.y );
		Z.SetValDesired( v.z );
	}

	public void SetDuration( float x, float y, float z )
	{
		X.Duration = x;
		Y.Duration = y;
		Z.Duration = z;
	}

	public void Snap()
	{
		X.Snap();
		Y.Snap();
		Z.Snap();
	}

	public void Update( float dT )
	{
		X.Update( dT );
		Y.Update( dT );
		Z.Update( dT );
	}
}

/// <summary>
/// tTable&lt;T&gt;::GetValue del juego (GetValue__t6tTable1ZfPff @ 0046f410 y sus variantes para bVector2/bVector4 y
/// para las entradas de 0xB0 bytes de la cámara). Igual que el juego: índice = ftol (trunca hacia cero), y si el
/// argumento queda un poco por debajo del mínimo interpola entre las dos primeras entradas con t = arg + 1.
/// </summary>
public static class MWCamTable
{
	/// <summary>Índice inferior de la mezcla (sin tuplas en .csx: Locate se separa en índice / fracción / exacto).</summary>
	static int LocateIndex( int count, float min, float max, float arg )
	{
		float f = (arg - min) * ((count - 1) / (max - min));
		int i = (int)f;
		if ( i < 0 ) return 0;
		if ( count - 1 <= i ) return count - 1;
		return i;
	}

	/// <summary>Fuera de la tabla: se usa el extremo tal cual.</summary>
	static bool LocateExact( int count, float min, float max, float arg )
	{
		int i = (int)((arg - min) * ((count - 1) / (max - min)));
		return i < 0 || count - 1 <= i;
	}

	static float LocateT( int count, float min, float max, float arg )
	{
		float f = (arg - min) * ((count - 1) / (max - min));
		int i = (int)f;
		float fi = i;
		if ( f < fi ) fi -= 1f;
		return f - fi;
	}

	public static float Get( float[] v, float min, float max, float arg )
	{
		int i = LocateIndex( v.Length, min, max, arg );
		if ( LocateExact( v.Length, min, max, arg ) ) return v[i];
		float t = LocateT( v.Length, min, max, arg );
		return v[i] * (1f - t) + v[i + 1] * t;
	}

	public static float[] Get( float[][] v, float min, float max, float arg )
	{
		int i = LocateIndex( v.Length, min, max, arg );
		bool exact = LocateExact( v.Length, min, max, arg );
		float t = exact ? 0f : LocateT( v.Length, min, max, arg );
		var r = new float[v[i].Length];
		for ( int k = 0; k < r.Length; k++ )
			r[k] = exact ? v[i][k] : v[i][k] * (1f - t) + v[i + 1][k] * t;
		return r;
	}
}

