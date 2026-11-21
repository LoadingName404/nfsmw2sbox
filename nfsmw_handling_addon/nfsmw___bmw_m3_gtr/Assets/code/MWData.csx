/// <summary>
/// Datos del addon (tarea 15). Al publicar un .sent solo se suben sus dependencias, y los .json no son assets de
/// s&box: por eso tools/make_addon_data.py guarda cada JSON dentro de un .csx (como comentario /* ... */) que los
/// componentes referencian con una propiedad ScriptResource. Sin esa propiedad se lee el archivo por ruta (pruebas).
/// </summary>
public static class MWData
{
	public static string Text( ScriptResource res, string path )
	{
		if ( res != null && res.Source != null )
		{
			var src = res.Source;
			int a = src.IndexOf( "/*" );
			int b = src.LastIndexOf( "*/" );
			if ( a >= 0 && b > a ) return src.Substring( a + 2, b - a - 2 );
		}
		return FileSystem.Mounted.ReadAllText( path );
	}
}
