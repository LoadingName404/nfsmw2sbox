using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Multijugador 07: CSTATEMGR_AICar de MW para los autos de otros jugadores. En MW el rival online es un auto de IA para
/// el sonido (SoundRacer::Construct) y lo suena un EAXAITunerCar de este gestor. Uno por cliente, creado en ejecución
/// (local, sin red) por el primer <see cref="MWCarSound"/> ajeno.
///  - CSTATEMGR_AICar::EnterWorld (PC 004f3000): hasta 4 estados (<see cref="MWMixer.AiInstanceCount"/>).
///  - CSTATEMGR_CarState::UpdateParams (PC 004e6330): un auto se conecta a un estado libre si está a menos de
///    m_fConnectDistance = 135 m de la cámara y se desconecta al salir (sin histéresis).
///  - CSTATEMGR_AICar::QueueSlots (PC 004e5c80): GINSU (CARSFX_SingleGinsuEng) si hacen falta menos de 3 motores
///    (rivales + 1 por los policías salvo en carrera rápida), si no solo AEMS (CARSFX_AEMSEngine).
///  - EAXSound::Update: UpdateParams de cada auto → mezclador (eMM_MAIN + eMM_AIRACECAR) → ProcessUpdate.
/// APROXIMACIONES: en MW la cantidad de rivales y la elección de GINSU se fijan al entrar a la carrera; aquí se cuentan
/// los autos ajenos con conductor cuando cada uno se conecta (sin policías, como carrera rápida). Mismo tope de pasos
/// por cuadro que MWCarSound.
/// </summary>
[Title( "MW AI Car Sound" )]
[Category( "NFSMW" )]
[Icon( "groups" )]
public sealed class MWAiCarSound : Component
{
	/// <summary>CSTATEMGR_CarState::m_fConnectDistance (CSTATEMGR_AICar::CSTATEMGR_AICar).</summary>
	[Property] public float ConnectDistance { get; set; } = 135f;
	[Property] public int MaxTicksPerUpdate { get; set; } = 3;

	public MWMixer Mixer { get; private set; }
	MWCarSound[] _slots;
	Vector3[] _prevPos;
	Vector3[] _vel;
	float _tickAcc;

	/// <summary>Autos conectados ahora.</summary>
	public int Connected => _slots == null ? 0 : _slots.Count( c => c != null );
	/// <summary>Pasos de 60 Hz corridos en el último cuadro (para medir).</summary>
	public int TicksLastFrame { get; private set; }

	/// <summary>El gestor de este cliente (lo crea si falta).</summary>
	public static MWAiCarSound Ensure( MWCarSound car )
	{
		var m = car.Scene.GetAllComponents<MWAiCarSound>().FirstOrDefault();
		if ( m != null && m.IsValid() ) return m;
		var go = car.Scene.CreateObject( true );
		go.Name = "MW AI car sound";
		go.Flags |= GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
		m = go.Components.Create<MWAiCarSound>();
		m.Setup( car );
		return m;
	}

	void Setup( MWCarSound car )
	{
		int n = MWMixer.AiInstanceCount;
		_slots = new MWCarSound[n];
		_prevPos = new Vector3[n];
		_vel = new Vector3[n];
		var mm = car.LoadMixMap();
		if ( mm == null || mm.Words == null || mm.Words.Count < 4 ) { Log.Warning( "MWAiCarSound: no se pudo leer el mapa del mezclador" ); return; }
		float[][] basin = null;
		if ( mm.BASinTable != null ) basin = mm.BASinTable.ToArray();
		Mixer = new MWMixer( n, Scene, mm.Words.ToArray(), mm.Reverb, basin );
	}

	protected override void OnUpdate()
	{
		if ( _slots == null ) return;
		var cars = Scene.GetAllComponents<MWCarSound>().ToList();

		// estados cuyo auto ya no es de IA (se bajó el conductor, cambió de dueño, se borró)
		for ( int i = 0; i < _slots.Length; i++ )
		{
			var c = _slots[i];
			if ( c == null ) continue;
			if ( c.IsValid() && c.IsAI && c.AiSlot == i && c.WantsAiSound ) continue;
			if ( c.IsValid() && c.IsAI && c.AiSlot == i ) c.StopAi();
			Free( i );
		}

		// CSTATEMGR_CarState::UpdateParams
		int remote = 0;
		foreach ( var c in cars ) if ( c.WantsAiSound ) remote++;
		bool ginsu = remote < 3; // QueueSlots sin policías (FEDatabase->IsQuickRaceMode)
		var cam = Scene.Camera;
		foreach ( var c in cars )
		{
			if ( !c.WantsAiSound ) continue;
			float d = cam != null ? (cam.WorldPosition - c.WorldPosition).Length * MWSpace.InchesToMeters : 0f;
			bool inRadius = d < ConnectDistance;
			int slot = SlotOf( c );
			if ( slot >= 0 )
			{
				if ( !inRadius ) { c.StopAi(); Free( slot ); }
			}
			else if ( inRadius )
			{
				int free = SlotOf( null );
				if ( free < 0 ) continue; // GetFreeState: sin estado libre no suena
				_slots[free] = c;
				_prevPos[free] = c.WorldPosition;
				_vel[free] = Vector3.Zero;
				c.StartAi( Mixer, free, ginsu );
			}
		}

		TicksLastFrame = 0;
		if ( Connected == 0 ) { _tickAcc = 0f; return; }

		// "auto del jugador" para las distancias del mezclador, y su cámara
		if ( Mixer != null )
		{
			Mixer.RefCar = null;
			Mixer.POV = 2;
			foreach ( var c in cars )
			{
				if ( !c.SandboxCar.IsValid() || !c.SandboxCar.IsLocalDriver ) continue;
				Mixer.RefCar = c.GameObject;
				if ( c.ChaseCamera.IsValid() ) Mixer.POV = c.ChaseCamera.CurrentPov;
			}
		}

		// velocidad de cada auto (m/s) para el Doppler, por cuadro
		float dt = Time.Delta;
		for ( int i = 0; i < _slots.Length; i++ )
		{
			var c = _slots[i];
			if ( c == null ) continue;
			var p = c.WorldPosition;
			if ( dt > 0f ) _vel[i] = (p - _prevPos[i]) * MWSpace.InchesToMeters / dt;
			_prevPos[i] = p;
		}

		_tickAcc = MathF.Min( _tickAcc + Time.Delta, 0.25f );
		float step = 1f / MWCarSound.TickRate;
		int ticks = 0;
		while ( _tickAcc >= step && ticks < MaxTicksPerUpdate )
		{
			_tickAcc -= step;
			Tick( step );
			ticks++;
		}
		if ( ticks >= MaxTicksPerUpdate ) _tickAcc = MathF.Min( _tickAcc, step );
		TicksLastFrame = ticks;
	}

	void Tick( float t )
	{
		for ( int i = 0; i < _slots.Length; i++ ) if ( _slots[i] != null ) _slots[i].TickAiParams( t );
		if ( Mixer != null && Mixer.IsReady )
		{
			for ( int i = 0; i < _slots.Length; i++ )
			{
				var c = _slots[i];
				if ( c == null ) continue;
				// SFXCTL_3DCarPos: posición del motor = auto + adelante·0,2 m (SFXCTL_Engine::UpdateParams)
				var pos = c.WorldPosition * MWSpace.InchesToMeters + c.WorldRotation.Forward * 0.2f;
				Mixer.SetAiPos( i, true, pos, _vel[i] );
			}
			Mixer.Process( t );
		}
		for ( int i = 0; i < _slots.Length; i++ ) if ( _slots[i] != null ) _slots[i].TickAiProcess( t );
	}

	int SlotOf( MWCarSound c )
	{
		for ( int i = 0; i < _slots.Length; i++ ) if ( _slots[i] == c ) return i;
		return -1;
	}

	void Free( int i )
	{
		_slots[i] = null;
		if ( Mixer != null ) Mixer.SetAiPos( i, false, Vector3.Zero, Vector3.Zero );
	}

	protected override void OnDestroy()
	{
		if ( _slots == null ) return;
		for ( int i = 0; i < _slots.Length; i++ )
		{
			var c = _slots[i];
			if ( c != null && c.IsValid() && c.IsAI ) c.StopAi();
			_slots[i] = null;
		}
	}
}
