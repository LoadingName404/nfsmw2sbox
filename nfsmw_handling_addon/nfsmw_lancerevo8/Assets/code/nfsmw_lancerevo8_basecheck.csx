/// <summary>
/// Addon nfsmw_lancerevo8 (Mitsubishi Lancer EVOLUTION VIII): avisa si el addon base de NFS Most Wanted no está cargado. Generado por
/// tools/make_car_project.py. No nombra ninguna clase de la base (si la nombrara, este script no compilaría justo cuando
/// falta la base): la busca por nombre. Clase propia por auto porque todos los addons montados comparten un ensamblado.
/// </summary>
public sealed class MWBaseCheck_lancerevo8 : Component
{
	TimeSince _since;
	bool _missing;

	protected override void OnStart()
	{
		_missing = TypeLibrary.GetType( "MWVehicle" ) == null;
		_since = 0;
		if ( _missing )
			Log.Warning( "[Mitsubishi Lancer EVOLUTION VIII] Missing the NFS Most Wanted base addon (Workshop 3843708092): subscribe to it and enable it. This car does not work without it." );
	}

	protected override void OnUpdate()
	{
		if ( _missing && _since < 20f )
			DebugOverlay.Text( WorldPosition + Vector3.Up * 60f, "Missing the NFS Most Wanted base addon" );
	}
}
