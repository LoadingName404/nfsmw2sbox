namespace MWHandling;

/// <summary>
/// Conversión entre el espacio de MW (X derecha, Y arriba, Z adelante, metros) y el de s&box
/// (X adelante, Y izquierda, Z arriba, pulgadas).
///
/// El cambio de ejes tiene determinante -1 (es una reflexión), así que los pseudovectores
/// (velocidad angular, torque) cambian de signo además de reordenarse.
/// </summary>
public static class MWSpace
{
	public const float MetersToInches = 39.3701f;
	public const float InchesToMeters = 1f / MetersToInches;

	/// <summary>Dirección / vector polar MW -> s&box (sin escala).</summary>
	public static Vector3 Dir( V3 v ) => new( v.z, -v.x, v.y );

	/// <summary>Dirección / vector polar s&box -> MW (sin escala).</summary>
	public static V3 Dir( Vector3 v ) => new( -v.y, v.z, v.x );

	/// <summary>Posición o velocidad MW (metros) -> s&box (pulgadas).</summary>
	public static Vector3 ToSbox( V3 v ) => Dir( v ) * MetersToInches;

	/// <summary>Posición o velocidad s&box (pulgadas) -> MW (metros).</summary>
	public static V3 ToMW( Vector3 v ) => Dir( v ) * InchesToMeters;

	/// <summary>Velocidad angular MW (rad/s) -> s&box (rad/s).</summary>
	public static Vector3 AngularToSbox( V3 w ) => new( -w.z, w.x, -w.y );

	/// <summary>Velocidad angular s&box (rad/s) -> MW (rad/s).</summary>
	public static V3 AngularToMW( Vector3 w ) => new( w.y, -w.z, -w.x );

	public static Basis ToBasis( Rotation rot, Vector3 position ) => new()
	{
		Right = Dir( rot.Right ),
		Up = Dir( rot.Up ),
		Forward = Dir( rot.Forward ),
		Position = ToMW( position ),
	};
}
