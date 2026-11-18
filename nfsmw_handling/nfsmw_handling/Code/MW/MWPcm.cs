using System;
using System.Collections.Generic;

namespace MWHandling;

/// <summary>Muestra AEMS exportada por tools/make_sound.py (WAV PCM16 mono + puntos de loop del parche "PT").</summary>
public sealed class SampleInfo
{
	public string File { get; set; }
	public int Rate { get; set; }
	public int LoopStart { get; set; } = -1;
	public int LoopEnd { get; set; } = -1;
}

public sealed class PcmSample
{
	public short[] Pcm;
	public int Rate;
	public int LoopStart = -1;
	/// <summary>Última muestra del loop (inclusive), como la etiqueta 0x87.</summary>
	public int LoopEnd = -1;
	public bool IsLooped => LoopStart >= 0 && LoopEnd > LoopStart;
	public float Duration => Pcm.Length / (float)Rate;

	static readonly Dictionary<string, PcmSample> Cache = new();

	public static PcmSample Load( SampleInfo info )
	{
		if ( info is null || string.IsNullOrEmpty( info.File ) ) return null;
		if ( Cache.TryGetValue( info.File, out var cached ) ) return cached;
		var s = LoadWav( info.File );
		if ( s is null ) return null;
		s.LoopStart = info.LoopStart;
		s.LoopEnd = info.LoopEnd;
		Cache[info.File] = s;
		return s;
	}

	public static PcmSample Load( List<SampleInfo> bank, int index ) =>
		bank is not null && index >= 0 && index < bank.Count ? Load( bank[index] ) : null;

	/// <summary>Lee un WAV PCM16 mono.</summary>
	public static PcmSample LoadWav( string path )
	{
		if ( !FileSystem.Mounted.FileExists( path ) ) { Log.Warning( $"MWPcm: falta {path}" ); return null; }
		var b = FileSystem.Mounted.ReadAllBytes( path ).ToArray();
		int rate = BitConverter.ToInt32( b, 24 );
		int o = 12;
		while ( o + 8 <= b.Length )
		{
			string id = System.Text.Encoding.ASCII.GetString( b, o, 4 );
			int size = BitConverter.ToInt32( b, o + 4 );
			if ( id == "data" )
			{
				var pcm = new short[size / 2];
				Buffer.BlockCopy( b, o + 8, pcm, 0, pcm.Length * 2 );
				return new PcmSample { Pcm = pcm, Rate = rate };
			}
			o += 8 + size;
		}
		return null;
	}
}

/// <summary>
/// Un "canal" AEMS: reproduce una muestra (una vez, o en loop si el parche tiene loop) con volumen y pitch.
/// Igual que el motor: remuestreo propio (SincResampler) a 48 kHz y SoundStream con pitch 1 en s&box.
/// El stream se mantiene vivo; cuando no suena nada se escribe silencio sin remuestrear.
/// </summary>
public sealed class PcmVoice : IDisposable
{
	readonly SoundStream _stream = new( SincResampler.OutputRate, 1 );
	readonly short[] _out = new short[480];
	SoundHandle _handle;
	SincResampler _resampler;
	PcmSample _sample;
	int _pos;
	bool _stopLoop;
	bool _sourceDone;

	public float Volume { get; set; }
	public float Pitch { get; set; } = 1f;
	public bool Spatial { get; set; }
	public PcmSample Sample => _sample;

	/// <summary>Sonando (o con audio aún en cola).</summary>
	public bool IsPlaying => _sample is not null;

	public void Play( PcmSample sample, float volume, float pitch = 1f, bool loop = true )
	{
		if ( sample is null ) return;
		_sample = sample;
		_pos = 0;
		_stopLoop = !loop || !sample.IsLooped;
		_sourceDone = false;
		Volume = volume;
		Pitch = pitch;
		_resampler = new SincResampler( sample.Rate, Read );
	}

	/// <summary>Sale del loop y deja terminar la muestra (como un "key off").</summary>
	public void Release() => _stopLoop = true;

	public void Stop()
	{
		_sample = null;
		_resampler = null;
	}

	int Read( short[] dest )
	{
		var s = _sample;
		if ( s is null ) return 0;
		int end = !_stopLoop && s.IsLooped ? s.LoopEnd + 1 : s.Pcm.Length;
		int written = 0;
		while ( written < dest.Length )
		{
			if ( _pos >= end )
			{
				if ( !_stopLoop && s.IsLooped ) _pos = s.LoopStart;
				else break;
			}
			int n = Math.Min( dest.Length - written, end - _pos );
			Array.Copy( s.Pcm, _pos, dest, written, n );
			_pos += n;
			written += n;
		}
		if ( written == 0 ) _sourceDone = true;
		return written;
	}

	/// <summary>Mantiene la cola del stream llena (llamar cada cuadro).</summary>
	public void Update( Vector3 position, float bufferMs = 100f )
	{
		int target = (int)(bufferMs * 0.001f * SincResampler.OutputRate);
		int guard = 0;
		while ( _stream.QueuedSampleCount < target && guard++ < 64 )
		{
			if ( _resampler is not null && !_sourceDone )
				_resampler.Process( _out, Math.Clamp( Pitch, 0.05f, 4f ) );
			else
			{
				Array.Clear( _out );
				if ( _sourceDone ) Stop();
			}
			_stream.WriteData( new ReadOnlySpan<short>( _out ) );
		}

		if ( _handle is null || !_handle.IsValid() )
		{
			_handle = _stream.Play( Volume, 1f );
			MWAudio.Configure( _handle, Spatial );
		}
		_handle.Volume = Math.Max( Volume, 0f );
		_handle.Position = position;
	}

	public void Dispose()
	{
		_handle?.Stop( 0f );
		_stream.Dispose();
	}
}
