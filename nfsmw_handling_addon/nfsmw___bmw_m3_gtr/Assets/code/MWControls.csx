using System;
using System.Collections.Generic;

/// <summary>
/// Controles del auto elegidos por el jugador (tarea 18, controles 01): el lado del auto.
///
/// Los ajustes son de cada jugador y viven en su PC, en <c>FileSystem.Data</c> (<see cref="FileName"/>), un archivo de
/// texto <c>clave=valor</c>: <c>&lt;id&gt;.key</c> / <c>&lt;id&gt;.action</c> por acción y <c>opt.manual</c>. La página del
/// menú (<see cref="MWControlsSettings"/>, en <see cref="MWSettingsPage"/>) lo escribe; esta clase lo lee con caché
/// (relee como mucho una vez por segundo). Quien maneja usa sus propios ajustes: no se mandan por la red.
///
/// Este es el único lugar con los ids y los valores por defecto (los que tenía MWSandboxCar: acciones de Sandbox, así
/// el mando y las teclas que el jugador tenga en Sandbox siguen valiendo). MWControlsSettings llama a estos métodos.
///
/// Uso: una instancia por componente (p. ej. <c>new MWControls()</c> en OnAwake) y <c>Controls.Gas.LocalDown()</c>.
/// Sin campos static (en .csx, un campo static en una clase nueva falla al recargar: ver tareas/00_COMUN.md).
/// </summary>
public class MWControls
{
	/// <summary>Archivo en FileSystem.Data (por jugador, queda entre partidas).</summary>
	public const string FileName = "mw_vehicle_base_controls.txt";

	/// <summary>Nombre del archivo antes de la base (tarea 08): se migra al nuevo la primera vez.</summary>
	public const string OldFileName = "nfsmw_bmw_m3_gtr_controls.txt";

	public const string Gas = "gas";
	public const string Brake = "brake";
	public const string SteerLeft = "steer_left";
	public const string SteerRight = "steer_right";
	public const string Handbrake = "handbrake";
	public const string Nitro = "nitro";
	public const string ShiftUp = "shift_up";
	public const string ShiftDown = "shift_down";
	public const string ResetCar = "reset";
	public const string Leave = "leave";
	public const string ChangeCamera = "camera";
	public const string LookBack = "look_back";

	public const string ManualKey = "opt.manual";

	/// <summary>Todas las acciones, en el orden de la página.</summary>
	public static string[] Ids()
	{
		return new string[] { Gas, Brake, SteerLeft, SteerRight, Handbrake, Nitro, ShiftUp, ShiftDown, ResetCar, Leave, ChangeCamera, LookBack };
	}

	/// <summary>Acción de Sandbox por defecto de cada id (las de MWSandboxCar y MWChaseCamera antes de esta tarea).</summary>
	public static string DefaultAction( string id )
	{
		switch ( id )
		{
			case Gas: return "Forward";
			case Brake: return "Backward";
			case SteerLeft: return "Left";
			case SteerRight: return "Right";
			case Handbrake: return "Jump";
			case Nitro: return "Run";
			case ShiftUp: return "SlotNext";
			case ShiftDown: return "SlotPrev";
			case ResetCar: return "Reload";
			case Leave: return "Use";
			case ChangeCamera: return "View";
			case LookBack: return "Duck";
		}
		return "";
	}

	/// <summary>Caja manual por defecto: no (como el prefab, MWVehicle.AutomaticShift = true).</summary>
	public static bool DefaultManual() { return false; }

	public static ClientInput DefaultInput( string id )
	{
		var c = new ClientInput();
		c.Action = DefaultAction( id );
		return c;
	}

	// ------------------------------------------------------------------ archivo
	public static Dictionary<string, string> ReadFile()
	{
		var map = new Dictionary<string, string>();
		MigrateOldFile();
		if ( !FileSystem.Data.FileExists( FileName ) ) return map;
		foreach ( var raw in FileSystem.Data.ReadAllText( FileName ).Split( '\n' ) )
		{
			string line = raw.Trim();
			int i = line.IndexOf( '=' );
			if ( i <= 0 ) continue;
			map[line.Substring( 0, i ).Trim()] = line.Substring( i + 1 ).Trim();
		}
		return map;
	}

	/// <summary>Si existe el archivo viejo y no el nuevo, copia el contenido al nuevo y borra el viejo (así un
	/// "Reset to Defaults" no lo resucita).</summary>
	static void MigrateOldFile()
	{
		if ( !FileSystem.Data.FileExists( OldFileName ) ) return;
		if ( !FileSystem.Data.FileExists( FileName ) )
			FileSystem.Data.WriteAllText( FileName, FileSystem.Data.ReadAllText( OldFileName ) );
		FileSystem.Data.DeleteFile( OldFileName );
	}

	public static void WriteFile(Dictionary<string, string> map )
	{
		var keys = map.Keys.OrderBy( k => k ).ToList();
		string text = "";
		foreach ( var k in keys ) text += k + "=" + map[k] + "\n";
		FileSystem.Data.WriteAllText( FileName, text );
	}

	/// <summary>Borra el archivo: todo vuelve a los valores por defecto.</summary>
	public static void ResetFile()
	{
		if ( FileSystem.Data.FileExists( OldFileName ) ) FileSystem.Data.DeleteFile( OldFileName );
		if ( FileSystem.Data.FileExists( FileName ) ) FileSystem.Data.DeleteFile( FileName );
	}

	/// <summary>El ClientInput de un id en un mapa leído del archivo (o el de por defecto si no está).</summary>
	public static ClientInput InputFrom( Dictionary<string, string> map, string id )
	{
		string keyName = id + ".key";
		string actionName = id + ".action";
		if ( !map.ContainsKey( keyName ) && !map.ContainsKey( actionName ) ) return DefaultInput( id );
		var c = new ClientInput();
		string key = map.ContainsKey( keyName ) ? map[keyName] : "";
		string action = map.ContainsKey( actionName ) ? map[actionName] : "";
		if ( key != "" ) c.Key = key;
		if ( action != "" ) c.Action = action;
		return c;
	}

	public static void PutInput( Dictionary<string, string> map, string id, ClientInput value )
	{
		map[id + ".key"] = value.Key ?? "";
		map[id + ".action"] = value.Action ?? "";
	}

	public static bool ManualFrom( Dictionary<string, string> map )
	{
		if ( !map.ContainsKey( ManualKey ) ) return DefaultManual();
		return map[ManualKey] == "1";
	}

	// ------------------------------------------------------------------ teclas repetidas (aviso de la página)
	/// <summary>
	/// Qué apretaría cada asignación, para comparar: "key:a+b" (botones en minúscula y ordenados, como el BindingId
	/// interno de ClientInput) o, para una acción, la tecla que Sandbox le tiene asignada (Input.GetButtonOrigin) si es
	/// una tecla simple, y si no el nombre de la acción. Así "Q" choca con una acción que esté en Q.
	/// </summary>
	static string BindingId( ClientInput c )
	{
		if ( c.HasKey )
		{
			var keys = c.Key.ToLowerInvariant().Split( '+' ).Select( k => k.Trim() ).Where( k => k != "" ).OrderBy( k => k ).ToList();
			return "key:" + string.Join( "+", keys );
		}
		if ( string.IsNullOrWhiteSpace( c.Action ) ) return "";
		string origin = Input.GetButtonOrigin( c.Action );
		if ( !string.IsNullOrEmpty( origin ) && origin.Length <= 12 && !origin.Contains( " " ) ) return "key:" + origin.ToLowerInvariant();
		return "action:" + c.Action;
	}

	/// <summary>Nombre para el aviso de la página (el mismo que el título de la propiedad en MWControlsSettings).</summary>
	public static string DisplayName( string id )
	{
		switch ( id )
		{
			case Gas: return "Accelerate";
			case Brake: return "Brake / Reverse";
			case SteerLeft: return "Steer Left";
			case SteerRight: return "Steer Right";
			case Handbrake: return "Handbrake";
			case Nitro: return "Nitrous";
			case ShiftUp: return "Shift Up";
			case ShiftDown: return "Shift Down";
			case ResetCar: return "Reset Car";
			case Leave: return "Exit Car";
			case ChangeCamera: return "Change Camera";
			case LookBack: return "Look Back";
		}
		return id;
	}

	/// <summary>Grupos de acciones con la misma tecla, uno por elemento ("Accelerate, Nitrous"); vacío si no hay.</summary>
	public static List<string> Duplicates()
	{
		var map = ReadFile();
		var byBinding = new Dictionary<string, List<string>>();
		foreach ( var id in Ids() )
		{
			string b = BindingId( InputFrom( map, id ) );
			if ( b == "" ) continue;
			if ( !byBinding.ContainsKey( b ) ) byBinding[b] = new List<string>();
			byBinding[b].Add( DisplayName( id ) );
		}
		var result = new List<string>();
		foreach ( var b in byBinding.Keys )
			if ( byBinding[b].Count > 1 ) result.Add( string.Join( ", ", byBinding[b] ) );
		return result;
	}

	// ------------------------------------------------------------------ caché (lado del auto)
	Dictionary<string, ClientInput> _inputs = new Dictionary<string, ClientInput>();
	bool _manual;
	bool _loaded;
	RealTimeSince _sinceRead;

	/// <summary>Relee el archivo como mucho una vez por segundo.</summary>
	void Refresh()
	{
		if ( _loaded && _sinceRead < 1f ) return;
		_loaded = true;
		_sinceRead = 0;
		var map = ReadFile();
		_inputs.Clear();
		foreach ( var id in Ids() ) _inputs[id] = InputFrom( map, id );
		_manual = ManualFrom( map );
	}

	/// <summary>Fuerza a releer el archivo en la próxima consulta.</summary>
	public void Invalidate() { _loaded = false; }

	/// <summary>La tecla o acción de un id (ver las constantes).</summary>
	public ClientInput Get( string id )
	{
		Refresh();
		if ( _inputs.ContainsKey( id ) ) return _inputs[id];
		return DefaultInput( id );
	}

	/// <summary>Caja manual elegida por el jugador (la usa la subtarea 03).</summary>
	public bool ManualTransmission
	{
		get
		{
			Refresh();
			return _manual;
		}
	}
}
