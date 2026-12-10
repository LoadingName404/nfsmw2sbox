/// <summary>
/// Datos del addon (tarea 15, 04). Al publicar solo viajan las dependencias del prefab y los .json no son assets de
/// s&box: tools/make_addon_data.py guarda cada JSON dentro de un .csx de solo comentario (/* ... */). Las ranuras de
/// un auto las pide cada componente a su MWCarDefinition (que las lee de un ScriptResource propio o por ruta de la
/// base) y lo común (mezclador, HUD, sonido de choques) lo lee la base por ruta en mw_addon/common/.
/// Tarea 15: estos .csx viajan como scripts (el host manda el texto de todos al que se une, en un solo mensaje con tope), así
/// que aquí van solo JSON chicos; la malla y los vinilos van en PNG sueltos (MWCarModel.DecodeGroup, MWCarVinyl).
/// </summary>
public static class MWData
{
	/// <summary>Quita el comentario que envuelve el JSON de un .csx de datos; null si no tiene.</summary>
	public static string Strip( string src )
	{
		if ( src == null ) return null;
		int a = src.IndexOf( "/*" );
		int b = src.LastIndexOf( "*/" );
		if ( a >= 0 && b > a ) return src.Substring( a + 2, b - a - 2 );
		return null;
	}

	/// <summary>Dato común de la base: mw_addon/common/&lt;nombre&gt;.csx (mixmap, hud, collision_sound, aems_fx_scrape).</summary>
	public static string Common( string name )
	{
		string path = "mw_addon/common/" + name + ".csx";
		string text = null;
		if ( FileSystem.Mounted.FileExists( path ) ) text = Strip( FileSystem.Mounted.ReadAllText( path ) );
		if ( text == null ) Log.Error( $"[{MWBaseInfo.Name}] falta el dato común {path}" );
		return text;
	}
}
