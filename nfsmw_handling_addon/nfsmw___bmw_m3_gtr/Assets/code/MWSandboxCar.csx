using System;

/// <summary>
/// Enlace del auto de MW con el modo Sandbox de Facepunch (tarea 15).
///
/// - Asiento: un <see cref="BaseChair"/> (tecla de usar para subir/bajar). Mientras alguien va sentado, el
///   ControlSystem de Sandbox llama a OnControl en el host con las teclas del conductor (<see cref="ClientInput"/>),
///   que pasan a <see cref="MWVehicle.OverrideControls"/>.
/// - Simulación: la corre quien tiene la autoridad del objeto (el host); los demás ven la pose por red.
///   APROXIMACIÓN: en los clientes que no son el host, el modelo y los efectos no reciben el estado de la simulación.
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

	[Property, Group( "Input" )] public ClientInput Forward { get; set; } = new ClientInput { Action = "Forward" };
	[Property, Group( "Input" )] public ClientInput Back { get; set; } = new ClientInput { Action = "Backward" };
	[Property, Group( "Input" )] public ClientInput Left { get; set; } = new ClientInput { Action = "Left" };
	[Property, Group( "Input" )] public ClientInput Right { get; set; } = new ClientInput { Action = "Right" };
	[Property, Group( "Input" )] public ClientInput Handbrake { get; set; } = new ClientInput { Action = "Jump" };
	[Property, Group( "Input" )] public ClientInput Nitro { get; set; } = new ClientInput { Action = "Run" };
	[Property, Group( "Input" )] public ClientInput ShiftUp { get; set; } = new ClientInput { Action = "SlotNext" };
	[Property, Group( "Input" )] public ClientInput ShiftDown { get; set; } = new ClientInput { Action = "SlotPrev" };
	[Property, Group( "Input" )] public ClientInput ResetCar { get; set; } = new ClientInput { Action = "Reload" };
	[Property, Group( "Input" )] public ClientInput Leave { get; set; } = new ClientInput { Action = "Use" };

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
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( Seat == null ) Seat = Components.Get<BaseChair>();
		if ( ChaseCamera == null ) ChaseCamera = Components.Get<MWChaseCamera>( FindMode.EverythingInSelfAndDescendants );
		if ( Vehicle.IsValid() ) Vehicle.ReadLocalInput = false;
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

	// ------------------------------------------------------------------ manejo (host)
	public bool CanControl( Player player ) => true;

	public void OnControl()
	{
		if ( !Vehicle.IsValid() || Vehicle.Engine == null ) return;

		Vehicle.OverrideControls = new InputControls
		{
			Gas = Forward.GetAnalog(),
			Brake = Back.GetAnalog(),
			Steering = Math.Clamp( Right.GetAnalog() - Left.GetAnalog(), -1f, 1f ),
			HandBrake = Handbrake.Down() ? 1f : 0f,
			Nos = Nitro.Down(),
		};
		if ( ShiftUp.Pressed() ) Vehicle.Shift( 1 );
		if ( ShiftDown.Pressed() ) Vehicle.Shift( -1 );
		if ( ResetCar.Pressed() ) Vehicle.ResetVehicle();
		// Bajarse: con la mirada apagada (LockLook) Sandbox ya no saca al jugador con la tecla de usar, así que se
		// hace aquí con la misma tecla.
		if ( Leave.Pressed() && _sinceSeated > 0.5f )
		{
			var occupant = Seat.GetOccupant();
			if ( occupant.IsValid() ) Seat.AskToLeave( occupant );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || !Vehicle.IsValid() ) return;
		bool occ = Seat.IsValid() && Seat.IsOccupied;
		if ( occ && !_wasOccupied ) _sinceSeated = 0;
		_wasOccupied = occ;
		// sin conductor: MWVehicle (ReadLocalInput apagado) deja el auto con freno de mano
		if ( !Seat.IsValid() || !Seat.IsOccupied ) Vehicle.OverrideControls = null;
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
	}
}
