using System;

namespace MWHandling;

/// <summary>
/// GinsuSynthData (EAXSound/Ginsu/ginsudata.cpp): grabación de un motor barriendo RPM, con la posición de
/// cada ciclo de combustión. Los samples van comprimidos en bloques EA-XA de 19 bytes (32 muestras).
/// Las "frecuencias" del archivo están en RPM.
/// </summary>
public sealed class GinsuData
{
	static readonly float[,] XaFilter = { { 0f, 0.9375f, 1.796875f, 1.53125f }, { 0f, 0f, -0.8125f, -0.859375f } };
	static readonly float[,] XaTable = BuildTable();

	static float[,] BuildTable()
	{
		var t = new float[16, 16];
		for ( int shift = 0; shift < 13; shift++ )
		{
			for ( int n = 0; n < 16; n++ )
			{
				int nib = n < 8 ? n : n - 16;
				t[shift, n] = nib * (float)(1 << (12 - shift));
			}
		}
		return t;
	}

	public float MinFrequency { get; private set; }
	public float MaxFrequency { get; private set; }
	public int SampleRate { get; private set; }
	int _segCount, _cycleCount, _sampleCount;
	int[] _freqPos, _cyclePos;
	byte[] _data;
	int _sampleOffset;
	float _minPeriod;
	readonly float[] _sample = new float[32];
	int _currentBlock = -1;

	public static GinsuData Load( byte[] bytes )
	{
		if ( bytes.Length < 32 || bytes[0] != 'G' || bytes[1] != 'n' || bytes[2] != 's' || bytes[3] != 'u' || bytes[4] != '2' )
			throw new Exception( "no es un archivo GINSU v2" );

		var g = new GinsuData
		{
			MinFrequency = BitConverter.ToSingle( bytes, 8 ),
			MaxFrequency = BitConverter.ToSingle( bytes, 12 ),
			_segCount = BitConverter.ToInt32( bytes, 16 ),
			_cycleCount = BitConverter.ToInt32( bytes, 20 ),
			_sampleCount = BitConverter.ToInt32( bytes, 24 ),
			SampleRate = BitConverter.ToInt32( bytes, 28 ),
			_data = bytes,
		};
		int o = 32;
		g._freqPos = new int[g._segCount + 1];
		for ( int i = 0; i <= g._segCount; i++, o += 4 ) g._freqPos[i] = BitConverter.ToInt32( bytes, o );
		g._cyclePos = new int[g._cycleCount + 1];
		for ( int i = 0; i <= g._cycleCount; i++, o += 4 ) g._cyclePos[i] = BitConverter.ToInt32( bytes, o );
		g._sampleOffset = o;

		int minperiod = g._sampleCount;
		for ( int i = 0; i < g._cycleCount; i++ )
			minperiod = Math.Min( minperiod, g._cyclePos[i + 1] - g._cyclePos[i] );
		g._minPeriod = minperiod;
		return g;
	}

	static int IntRound( float x ) => x > 0f ? (int)(x + 0.5f) : (int)(x - 0.5f);
	static int IntFloor( float x ) { if ( x >= 0f ) return (int)x; int i = (int)x; return i == x ? i : i - 1; }
	static int IntCeil( float x ) { if ( x > 0f ) { int i = (int)x; return i == x ? i : i + 1; } return (int)x; }

	void DecodeBlock( int block )
	{
		int src = _sampleOffset + block * 0x13;
		_currentBlock = block;
		if ( src + 19 > _data.Length ) { Array.Clear( _sample ); return; }

		var d = _data;
		_sample[0] = (d[src] & 0xF0) + (sbyte)d[src + 1] * 0x100;
		_sample[1] = (d[src + 2] & 0xF0) + (sbyte)d[src + 3] * 0x100;
		int filt = d[src] & 0xF;
		float f0 = XaFilter[0, filt & 3];
		float f1 = XaFilter[1, filt & 3];
		int shift = d[src + 2] & 0xF;
		src += 4;

		int o = 2;
		for ( int i = 0; i < 15; i++ )
		{
			int s0 = d[src + i] >> 4;
			int s1 = d[src + i] & 0xF;
			_sample[o] = XaTable[shift, s0] + f0 * _sample[o - 1] + f1 * _sample[o - 2];
			_sample[o + 1] = XaTable[shift, s1] + f0 * _sample[o] + f1 * _sample[o - 1];
			o += 2;
		}
	}

	public int FrequencyToSample( float freq )
	{
		if ( _segCount < 1 ) return 0;
		if ( freq <= MinFrequency ) return _freqPos[0];
		if ( freq >= MaxFrequency ) return _freqPos[_segCount];
		float seg = _segCount * (freq - MinFrequency) / (MaxFrequency - MinFrequency);
		int i = IntFloor( seg );
		float a = seg - i;
		return IntRound( _freqPos[i] + a * (_freqPos[i + 1] - _freqPos[i]) );
	}

	public int CycleToSample( float cycle )
	{
		if ( _cycleCount < 1 ) return 0;
		if ( cycle <= 0f ) return _cyclePos[0];
		if ( cycle >= _cycleCount ) return _cyclePos[_cycleCount];
		int i = IntFloor( cycle );
		float a = cycle - i;
		return IntRound( _cyclePos[i] + a * (_cyclePos[i + 1] - _cyclePos[i]) );
	}

	public float CyclePeriod( float cycle )
	{
		if ( _cycleCount < 1 ) return 0f;
		float start, end;
		int i = IntFloor( cycle );
		if ( i < 1 )
		{
			if ( i < 0 ) { cycle = 0f; i = 0; }
			start = _cyclePos[1] - _cyclePos[0];
			end = (_cyclePos[2] - _cyclePos[0]) * 0.5f;
		}
		else if ( i >= _cycleCount - 1 )
		{
			if ( i >= _cycleCount ) { i = _cycleCount - 1; cycle = _cycleCount; }
			start = (_cyclePos[_cycleCount] - _cyclePos[_cycleCount - 2]) * 0.5f;
			end = _cyclePos[_cycleCount] - _cyclePos[_cycleCount - 1];
		}
		else
		{
			start = (_cyclePos[i + 1] - _cyclePos[i - 1]) * 0.5f;
			end = (_cyclePos[i + 2] - _cyclePos[i]) * 0.5f;
		}
		float a = cycle - i;
		return start + a * (end - start);
	}

	public float SampleToCycle( int sample )
	{
		if ( _cycleCount <= 0 ) return 0f;
		if ( sample <= _cyclePos[0] ) return 0f;
		if ( sample >= _cyclePos[_cycleCount] ) return _cycleCount;

		int low = 0, high = _cycleCount, guess;
		while ( true )
		{
			while ( true )
			{
				guess = low + IntFloor( (float)(sample - _cyclePos[low]) / (_cyclePos[high] - _cyclePos[low]) * (high - low) );
				guess = Math.Clamp( guess, 0, _cycleCount - 1 );
				if ( sample >= _cyclePos[guess] ) break;
				int newlow = guess - IntCeil( (_cyclePos[guess] - sample) / _minPeriod );
				high = guess;
				if ( newlow > low ) low = newlow;
			}
			if ( sample < _cyclePos[guess + 1] ) break;
			int newhigh = guess + IntCeil( (sample - _cyclePos[guess]) / _minPeriod ) + 1;
			low = guess + 1;
			if ( newhigh < high ) high = newhigh;
		}
		float s1 = _cyclePos[guess];
		float s2 = _cyclePos[guess + 1];
		return (sample - s1) / (s2 - s1) + guess;
	}

	public bool GetSamples( int start, int count, Span<short> dest )
	{
		if ( count <= 0 ) return true;
		if ( start < 0 || start + count - 1 >= _sampleCount ) { dest.Slice( 0, count ).Clear(); return false; }

		int block = start >> 5;
		if ( block != _currentBlock ) DecodeBlock( block );
		int index = start & 0x1F;
		for ( int i = 0; i < count; i++ )
		{
			dest[i] = (short)Math.Clamp( (int)_sample[index], -0x8000, 0x7FFF );
			if ( ++index == 0x20 )
			{
				DecodeBlock( _currentBlock + 1 );
				index = 0;
			}
		}
		return true;
	}
}

/// <summary>
/// GinsuSynthesis (EAXSound/Ginsu/ginsusynth.cpp): recorre la grabación hacia la posición de la frecuencia
/// pedida, saltando ciclos completos con un pequeño crossfade, y entrega paquetes de ~11 ms.
/// </summary>
public sealed class GinsuSynth
{
	const float NOJUMP_DURATION = 0.011f;
	const float PACKET_DURATION = 0.011f;
	const float OVERLAP_DURATION = 0.0005f;

	readonly GinsuData _data;
	readonly int _packetSize, _noJumpSize, _overlapSize;
	int _playbackPos, _currentPos, _targetPos, _packetCountdown, _noJumpRemaining;
	float _currentCycle;
	readonly short[] _buff = new short[256];

	public int SampleRate => _data.SampleRate;
	public int PacketSize => _packetSize;
	public GinsuData Data => _data;

	public GinsuSynth( GinsuData data, float startFreq )
	{
		_data = data;
		_noJumpSize = IntRound( data.SampleRate * NOJUMP_DURATION );
		_packetSize = IntRound( data.SampleRate * PACKET_DURATION );
		_overlapSize = IntRound( data.SampleRate * OVERLAP_DURATION );

		_playbackPos = data.FrequencyToSample( startFreq );
		_packetCountdown = 1;
		_noJumpRemaining = _noJumpSize;
		_currentPos = _playbackPos;
		_targetPos = _playbackPos;
		_currentCycle = data.SampleToCycle( _playbackPos );
	}

	static int IntRound( float x ) => x > 0f ? (int)(x + 0.5f) : (int)(x - 0.5f);
	static int IntFloor( float x ) { if ( x >= 0f ) return (int)x; int i = (int)x; return i == x ? i : i - 1; }
	static int IntCeil( float x ) { if ( x > 0f ) { int i = (int)x; return i == x ? i : i + 1; } return (int)x; }

	public void UpdateFrequency( float targetFreq, float latencyMs )
	{
		_targetPos = _data.FrequencyToSample( targetFreq );
		_packetCountdown = IntFloor( latencyMs * 0.09090909f ) + 1;
	}

	public float GetCurrentPitch() => _data.SampleRate / _data.CyclePeriod( _currentCycle + 0.5f );

	/// <summary>HandlePacketRelease: escribe el siguiente paquete; devuelve cuántas muestras escribió.</summary>
	public int NextPacket( Span<short> samples )
	{
		_currentCycle = _data.SampleToCycle( _currentPos );
		float change = (float)(_targetPos - _currentPos) / _packetCountdown;
		float jumpTime = 0f;
		int jumpDist = 0;

		if ( _noJumpRemaining < _packetSize )
		{
			float playbackCycle = _data.SampleToCycle( _playbackPos );
			float playbackRate = _packetSize / _data.CyclePeriod( playbackCycle );
			float currentRate = change / _data.CyclePeriod( _currentCycle );
			float posDiff = _currentCycle - playbackCycle;
			float rateDiff = currentRate - playbackRate;
			float nojumpTime = (float)_noJumpRemaining / _packetSize;
			float nojumpDist = posDiff + rateDiff * nojumpTime;
			float packetDist = posDiff + rateDiff;

			if ( IntFloor( nojumpDist ) != IntFloor( packetDist ) )
			{
				jumpDist = nojumpDist < packetDist ? IntCeil( nojumpDist ) : IntFloor( nojumpDist );
				jumpTime = (jumpDist - posDiff) / rateDiff;
			}
			else
			{
				float maxDist = IntCeil( MathF.Abs( rateDiff * 0.99999994f ) );
				if ( MathF.Abs( nojumpDist ) > maxDist )
				{
					jumpTime = nojumpTime;
					jumpDist = nojumpDist < 0f ? IntCeil( nojumpDist ) : IntFloor( nojumpDist );
				}
			}
		}

		if ( jumpDist == 0 ) jumpTime = 1f;

		int sampleCount = Math.Clamp( IntRound( jumpTime * _packetSize ), 0, _packetSize );
		_data.GetSamples( _playbackPos, sampleCount, samples );
		_playbackPos += sampleCount;
		_noJumpRemaining = Math.Max( _noJumpRemaining - sampleCount, 0 );

		if ( jumpDist != 0 )
		{
			var dest = samples.Slice( sampleCount );
			_data.GetSamples( _playbackPos, _overlapSize, dest );
			float cycle = _data.SampleToCycle( _playbackPos );
			_playbackPos = _data.CycleToSample( cycle + jumpDist );
			_data.GetSamples( _playbackPos, _overlapSize, _buff );

			float blend = 0f, step = 1f / _overlapSize;
			for ( int i = 0; i < _overlapSize; i++ )
			{
				dest[i] = (short)IntRound( dest[i] + blend * (_buff[i] - dest[i]) );
				blend += step;
			}

			sampleCount += _overlapSize;
			_playbackPos += _overlapSize;
			int count = _packetSize - sampleCount;
			_noJumpRemaining = _noJumpSize - _overlapSize;
			if ( count > 0 )
			{
				_data.GetSamples( _playbackPos, count, samples.Slice( sampleCount ) );
				sampleCount = _packetSize;
				_playbackPos += count;
				_noJumpRemaining -= count;
			}
		}

		_currentPos = IntRound( _currentPos + change );
		if ( _packetCountdown > 1 ) _packetCountdown--;
		return sampleCount;
	}
}
