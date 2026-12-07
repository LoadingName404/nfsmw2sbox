using System;

/// <summary>
/// Enlace del auto de MW con el modo Sandbox de Facepunch (tarea 15).
///
/// - Asiento: un <see cref="BaseChair"/> (tecla de usar para subir/bajar).
/// - Red: al sentarse alguien, el host le pasa la propiedad del objeto (AssignOwnership); al bajarse vuelve al host.
///   Así simula y lee la entrada el cliente del conductor, sin demora, y manda pose (s&box) y estado (MWNetState) a
///   los demás. Si el conductor se desconecta, el auto vuelve al host (NetworkOrphaned.Host).
/// - Entrada: en el cliente del conductor, con las teclas que ese jugador eligió en el menú (<see cref="MWControls"/>:
///   un <see cref="ClientInput"/> por acción, LocalDown/LocalPressed) → <see cref="MWVehicle.OverrideControls"/>. Bajarse también (TryLeave → BaseChair.AskToLeave, un [Rpc.Host] que
///   exige que lo llame el dueño del jugador). El ControlSystem de Sandbox (OnControl, en el host) no se usa.
/// - Cámara: en .csx no existe ICameraModifier. MWChaseCamera (hijo "ChaseCamera") corre solo para quien maneja y
///   pisa la vista del jugador en Local.IPlayerEvents.OnCameraPostSetup (posición, rotación y FOV de MW).
/// - Sonido: sin sonido propio; lo hace MWCarSound (tarea 02).
/// </summary>
[Title( "MW Sandbox Car" )]
[Category( "NFSMW" )]
[Icon( "directions_car" )]
public sealed class MWSandboxCar : Component, IPlayerControllable, IPhysgunEvent
{
	[Property] public MWVehicle Vehicle { get; set; }
	/// APROXIMACIÓN (tarea 16): la posición del asiento del prefab (Seat -2,15,-33; Eye -6,15,14, ejes del auto en
	/// pulgadas) no sale del juego: se midió con los huesos del personaje de Sandbox sentado (pose Chair) para que la
	/// cadera y la cabeza queden donde las tiene el conductor de MW (KIT00_DRIVER: cadera ≈ 0,35 m, cabeza x ≈ −0,05 m
	/// del modelo). El personaje sentado (~55 in) no entra en el interior (~40 in): los pies quedan bajo el piso.
	[Property] public BaseChair Seat { get; set; }
	[Property] public MWChaseCamera ChaseCamera { get; set; }

	/// <summary>Teclas del jugador local (tarea 18, controles 02): las elige cada uno en la página del menú
	/// (MWSettingsPage) y se leen de su archivo en FileSystem.Data, con caché. Ids y valores por defecto (las acciones
	/// de Sandbox de antes: Forward, Backward, Left, Right, Jump, Run, SlotNext/Prev, Reload, Use) en MWControls.</summary>
	MWControls _controls;

	TimeSince _sinceSeated; // para no bajarse con la misma tecla con que se subió
	bool _wasOccupied;

	PlayerController _lockedPlayer; // conductor local al que se le bloqueó la mirada
	bool _lockedPlayerHadLook;
	bool _lockedPlayerHadThirdPerson;

	/// <summary>El jugador de este cliente va sentado al volante.</summary>
	public bool IsLocalDriver
	{
		get
		{
			if ( !Seat.IsValid() || !Seat.IsOccupied ) return false;
			var p = Seat.GetOccupant();
			return p.IsValid() && !p.IsProxy;
		}
	}

	protected override void OnAwake()
	{
		_controls = new MWControls();
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( Seat == null ) Seat = Components.Get<BaseChair>();
		if ( ChaseCamera == null ) ChaseCamera = Components.Get<MWChaseCamera>( FindMode.EverythingInSelfAndDescendants );
		if ( Vehicle.IsValid() )
		{
			Vehicle.ReadLocalInput = false;
			Vehicle.HasDriver = IsSeatOccupied();
		}
	}

	// ------------------------------------------------------------------ physgun
	// Pickup corre en el cliente que agarra y Drop en el que simula: se avisa a todos para que lo vea quien simula.
	public void OnPhysgunPickup() { SetPhysgunHeld( true ); }
	public void OnPhysgunDrop() { SetPhysgunHeld( false ); }

	[Rpc.Broadcast]
	void SetPhysgunHeld( bool held )
	{
		if ( Vehicle.IsValid() ) Vehicle.PhysgunHeld = held;
	}

	// ------------------------------------------------------------------ ControlSystem (host)
	public bool CanControl( Player player ) => true;

	/// <summary>Sin uso: todo se lee en el cliente del conductor (ver ReadDriverInput y TryLeave).</summary>
	public void OnControl() { }

	/// <summary>
	/// Bajarse, en el cliente del conductor (multijugador 02). Con la mirada apagada (LockLook) Sandbox ya no saca al
	/// jugador con la tecla de usar, así que se hace aquí con la misma tecla. <c>BaseChair.AskToLeave</c> es
	/// <c>[Rpc.Host]</c> y descarta la llamada si <c>Rpc.Caller</c> no es el dueño del jugador: llamarlo desde el host
	/// (antes, en OnControl) solo funcionaba si el que manejaba era el host. Llamado desde el cliente del conductor
	/// viaja al host con él como Caller, igual que hace SitMoveMode.FailPressing de Sandbox.
	/// </summary>
	void TryLeave()
	{
		if ( !_controls.Get( MWControls.Leave ).LocalPressed() || _sinceSeated <= 0.5f ) return;
		var occupant = Seat.GetOccupant();
		if ( occupant.IsValid() ) Seat.AskToLeave( occupant );
	}

	protected override void OnStart()
	{
		// si el conductor se desconecta, el auto queda del host (por defecto el prefab lo destruiría)
		if ( Networking.IsHost && !IsProxy ) Network.SetOrphanedMode( NetworkOrphaned.Host );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Vehicle.IsValid() ) return;
		bool occ = Seat.IsValid() && Seat.IsOccupied;
		if ( occ && !_wasOccupied ) _sinceSeated = 0;
		_wasOccupied = occ;
		// multijugador 04: la simulación de MW (y sus choques) solo corre con alguien al volante; sin conductor el auto
		// es un objeto de s&box en todos los clientes (MWVehicle.Parked). El asiento lo sincroniza Sandbox.
		Vehicle.HasDriver = occ;

		if ( Networking.IsHost ) UpdateOwner();
		// antes del IsProxy: justo al sentarse el auto todavía puede ser del host
		if ( IsLocalDriver ) TryLeave();
		if ( IsProxy ) return;

		// manejo: lo lee y lo simula el cliente del conductor (dueño del objeto)
		if ( IsLocalDriver ) ReadDriverInput();
		// sin conductor MWVehicle no simula (objeto de s&box)
		else Vehicle.OverrideControls = null;
	}

	/// <summary>Host: el dueño del auto es el conductor; sin conductor (o si maneja el host), el host.</summary>
	void UpdateOwner()
	{
		Connection want = null;
		if ( IsSeatOccupied() )
		{
			var p = Seat.GetOccupant();
			if ( p.IsValid() && p.Network.Owner != null && p.Network.Owner != Connection.Local ) want = p.Network.Owner;
		}
		var now = Network.Owner;
		if ( now == Connection.Local ) now = null;
		if ( now == want ) return;
		if ( want == null ) Network.DropOwnership();
		else Network.AssignOwnership( want );
	}

	bool IsSeatOccupied() => Seat.IsValid() && Seat.IsOccupied;

	void ReadDriverInput()
	{
		if ( Vehicle.Engine == null ) return;
		var amounts = Seat.GetOccupant().Components.Get<Player>();
		var c = _controls;
		// Caja (controles 03): InputPlayer::IsAutomaticShift (PC @ 0068d090) lee PlayerSettings::Transmission del
		// jugador en cada llamada, así que el cambio en el menú vale al momento. Aquí, el ajuste del que maneja (su
		// archivo, releído cada ~1 s); solo lo usa este cliente, que es el que simula.
		Vehicle.AutomaticShift = !c.ManualTransmission;
		Vehicle.OverrideControls = new MWInputControls
		{
			Gas = Analog( c.Get( MWControls.Gas ), amounts ),
			Brake = Analog( c.Get( MWControls.Brake ), amounts ),
			Steering = Math.Clamp( Analog( c.Get( MWControls.SteerRight ), amounts ) - Analog( c.Get( MWControls.SteerLeft ), amounts ), -1f, 1f ),
			HandBrake = c.Get( MWControls.Handbrake ).LocalDown() ? 1f : 0f,
			Nos = c.Get( MWControls.Nitro ).LocalDown(),
		};
		if ( c.Get( MWControls.ShiftUp ).LocalPressed() ) Vehicle.Shift( 1 );
		if ( c.Get( MWControls.ShiftDown ).LocalPressed() ) Vehicle.Shift( -1 );
		if ( c.Get( MWControls.ResetCar ).LocalPressed() ) Vehicle.ResetVehicle();
	}

	/// <summary>Como ClientInput.GetAnalog, pero en el cliente del conductor: cuánto se aprieta (gatillos/stick, que
	/// Sandbox anota en Player.ActionAmounts) o 1 si es una tecla. Con una tecla suelta (HasKey) vale 1; si el jugador
	/// deja una acción de Sandbox, el mando sigue siendo progresivo (tarea 13).</summary>
	static float Analog( ClientInput input, Player driver )
	{
		if ( !input.LocalDown() ) return 0f;
		if ( input.HasKey || driver == null ) return 1f;
		var a = driver.ActionAmounts;
		return a != null && a.ContainsKey( input.Action ) ? a[input.Action] : 1f;
	}

	// ------------------------------------------------------------------ cámara (cada cliente)
	/// <summary>
	/// La cámara de MW corre solo en el cliente que maneja; MWChaseCamera pisa la vista del jugador en
	/// OnCameraPostSetup (ver allí). El punto de ojos del asiento queda como está.
	/// </summary>
	protected override void OnUpdate()
	{
		bool local = IsLocalDriver;
		if ( ChaseCamera.IsValid() ) ChaseCamera.RunCamera = local;
		LockLook( local );
	}

	/// <summary>
	/// Mientras este cliente maneja se apagan los controles de mirada del jugador (la cabeza queda al frente; la vista
	/// la da solo MWChaseCamera) y se fija la primera persona; al bajarse se restaura todo.
	/// </summary>
	void LockLook( bool local )
	{
		var occupant = local ? Seat.GetOccupant() : null;
		if ( _lockedPlayer.IsValid() && _lockedPlayer != occupant ) Unlock();
		if ( !occupant.IsValid() ) return;
		if ( _lockedPlayer != occupant )
		{
			_lockedPlayer = occupant;
			_lockedPlayerHadLook = occupant.UseLookControls;
			_lockedPlayerHadThirdPerson = occupant.ThirdPerson;
		}
		occupant.UseLookControls = false;
		occupant.EyeAngles = new Angles( 0f, 0f, 0f );
		// Tercera persona fija (tarea 16): el conductor de MW ya no se dibuja y en su lugar va el personaje del jugador.
		// En primera persona Sandbox dibuja el cuerpo pero oculta la cabeza (etiqueta "viewer" excluida en la cámara):
		// en la cámara de MW se veía sin cabeza. La vista la sigue dando MWChaseCamera. Fijarla también anula el cambio
		// 1.ª/3.ª persona de Sandbox, que usa la misma tecla que el cambio de cámara de MW (View = C).
		occupant.ThirdPerson = true;
		// Sin el aviso "[E] Sit": sentado, el jugador apunta a su propio asiento (Hovered = este BaseChair) y Sandbox lo
		// lista en PlayerController.Tooltips. Solo se vacía la lista (es visual): el sistema de "presionar" sigue activo,
		// porque bajarse depende de él (Usar sin nada que presionar → SitMoveMode FailPressing → BaseChair.AskToLeave).
		occupant.Tooltips.Clear();
	}

	void Unlock()
	{
		if ( _lockedPlayer.IsValid() )
		{
			_lockedPlayer.UseLookControls = _lockedPlayerHadLook;
			_lockedPlayer.ThirdPerson = _lockedPlayerHadThirdPerson;
		}
		_lockedPlayer = null;
	}

	protected override void OnDisabled()
	{
		Unlock();
		// pruebas por script (tareas/00_COMUN.md): con este componente apagado se maneja con OverrideControls
		if ( Vehicle.IsValid() ) Vehicle.HasDriver = true;
	}
}
