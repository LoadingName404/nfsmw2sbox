using System;

namespace MWHandling;

/// <summary>
/// Remuestreo de alta calidad (sinc con ventana de Blackman, 16 coeficientes, 256 fases) de la frecuencia de
/// la grabación a la de salida, aplicando también el pitch. Así el SoundStream de s&box recibe audio ya a
/// 48 kHz con pitch 1 y no lo vuelve a remuestrear (su remuestreo de 24 kHz daba un sonido áspero, "de 8 bits").
/// </summary>
public sealed class SincResampler
{
	public const int OutputRate = 48000;

	const int HalfTaps = 8;
	const int Taps = HalfTaps * 2;
	const int Phases = 256;
	static readonly float[] Table = BuildTable();

	readonly Func<short[], int> _source;
	readonly short[] _pull = new short[1024];
	float[] _buf = new float[4096];
	int _count;      // muestras válidas en _buf
	double _pos;     // posición de lectura (en muestras de origen) dentro de _buf

	public int SourceRate { get; }

	/// <param name="source">Rellena el arreglo con muestras de origen y devuelve cuántas escribió (0 = nada).</param>
	public SincResampler( int sourceRate, Func<short[], int> source )
	{
		SourceRate = sourceRate;
		_source = source;
		_count = HalfTaps; // silencio inicial para la ventana
		_pos = HalfTaps;
	}

	static float[] BuildTable()
	{
		var t = new float[(Phases + 1) * Taps];
		for ( int p = 0; p <= Phases; p++ )
		{
			double frac = (double)p / Phases;
			double sum = 0;
			for ( int k = 0; k < Taps; k++ )
			{
				double x = k - (HalfTaps - 1) - frac; // distancia a la muestra k
				double sinc = Math.Abs( x ) < 1e-9 ? 1.0 : Math.Sin( Math.PI * x ) / (Math.PI * x);
				double wpos = (x + HalfTaps) / (2.0 * HalfTaps); // 0..1
				double win = 0.42 - 0.5 * Math.Cos( 2 * Math.PI * wpos ) + 0.08 * Math.Cos( 4 * Math.PI * wpos );
				double v = sinc * Math.Max( win, 0 );
				t[p * Taps + k] = (float)v;
				sum += v;
			}
			for ( int k = 0; k < Taps; k++ ) t[p * Taps + k] = (float)(t[p * Taps + k] / sum);
		}
		return t;
	}

	bool Fill( int needed )
	{
		while ( _count < needed )
		{
			int n = _source( _pull );
			if ( n <= 0 ) return false;
			if ( _count + n > _buf.Length ) Array.Resize( ref _buf, Math.Max( _buf.Length * 2, _count + n ) );
			for ( int i = 0; i < n; i++ ) _buf[_count + i] = _pull[i];
			_count += n;
		}
		return true;
	}

	/// <summary>Escribe <paramref name="dest"/>.Length muestras de salida a 48 kHz con el pitch dado.</summary>
	public void Process( Span<short> dest, float pitch, float gain = 1f )
	{
		double step = (double)SourceRate * pitch / OutputRate;
		for ( int o = 0; o < dest.Length; o++ )
		{
			int i = (int)_pos;
			if ( !Fill( i + HalfTaps + 1 ) ) { dest.Slice( o ).Clear(); return; }

			double frac = _pos - i;
			int phase = (int)(frac * Phases);
			float a = (float)(frac * Phases - phase);
			int t0 = phase * Taps, t1 = t0 + Taps;
			int s = i - (HalfTaps - 1);
			float acc = 0f;
			for ( int k = 0; k < Taps; k++ )
			{
				float c = Table[t0 + k] + a * (Table[t1 + k] - Table[t0 + k]);
				acc += c * _buf[s + k];
			}
			dest[o] = (short)Math.Clamp( (int)MathF.Round( acc * gain ), -32768, 32767 );
			_pos += step;
		}

		// descartar lo ya consumido
		int drop = (int)_pos - HalfTaps;
		if ( drop > 2048 )
		{
			Array.Copy( _buf, drop, _buf, 0, _count - drop );
			_count -= drop;
			_pos -= drop;
		}
	}
}
