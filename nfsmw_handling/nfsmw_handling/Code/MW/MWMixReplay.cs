using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Herramienta de validación: pasa por el NFSMixMap del port las entradas grabadas del juego real con
/// tools/mw_live.py (--log) y compara las salidas de cada objeto SFX con las que dio el juego.
/// Uso (run_csharp): <c>return MWMixReplay.Run( System.IO.File.ReadAllLines( "…/juego.jsonl" ) );</c>
/// Las entradas de eMM_MAIN se toman de la grabación si están ("main_ctl"); si no, las de MWMixer.
/// los eventos (envolventes) dependen del tiempo entre lecturas (0,5 s), así que pueden diferir un poco.
/// </summary>
public static class MWMixReplay
{
	sealed class Host : IMixHost
	{
		public readonly Dictionary<int, int[]> Out = new(), In = new();
		public readonly HashSet<int> Exists = new();
		public int[] GetPointerCallback( int nid )
		{
			int k = nid & unchecked((int)0xE0FFFFF0);
			if ( !Exists.Contains( k ) ) return NFSMixMap.g_DMIX_DummyInputBlock;
			return Out.TryGetValue( k, out var b ) ? b : null;
		}
		public void SetSFXOutCallback( int nid, int[] ptr ) { Out[nid & unchecked((int)0xE0FFFFF0)] = ptr; }
		public bool SetSFXInputCallback( int nid, int[] ptr )
		{
			int k = nid & unchecked((int)0xE0FFFFF0);
			if ( !Exists.Contains( k ) ) return false;
			In[k] = ptr;
			ptr[15] = 1;
			return true;
		}
		public int GetStateRefCount( int nstate ) => nstate is 0 or 2 ? 1 : 0;
	}


	static int Key( int type, int state, int num ) => type | (state << 16) | (num << 4);

	public static string Run( string[] lines, string mixmap = "data/sound/mixmap_mapoutput.json", float dt = 0.5f )
	{
		var doc = JsonDocument.Parse( FileSystem.Mounted.ReadAllText( mixmap ) );
		var wl = new List<int>();
		foreach ( var w in doc.RootElement.GetProperty( "Words" ).EnumerateArray() ) wl.Add( w.GetInt32() );

		var frames = new List<JsonElement>();
		foreach ( var l in lines ) if ( !string.IsNullOrWhiteSpace( l ) ) frames.Add( JsonDocument.Parse( l ).RootElement );
		if ( frames.Count == 0 ) return "sin lecturas";

		var host = new Host();
		host.Exists.Add( Key( 0x60000000, 0, 0 ) );
		host.Exists.Add( Key( 0x60000000, 0, 1 ) );
		foreach ( var p in frames[0].GetProperty( "sfxobj" ).EnumerateObject() ) host.Exists.Add( Key( 0x40000000, 2, int.Parse( p.Name ) ) );
		foreach ( var p in frames[0].GetProperty( "sfxctl" ).EnumerateObject() ) host.Exists.Add( Key( 0x60000000, 2, int.Parse( p.Name ) ) );
		if ( frames[0].TryGetProperty( "main_ctl", out var mc0 ) )
			foreach ( var p in mc0.EnumerateObject() ) host.Exists.Add( Key( 0x60000000, 0, int.Parse( p.Name ) ) );

		var map = new NFSMixMap( wl.ToArray(), host );
		map.InitMixMap();
		NFSMixMap.g_DMIX_DummyInputBlock[15] = 1;

		// SFXCTL_MasterVol con AudioSettings::Default (como MWMixer)
		int mv = NFSMixShape.GetCurveOutput( NFSMixShape.SHAPE_UP_EQPWR, 32767, false );
		float f = mv / 32767f;
		int[] master = { (int)((1 - 0.8f * f) * 32767), (int)((1 - 0.8f * f) * 32767), (int)((1 - f) * 32767), (int)((1 - f) * 32767), (int)((1 - f) * 32767), (int)((1 - f) * 32767) };

		// --- etapas internas (si la grabación las trae): eventos del juego inyectados para aislar el resto
		var stage = new Dictionary<string, (double sum, int n, int max, int game, int port)>();
		void Acc( string k, int game, int port )
		{
			int d = Math.Abs( game - port );
			var v = stage.TryGetValue( k, out var x ) ? x : (0, 0, -1, 0, 0);
			stage[k] = (v.sum + d, v.n + 1, Math.Max( v.max, d ), d > v.max ? game : v.game, d > v.max ? port : v.port);
		}
		string Label( string kind, int off )
		{
			for ( int st = 0; st < map.m_pStateProcs.Length; st++ )
			{
				var sp = map.m_pStateProcs[st];
				if ( sp is null ) continue;
				for ( int i = 0; i < sp.MixCtlProcs.Count; i++ ) if ( kind == "mc" && sp.MixCtlProcs[i].S.Params == off ) return $"st{st} mc{i}";
				for ( int i = 0; i < sp.EvtProcs.Count; i++ ) if ( kind == "evt" && sp.EvtProcs[i].S.MapParms == off ) return $"st{st} evt{i}";
				for ( int i = 0; i < sp.SubProcs.Count; i++ ) if ( kind == "sub" && sp.SubProcs[i].S.MapParams == off ) return $"st{st} sub{i}";
				for ( int i = 0; i < sp.MasterProcs.Count; i++ ) if ( kind == "m" && sp.MasterProcs[i].S.MapParams == off ) return $"st{st} m{i}";
			}
			return null;
		}
		var labels = new Dictionary<string, string>();
		string L( string kind, int off ) { var k = kind + off; if ( !labels.TryGetValue( k, out var v ) ) labels[k] = v = Label( kind, off ); return v; }
		JsonElement curMixer = default;
		bool hasMixer = false;
		map.AfterEvents = m =>
		{
			if ( !hasMixer ) return;
			foreach ( var e in curMixer.GetProperty( "evt" ).EnumerateArray() )
			{
				int off = e[0].GetInt32();
				foreach ( var pe in m.m_pEvtMixCtlProc )
					if ( pe.S.MapParms == off )
					{
						var lab = L( "evt", off );
						if ( lab is not null ) Acc( "2 " + lab, e[1].GetInt32(), pe.U.output );
						pe.U.output = e[1].GetInt32();
						pe.U.qoutput = e[2].GetInt32();
						break;
					}
			}
		};

		var maxDiff = new Dictionary<string, (int diff, int slot, int game, int port, int frame)>();
		var sumAbs = new Dictionary<string, (double s, int n)>();
		for ( int fi = 0; fi < frames.Count; fi++ )
		{
			var fr = frames[fi];
			if ( host.Out.TryGetValue( Key( 0x60000000, 0, 0 ), out var mb ) ) for ( int i = 0; i < 6; i++ ) mb[i] = master[i];
			foreach ( var (kind, type) in new[] { ("sfxobj", 0x40000000), ("sfxctl", 0x60000000) } )
				foreach ( var p in fr.GetProperty( kind ).EnumerateObject() )
				{
					if ( !p.Value.TryGetProperty( "in", out var inp ) ) continue;
					if ( !host.Out.TryGetValue( Key( type, 2, int.Parse( p.Name ) ), out var blk ) ) continue;
					int i = 0;
					foreach ( var v in inp.EnumerateArray() ) { if ( i < 16 ) blk[i] = v.GetInt32(); i++; }
				}

			if ( fr.TryGetProperty( "main_ctl", out var mainCtl ) )
				foreach ( var p in mainCtl.EnumerateObject() )
				{
					if ( !host.Out.TryGetValue( Key( 0x60000000, 0, int.Parse( p.Name ) ), out var blk ) ) continue;
					int i = 0;
					foreach ( var v in p.Value.EnumerateArray() ) { if ( i < 16 ) blk[i] = v.GetInt32(); i++; }
				}

			hasMixer = fr.TryGetProperty( "mixer", out curMixer ) && curMixer.ValueKind == JsonValueKind.Object;
			map.ProcessMixMap( dt, hasMixer ? curMixer.GetProperty( "cam" ).GetInt32() : 0 );
			if ( fi < 2 ) continue; // primeras lecturas: el estado previo del port arranca vacío

			if ( hasMixer )
			{
				foreach ( var e in curMixer.GetProperty( "mixctl" ).EnumerateArray() )
				{
					int off = e[0].GetInt32();
					var lab = L( "mc", off );
					if ( lab is null ) continue;
					foreach ( var pm in map.m_pMixCtlProc ) if ( pm.S.Params == off ) { Acc( "1 " + lab, e[1].GetInt32(), pm.U.CmpdBOut[0] ); break; }
				}
				foreach ( var e in curMixer.GetProperty( "sub" ).EnumerateArray() )
				{
					int off = e[0].GetInt32();
					var lab = L( "sub", off );
					if ( lab is null ) continue;
					foreach ( var ps in map.m_pSubChProc ) if ( ps.S.MapParams == off ) { Acc( "3 " + lab, e[1].GetInt32(), ps.U.Output[0] ); break; }
				}
				foreach ( var e in curMixer.GetProperty( "master" ).EnumerateArray() )
				{
					int off = e[0].GetInt32();
					var lab = L( "m", off );
					if ( lab is null ) continue;
					foreach ( var pm in map.m_pMasterChProc ) if ( pm.S.MapParams == off ) { Acc( "4 " + lab, e[1].GetInt32(), pm.U.Output[0] ); break; }
				}
			}

			foreach ( var p in fr.GetProperty( "sfxobj" ).EnumerateObject() )
			{
				if ( !p.Value.TryGetProperty( "out", out var gout ) ) continue;
				if ( !host.In.TryGetValue( Key( 0x40000000, 2, int.Parse( p.Name ) ), out var blk ) ) continue;
				string name = p.Value.GetProperty( "name" ).GetString();
				int s = 0;
				foreach ( var gv in gout.EnumerateArray() )
				{
					int port = (short)((blk[s >> 1] >> ((s & 1) << 4)) & 0xFFFF);
					int game = gv.GetInt32();
					int d = Math.Abs( port - game );
					if ( game != 0 || port != 0 )
					{
						var k = $"{p.Name} {name} [{s}]";
						if ( !maxDiff.TryGetValue( k, out var m ) || d > m.diff ) maxDiff[k] = (d, s, game, port, fi);
						var sa = sumAbs.TryGetValue( k, out var x ) ? x : (0, 0);
						sumAbs[k] = (sa.s + d, sa.n + 1);
					}
					s++;
				}
			}
		}

		var lines2 = new List<string>();
		if ( stage.Count > 0 )
		{
			lines2.Add( "ETAPAS INTERNAS (1 control dB, 2 evento, 3 subcanal dB, 4 maestro dB); solo las que difieren (media > 2):" );
			var keys = new List<string>( stage.Keys );
			keys.Sort( string.CompareOrdinal );
			int ok = 0;
			foreach ( var k in keys )
			{
				var v = stage[k];
				if ( v.sum / v.n <= 2 ) { ok++; continue; }
				lines2.Add( $"  {k,-14} media {v.sum / v.n,7:F0}  máx {v.max,6} (juego {v.game}, port {v.port})" );
			}
			lines2.Add( $"  ({ok} elementos coinciden)" );
		}
		lines2.Add( $"{frames.Count} lecturas. Salidas por objeto: diferencia media / máxima (juego vs port en el cuadro de la máxima)" );
		foreach ( var kv in maxDiff )
		{
			var sa = sumAbs[kv.Key];
			lines2.Add( $"{kv.Key,-24} media {sa.s / sa.n,7:F0}  máx {kv.Value.diff,6} (juego {kv.Value.game}, port {kv.Value.port}, lectura {kv.Value.frame})" );
		}
		return string.Join( "\n", lines2 );
	}
}
