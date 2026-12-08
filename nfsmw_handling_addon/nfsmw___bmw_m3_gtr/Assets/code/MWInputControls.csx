
/// <summary>MWInputControls (Interfaces/Simables/IINput.h): lo que el jugador pide en este paso.</summary>
public sealed class MWInputControls
{
	public float Gas;
	public float Brake;
	public float HandBrake;
	public float Steering;
	public bool Nos;
}

/// <summary>
/// Lo que la física consulta del vehículo / jugador (IVehicle, IPlayer, PlayerSettings).
/// Valores por defecto = auto de serie, carrera normal, control de estabilidad activado.
/// </summary>
public sealed class MWVehicleContext
{
	public float SimTime;
	public bool IsStaging;
	public bool IsDestroyed;
	public bool IsDragRace;
	public float PerfectLaunch;
	public bool InGameBreaker;
	public bool StabilityControl = true;
	public bool AutomaticShift = true;
	/// <summary>Tuneo 04: PVehicle::GetTunings (ajustes finos del jugador). null = sin ajustes (como en el juego, un auto que
	/// no es del jugador); los pone MWCarTuning.</summary>
	public MWTunings Tunings;

	/// <summary>Velocidad con signo según el eje adelante (IVehicle::GetSpeed).</summary>
	public float Speed;

	/// <summary>|velocidad| (IVehicle::GetAbsoluteSpeed).</summary>
	public float AbsoluteSpeed;
}

