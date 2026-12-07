using System;
using System.Collections.Generic;

// Intérprete de módulos AEMS de NFS:MW (tarea 02). Los módulos (CAR_TRANNY, FX_SKID, FX_WIND...) son código x86 dentro
// de cada .abk: un grafo de primitivas compilado (copia valores entre nodos y llama a sndaemsfuncs). tools/aems_sim.py
// decodifica ese x86 a un programa (cargar / sumar / guardar una palabra de la instancia, llamar a la primitiva de un
// nodo) y lo exporta con la memoria inicial de la instancia y los campos tipados de cada nodo (aems_<módulo>.json).
// Aquí se ejecuta igual que el juego, con las primitivas portadas de saems.c (nfsmw-main/.../snd/9/source/library/cmn).
// Corre cada TimerPeriodMs (Snd::gVariableTimerPeriod = 20 ms en PC). Los reproductores (updateplayer) usan MWSndVoice.
// APROXIMACIÓN: de los parámetros del reproductor solo se aplican pitch (tipo 0, 0x1000 = 1) y volumen (tipo 2,
// 0..0x7FFF); azimut, reverb, pasa bajos/altos y nivel seco no tienen equivalente en SoundHandle.

/// <summary>aems_&lt;módulo&gt;.json (tools/aems_sim.py export).</summary>
public sealed class MWAemsModuleData
{
	public string Module { get; set; }
	/// <summary>Clase Csis del módulo (FX_SKID, CAR_SWTN...).</summary>
	public string Class { get; set; }
	/// <summary>Byte de ClassDestructorSettings.triggered (-1 si el módulo no tiene destructor de clase).</summary>
	public int DestructorAddr { get; set; } = -1;
	public float TimerPeriodMs { get; set; }
	public int ClassBase { get; set; }
	public List<int> Mem { get; set; }
	public List<List<int>> Program { get; set; }
	public List<MWAemsNode> Nodes { get; set; }
}

/// <summary>Un nodo del grafo: campos de su estado (saems.c / aemsdef.h) con los nombres genéricos del JSON.</summary>
public sealed class MWAemsNode
{
	public string Type { get; set; }
	public int Addr { get; set; }
	public int N { get; set; }
	public int I { get; set; }
	public int Off { get; set; }
	public int B { get; set; }
	public int B2 { get; set; }
	public float F { get; set; }
	public float F2 { get; set; }
	public float F3 { get; set; }
	public float F4 { get; set; }
	public int Min { get; set; }
	public int Max { get; set; }
	public List<int> Ints { get; set; }
	public List<float> Floats { get; set; }
	public List<int> Samples { get; set; }

	// estado del reproductor (PLAYERSETTINGS)
	public int Kind;
	public int PrevCtl;
	public int Playing = -1;
	public bool Paused;
	public MWSndVoice Voice;

	/// <summary>Copia del estado para una instancia nueva (cada `new Csis::Clase` arranca con los datos del módulo).</summary>
	public MWAemsNode Copy()
	{
		return new MWAemsNode { Type = Type, Addr = Addr, N = N, I = I, Off = Off, B = B, B2 = B2, F = F, F2 = F2, F3 = F3, F4 = F4,
			Min = Min, Max = Max, Ints = Ints, Floats = Floats, Samples = Samples };
	}
}

public sealed class MWAemsRuntime
{
	const int K_CLASSDATA = 1, K_TABLE = 2, K_SCALE2 = 3, K_SCALE = 4, K_ADD = 5, K_ADDMAX = 6, K_SUBTRACTMIN = 7,
		K_MUX = 8, K_RAMP = 9, K_RANGETRIG = 10, K_DELAYTRIG = 11, K_STATEGEN = 12, K_ENVELOPE = 13, K_OSCILLATOR = 14,
		K_PLAYER = 15, K_RANDOMSHUFFLE = 16, K_MERGE = 17, K_DIVIDE = 18, K_RANDOM = 19, K_CLASSDESTRUCTOR = 20,
		K_DESTROY = 21, K_MAX = 22, K_COUNTER = 23, K_DELAYLINE = 24;

	MWAemsModuleData _d;
	int[] _mem;
	int[] _op;
	int[] _arg;
	int[] _arg2;
	List<MWAemsNode> _nodes;
	MWCarSound _car;

	/// <summary>
	/// La instancia se destruyó (updatedestroy): el juego la ve con GetRefCount() &lt; 2 y la borra. Sus voces ya pararon.
	/// </summary>
	public bool Finished { get; private set; }
	float _period;
	float _acc;
	List<MWSndSample> _bank;

	public List<MWAemsNode> Players { get; private set; } = new List<MWAemsNode>();
	public string Name => _d.Module;

	/// <param name="bank">muestras del .abk del módulo (WAV de 48 kHz), en el orden de abk.patches.</param>
	public MWAemsRuntime( MWAemsModuleData d, List<MWSndSample> bank, MWCarSound car )
	{
		Setup( d, bank );
		_car = car;
		foreach ( var p in Players ) car.AddVoice( p.Voice );
	}

	/// <summary>Sin MWCarSound (tarea 05, roce): las voces de los reproductores quedan en <see cref="Players"/>.</summary>
	public MWAemsRuntime( MWAemsModuleData d, List<MWSndSample> bank )
	{
		Setup( d, bank );
	}

	void Setup( MWAemsModuleData d, List<MWSndSample> bank )
	{
		_d = d;
		_bank = bank;
		_mem = d.Mem.ToArray();
		_period = d.TimerPeriodMs > 0f ? d.TimerPeriodMs : 20f;
		_op = new int[d.Program.Count];
		_arg = new int[d.Program.Count];
		_arg2 = new int[d.Program.Count];
		for ( int i = 0; i < d.Program.Count; i++ )
		{
			_op[i] = d.Program[i][0];
			_arg[i] = d.Program[i][1];
			if ( d.Program[i].Count > 2 ) _arg2[i] = d.Program[i][2];
		}
		_nodes = new List<MWAemsNode>();
		foreach ( var src in d.Nodes ) _nodes.Add( src.Copy() );
		foreach ( var n in _nodes )
		{
			n.Kind = KindOf( n.Type );
			if ( n.Kind == K_PLAYER )
			{
				n.Voice = new MWSndVoice();
				Players.Add( n );
			}
		}
	}

	static int KindOf( string t )
	{
		if ( t == "classdata" ) return K_CLASSDATA;
		if ( t == "table" ) return K_TABLE;
		if ( t == "scale2" ) return K_SCALE2;
		if ( t == "scale" ) return K_SCALE;
		if ( t == "add" ) return K_ADD;
		if ( t == "addmax" ) return K_ADDMAX;
		if ( t == "subtractmin" ) return K_SUBTRACTMIN;
		if ( t == "mux" ) return K_MUX;
		if ( t == "ramp" ) return K_RAMP;
		if ( t == "rangetrig" ) return K_RANGETRIG;
		if ( t == "delaytrig" ) return K_DELAYTRIG;
		if ( t == "stategen" ) return K_STATEGEN;
		if ( t == "envelope" ) return K_ENVELOPE;
		if ( t == "oscillator" ) return K_OSCILLATOR;
		if ( t == "player" ) return K_PLAYER;
		if ( t == "randomshuffle" ) return K_RANDOMSHUFFLE;
		if ( t == "merge" ) return K_MERGE;
		if ( t == "divide" ) return K_DIVIDE;
		if ( t == "random" ) return K_RANDOM;
		if ( t == "classdestructor" ) return K_CLASSDESTRUCTOR;
		if ( t == "destroy" ) return K_DESTROY;
		if ( t == "max" ) return K_MAX;
		if ( t == "counter" ) return K_COUNTER;
		if ( t == "delayline" ) return K_DELAYLINE;
		return 0;
	}

	/// <summary>Valor i de los datos de la clase Csis (CAR_TRANNY: car_class, Magnitude, VOL, AZIMUTH, ...).</summary>
	public void SetClass( int i, int v ) { _mem[_d.ClassBase + i] = v; }

	/// <summary>
	/// ~Csis::Clase → Class::Release: dispara el destructor de clase del módulo (el grafo suele soltar la muestra y
	/// llamar a updatedestroy). Sin destructor la instancia se destruye ya.
	/// </summary>
	public void Release()
	{
		if ( Finished ) return;
		if ( _d.DestructorAddr >= 0 ) W( _d.DestructorAddr, 1 );
		else Destroy();
	}

	/// <summary>SNDAEMSI_updatedestroy: para los reproductores y saca la instancia.</summary>
	void Destroy()
	{
		Finished = true;
		foreach ( var p in Players )
		{
			p.Voice.Stop();
			p.Playing = -1;
			if ( _car != null ) _car.RemoveVoice( p.Voice );
		}
	}

	/// <summary>Avanza el temporizador de AEMS: un paso del grafo cada TimerPeriodMs.</summary>
	public void Update( float dt )
	{
		if ( Finished ) return;
		_acc = MathF.Min( _acc + dt * 1000f, _period * 10f );
		while ( _acc >= _period && !Finished )
		{
			_acc -= _period;
			Tick();
		}
	}

	int M( int byteAddr ) => _mem[byteAddr >> 2];
	void W( int byteAddr, int v ) { _mem[byteAddr >> 2] = v; }

	/// <summary>SNDI_ftoiround.</summary>
	static int Ftoi( float v ) => (int)MathF.Floor( v + 0.5f );

	public void Tick()
	{
		// códigos de tools/aems_sim.py: 0 load, 1 add, 2 store, 3 llamada, 4 sub, 5 imul, 6 mov ecx, 7 mín, 8 máx,
		// 9 mov byte [esi+d], imm
		int eax = 0, ecx = 0;
		for ( int i = 0; i < _op.Length; i++ )
		{
			int op = _op[i];
			if ( op == 0 ) eax = _mem[_arg[i]];
			else if ( op == 1 ) eax += _mem[_arg[i]];
			else if ( op == 2 ) _mem[_arg[i]] = eax;
			else if ( op == 3 ) eax = Run( _nodes[_arg[i]] );
			else if ( op == 4 ) eax -= _mem[_arg[i]];
			else if ( op == 5 ) eax *= _mem[_arg[i]];
			else if ( op == 6 ) ecx = _mem[_arg[i]];
			else if ( op == 7 ) { if ( ecx < eax ) eax = ecx; }
			else if ( op == 8 ) { if ( ecx > eax ) eax = ecx; }
			else if ( op == 9 ) SetU8( _arg[i], _arg2[i] );
			if ( Finished ) return;
		}
		foreach ( var p in Players ) ApplyPlayer( p );
	}

	int Run( MWAemsNode n )
	{
		int s = n.Addr;
		int k = n.Kind;
		if ( k == K_CLASSDATA ) return M( s + 0x14 );
		if ( k == K_CLASSDESTRUCTOR )
		{
			// SNDAEMSI_UpdateClassDestructor: devuelve triggered y lo borra
			int v = M( s + 0x10 );
			W( s + 0x10, 0 );
			return v;
		}
		if ( k == K_DESTROY )
		{
			if ( M( s + 0xC ) != 0 ) Destroy();
			return 0;
		}
		if ( k == K_MAX )
		{
			int o = M( s + 4 );
			for ( int j = 1; j < n.N; j++ ) { int v = M( s + 4 + 4 * j ); if ( v > o ) o = v; }
			return o;
		}
		if ( k == K_COUNTER ) return Counter( n, s );
		if ( k == K_DELAYLINE ) return DelayLine( n, s );
		if ( k == K_TABLE ) return Table( n, s );
		if ( k == K_SCALE2 ) return Ftoi( (float)M( s + 4 ) * (float)M( s + 8 ) * n.F );
		if ( k == K_SCALE )
		{
			float o = M( s + 8 );
			for ( int j = 1; j < n.N; j++ ) o *= M( s + 8 + 4 * j );
			return Ftoi( o * n.F );
		}
		if ( k == K_ADD )
		{
			int o = M( s + 4 );
			for ( int j = 1; j < n.N; j++ ) o += M( s + 4 + 4 * j );
			return o;
		}
		if ( k == K_ADDMAX )
		{
			int o = M( s + 8 );
			for ( int j = 1; j < n.N; j++ ) o += M( s + 8 + 4 * j );
			return o > n.I ? n.I : o;
		}
		if ( k == K_SUBTRACTMIN )
		{
			int o = M( s + 4 ) - M( s + 8 );
			return o < n.I ? n.I : o;
		}
		if ( k == K_MUX )
		{
			int c = M( s + 4 );
			if ( c <= 0 || c > n.N ) return 0;
			return M( s + 4 + 4 * c );
		}
		if ( k == K_RAMP ) return Ramp( n, s );
		if ( k == K_RANGETRIG ) return RangeTrig( n, s );
		if ( k == K_DELAYTRIG ) return DelayTrig( n, s );
		if ( k == K_STATEGEN )
		{
			for ( int j = 0; j < n.N; j++ )
			{
				if ( M( s + n.Off + 4 * j ) != 0 ) { W( s + 4, M( s + 8 + 4 * j ) ); break; }
			}
			return M( s + 4 );
		}
		if ( k == K_ENVELOPE ) return Envelope( n, s );
		if ( k == K_OSCILLATOR ) return Oscillator( n, s );
		if ( k == K_PLAYER ) return Player( n, s );
		if ( k == K_DIVIDE )
		{
			int b = M( s + 4 );
			return b != 0 ? M( s ) / b : 0;
		}
		if ( k == K_RANDOM )
		{
			// APROXIMACIÓN: iSNDrandom (generador de AEMS) reemplazado por System.Random
			if ( M( s + 0xC ) == 0 ) return M( s + 8 );
			int range = M( s + 4 );
			int o = (range > 0 ? _rnd.Next( 32768 ) % range : 0) + M( s );
			W( s + 8, o );
			return o;
		}
		if ( k == K_RANDOMSHUFFLE ) return RandomShuffle( n, s );
		if ( k == K_MERGE )
		{
			// SNDAEMSI_updatemerge: 1 si alguna entrada (desde +4) disparó
			for ( int j = 0; j < n.N; j++ ) if ( M( s + 4 + 4 * j ) != 0 ) return 1;
			return 0;
		}
		return 0;
	}

	/// <summary>SNDAEMSI_updatetable (prev/salida en la memoria de la instancia; tabla en Ints, Min/Max, F = resolución).</summary>
	int Table( MWAemsNode n, int s )
	{
		int inp = M( s + 0xC );
		if ( inp != M( s + 4 ) )
		{
			W( s + 4, inp );
			int ia = Math.Clamp( inp, n.Min, n.Max ) - n.Min;
			int count = n.Ints.Count;
			int o;
			if ( n.F == 1.0f ) o = n.Ints[Math.Clamp( ia, 0, count - 1 )];
			else
			{
				float fi = ia * n.F;
				int a = (int)fi;
				float fr = fi - a;
				int b = a + 1;
				if ( b >= count ) b = count - 1;
				a = Math.Clamp( a, 0, count - 1 );
				float ea = n.Ints[a], eb = n.Ints[b];
				o = Ftoi( fr * (eb - ea) + ea );
			}
			W( s + 8, o );
		}
		return M( s + 8 );
	}

	/// <summary>SNDAEMSI_updateramp (F = currentvalue, F2 = delta; prevtarget/prevduration en la memoria).</summary>
	int Ramp( MWAemsNode n, int s )
	{
		int dur = M( s + 0x10 ), scale = M( s + 0x14 ), tgt = M( s + 0x18 );
		if ( (float)tgt == n.F ) return tgt;
		if ( tgt != M( s + 8 ) || dur != M( s + 0xC ) )
		{
			W( s + 8, tgt );
			W( s + 0xC, dur );
			if ( dur <= 0 ) { n.F = tgt; return tgt; }
			n.F2 = (tgt - n.F) * _period / dur * 0.00024414063f;
		}
		n.F += n.F2 * scale;
		if ( n.F2 >= 0f ) { if ( n.F > tgt ) n.F = tgt; }
		else if ( n.F < tgt ) n.F = tgt;
		return Ftoi( n.F );
	}

	/// <summary>SNDAEMSI_updaterangetrig (Ints = tripgte, triplte, resetgte, resetlte; B = hastripped).</summary>
	int RangeTrig( MWAemsNode n, int s )
	{
		int inp = M( s + 0x14 );
		if ( inp >= n.Ints[0] && inp <= n.Ints[1] )
		{
			if ( n.B == 0 ) { n.B = 1; return 1; }
		}
		else if ( inp >= n.Ints[2] && inp <= n.Ints[3] ) n.B = 0;
		return 0;
	}

	// bytes y medias palabras de la memoria de la instancia (little endian, como en x86)
	int U8( int a ) => (_mem[a >> 2] >> ((a & 3) * 8)) & 0xFF;
	int U16( int a ) => (_mem[a >> 2] >> ((a & 2) * 8)) & 0xFFFF; // a par
	void SetU8( int a, int v )
	{
		int sh = (a & 3) * 8;
		_mem[a >> 2] = (_mem[a >> 2] & ~(0xFF << sh)) | ((v & 0xFF) << sh);
	}
	void SetU16( int a, int v )
	{
		int sh = (a & 2) * 8;
		_mem[a >> 2] = (_mem[a >> 2] & ~(0xFFFF << sh)) | ((v & 0xFFFF) << sh);
	}

	Random _rnd = new Random();

	/// <summary>
	/// SNDAEMSI_updaterandomshuffle (tarea 05, FX_Scrape): baraja sin repetir. RANDOMSHUFFLESETTINGS en la memoria:
	/// +0 inputoffset (u16), +2 tamaño de entrada, +3 avoidrepeat (s8), +4 minvalue, +8 numbersetindex (u16),
	/// +0xA range (u16), +0xC outputcurrent, +0x10 conjunto (u8 o u16). APROXIMACIÓN: iSNDrandom → System.Random.
	/// </summary>
	int RandomShuffle( MWAemsNode n, int s )
	{
		int off = U16( s );
		if ( M( s + off ) == 0 ) return M( s + 0xC );
		int size = U8( s + 2 );
		int avoid = (sbyte)U8( s + 3 );
		int idx = U16( s + 8 ), rng = U16( s + 0xA );
		int span = rng - idx - avoid;
		int swap = (span > 0 ? _rnd.Next( span ) : 0) + idx;
		int o;
		if ( size == 1 )
		{
			o = U8( s + 0x10 + swap );
			SetU8( s + 0x10 + swap, U8( s + 0x10 + idx ) );
			SetU8( s + 0x10 + idx, o );
		}
		else
		{
			o = U16( s + 0x10 + 2 * swap );
			SetU16( s + 0x10 + 2 * swap, U16( s + 0x10 + 2 * idx ) );
			SetU16( s + 0x10 + 2 * idx, o );
		}
		idx++;
		o += M( s + 4 );
		if ( idx >= rng ) { idx = 0; avoid = 1; }
		else avoid = 0;
		SetU16( s + 8, idx );
		SetU8( s + 3, avoid );
		W( s + 0xC, o );
		return o;
	}

	/// <summary>SNDAEMSI_updatecounter (min, max, value en memoria; B = direction; triggered +0x10, override +0x14).</summary>
	int Counter( MWAemsNode n, int s )
	{
		int mn = M( s ), mx = M( s + 4 ), ov = M( s + 0x14 );
		if ( ov >= mn && ov <= mx ) return ov;
		int v = M( s + 8 );
		if ( M( s + 0x10 ) > 0 )
		{
			v += n.B;
			if ( v > mx ) v = mn;
			else if ( v < mn ) v = mx;
			W( s + 8, v );
		}
		return v;
	}

	/// <summary>
	/// SNDAEMSI_updatedelayline: Off = inputoffset, N = maxslots; inputslot/outputslot (u16 en +4/+6), prevdelaytime (+8)
	/// y la línea (desde +0xC) en la memoria; entradas (valor, tiempo en ms) en +Off.
	/// </summary>
	int DelayLine( MWAemsNode n, int s )
	{
		int ins = U16( s + 4 ), outs = U16( s + 6 );
		int dt = M( s + n.Off + 4 );
		if ( dt != M( s + 8 ) )
		{
			W( s + 8, dt );
			if ( dt < 0 ) { dt = 0; W( s + n.Off + 4, 0 ); }
			int k = (int)(dt / _period + 0.5f);
			if ( k >= n.N ) k = n.N - 1;
			ins = outs + k;
		}
		if ( ins >= n.N ) ins -= n.N;
		if ( outs >= n.N ) outs = 0;
		W( s + 0xC + 4 * ins, M( s + n.Off ) );
		int o = M( s + 0xC + 4 * outs );
		SetU16( s + 4, ins + 1 );
		SetU16( s + 6, outs + 1 );
		return o;
	}

	/// <summary>SNDAEMSI_updatedelaytrig (F = curtime en ms).</summary>
	int DelayTrig( MWAemsNode n, int s )
	{
		if ( M( s + 8 ) != 0 ) n.F = 0f;
		if ( n.F >= 0f )
		{
			if ( n.F >= M( s + 0xC ) ) { n.F = -1f; return 1; }
			n.F += _period;
		}
		return 0;
	}

	/// <summary>
	/// SNDAEMSI_updateenvelope. B = prevcontrol, B2 = cursegment, F = segmentremaining, F2 = delta, F3 = outputvalue,
	/// N = numsegments, I = releasesegment, F4 = initialvalue, Floats = (duración, objetivo) por segmento.
	/// </summary>
	int Envelope( MWAemsNode n, int s )
	{
		int ctl = M( s + n.Off );
		if ( ctl == 1 && n.B == 0 )
		{
			n.F3 = n.F4;
			n.B2 = 0;
			EnvProgram( n );
		}
		else if ( ctl == 3 && n.B != 3 && n.B2 < n.I )
		{
			n.B2 = n.I;
			EnvProgram( n );
		}
		else if ( (ctl == 1 || ctl == 3) && n.B2 < n.N )
		{
			n.F -= _period;
			if ( n.F <= 0f )
			{
				n.F3 = n.Floats[n.B2 * 2 + 1];
				n.B2++;
				if ( n.B2 < n.N ) EnvProgram( n );
				else n.F3 = 0f;
			}
			else n.F3 += n.F2;
		}
		else if ( ctl != 2 ) n.F3 = 0f;
		n.B = ((ctl + 128) & 0xFF) - 128; // (signed char)
		return Ftoi( n.F3 );
	}

	void EnvProgram( MWAemsNode n )
	{
		float dur = n.Floats[n.B2 * 2];
		n.F = dur;
		n.F2 = dur != 0f ? (n.Floats[n.B2 * 2 + 1] - n.F3) / dur * _period : 0f;
	}

	/// <summary>SNDAEMSI_updateoscillator (N = forma de onda, F = porcentaje del ciclo; período/amplitud en memoria).</summary>
	int Oscillator( MWAemsNode n, int s )
	{
		int period = M( s + 8 ), amp = M( s + 0xC );
		if ( period <= 0 ) return 0;
		float inc = _period / period;
		while ( n.F >= 1f ) n.F -= 1f;
		float o;
		if ( n.N == 0 ) o = MathF.Sin( Ftoi( n.F * 1024f ) * (MathF.PI * 2f / 1024f) ) * amp; // iSNDsin: 1024 por vuelta
		else if ( n.N == 1 ) o = n.F >= 0.5f ? amp : 0f;
		else if ( n.N == 2 ) o = n.F * amp;
		else o = n.F < 0.5f ? n.F * 2f * amp : (1f - n.F) * 2f * amp;
		n.F += inc;
		return Ftoi( o );
	}

	/// <summary>SNDAEMSI_updateplayer: 0 parar, 1 tocar (o reanudar), 2 pausar; mientras suena devuelve 1.</summary>
	int Player( MWAemsNode n, int s )
	{
		int ctl = Math.Clamp( M( s + 0x18 ), 0, 2 );
		if ( ctl != n.PrevCtl )
		{
			if ( ctl == 0 )
			{
				if ( n.Playing >= 0 ) { n.Voice.Stop(); n.Playing = -1; }
			}
			else if ( ctl == 1 )
			{
				if ( n.Playing >= 0 ) n.Paused = false;
				else
				{
					int sel = Math.Clamp( M( s + 0x14 ), 0, n.Samples.Count - 1 );
					n.Playing = sel;
					n.Paused = false;
					n.Voice.Play( MWCarSound.At( _bank, n.Samples[sel] ), 0f, 1f );
				}
			}
			else if ( n.Playing >= 0 ) n.Paused = true;
			n.PrevCtl = ctl;
		}
		if ( ctl == 1 && n.Playing < 0 ) return 0;
		if ( ctl == 1 && !n.Voice.IsPlaying ) { n.Playing = -1; return 0; } // la muestra terminó (playerresetoutputs)
		return ctl == 1 ? 1 : ctl;
	}

	/// <summary>Entradas del reproductor → voz: tipo 0 pitch (0x1000 = 1, 0..0xFFFF), tipo 2 volumen (0..0x7FFF).</summary>
	void ApplyPlayer( MWAemsNode n )
	{
		if ( n.Playing < 0 ) return;
		int pitch = 0x1000, vol = 0x7FFF;
		for ( int j = 0; j < n.N; j++ )
		{
			int type = n.Ints[j];
			int v = M( n.Addr + 0x1C + 12 * j + 8 );
			if ( type == 0 ) pitch = Math.Clamp( v, 0, 0xFFFF );
			else if ( type == 2 ) vol = Math.Clamp( v, 0, 0x7FFF );
		}
		// pitch 0 = la muestra no avanza (silencio); SoundHandle no admite pitch 0
		n.Voice.Pitch = pitch / 4096f;
		n.Voice.Volume = n.Paused || pitch == 0 ? 0f : vol / 32767f;
	}

	public string Debug()
	{
		var parts = new List<string>();
		foreach ( var p in Players )
		{
			parts.Add( "[" + p.Addr + " sel " + p.Playing + " p " + p.Voice.Pitch.ToString( "0.000" ) + " v " + p.Voice.Volume.ToString( "0.000" ) + "]" );
		}
		return string.Join( " ", parts );
	}
}
