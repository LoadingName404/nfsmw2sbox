/// <summary>
/// Conversión entre el espacio de MW (X derecha, Y arriba, Z adelante, metros) y el de s&box
/// (X adelante, Y izquierda, Z arriba, pulgadas).
///
/// El cambio de ejes tiene determinante -1 (es una reflexión), así que los pseudovectores
/// (velocidad angular, torque) cambian de signo además de reordenarse.
/// En .csx los vectores MW también son Vector3, así que las dos direcciones tienen nombres distintos
/// (en Code/MW era una sobrecarga Dir(V3) / Dir(Vector3)).
/// </summary>
public static class MWSpace
{
	// tarea 16: static readonly y no const. Breen 1.0.12 no compila a DirectIL (queda interpretado, ~20 veces más lento)
	// ningún método que lea una const de OTRA clase (ni MathF.PI ni un valor de enum): ver 00_COMUN.md.
	public static readonly float MetersToInches = 39.3701f;
	public static readonly float InchesToMeters = 0.0254f;

	/// <summary>Dirección / vector polar MW -> s&box (sin escala).</summary>
	public static Vector3 DirToSbox( Vector3 v ) => new Vector3( v.z, -v.x, v.y );

	/// <summary>Dirección / vector polar s&box -> MW (sin escala).</summary>
	public static Vector3 DirToMW( Vector3 v ) => new Vector3( -v.y, v.z, v.x );

	/// <summary>Posición o velocidad MW (metros) -> s&box (pulgadas).</summary>
	public static Vector3 ToSbox( Vector3 v ) => DirToSbox( v ) * MetersToInches;

	/// <summary>Posición o velocidad s&box (pulgadas) -> MW (metros).</summary>
	public static Vector3 ToMW( Vector3 v ) => DirToMW( v ) * InchesToMeters;

	/// <summary>Velocidad angular MW (rad/s) -> s&box (rad/s).</summary>
	public static Vector3 AngularToSbox( Vector3 w ) => new Vector3( -w.z, w.x, -w.y );

	/// <summary>Velocidad angular s&box (rad/s) -> MW (rad/s).</summary>
	public static Vector3 AngularToMW( Vector3 w ) => new Vector3( w.y, -w.z, -w.x );

	/// <summary>Orientación de una Basis MW como Rotation de s&box (inversa de <see cref="ToBasis"/>).</summary>
	public static Rotation ToRotation( MWBasis m ) => Rotation.LookAt( DirToSbox( m.Forward ), DirToSbox( m.Up ) );

	public static MWBasis ToBasis( Rotation rot, Vector3 position ) => new MWBasis
	{
		Right = DirToMW( rot.Right ),
		Up = DirToMW( rot.Up ),
		Forward = DirToMW( rot.Forward ),
		Position = ToMW( position ),
	};
}

