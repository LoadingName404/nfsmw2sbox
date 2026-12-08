using System;
using System.Collections.Generic;

/// <summary>
/// Tuneo 04: mejoras de rendimiento por paquete (Physics::Upgrades) y ajustes finos (Physics::Tunings) de MW, editables con
/// la tecla C de Sandbox (BITACORA "Tuneo: investigación", puntos 3, 6 y 7; "Tuneo 04").
/// Va en la RAÍZ del auto (el menú de C solo lista los componentes de la raíz). Sandbox pone el valor en el host
/// (GameManager.ChangeProperty) y refresca el objeto; con Sync( FromHost ) llega a todos, también al conductor (el dueño, que
/// es quien simula) y a quien entra después. Las [Property] se guardan con la partida y las copia el duplicador.
/// <list type="bullet">
/// <item>Niveles: cada cliente, al ver que cambiaron, arma las estadísticas con MWUpgrades.Apply (mezcla de PC) y se las da a
/// MWVehicle.ApplySpec. Lo hacen todos los clientes, no solo el que simula: es solo dato (sin simular) y los demás lo usan para
/// las ruedas de los proxies (MWNetState.PlaceWheels), el HUD y cuando pasan a ser dueños.</item>
/// <item>Ajustes finos: la física los lee cada paso de MWVehicleContext.Tunings (PVehicle::GetTunings, que en el juego apunta al
/// registro del jugador), así que no hay nada que recalcular.</item>
/// </list>
/// Qué se puede cambiar, como el garaje de MW: el nivel de un paquete hasta el máximo del auto (los 6 autos de bonificación,
/// incluido el BMW de la base, solo tienen nitro) y cada ajuste fino solo si CustomTuningScreen::IsTuningAvailable (PC 00593f20)
/// lo permite: dirección, manejo y altura con suspensión mejorada; frenos con frenos mejorados; nitro y turbo con su mejora;
/// aerodinámica con un alerón o un kit que no sean de serie (piezas: tuneo 05; hasta entonces no se puede).
/// APROXIMACIÓN: MW esconde lo que no se puede tunear; en .csx no existe ShowIf ("Attribute type 'ShowIf' is unavailable"),
/// así que el menú de C muestra todo y el host devuelve el valor: un nivel mayor que el máximo del auto baja al máximo y un
/// ajuste no disponible vuelve a 0 (el deslizador salta de vuelta). Range también es fijo (0..4) para todos los autos.
/// </summary>
[Title( "MW Car Tuning" )]
[Category( "NFSMW" )]
[Icon( "speed" )]
public sealed class MWCarTuning : Component
{
	// ---------------------------------------------------------------- mejoras de rendimiento (nivel 0 = de serie)
	// Range es fijo (1..4 según el auto en MW): el host baja al máximo del auto lo que se pase.

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Tires" ), Range( 0, 4 ), Step( 1 )]
	public int TiresLevel { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Brakes" ), Range( 0, 4 ), Step( 1 )]
	public int BrakesLevel { get; set; }

	/// <summary>Chassis: en el garaje de MW es "Suspensión".</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Suspension" ), Range( 0, 4 ), Step( 1 )]
	public int ChassisLevel { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Transmission" ), Range( 0, 4 ), Step( 1 )]
	public int TransmissionLevel { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Engine" ), Range( 0, 4 ), Step( 1 )]
	public int EngineLevel { get; set; }

	/// <summary>Induction: turbo o compresor.</summary>
	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Turbo" ), Range( 0, 4 ), Step( 1 )]
	public int InductionLevel { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Performance" ), Title( "Nitrous" ), Range( 0, 4 ), Step( 1 )]
	public int NosLevel { get; set; }

	// ---------------------------------------------------------------- ajustes finos (−1..1, Physics::Tunings)

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Steering" ), Range( -1f, 1f ), Step( 0.05f )]
	public float SteeringTuning { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Handling" ), Range( -1f, 1f ), Step( 0.05f )]
	public float HandlingTuning { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Brakes" ), Range( -1f, 1f ), Step( 0.05f )]
	public float BrakesTuning { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Ride Height" ), Range( -1f, 1f ), Step( 0.05f )]
	public float RideHeightTuning { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Aerodynamics" ), Range( -1f, 1f ), Step( 0.05f )]
	public float AerodynamicsTuning { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Nitrous" ), Range( -1f, 1f ), Step( 0.05f )]
	public float NosTuning { get; set; }

	[Property, ClientEditable, Sync( SyncFlags.FromHost ), Group( "Tuning" ), Title( "Turbo" ), Range( -1f, 1f ), Step( 0.05f )]
	public float InductionTuning { get; set; }

	// ---------------------------------------------------------------- qué se puede cambiar (cada cliente lo calcula de los datos)

	public bool CanUpgradeTires { get; private set; }
	public bool CanUpgradeBrakes { get; private set; }
	public bool CanUpgradeChassis { get; private set; }
	public bool CanUpgradeTransmission { get; private set; }
	public bool CanUpgradeEngine { get; private set; }
	public bool CanUpgradeInduction { get; private set; }
	public bool CanUpgradeNos { get; private set; }

	/// <summary>
	/// Hay un alerón (ranura 44) o un kit de carrocería (ranura 23) que no son de serie (IsTuningAvailable, AERODYNAMICS). Lo
	/// pondrá el mecanismo de piezas (tuneo 05); hasta entonces es falso y el ajuste de aerodinámica no se puede usar.
	/// </summary>
	public bool HasAeroParts { get; set; }

	public bool SteeringAvailable { get; private set; }
	public bool HandlingAvailable { get; private set; }
	public bool BrakesAvailable { get; private set; }
	public bool RideHeightAvailable { get; private set; }
	public bool AerodynamicsAvailable { get; private set; }
	public bool NosAvailable { get; private set; }
	public bool InductionAvailable { get; private set; }

	/// <summary>Máximo de cada paquete (índice = MWUpgradeType); 0 hasta que haya datos.</summary>
	public int MaxLevel( MWUpgradeType type ) => _max == null ? 0 : _max[(int)type];

	MWVehicle _vehicle;
	MWCarSpec _stock;
	int[] _max;
	int[] _applied;     // niveles con los que se armó el Spec actual
	bool _hasApplied;
	MWTunings _tunings;

	static bool IsHostOrOffline() => !Networking.IsActive || Networking.IsHost;

	protected override void OnStart()
	{
		_vehicle = Components.Get<MWVehicle>( FindMode.EverythingInSelf );
		_tunings = new MWTunings();
	}

	/// <summary>Niveles de las propiedades, en el orden de MWUpgradeType.</summary>
	public int[] Levels() => new int[] { TiresLevel, BrakesLevel, ChassisLevel, TransmissionLevel, EngineLevel, InductionLevel, NosLevel };

	protected override void OnUpdate()
	{
		if ( !_vehicle.IsValid() || _vehicle.StockSpec == null || _vehicle.Context == null ) return;
		if ( _stock != _vehicle.StockSpec ) ReadLimits();

		// el host deja cada nivel entre 0 y el máximo del auto (Range es el mismo para todos los autos)
		if ( IsHostOrOffline() ) ClampLevels();

		// un cliente que recibe un nivel fuera de rango antes de que el host lo corrija: el juego (SetLevel) no lo aplicaría
		var levels = Levels();
		if ( !_hasApplied || !Same( levels, _applied ) )
		{
			_applied = levels;
			_hasApplied = true;
			_vehicle.ApplySpec( MWUpgrades.Apply( _stock, levels ) );
		}

		UpdateTunings();
		if ( IsHostOrOffline() ) ResetUnavailableTunings();
	}

	/// <summary>Host: un ajuste fino que el auto no permite (ver arriba) vuelve a 0. Solo escribe lo que cambia.</summary>
	void ResetUnavailableTunings()
	{
		if ( !SteeringAvailable && SteeringTuning != 0f ) SteeringTuning = 0f;
		if ( !HandlingAvailable && HandlingTuning != 0f ) HandlingTuning = 0f;
		if ( !BrakesAvailable && BrakesTuning != 0f ) BrakesTuning = 0f;
		if ( !RideHeightAvailable && RideHeightTuning != 0f ) RideHeightTuning = 0f;
		if ( !AerodynamicsAvailable && AerodynamicsTuning != 0f ) AerodynamicsTuning = 0f;
		if ( !NosAvailable && NosTuning != 0f ) NosTuning = 0f;
		if ( !InductionAvailable && InductionTuning != 0f ) InductionTuning = 0f;
	}

	void ReadLimits()
	{
		_stock = _vehicle.StockSpec;
		_max = new int[MWUpgrades.NumTypes];
		for ( int i = 0; i < MWUpgrades.NumTypes; i++ ) _max[i] = MWUpgrades.GetMaxLevel( _stock, (MWUpgradeType)i );
		CanUpgradeTires = _max[(int)MWUpgradeType.Tires] > 0;
		CanUpgradeBrakes = _max[(int)MWUpgradeType.Brakes] > 0;
		CanUpgradeChassis = _max[(int)MWUpgradeType.Chassis] > 0;
		CanUpgradeTransmission = _max[(int)MWUpgradeType.Transmission] > 0;
		CanUpgradeEngine = _max[(int)MWUpgradeType.Engine] > 0;
		CanUpgradeInduction = _max[(int)MWUpgradeType.Induction] > 0;
		CanUpgradeNos = _max[(int)MWUpgradeType.Nos] > 0;
		_hasApplied = false;
	}

	/// <summary>Solo escribe lo que cambia (cada escritura de una [Sync] viaja por la red).</summary>
	void ClampLevels()
	{
		int x;
		x = Clamp( TiresLevel, MWUpgradeType.Tires ); if ( x != TiresLevel ) TiresLevel = x;
		x = Clamp( BrakesLevel, MWUpgradeType.Brakes ); if ( x != BrakesLevel ) BrakesLevel = x;
		x = Clamp( ChassisLevel, MWUpgradeType.Chassis ); if ( x != ChassisLevel ) ChassisLevel = x;
		x = Clamp( TransmissionLevel, MWUpgradeType.Transmission ); if ( x != TransmissionLevel ) TransmissionLevel = x;
		x = Clamp( EngineLevel, MWUpgradeType.Engine ); if ( x != EngineLevel ) EngineLevel = x;
		x = Clamp( InductionLevel, MWUpgradeType.Induction ); if ( x != InductionLevel ) InductionLevel = x;
		x = Clamp( NosLevel, MWUpgradeType.Nos ); if ( x != NosLevel ) NosLevel = x;
	}

	int Clamp( int level, MWUpgradeType type )
	{
		int max = _max[(int)type];
		if ( level < 0 ) return 0;
		if ( level > max ) return max;
		return level;
	}

	static bool Same( int[] a, int[] b )
	{
		if ( a == null || b == null || a.Length != b.Length ) return false;
		for ( int i = 0; i < a.Length; i++ ) if ( a[i] != b[i] ) return false;
		return true;
	}

	/// <summary>
	/// CustomTuningScreen::IsTuningAvailable (PC 00593f20) con los niveles actuales, y los valores que ve la física (0 si el
	/// ajuste no está disponible, también en un cliente que todavía no recibió la corrección del host; límites ±1 de
	/// Tunings::LowerLimit/UpperLimit).
	/// </summary>
	void UpdateTunings()
	{
		bool chassis = ChassisLevel > 0;
		SteeringAvailable = chassis;
		HandlingAvailable = chassis;
		RideHeightAvailable = chassis;
		BrakesAvailable = BrakesLevel > 0;
		AerodynamicsAvailable = HasAeroParts;
		NosAvailable = NosLevel > 0;
		InductionAvailable = InductionLevel > 0;

		var v = _tunings.Value;
		v[(int)MWTuningPath.Steering] = SteeringAvailable ? Limit( SteeringTuning ) : 0f;
		v[(int)MWTuningPath.Handling] = HandlingAvailable ? Limit( HandlingTuning ) : 0f;
		v[(int)MWTuningPath.Brakes] = BrakesAvailable ? Limit( BrakesTuning ) : 0f;
		v[(int)MWTuningPath.RideHeight] = RideHeightAvailable ? Limit( RideHeightTuning ) : 0f;
		v[(int)MWTuningPath.Aerodynamics] = AerodynamicsAvailable ? Limit( AerodynamicsTuning ) : 0f;
		v[(int)MWTuningPath.Nos] = NosAvailable ? Limit( NosTuning ) : 0f;
		v[(int)MWTuningPath.Induction] = InductionAvailable ? Limit( InductionTuning ) : 0f;
		_vehicle.Context.Tunings = _tunings;
	}

	static float Limit( float x ) => MathF.Max( MWTunings.LowerLimit, MathF.Min( MWTunings.UpperLimit, x ) );
}
