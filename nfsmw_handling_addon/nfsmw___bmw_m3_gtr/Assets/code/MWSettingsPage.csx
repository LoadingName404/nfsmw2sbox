using Sandbox.UI;

/// <summary>
/// Página del menú de utilidades de Sandbox (tarea 18, controles 01): MW Vehicle Base → Settings (valen para todos los autos de la base).
/// Sandbox la encuentra por su tipo (TypeLibrary.GetTypes&lt;UtilityPage&gt;, en UtilityTab.razor), no va en el prefab.
/// Muestra <see cref="MWControlsSettings"/> con el UISheet del juego (igual que HudSettingsPage de Sandbox).
/// Textos solo en inglés: los títulos son atributos (literales) y los tokens "#..." de Sandbox salen de su carpeta
/// Localization, que el addon no publica.
/// </summary>
[Icon( "directions_car" )]
[Title( "Settings" )]
[Group( "MW Vehicle Base" )]
[Order( 1000 )]
public class MWSettingsPage : UtilityPage
{
	UISheet _sheet;
	MWControlsSettings _settings;
	int _revision;
	Label _warning;           // controles 02: acciones con la misma tecla
	RealTimeSince _sinceCheck;
	string _warningText = "-";

	public MWSettingsPage()
	{
		AddClass( "page" );
		_settings = new MWControlsSettings();
		_warning = AddChild<Label>();
		_warning.Style.Set( "color", "#ffb347" );
		_warning.Style.Set( "padding", "8px 16px" );
		_warning.Style.Set( "white-space", "pre" );
		_warning.Style.Set( "display", "none" );
		_sheet = AddChild<UISheet>();
		_sheet.Target = _settings;
		_sheet.PropertyFilter = UISheet.PropertiesAndButtons;
	}

	public override void Tick()
	{
		base.Tick();
		UpdateWarning();
		// tras "Reset to Defaults" los controles siguen mostrando la tecla vieja: rearmar la hoja
		if ( _settings.Revision == _revision ) return;
		_revision = _settings.Revision;
		_sheet.Rebuild();
	}

	/// <summary>Aviso de teclas repetidas (relee el archivo cada medio segundo mientras la página está abierta). No
	/// impide guardar: dos acciones con la misma tecla simplemente se activan juntas.</summary>
	void UpdateWarning()
	{
		if ( _warningText != "-" && _sinceCheck < 0.5f ) return;
		_sinceCheck = 0;
		var dups = MWControls.Duplicates();
		string text = "";
		foreach ( var d in dups ) text += ( text == "" ? "" : "\n" ) + "Same key: " + d;
		if ( text == _warningText ) return;
		_warningText = text;
		_warning.Text = text;
		_warning.Style.Set( "display", text == "" ? "none" : "flex" );
	}
}
