using System;
using System.Collections.Generic;

// Port del mezclador dinámico de NFS:MW: EAXSound/Dynamic_Mixer/NFSMixMap.cpp, NFSMixMapState.cpp, NFSMixMaster.cpp
// (NFSMixerDefines.hpp). El mapa (.mxb) se recorre como arreglo de int32 con desplazamientos en bytes, igual que el juego.
// Los punteros int* del juego se representan con DmxRef (arreglo + índice); los bloques de memoria con listas.
// La lógica sigue el decomp línea por línea; lo que cambia está marcado.

/// <summary>Puntero a int del juego: arreglo + índice.</summary>
public readonly struct DmxRef
{
	public readonly int[] A;
	public readonly int I;
	public DmxRef( int[] a, int i ) { A = a; I = i; }
	public bool IsNull => A is null;
	public int V { get => A[I]; set => A[I] = value; }
	public int this[int k] { get => A[I + k]; set => A[I + k] = value; }
}

/// <summary>Callbacks que el juego registra con NFSMixMap::AssignSFXCallbacks (EAXSound.cpp).</summary>
public interface IMixHost
{
	/// <summary>
	/// EAXSound::GetPointerCallback: bloque de entradas del objeto (SndBase::m_pOutPutBlock). null = el objeto existe pero
	/// aún no tiene bloque; <see cref="NFSMixMap.g_DMIX_DummyInputBlock"/> = el objeto no existe.
	/// </summary>
	int[] GetPointerCallback( int nid );
	/// <summary>EAXSound::SetSFXOutCallback.</summary>
	void SetSFXOutCallback( int nid, int[] block );
	/// <summary>EAXSound::SetSFXInputCallback: asigna el bloque de salidas del mezclador; devuelve si el estado está conectado.</summary>
	bool SetSFXInputCallback( int nid, int[] block );
	/// <summary>EAXSound::GetStateRefCount.</summary>
	int GetStateRefCount( int nstate );
}

public sealed class NFSMixMap
{
	// NFSMixerDefines.hpp / SFXObj_Enums.hpp
	public const int DMX_VOL = 0, DMX_PITCH = 1, DMX_FREQ = 2, DMX_AZIM = 3, DMX_DEPTH = 4;
	public const int DMENV_AR = 0, DMENV_ASR = 1, DMENV_ATR = 2, DMENV_LFO = 3;
	public const int DMIX_DEFAULT_CAM = 0, DMIX_NFS_BUMPER_CAM = 1, DMIX_NFS_INCAR_CAM = 2, DMIX_NFS_JUMP_CAM = 3,
		DMIX_NFS_NIS_CAM = 4, DMIX_NFS_COLLISION_CAM = 5;
	public const int eMM_AIRACECAR = 3;
	const float F_DT_FRAME_LOCK = 0.0333667f;
	const float DOPPLER_SMOOTHING_FACTOR = 0.2f;

	public static readonly int[] g_DMIX_DummyInputBlock = new int[16];
	static readonly int[] DUMMYINPUT = new int[1];

	// ---------------------------------------------------------------- estructuras (NFSMixerDefines.hpp)

	public sealed class CurveDataProc
	{
		public int nINPUTID;
		public DmxRef pInputParam;
		public readonly int[] Out = { 0, 0x7FFF }; // [0] dBOutput, [1] Q15Output
		public int Q15Output { get => Out[1]; set => Out[1] = value; }
	}

	public sealed class MixCtlShared { public int Params; public int MIXCTLOBJID, nOffset, nRatio; }
	public sealed class MixCtlUnique { public CurveDataProc pstCurveData; public int ppScaleRatios = -1; public readonly int[] CmpdBOut = new int[1]; }
	public sealed class MixCtlProc { public MixCtlShared S; public MixCtlUnique U; }

	public sealed class ThreeDShared { public int MapParams, CurStateParams, CurCamState, PrevCamState, msSinceCamTrans; }
	public sealed class ThreeDUnique
	{
		public int nINPUTID;
		public int pInputsId;
		public DmxRef pInputs;
		public readonly int[] V = new int[4]; // azimuth, dBRolloff, q15Rolloff, DopplerCents
		public float fPrevDist, fPrevDeltaDist;
		public int azimuth { get => V[0]; set => V[0] = value; }
		public int dBRolloff { get => V[1]; set => V[1] = value; }
		public int q15Rolloff { get => V[2]; set => V[2] = value; }
		public int DopplerCents { get => V[3]; set => V[3] = value; }
	}
	public sealed class ThreeDProc { public ThreeDShared S; public ThreeDUnique U; }

	public sealed class EvtShared { public int MapParms; }
	public sealed class EvtUnique
	{
		public float msTimeElapsed, msResetTime;
		public int reset, reset_level;
		public int TriggerId;
		public DmxRef pTriggerPtr;
		public int ppScaleRatios = -1;
		public readonly int[] V = { 0, 0x7FFF }; // output, qoutput
		public int output { get => V[0]; set => V[0] = value; }
		public int qoutput { get => V[1]; set => V[1] = value; }
	}
	public sealed class EvtProc { public EvtShared S; public EvtUnique U; }

	public sealed class SubShared { public int MapParams, MIXCHINID, NumInputs; }
	public sealed class SubUnique { public int pInputs = -1; public readonly int[] Output = new int[1]; }
	public sealed class SubProc { public SubShared S; public SubUnique U; }

	public sealed class MasterShared { public int MapParams, MIXCHINID, NumInputs; public int pPRESETS = -1; }
	public sealed class MasterUnique
	{
		public int outputID;
		public int pInputs = -1;
		public readonly int[] Output = { -10000 };
		public int p3DData = -1;
		public int[] pOutputs;
	}
	public sealed class MasterProc { public MasterShared S; public MasterUnique U; }

	// ---------------------------------------------------------------- datos del mapa

	readonly int[] m_pMixMap;
	readonly IMixHost m_Host;
	int W( int byteOff ) => m_pMixMap[byteOff >> 2];
	void SetW( int byteOff, int v ) => m_pMixMap[byteOff >> 2] = v;

	public int m_MapType;
	public int NumStates;
	int StateTableOffset;
	public readonly int[] m_StateRefCount = new int[13];
	public NFSMixMapState[] m_pStateProcs;

	int m_PrevCamState, m_CurCamState;
	float m_fDeltaTime, m_msDeltaTime;
	readonly float[] m_fDeltaTimeRatio = new float[2];

	// contadores de PreProcessMixMap
	int m_nStateMapCount, m_MixCtlsAdded, m_SharedMixCtlCount, m_DataProcsAdded, m_ScaleParamsAdded, m_ScaleParamsIDCount;
	int m_3DMixCtlsAdded, m_Shared3DMixCtlCount, m_n3DCamStatesAdded, m_EventCtlsAdded, m_SharedEvtMixCtlCount;
	int m_SharedSubMixCount, m_SubMixChannelsAdded, m_nTotalSubChannelInputs;
	int m_nTotalUniqueMasterChannels, m_SharedMasterMixCount, m_MasterChannelsAdded, m_nTotalMasterChannelInputs;
	readonly int[,] m_CurveProcsTotal = new int[10, 2];

	// bloques (en el juego, memoria contigua asignada en AllocateMixerMemory)
	readonly List<CurveDataProc>[] m_CurveGroups = new List<CurveDataProc>[10];
	int[] m_pScaleIds;
	DmxRef[] m_pScalePtrArray;
	public readonly List<MixCtlShared> m_pMixCtlData_S = new();
	public readonly List<MixCtlProc> m_pMixCtlProc = new();
	public readonly List<ThreeDShared> m_p3DMixCtlData_S = new();
	public readonly List<ThreeDProc> m_p3DMixCtlProc = new();
	public readonly List<EvtProc> m_pEvtMixCtlProc = new();
	public readonly List<SubProc> m_pSubChProc = new();
	public readonly List<MasterProc> m_pMasterChProc = new();
	readonly List<int> m_SubInputIds = new();
	DmxRef[] m_pSubChannelInputs;
	readonly List<int> m_MasterInputIds = new();
	DmxRef[] m_pMasterChannelInputs;
	ThreeDProc[] m_pMasterChannel3D;

	public bool IsMapReady { get; private set; }

	public NFSMixMap( int[] words, IMixHost host )
	{
		m_pMixMap = new int[words.Length]; Array.Copy( words, m_pMixMap, words.Length ); // el juego modifica el mapa en memoria (AddScaleIDs, CreateEvtMixCtls)
		m_Host = host;
		for ( int i = 0; i < 10; i++ ) m_CurveGroups[i] = new();
	}

	// ================================================================ NFSMixMaster::InitMixMap

	public void InitMixMap()
	{
		InitMixMapHeader();
		m_pStateProcs = new NFSMixMapState[NumStates];

		for ( int i = 0; i < 13 && i < NumStates; i++ )
			for ( int n = 0; n < m_StateRefCount[i]; n++ )
				CreateMainMapState( i, m_StateRefCount[i], n );

		// AllocateInputArrays solo dimensiona la memoria de los bloques de entrada; aquí se crean a pedido (GetNextInputBlock).

		for ( int i = 0; i < 13 && i < NumStates; i++ )
			for ( int n = 0; n < m_StateRefCount[i]; n++ )
			{
				var pmmp = m_pStateProcs[i].GetMixMapProc( n );
				pmmp.CreateSubMixChannels();
				pmmp.CreateMasterMixChannels();
			}

		SetupStateProcArrays();
		ConnectMixMap();
		IsMapReady = true;
	}

	/// <summary>NFSMixMap::InitMixMap + PreProcessMixMap (conteos para dimensionar los bloques).</summary>
	void InitMixMapHeader()
	{
		m_MapType = m_pMixMap[0];
		NumStates = W( 4 );
		StateTableOffset = W( 8 );

		// SetupStateRefCount
		for ( int nst = 0; nst < NumStates && nst < 13; nst++ )
		{
			m_StateRefCount[nst] = 0;
			if ( W( StateTableOffset + 4 * nst ) != -1 ) m_StateRefCount[nst] = m_Host.GetStateRefCount( nst );
		}

		for ( int n = 0; n < NumStates && n < 13; n++ )
		{
			int hdrOff = W( StateTableOffset + 4 * n );
			if ( hdrOff == -1 ) continue;
			int S = hdrOff;
			m_nStateMapCount += m_StateRefCount[n];

			int offMix = W( S + 4 ), off3D = W( S + 8 ), offSub = W( S + 12 ), offMaster = W( S + 16 ), offEvt = W( S + 24 );

			if ( offMix != -1 )
			{
				int hdr = S + offMix;
				int num = W( hdr );
				var inputIds = new int[num];
				int p = hdr + 16;
				m_MixCtlsAdded += m_StateRefCount[n] * num;
				m_SharedMixCtlCount += num;
				m_DataProcsAdded += m_StateRefCount[n] * W( hdr + 4 );
				for ( int nctl = 0; nctl < num; nctl++ )
				{
					int inId = W( p ), swing = W( p + 4 );
					int ncurve = (inId >> 24) & 0xF;
					int nscale = (swing >> 16) & 0xF;
					bool bunique = true;
					inputIds[nctl] = inId;
					for ( int t = 0; t < nctl; t++ ) if ( inputIds[t] == inId ) bunique = false;
					if ( bunique ) m_CurveProcsTotal[ncurve, 0] += m_StateRefCount[n];

					int ntotaladded = 0;
					for ( int s = 0; s < nscale; s++ )
					{
						int state = (W( p + 8 + 4 * s ) >> 16) & 0xFF;
						ntotaladded += state != n ? RefCount( state ) : 1;
					}
					m_ScaleParamsAdded += ntotaladded * m_StateRefCount[n];
					p += 8 + nscale * 4;
				}
			}

			if ( off3D != -1 )
			{
				int hdr = S + off3D;
				int num3d = W( hdr ) & 0xFF;
				m_3DMixCtlsAdded += m_StateRefCount[n] * num3d;
				m_Shared3DMixCtlCount += num3d;
			}

			if ( offEvt != -1 )
			{
				int hdr = S + offEvt;
				int num = W( hdr );
				int p = hdr + 16;
				int ntotaladded = 0;
				m_EventCtlsAdded += m_StateRefCount[n] * num;
				m_SharedEvtMixCtlCount += num;
				for ( int nctl = 0; nctl < num; nctl++ )
				{
					int nscale = (W( p + 4 ) >> 16) & 0xF;
					for ( int s = 0; s < nscale; s++ )
					{
						int state = (W( p + 24 + 4 * s ) >> 16) & 0xFF;
						ntotaladded += state != n ? RefCount( state ) : 1;
					}
					p += 24 + nscale * 4;
				}
				m_ScaleParamsAdded += ntotaladded * m_StateRefCount[n];
			}

			if ( offSub != -1 )
			{
				int hdr = S + offSub;
				int num = W( hdr );
				int p = hdr + 16;
				m_SharedSubMixCount += num;
				m_SubMixChannelsAdded += m_StateRefCount[n] * num;
				for ( int nsc = 0; nsc < num; nsc++ )
				{
					int numinputs = (W( p ) >> 16) & 0xFF;
					p += 8;
					int tot = 0;
					for ( int nin = 0; nin < numinputs; nin++, p += 4 )
					{
						int nstate = (W( p ) >> 16) & 0xFF;
						tot += nstate != n ? RefCount( nstate ) : 1;
					}
					m_nTotalSubChannelInputs += tot * m_StateRefCount[n];
				}
			}

			if ( offMaster != -1 )
			{
				int hdr = S + offMaster;
				int num = W( hdr );
				int p = hdr + 16;
				m_nTotalUniqueMasterChannels += W( hdr + 4 ) + m_StateRefCount[n] * W( hdr + 4 );
				m_SharedMasterMixCount += num;
				m_MasterChannelsAdded += m_StateRefCount[n] * num;
				for ( int nmc = 0; nmc < num; nmc++ )
				{
					int numinputs = (W( p ) >> 16) & 0xFF;
					p += 12;
					int tot = 0;
					for ( int nin = 0; nin < numinputs; nin++, p += 4 )
					{
						int nstate = (W( p ) >> 16) & 0xFF;
						tot += nstate != n ? RefCount( nstate ) : 1;
					}
					m_nTotalMasterChannelInputs += tot * m_StateRefCount[n];
				}
			}
		}

		m_pScaleIds = new int[m_ScaleParamsAdded + 32]; // +32: AddScaleIDs del juego puede escribir más allá con estados duplicados
	}

	internal int RefCount( int state ) => state >= 0 && state < 13 ? m_StateRefCount[state] : 0;

	// ================================================================ creación (NFSMixMap.cpp)

	void CreateMainMapState( int estate, int numstates, int objnum )
	{
		if ( m_pStateProcs[estate] is null )
		{
			m_pStateProcs[estate] = new NFSMixMapState( this );
			m_pStateProcs[estate].Initialize( estate, numstates, objnum );
		}

		var first = m_pStateProcs[estate];
		first.AddMixState( objnum, first );

		int smoffset = W( StateTableOffset + 4 * estate );
		var pmmp = first.GetMixMapProc( objnum );
		pmmp.SetStateHdr( smoffset );
		pmmp.CreateMixCtls();
		pmmp.Create3DMixCtls();
		pmmp.CreateEvtMixCtls();
	}

	internal int ReadWord( int byteOff ) => W( byteOff );
	internal void WriteWord( int byteOff, int v ) => SetW( byteOff, v );

	internal CurveDataProc GetCurveDataPtr( int nINPUTID )
	{
		int ncurve = (nINPUTID >> 24) & 0xF;
		var group = m_CurveGroups[ncurve];
		foreach ( var c in group )
			if ( c.nINPUTID == nINPUTID ) return c;
		// el juego reserva m_CurveProcsTotal[ncurve][0] entradas por curva; aquí la lista crece
		var pcdp = new CurveDataProc { nINPUTID = nINPUTID };
		group.Add( pcdp );
		m_CurveProcsTotal[ncurve, 1]++;
		return pcdp;
	}

	/// <summary>AddScaleIDs (stMixCtlParams y stMixEvtParams: misma lógica, el evento corta si ya no hay lugar).</summary>
	internal int AddScaleIDs( int pparams, int scaleWordOffset, int instance, bool isEvent )
	{
		if ( isEvent && m_ScaleParamsIDCount == m_ScaleParamsAdded ) return -1;
		int swingOff = pparams + 4;
		int swing = W( swingOff );
		int numscale = (swing >> 16) & 0x1F;
		if ( numscale == 0 ) return -1;

		int pIDs = pparams + scaleWordOffset;
		int paddr = m_ScaleParamsIDCount;
		int ntotaladded = 0;
		int selfstate = (W( pparams ) >> 16) & 0xFF;
		for ( int n = 0; n < numscale; n++ )
		{
			int ID = W( pIDs + 4 * n );
			int state = (ID >> 16) & 0xFF;
			if ( state != selfstate )
			{
				for ( int m = 0; m < RefCount( state ); m++ )
				{
					SetScaleId( n + m + m_ScaleParamsIDCount, ID | (m << 11) );
					ntotaladded++;
				}
			}
			else
			{
				SetScaleId( n + m_ScaleParamsIDCount, ID | (instance << 11) );
				ntotaladded++;
			}
		}

		SetW( swingOff, (swing & 0x00FFFFFF) | (ntotaladded << 24) );
		m_ScaleParamsIDCount += ntotaladded;
		return paddr;
	}

	void SetScaleId( int i, int id )
	{
		if ( i < m_pScaleIds.Length ) m_pScaleIds[i] = id;
	}

	internal MixCtlShared AssignMixCtlDataPtrs( MixCtlProc pmixctl, int pparms, int nstateindex, int ctlcount )
	{
		if ( nstateindex == 0 )
		{
			var s = new MixCtlShared();
			m_pMixCtlData_S.Add( s );
			pmixctl.S = s;
		}
		else
		{
			int inId = W( pparms );
			int MIXCTLOBJID = (inId & 0x0F000000) | (inId & 0x00FF0000) | ((inId >> 16) & 0xE000) | ctlcount | (m_MapType << 8);
			foreach ( var ps in m_pMixCtlData_S )
				if ( ps.MIXCTLOBJID == MIXCTLOBJID ) pmixctl.S = ps;
			pmixctl.S ??= new MixCtlShared();
		}
		pmixctl.U = new MixCtlUnique();
		return pmixctl.S;
	}

	internal int AddSubChannelInputs( List<int> ids )
	{
		int start = m_SubInputIds.Count;
		m_SubInputIds.AddRange( ids );
		return start;
	}

	internal int AddMasterChannelInputs( List<int> ids )
	{
		int start = m_MasterInputIds.Count;
		m_MasterInputIds.AddRange( ids );
		return start;
	}

	/// <summary>GetMasterChannelOutputArrayPtr: un bloque de 16 int por objeto SFX único del estado.</summary>
	internal static int[] NewOutputBlock() => new int[16];

	internal bool SETSFXID( int id, int[] ptr ) => m_Host.SetSFXInputCallback( id, ptr );

	// ================================================================ conexión

	void SetupStateProcArrays()
	{
		for ( int n = 0; n < NumStates && n < 13; n++ )
		{
			var sp = m_pStateProcs[n];
			if ( sp is null ) continue;
			for ( int m = 0; m < sp.m_ThisStateRefCnt; m++ )
			{
				sp.GetMixMapProc( m ).InitializeSubChannels();
				sp.GetMixMapProc( m ).InitializeMasterChannels();
			}
		}
	}

	/// <summary>NFSMixMap::GetObjectPtr. Para 3D con bHACKINIT devuelve el proc en <paramref name="proc3D"/>.</summary>
	DmxRef GetObjectPtr( int sfxid, bool busedB, bool bHACKINIT, out ThreeDProc proc3D )
	{
		proc3D = null;
		var ptr = new DmxRef( DUMMYINPUT, 0 );
		int ntype = (int)((uint)sfxid & 0xE0000000);
		int nstate = (sfxid >> 16) & 0xFF;
		int ninst = (sfxid >> 11) & 0x1F;
		int nidx = sfxid & 0xFF;
		var sp = nstate < 13 && m_pStateProcs is not null && nstate < m_pStateProcs.Length ? m_pStateProcs[nstate] : null;

		switch ( (uint)ntype )
		{
			case 0:
				{
					var p = sp?.GetMixCtlProc( nidx, ninst );
					if ( p is null ) break; // en el juego, puntero nulo
					ptr = busedB ? new DmxRef( p.U.CmpdBOut, 0 ) : new DmxRef( p.U.pstCurveData.Out, 1 );
					break;
				}
			case 0x20000000:
				{
					if ( (sfxid & 0x10000000) == 0 )
					{
						var pmch = sp?.GetMasterMixChProc( nidx, ninst );
						if ( pmch is not null ) ptr = new DmxRef( pmch.U.Output, 0 );
					}
					else
					{
						var psch = sp?.GetSubMixChProc( nidx, ninst );
						if ( psch is not null ) ptr = new DmxRef( psch.U.Output, 0 );
					}
					break;
				}
			case 0x40000000:
			case 0x60000000:
				{
					int idx = sfxid & 0xF;
					int[] pinput = m_Host.GetPointerCallback( sfxid );
					if ( pinput is null )
					{
						pinput = new int[16]; // GetNextInputBlock
						m_Host.SetSFXOutCallback( sfxid, pinput );
					}
					ptr = new DmxRef( pinput, idx );
					break;
				}
			case 0x80000000:
				{
					var p3d = sp?.Get3DMixCtlProc( nidx, ninst );
					if ( p3d is null ) break;
					if ( bHACKINIT ) { proc3D = p3d; break; }
					ptr = busedB ? new DmxRef( p3d.U.V, 1 ) : new DmxRef( p3d.U.V, 2 );
					break;
				}
			case 0xA0000000:
				{
					var pevt = sp?.GetEvtMixCtlProc( nidx, ninst );
					if ( pevt is null ) break;
					ptr = busedB ? new DmxRef( pevt.U.V, 0 ) : new DmxRef( pevt.U.V, 1 );
					break;
				}
		}
		return ptr;
	}

	void ConnectMixMap()
	{
		for ( int c = 0; c < 10; c++ )
			foreach ( var pcdp in m_CurveGroups[c] )
				pcdp.pInputParam = GetObjectPtr( pcdp.nINPUTID, false, false, out _ );

		m_pScalePtrArray = new DmxRef[m_ScaleParamsAdded];
		for ( int k = 0; k < m_ScaleParamsAdded; k++ )
			m_pScalePtrArray[k] = GetObjectPtr( m_pScaleIds[k], false, false, out _ );

		foreach ( var p3d in m_p3DMixCtlProc )
			p3d.U.pInputs = GetObjectPtr( p3d.U.pInputsId, false, false, out _ );

		foreach ( var pevp in m_pEvtMixCtlProc )
			pevp.U.pTriggerPtr = GetObjectPtr( pevp.U.TriggerId, false, false, out _ );

		m_pSubChannelInputs = new DmxRef[m_SubInputIds.Count];
		for ( int k = 0; k < m_SubInputIds.Count; k++ )
			m_pSubChannelInputs[k] = GetObjectPtr( m_SubInputIds[k], true, false, out _ );

		m_pMasterChannelInputs = new DmxRef[m_MasterInputIds.Count];
		m_pMasterChannel3D = new ThreeDProc[m_MasterInputIds.Count];
		for ( int k = 0; k < m_MasterInputIds.Count; k++ )
		{
			m_pMasterChannelInputs[k] = GetObjectPtr( m_MasterInputIds[k], true, true, out var p3d );
			m_pMasterChannel3D[k] = p3d;
		}
	}

	// ================================================================ proceso por cuadro

	/// <summary>Solo para validación (MWMixReplay): se llama después de los eventos, antes de los canales.</summary>
	public Action<NFSMixMap> AfterEvents;

	public void ProcessMixMap( float dt, int camstate )
	{
		m_msDeltaTime = dt * 1000.0f;
		m_fDeltaTimeRatio[1] = m_fDeltaTimeRatio[0];
		m_PrevCamState = m_CurCamState;
		m_CurCamState = camstate;
		m_fDeltaTimeRatio[0] = dt / F_DT_FRAME_LOCK;
		m_fDeltaTime = dt;

		for ( int c = 0; c < 10; c++ )
			foreach ( var pcvdp in m_CurveGroups[c] )
			{
				pcvdp.Q15Output = NFSMixShape.GetCurveOutput( (pcvdp.nINPUTID >> 24) & 0xF, pcvdp.pInputParam.V, false );
				pcvdp.Out[0] = NFSMixShape.GetdBFromQ15( pcvdp.Q15Output );
			}

		foreach ( var pmxdp in m_pMixCtlProc )
		{
			int Q15Val = ((0x7FFF - pmxdp.U.pstCurveData.Q15Output) * pmxdp.S.nRatio) >> 15;
			int nout = 0x7FFF - Q15Val;
			nout = NFSMixShape.GetdBFromQ15( nout );
			nout += pmxdp.S.nOffset;

			int scaleby = 0x7FFF;
			if ( pmxdp.U.ppScaleRatios >= 0 )
			{
				int numscale = (W( pmxdp.S.Params + 4 ) >> 24) & 0xFF;
				for ( int ns = 0; ns < numscale; ns++ )
					scaleby = (m_pScalePtrArray[pmxdp.U.ppScaleRatios + ns].V * scaleby) >> 15;
			}

			nout = (scaleby * nout) >> 15;
			pmxdp.U.CmpdBOut[0] = nout;
		}

		Update3DMixCtls();
		UpdateEvtMixCtls();
		AfterEvents?.Invoke( this );
		UpdateSubChannels();
		UpdateMasterChannels();
		MixMasterChannels();
	}

	void UpdateSubChannels()
	{
		foreach ( var p in m_pSubChProc )
		{
			var u = p.U;
			var s = p.S;
			if ( u.pInputs < 0 ) continue;
			int numin = s.NumInputs & 0xFF;
			u.Output[0] = 0;
			for ( int mix = 0; mix < numin; mix++ ) u.Output[0] += m_pSubChannelInputs[u.pInputs + mix].V;

			int ul = W( s.MapParams + 4 );
			int nUp = (ul >> 16) & 0x7FFF;
			int nDwn = ul | unchecked((int)0xFFFF0000);
			if ( u.Output[0] > nUp ) u.Output[0] = nUp;
			if ( u.Output[0] < nDwn ) u.Output[0] = nDwn;
		}
	}

	void UpdateMasterChannels()
	{
		foreach ( var p in m_pMasterChProc )
		{
			var u = p.U;
			var s = p.S;
			if ( (u.pOutputs[0xF] & 1) != 0 )
			{
				// El decomp (GameCube, big-endian) lee *(short*)&MixData = los 16 bits altos del int. En PC el mismo valor
				// (ganancia base del canal, p. ej. 0xFE70 = -4 dB; los bajos son siempre 0xD8F0 = -100 dB) está también arriba.
				int mixData = W( s.MapParams + 4 );
				u.Output[0] = (short)(mixData >> 16);
				if ( u.pInputs >= 0 )
				{
					int numin = s.NumInputs & 0xFF;
					for ( int mix = 0; mix < numin; mix++ ) u.Output[0] += m_pMasterChannelInputs[u.pInputs + mix].V;
				}
			}
			else u.Output[0] = -10000;
		}
	}

	void MixMasterChannels()
	{
		foreach ( var pMChP in m_pMasterChProc )
		{
			int pPresets = pMChP.S.pPRESETS;
			int masterindex = W( pPresets );
			pPresets += 4;
			int NumPresets = masterindex & 0xF;
			int type = (masterindex >> 24) & 0xF;
			var u = pMChP.U;
			int[] pOut = u.pOutputs;

			if ( (pOut[0xF] & 1) != 0 )
			{
				for ( int np = 0; np < NumPresets; np++, pPresets += 4 )
				{
					int nmasteridx = W( pPresets );
					int nIndex = nmasteridx >> 26;
					int n3DIndex = (nmasteridx >> 21) & 0x1F;
					short vol = (short)nmasteridx;
					int num3d = (pMChP.S.NumInputs >> 16) & 0x1F;
					int outv;
					int shift = (nIndex & 1) << 4;
					int maskshift = (((nIndex & 0x1F) + 1) & 1) << 4;
					int mask = 0xFFFF << maskshift;
					int slot = (nIndex & 0x1F) >> 1;

					if ( num3d > 0 && n3DIndex < num3d )
					{
						var p3d = m_pMasterChannel3D[u.p3DData + n3DIndex];
						if ( nmasteridx < 0 )
						{
							outv = p3d is null ? 0 : p3d.U.azimuth & 0xFFFF;
						}
						else
						{
							switch ( type )
							{
								case 0:
								case 4:
									outv = (p3d?.U.dBRolloff ?? -10000) + u.Output[0] + vol;
									if ( outv < -10000 ) outv = -10000;
									if ( outv > 0 ) outv = 0;
									outv = NFSMixShape.GetQ15FromHundredthsdB( outv );
									break;
								case 1:
									outv = (p3d?.U.DopplerCents ?? 0) + u.Output[0] + vol;
									if ( outv > 0x960 ) outv = 0x960;
									if ( outv < -0x12C0 ) outv = 0;
									break;
								case 2:
									outv = u.Output[0] + vol;
									if ( outv < -10000 ) outv = -10000;
									if ( outv > 0 ) outv = 0;
									break;
								default:
									outv = u.Output[0];
									break;
							}
						}
					}
					else
					{
						outv = u.Output[0] + vol;
						switch ( type )
						{
							case 0:
							case 4:
								if ( outv < -10000 ) outv = -10000;
								if ( outv > 0 ) outv = 0;
								outv = NFSMixShape.GetQ15FromHundredthsdB( outv );
								break;
							case 1:
								if ( outv > 0x960 ) outv = 0x960;
								if ( outv < -0x12C0 ) outv = -0x12C0;
								break;
							case 2:
								{
									if ( outv < -10000 ) outv = -10000;
									if ( outv > 0 ) outv = 0;
									float ftmp = NFSMixShape.GetPitchMultFromCents( outv );
									outv = (int)(ftmp * 25000.0f);
									break;
								}
							default:
								if ( outv < 0 ) outv = 0;
								if ( outv > 25000 ) outv = 25000;
								break;
						}
					}

					int tmpvol = (outv & 0xFFFF) << shift;
					pOut[slot] &= mask;
					pOut[slot] |= tmpvol;
				}
			}
			else
			{
				int outv = type switch { 0 or 4 => -10000, 1 => 0, 2 => 25000, _ => -10000 };
				int nmasteridx = W( pPresets );
				int idx = (nmasteridx >> 26) & 0x1F;
				int shift = (idx & 1) << 4;
				int maskshift = ((idx + 1) & 1) << 4;
				int mask = 0xFFFF << maskshift;
				int slot = idx >> 1;
				pOut[slot] = (pOut[slot] & mask) | ((outv & 0xFFFF) << shift);
			}
		}
	}

	void UpdateEvtMixCtls()
	{
		foreach ( var pevtproc in m_pEvtMixCtlProc )
		{
			var u = pevtproc.U;
			if ( u.msTimeElapsed == 0.0f && u.pTriggerPtr.V == 0 )
			{
				u.output = 0;
				u.qoutput = 0x7FFF;
				u.reset = 0;
				u.reset_level = -10000;
				continue;
			}

			u.msTimeElapsed += m_msDeltaTime;
			int parms = pevtproc.S.MapParms;
			switch ( (W( parms ) >> 24) & 0xF )
			{
				case DMENV_AR: UpdateAREvent( pevtproc ); break;
				case DMENV_ASR: UpdateASREvent( pevtproc ); break;
				case DMENV_ATR: UpdateATREvent( pevtproc ); break;
				case DMENV_LFO: break; // UpdateLFOEvent: vacía en el juego
			}

			if ( u.ppScaleRatios >= 0 )
			{
				int numscale = (W( parms + 4 ) >> 24) & 0xFF;
				int nout = u.output;
				for ( int ns = 0; ns < numscale; ns++ ) nout = (nout * m_pScalePtrArray[u.ppScaleRatios + ns].V) >> 15;
				u.output = nout;
			}
		}
	}

	int EvtSwing( int parms )
	{
		int sw = W( parms + 4 );
		int nSwing = sw & 0xFFFF;
		if ( (sw & 0x8000) != 0 ) nSwing |= unchecked((int)0xFFFF0000);
		return nSwing;
	}

	static float StageMs( int param ) => (param & 0xFFF) * 16.66667f;
	static int StageCurve( int param ) => (param >> 12) & 0xF;

	void UpdateATREvent( EvtProc p )
	{
		int parms = p.S.MapParms;
		var u = p.U;
		float ftstage_0 = StageMs( W( parms + 12 ) );
		int ncurvestage_0 = StageCurve( W( parms + 12 ) );
		float ftstage_2 = StageMs( W( parms + 20 ) );
		int ncurvestage_2 = StageCurve( W( parms + 20 ) );
		int nSwing = EvtSwing( parms );

		if ( u.msTimeElapsed < ftstage_0 )
		{
			if ( u.pTriggerPtr.V == 0 )
			{
				u.reset = 1;
				u.reset_level = u.output;
				u.msTimeElapsed = ftstage_0;
				return;
			}
			int ndt = (int)(u.msTimeElapsed * 32767.0f / ftstage_0);
			u.qoutput = nSwing < 0 ? NFSMixShape.GetCurveOutput( ncurvestage_0, ndt, false ) : 0x7FFF - NFSMixShape.GetCurveOutput( ncurvestage_0, ndt, false );
		}
		else
		{
			if ( u.pTriggerPtr.V == 0 )
			{
				if ( u.msResetTime == 0.0f ) u.msResetTime = u.msTimeElapsed;
				if ( u.msTimeElapsed - u.msResetTime > ftstage_2 )
				{
					u.reset = 0;
					u.reset_level = 0;
					u.msTimeElapsed = 0.0f;
					u.msResetTime = 0.0f;
					u.qoutput = 0x7FFF;
					return;
				}
				int ndt = (int)(32767.0f - (u.msTimeElapsed - u.msResetTime) * 32767.0f / ftstage_2);
				u.qoutput = nSwing < 0 ? NFSMixShape.GetCurveOutput( ncurvestage_2, ndt, false ) : 0x7FFF - NFSMixShape.GetCurveOutput( ncurvestage_2, ndt, false );
			}
			else
			{
				if ( u.pTriggerPtr.V == 1 && u.msResetTime != 0.0f )
				{
					u.reset = 1;
					u.msTimeElapsed = 0.0f;
					u.reset_level = u.output;
					u.qoutput = 0x7FFF;
					u.msResetTime = 0.0f;
					return;
				}
				u.reset = 0;
				u.reset_level = 0;
				u.msResetTime = 0.0f;
				u.msTimeElapsed = ftstage_0;
				u.qoutput = 0;
			}
		}

		float nratio = (32767.0f - u.qoutput) / 32767.0f;
		if ( u.reset != 0 )
		{
			if ( u.pTriggerPtr.V == 0 )
			{
				u.output = (int)(nratio * u.reset_level);
				return;
			}
			u.output = (int)(nratio * (nSwing - u.reset_level)) + u.reset_level;
			return;
		}
		u.output = (int)(nratio * nSwing);
	}

	void UpdateASREvent( EvtProc p )
	{
		int parms = p.S.MapParms;
		var u = p.U;
		float ftstage_0 = StageMs( W( parms + 12 ) );
		int ncurvestage_0 = StageCurve( W( parms + 12 ) );
		float ftstage_1 = StageMs( W( parms + 16 ) );
		float ftstage_2 = StageMs( W( parms + 20 ) );
		int ncurvestage_2 = StageCurve( W( parms + 20 ) );
		int nSwing = EvtSwing( parms );

		if ( u.msTimeElapsed < ftstage_0 )
		{
			int ndt = (int)(u.msTimeElapsed * 32767.0f / ftstage_0);
			u.qoutput = nSwing < 0 ? NFSMixShape.GetCurveOutput( ncurvestage_0, ndt, false ) : 0x7FFF - NFSMixShape.GetCurveOutput( ncurvestage_0, ndt, false );
		}
		else if ( u.msTimeElapsed - ftstage_0 > ftstage_1 )
		{
			if ( u.msTimeElapsed - (ftstage_0 + ftstage_1) < ftstage_2 )
			{
				int ndt = (int)(32767.0f - (u.msTimeElapsed - (ftstage_0 + ftstage_1)) * 32767.0f / ftstage_2);
				u.qoutput = nSwing < 0 ? NFSMixShape.GetCurveOutput( ncurvestage_2, ndt, false ) : 0x7FFF - NFSMixShape.GetCurveOutput( ncurvestage_2, ndt, false );
			}
			else
			{
				u.msTimeElapsed = 0.0f;
				u.qoutput = 0x7FFF;
			}
		}
		else u.qoutput = 0;

		float nratio = (32767.0f - u.qoutput) / 32767.0f;
		u.output = (int)(nratio * nSwing);
	}

	void UpdateAREvent( EvtProc p )
	{
		int parms = p.S.MapParms;
		var u = p.U;
		float ftstage_0 = StageMs( W( parms + 12 ) );
		int ncurvestage_0 = StageCurve( W( parms + 12 ) );
		float ftstage_2 = StageMs( W( parms + 20 ) );
		int ncurvestage_2 = StageCurve( W( parms + 20 ) );
		int nSwing = EvtSwing( parms );

		if ( u.msTimeElapsed < ftstage_0 )
		{
			int ndt = (int)(u.msTimeElapsed * 32767.0f / ftstage_0);
			u.qoutput = nSwing < 0 ? NFSMixShape.GetCurveOutput( ncurvestage_0, ndt, false ) : 0x7FFF - NFSMixShape.GetCurveOutput( ncurvestage_0, ndt, false );
		}
		else if ( u.msTimeElapsed - ftstage_0 < ftstage_2 )
		{
			int ndt = (int)(32767.0f - (u.msTimeElapsed - ftstage_0) * 32767.0f / ftstage_2);
			u.qoutput = nSwing < 0 ? NFSMixShape.GetCurveOutput( ncurvestage_2, ndt, false ) : 0x7FFF - NFSMixShape.GetCurveOutput( ncurvestage_2, ndt, false );
		}
		else
		{
			u.msTimeElapsed = 0.0f;
			u.qoutput = 0x7FFF;
		}

		float nratio = (32767.0f - u.qoutput) / 32767.0f;
		u.output = (int)(nratio * nSwing);
	}

	void Update3DMixCtls()
	{
		if ( m_CurCamState != m_PrevCamState )
		{
			foreach ( var p3Ds in m_p3DMixCtlData_S )
			{
				int numstates = (W( p3Ds.MapParams ) >> 24) & 0xF;
				int stateParams = p3Ds.MapParams + 4;
				int camstate = m_CurCamState;
				for ( int pass = 0; pass < 2; pass++ )
				{
					bool found = false;
					for ( int nsp = 0; nsp < numstates; nsp++ )
					{
						int p3dsp = stateParams + 24 * nsp;
						if ( ((W( p3dsp ) >> 24) & 0xF) == camstate )
						{
							p3Ds.CurStateParams = p3dsp;
							p3Ds.PrevCamState = m_PrevCamState;
							p3Ds.CurCamState = m_CurCamState;
							p3Ds.msSinceCamTrans = 0;
							found = true;
							break;
						}
					}
					if ( found ) break;
					camstate = DMIX_DEFAULT_CAM; // RestartLoop
				}
			}
		}

		foreach ( var p3Dproc in m_p3DMixCtlProc )
		{
			var u = p3Dproc.U;
			var inp = u.pInputs;
			if ( (inp[15] & 1) == 0 )
			{
				u.dBRolloff = -10000;
				u.q15Rolloff = 0;
				u.azimuth = 0;
				u.DopplerCents = 0;
				continue;
			}

			int ps = p3Dproc.S.CurStateParams;
			int nid = W( ps );
			int nDistType = (nid >> 12) & 0xF;
			int nAzimType = (nid >> 8) & 0xF;
			int ntables = W( ps + 4 );
			var fmindist = new float[2];
			var fmaxdist = new float[2];
			var fdist = new float[2];
			int uAverage = 0;
			int nqOne = NFSMixShape.SHAPE_DWN_LINEAR, nqTwo = NFSMixShape.SHAPE_DWN_LINEAR;

			fdist[0] = nDistType switch { 0 => inp[1] * 0.01f, 1 => inp[0] * 0.01f, _ => -1.00000006f };
			fdist[1] = fdist[0];
			int nazim = nAzimType switch { 0 => inp[3], 1 => inp[2], _ => 0 };

			int AzimOut = nazim;
			int nQuad = (int)(((uint)AzimOut >> 14) & 3);
			u.azimuth = AzimOut;

			int q0 = W( ps + 8 ), q1 = W( ps + 12 ), q2 = W( ps + 16 ), q3 = W( ps + 20 );
			void Quad( int a, int b ) { fmindist[0] = a & 0x7FFF; fmaxdist[0] = (a >> 16) & 0x7FFF; fmindist[1] = b & 0x7FFF; fmaxdist[1] = (b >> 16) & 0x7FFF; }
			switch ( nQuad )
			{
				case 0: nqOne = (ntables >> 28) & 0xF; nqTwo = (ntables >> 16) & 0xF; Quad( q0, q1 ); uAverage = AzimOut; break;
				case 1: nqOne = (ntables >> 16) & 0xF; nqTwo = (ntables >> 24) & 0xF; Quad( q1, q2 ); uAverage = AzimOut - 0x4000; break;
				case 2: nqOne = (ntables >> 24) & 0xF; nqTwo = (ntables >> 20) & 0xF; Quad( q2, q3 ); uAverage = AzimOut - 0x8000; break;
				case 3: nqOne = (ntables >> 20) & 0xF; nqTwo = (ntables >> 28) & 0xF; Quad( q3, q0 ); uAverage = AzimOut - 0xC000; break;
			}

			if ( fdist[0] > fmaxdist[0] && fdist[0] > fmaxdist[1] )
			{
				u.dBRolloff = -10000;
				u.q15Rolloff = 0;
				u.DopplerCents = 0;
				continue;
			}

			for ( int k = 0; k < 2; k++ )
			{
				if ( fdist[k] < fmindist[k] ) fdist[k] = fmindist[k];
				if ( fdist[k] > fmaxdist[k] ) fdist[k] = fmaxdist[k];
				fdist[k] = (fdist[k] - fmindist[k]) / (fmaxdist[k] - fmindist[k]);
			}

			u.q15Rolloff = NFSMixShape.GetAzimShapeOutput( nqOne, nqTwo, (int)(fdist[0] * 32767.0f), (int)(fdist[1] * 32767.0f), uAverage );
			u.dBRolloff = NFSMixShape.GetdBFromQ15( u.q15Rolloff );

			if ( (ntables & 0xFFFF) != 0 )
			{
				float fvelsound = ntables & 0xFFFF;
				float fcurdist, fvel, fcents = 0.0f;
				if ( m_CurCamState < 3 || m_CurCamState == DMIX_NFS_NIS_CAM )
				{
					fcurdist = inp[0] * 0.01f;
					fvel = inp[13] * 0.01f;
					if ( inp[15] < 0 ) inp[15] &= 0x7FFFFFFF;
					else
					{
						float divisor = fvelsound + fvel;
						if ( divisor <= 0.0f ) divisor = fvelsound;
						fcents = NFSMixShape.GetCentsFromPitchMult( fvelsound / divisor );
					}
				}
				else
				{
					fcurdist = inp[1] * 0.01f;
					fvel = inp[14] * 0.01f;
					if ( (inp[15] & 0x40000000) == 0 )
					{
						float divisor = fvelsound + fvel;
						if ( divisor <= 0.0f ) divisor = fvelsound;
						fcents = NFSMixShape.GetCentsFromPitchMult( fvelsound / divisor );
					}
					else inp[15] &= unchecked((int)0xBFFFFFFF);
				}

				if ( u.fPrevDeltaDist == 0.0f ) u.fPrevDeltaDist = 1.0f;
				float fdeltanewdist = fcurdist > u.fPrevDist ? fcurdist - u.fPrevDist : u.fPrevDist - fcurdist;
				u.fPrevDeltaDist = fdeltanewdist;
				u.fPrevDist = fcurdist;
				float fdoppler = fcents - u.DopplerCents;
				u.DopplerCents += (int)(fdoppler * DOPPLER_SMOOTHING_FACTOR);
			}
		}
	}
}

/// <summary>NFSMixMapState (NFSMixMapState.cpp): un estado del mapa (eMM_*) y una instancia (objeto).</summary>
public sealed class NFSMixMapState
{
	readonly NFSMixMap m_pNFSMixMap;
	public int m_StateIndex, m_ThisStateRefCnt, m_ObjectIndex, m_NumStateCopies;
	public NFSMixMapState m_pFirstInstance;
	readonly List<NFSMixMapState> _instances = new(); // solo en la primera instancia (memoria contigua en el juego)
	int m_pMMStateHdr;

	public readonly List<NFSMixMap.MixCtlProc> MixCtlProcs = new();
	public readonly List<NFSMixMap.ThreeDProc> ThreeDProcs = new();
	public readonly List<NFSMixMap.EvtProc> EvtProcs = new();
	public readonly List<NFSMixMap.SubProc> SubProcs = new();
	public readonly List<NFSMixMap.MasterProc> MasterProcs = new();

	public NFSMixMapState( NFSMixMap map ) => m_pNFSMixMap = map;

	int W( int byteOff ) => m_pNFSMixMap.ReadWord( byteOff );

	public void Initialize( int stateindex, int numstatecopies, int objnum )
	{
		m_StateIndex = stateindex;
		m_NumStateCopies = numstatecopies;
		m_ObjectIndex = objnum;
		if ( objnum == 0 ) m_ThisStateRefCnt = 1;
		else
		{
			m_pFirstInstance.m_ThisStateRefCnt++;
			foreach ( var s in m_pFirstInstance._instances ) s.m_ThisStateRefCnt = m_pFirstInstance.m_ThisStateRefCnt;
		}
	}

	public void AddMixState( int objnum, NFSMixMapState pinst0 )
	{
		m_pFirstInstance = pinst0;
		if ( objnum == 0 )
		{
			if ( !_instances.Contains( this ) ) _instances.Add( this );
			Initialize( m_StateIndex, 1, 0 );
		}
		else
		{
			var ps = new NFSMixMapState( m_pNFSMixMap ) { m_pFirstInstance = pinst0 };
			pinst0._instances.Add( ps );
			ps.Initialize( m_StateIndex, 1, objnum );
		}
	}

	public int GetStateRefCount() => m_pFirstInstance.m_ThisStateRefCnt;
	public NFSMixMapState GetMixMapProc( int refcnt ) => refcnt < m_pFirstInstance._instances.Count ? m_pFirstInstance._instances[refcnt] : null;
	public void SetStateHdr( int phdr ) => m_pMMStateHdr = phdr;

	NFSMixMapState Inst( int n ) => n >= 0 && n < m_pFirstInstance._instances.Count ? m_pFirstInstance._instances[n] : null;

	public NFSMixMap.MixCtlProc GetMixCtlProc( int id, int inst ) { var s = Inst( inst ); int i = id & 0xFF; return s is not null && i < s.MixCtlProcs.Count ? s.MixCtlProcs[i] : null; }
	public NFSMixMap.ThreeDProc Get3DMixCtlProc( int id, int inst ) { var s = Inst( inst ); int i = id & 0xFF; return s is not null && i < s.ThreeDProcs.Count ? s.ThreeDProcs[i] : null; }
	public NFSMixMap.EvtProc GetEvtMixCtlProc( int id, int inst ) { var s = Inst( inst ); int i = id & 0xFF; return s is not null && i < s.EvtProcs.Count ? s.EvtProcs[i] : null; }
	public NFSMixMap.SubProc GetSubMixChProc( int id, int inst ) { var s = Inst( inst ); int i = id & 0xFF; return s is not null && i < s.SubProcs.Count ? s.SubProcs[i] : null; }
	public NFSMixMap.MasterProc GetMasterMixChProc( int id, int inst ) { var s = Inst( inst ); int i = id & 0xFF; return s is not null && i < s.MasterProcs.Count ? s.MasterProcs[i] : null; }

	int Off( int field ) => W( m_pMMStateHdr + 4 * field ); // 1 MixCtl, 2 3D, 3 Sub, 4 Master, 5 Preset, 6 Event

	/// <summary>CreateMixCtls (UNSOLVED en el decomp; el recorrido es el mismo que PreProcessMixMap).</summary>
	public void CreateMixCtls()
	{
		MixCtlProcs.Clear();
		int offset = Off( 1 );
		if ( offset < 0 ) return;
		int hdr = m_pMMStateHdr + offset;
		int num = W( hdr );
		int pparams = hdr + 16;
		for ( int n = 0; n < num; n++ )
		{
			int inId = W( pparams );
			int swing = W( pparams + 4 );
			int mixInputId = (inId & unchecked((int)0xFFFF07FF)) | (m_ObjectIndex << 11);

			var pcurvedata = m_pNFSMixMap.GetCurveDataPtr( mixInputId );
			int pscaleaddr = m_pNFSMixMap.AddScaleIDs( pparams, 8, m_ObjectIndex, false );
			var pmcp = new NFSMixMap.MixCtlProc();
			m_pNFSMixMap.m_pMixCtlProc.Add( pmcp );
			m_pNFSMixMap.AssignMixCtlDataPtrs( pmcp, pparams, m_ObjectIndex, n );

			int nummapscales = (swing >> 16) & 0x1F;
			int nOBJID = (inId >> 16) & 0xE000;
			pmcp.S.MIXCTLOBJID = (inId & 0x0F000000) | (inId & 0x00FF0000) | nOBJID | n | (m_pNFSMixMap.m_MapType << 8);
			pmcp.S.Params = pparams;
			pmcp.S.nOffset = 0;
			int ntmp;
			if ( (swing & 0x8000) == 0 )
			{
				pmcp.S.nOffset = swing & 0x7FFF;
				ntmp = -pmcp.S.nOffset;
			}
			else ntmp = swing | unchecked((int)0xFFFF0000);
			pmcp.S.nRatio = 0x7FFF - NFSMixShape.GetQ15FromHundredthsdB( ntmp );

			pmcp.U.CmpdBOut[0] = 0;
			pmcp.U.pstCurveData = pcurvedata;
			pmcp.U.ppScaleRatios = pscaleaddr;
			MixCtlProcs.Add( pmcp );
			pparams += 8 + nummapscales * 4;
		}
	}

	public void Create3DMixCtls()
	{
		ThreeDProcs.Clear();
		int offset = Off( 2 );
		if ( offset < 0 ) return;
		int hdr = m_pMMStateHdr + offset;
		int num = W( hdr );
		int p = hdr + 16;
		for ( int n = 0; n < num; n++ )
		{
			NFSMixMap.ThreeDShared p3DSD;
			if ( m_ObjectIndex != 0 ) p3DSD = m_pFirstInstance.ThreeDProcs[n].S;
			else
			{
				p3DSD = new NFSMixMap.ThreeDShared { MapParams = p };
				m_pNFSMixMap.m_p3DMixCtlData_S.Add( p3DSD );
			}
			var proc = new NFSMixMap.ThreeDProc { S = p3DSD, U = new NFSMixMap.ThreeDUnique() };
			m_pNFSMixMap.m_p3DMixCtlProc.Add( proc );
			p3DSD.CurStateParams = p + 4;
			var u = proc.U;
			u.azimuth = 0;
			u.dBRolloff = 0;
			u.q15Rolloff = 0x7FFF;
			u.DopplerCents = 0;
			int pin = W( p3DSD.MapParams );
			u.nINPUTID = (m_ObjectIndex << 11) | (pin & unchecked((int)0xFFFF07FF));
			u.pInputsId = ((pin | (m_ObjectIndex << 11)) & 0x1FFFFFFF) | 0x60000000;
			ThreeDProcs.Add( proc );

			int numstates = (W( p ) >> 24) & 0xF;
			p += 4 + numstates * 24;
		}
	}

	public void CreateEvtMixCtls()
	{
		EvtProcs.Clear();
		int offset = Off( 6 );
		if ( offset < 0 ) return;
		int hdr = m_pMMStateHdr + offset;
		int num = W( hdr );
		int pEvt = hdr + 16;
		for ( int n = 0; n < num; n++ )
		{
			NFSMixMap.EvtShared pEVS;
			if ( m_ObjectIndex != 0 ) pEVS = m_pFirstInstance.EvtProcs[n].S;
			else pEVS = new NFSMixMap.EvtShared { MapParms = pEvt };
			var pEVP = new NFSMixMap.EvtProc { S = pEVS, U = new NFSMixMap.EvtUnique { reset_level = -10000 } };
			m_pNFSMixMap.m_pEvtMixCtlProc.Add( pEVP );

			int parms = pEVS.MapParms;
			int ntype = (W( parms ) >> 24) & 0xF;
			void Fix( int byteOff ) { if ( (W( byteOff ) & 0xFFF) == 0 ) m_pNFSMixMap.WriteWord( byteOff, W( byteOff ) | 1 ); }
			switch ( ntype )
			{
				case NFSMixMap.DMENV_AR:
				case NFSMixMap.DMENV_ATR:
					Fix( parms + 12 ); Fix( parms + 20 ); break;
				case NFSMixMap.DMENV_ASR:
					Fix( parms + 12 ); Fix( parms + 16 ); Fix( parms + 20 ); break;
			}

			var u = pEVP.U;
			u.msResetTime = 0.0f;
			u.msTimeElapsed = 0.0f;
			u.output = 0;
			u.qoutput = 0x7FFF;
			u.TriggerId = W( parms + 8 ) | (m_ObjectIndex << 11);
			u.ppScaleRatios = m_pNFSMixMap.AddScaleIDs( parms, 24, m_ObjectIndex, true );
			EvtProcs.Add( pEVP );

			int numscale = (W( parms + 4 ) >> 16) & 0xF;
			pEvt += 24 + numscale * 4;
		}
	}

	/// <summary>CreateSubMixChannels (UNSOLVED en el decomp; mismo recorrido que PreProcessMixMap).</summary>
	public void CreateSubMixChannels()
	{
		SubProcs.Clear();
		int offset = Off( 3 );
		if ( offset < 0 ) return;
		int hdr = m_pMMStateHdr + offset;
		int num = W( hdr );
		int p = hdr + 16;
		for ( int n = 0; n < num; n++ )
		{
			NFSMixMap.SubShared pSMSD;
			if ( m_ObjectIndex != 0 ) pSMSD = m_pFirstInstance.SubProcs[n].S;
			else
			{
				int id = W( p );
				int MixInID = (id & 0x10000000) | ((id & 0xFF00) << 8) | 0x20000000 | n;
				pSMSD = new NFSMixMap.SubShared { MIXCHINID = MixInID, MapParams = p, NumInputs = (id & 0x00FF0000) >> 16 };
			}
			var proc = new NFSMixMap.SubProc { S = pSMSD, U = new NFSMixMap.SubUnique() };
			m_pNFSMixMap.m_pSubChProc.Add( proc );
			SubProcs.Add( proc );
			int numin = (W( p ) & 0x00FF0000) >> 16;
			p += 8 + numin * 4;
		}
	}

	public void CreateMasterMixChannels()
	{
		MasterProcs.Clear();
		int offset = Off( 4 );
		if ( offset < 0 ) return;
		int hdr = m_pMMStateHdr + offset;
		int num = W( hdr );
		var chOut = new List<int[]>(); // m_pChOutArrays (NumUniqueSFXOBJs bloques de 16 int)
		int p = hdr + 16;
		int nid = 0;
		int[] pOutputs = null;
		for ( int n = 0; n < num; n++ )
		{
			NFSMixMap.MasterShared pMMSD;
			if ( m_ObjectIndex != 0 ) pMMSD = m_pFirstInstance.MasterProcs[n].S;
			else
			{
				int id = W( p );
				int MixInID = (id & 0x10000000) | ((id & 0xFF00) << 8) | 0x20000000 | n;
				pMMSD = new NFSMixMap.MasterShared { MapParams = p, MIXCHINID = MixInID, NumInputs = (id & 0x00FF0000) >> 16 };
			}
			var u = new NFSMixMap.MasterUnique();
			var proc = new NFSMixMap.MasterProc { S = pMMSD, U = u };
			m_pNFSMixMap.m_pMasterChProc.Add( proc );

			int sfxObjId = W( pMMSD.MapParams + 8 );
			u.outputID = sfxObjId | (m_ObjectIndex << 11);
			bool bisattached;
			if ( nid != sfxObjId || pOutputs is null )
			{
				pOutputs = NFSMixMap.NewOutputBlock();
				chOut.Add( pOutputs );
			}
			bisattached = m_pNFSMixMap.SETSFXID( u.outputID, pOutputs );
			u.pOutputs = pOutputs;
			for ( int o = 0; o < 0xF; o++ ) pOutputs[o] = 0;
			pOutputs[15] = bisattached ? 1 : 0;
			nid = sfxObjId;
			MasterProcs.Add( proc );

			int numin = (W( p ) & 0x00FF0000) >> 16;
			p += 12 + numin * 4;
		}
	}

	public void InitializeSubChannels()
	{
		foreach ( var proc in SubProcs )
		{
			int map = proc.S.MapParams;
			int numinputs = (int)(((uint)W( map ) >> 16) & 0xFF);
			var ids = new List<int>();
			for ( int j = 0; j < numinputs; j++ )
			{
				int chid = W( map + 8 + 4 * j );
				int ncnt = (chid >> 16) & 0xFF;
				int newid = chid & unchecked((int)0xFFFF07FF);
				if ( ncnt == m_StateIndex ) ids.Add( newid | (m_ObjectIndex << 11) );
				else for ( int nd = 0; nd < m_pNFSMixMap.RefCount( ncnt ); nd++ ) ids.Add( newid | (nd << 11) );
			}
			proc.U.pInputs = m_pNFSMixMap.AddSubChannelInputs( ids );
			proc.S.NumInputs = ids.Count;
		}
	}

	public void InitializeMasterChannels()
	{
		int pPresetTable = m_pMMStateHdr + Off( 5 );
		foreach ( var proc in MasterProcs )
		{
			int map = proc.S.MapParams;
			int nummapinputs = (int)(((uint)W( map ) >> 16) & 0xFF);
			proc.S.pPRESETS = pPresetTable;
			int nTotalPresets = W( pPresetTable ) & 0x1F;

			// los controles 3D van primero en la lista del mapa
			var threeD = new List<int>();
			var fixedIds = new List<int>();
			for ( int j = 0; j < nummapinputs; j++ )
			{
				int chid = W( map + 12 + 4 * j );
				if ( (int)((uint)chid & 0xE0000000) == unchecked((int)0x80000000) )
				{
					threeD.Add( (chid & unchecked((int)0xFFFF07FF)) | (m_ObjectIndex << 11) );
					continue;
				}
				int ncnt = (chid >> 16) & 0xFF;
				int nidv = chid & unchecked((int)0xFFFF07FF);
				if ( ncnt == m_StateIndex ) fixedIds.Add( nidv | (m_ObjectIndex << 11) );
				else for ( int nd = 0; nd < m_pNFSMixMap.RefCount( ncnt ); nd++ ) fixedIds.Add( nidv | (nd << 11) );
			}

			var all = new List<int>( fixedIds );
			all.AddRange( threeD );
			proc.U.pInputs = m_pNFSMixMap.AddMasterChannelInputs( all );
			proc.U.p3DData = threeD.Count > 0 ? proc.U.pInputs + fixedIds.Count : -1;
			proc.S.NumInputs = fixedIds.Count | (threeD.Count << 16);

			pPresetTable += 4 * (nTotalPresets + 1);
		}
	}
}
