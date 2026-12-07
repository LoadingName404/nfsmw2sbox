/// <summary>
/// Datos de la base (MW Vehicle Base). FormatVersion es la versión del formato de auto (MWCarDefinition) que entiende
/// esta base: un auto hecho con una versión mayor avisa en consola. Solo sube cuando el formato cambia de forma que
/// un auto viejo no puede seguir andando; agregar un campo con valor por defecto no la sube.
/// </summary>
public static class MWBaseInfo
{
	public const int FormatVersion = 1;
	public const string Name = "MW Vehicle Base";
}
