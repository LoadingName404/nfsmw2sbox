using System;
using System.Collections.Generic;

/// <summary>Cómo se muestra el auto: con la malla y los marcadores de MW (Mw) o con el modelo de s&amp;box del prefab (Prefab).</summary>
public enum MWModelType
{
	Mw,
	Prefab
}

/// <summary>
/// Definición de un auto (tarea 03/04, BITACORA "Base de vehículos: diseño"): todo lo que es del auto en un solo
/// lugar. Va primero en el prefab del auto; los demás componentes no tienen rutas ni datos propios, piden su ranura
/// aquí (<see cref="Slot"/>). Cada ranura sale del recurso propio del auto o, si no lo trae, del auto de MW de la base
/// que nombra <see cref="BaseCar"/> (<see cref="SoundCar"/> para el sonido), por la ruta fija
/// mw_addon/cars/&lt;auto&gt;/&lt;ranura&gt;.csx. Los nombres de los campos son permanentes (un auto de tercero los guarda).
/// </summary>
[Title( "MW Car Definition" )]
[Category( "NFSMW" )]
[Icon( "assignment" )]
public sealed class MWCarDefinition : Component
{
	/// <summary>Versión del formato con que se hizo el auto (la pone la herramienta).</summary>
	[Property] public int FormatVersion { get; set; } = 1;
	/// <summary>Id único: minúsculas, dígitos y _ (bmwm3gtre46, azx_rx8). Autos de MW = nombre de su colección.</summary>
	[Property] public string CarId { get; set; } = "";
	[Property] public string DisplayName { get; set; } = "";
	/// <summary>Auto de MW de la base de donde salen las ranuras que este auto no trae.</summary>
	[Property] public string BaseCar { get; set; } = "bmwm3gtre46";
	/// <summary>Auto de MW de la base del que sale el sonido si el auto no trae el suyo (vacío = BaseCar).</summary>
	[Property] public string SoundCar { get; set; } = "";
	[Property] public MWModelType ModelType { get; set; }

	// ranuras (ScriptResource: datos empaquetados por tools/make_addon_data.py)
	[Property] public ScriptResource Handling { get; set; }
	[Property] public ScriptResource MwModel { get; set; }
	[Property] public ScriptResource MwMesh { get; set; }
	[Property] public ScriptResource CarFx { get; set; }
	[Property] public ScriptResource TireFx { get; set; }
	[Property] public ScriptResource CollisionFx { get; set; }
	[Property] public ScriptResource BodyMotion { get; set; }
	[Property] public ScriptResource Camera { get; set; }
	[Property] public ScriptResource Sound { get; set; }
	[Property] public ScriptResource SoundModules { get; set; }
	/// <summary>Tuneo 02: pintura de serie (color, familia, material de luz; tools/carparts.py). Opcional: sin ella no se pinta.</summary>
	[Property] public ScriptResource Paint { get; set; }
	/// <summary>Tuneo 05: ranuras y piezas visuales del auto (kits, alerones, capós...; formato en MWCarParts.csx). Opcional.</summary>
	[Property] public ScriptResource Parts { get; set; }
	/// <summary>Tuneo 07: vinilos del auto (VINYLS.BIN; tools/make_vinyls.py, formato en MWCarVinyl.csx). Opcional.</summary>
	[Property] public ScriptResource Vinyls { get; set; }
	/// <summary>Tuneo 07: modelos de calcomanía del auto (data/decals/decals_&lt;auto&gt;.json, MWCarDecals).</summary>
	[Property] public ScriptResource Decals { get; set; }

	[Property] public int EngineUpgradeLevel { get; set; } = 0;
	/// <summary>La caja de la física toma la caja del modelo (si no, se usa HalfExtents).</summary>
	[Property] public bool FitPhysicsBox { get; set; } = true;
	/// <summary>Media caja en metros, ejes MW (X ancho, Y alto, Z largo). Solo si FitPhysicsBox es false.</summary>
	[Property] public Vector3 HalfExtents { get; set; } = new Vector3( 0f, 0f, 0f );

	Dictionary<string, string> _cache = new Dictionary<string, string>();

	/// <summary>Nombres de las ranuras (los archivos de la base son mw_addon/cars/&lt;auto&gt;/&lt;nombre en minúsculas&gt;.csx).</summary>
	public string[] SlotNames => new string[] { "Handling", "MwModel", "MwMesh", "CarFx", "TireFx", "CollisionFx", "BodyMotion", "Camera", "Sound", "SoundModules", "Paint", "Parts", "Vinyls", "Decals" };

	protected override void OnAwake()
	{
		if ( FormatVersion > MWBaseInfo.FormatVersion )
			Log.Warning( $"[{MWBaseInfo.Name}] El auto '{Label}' se hizo con el formato {FormatVersion} y esta base entiende hasta el {MWBaseInfo.FormatVersion}: actualiza la base. Se intenta usar igual." );
		Validate();
		EnsureComponents();
	}

	/// <summary>
	/// Tarea 07: avisos claros al aparecer el auto por lo que se puede equivocar quien arma uno (id mal escrito, auto de la
	/// base que no existe, caja de la física sin medidas). Los datos de Handling los valida MWCarSpec.Load.
	/// </summary>
	void Validate()
	{
		string who = $"[{MWBaseInfo.Name}] {Label}:";
		if ( string.IsNullOrEmpty( CarId ) )
			Log.Warning( $"{who} CarId está vacío (es obligatorio: minúsculas, dígitos y _)." );
		else
		{
			bool bad = false;
			for ( int i = 0; i < CarId.Length; i++ )
			{
				char ch = CarId[i];
				if ( !( ( ch >= 'a' && ch <= 'z' ) || ( ch >= '0' && ch <= '9' ) || ch == '_' ) ) bad = true;
			}
			if ( bad ) Log.Warning( $"{who} CarId '{CarId}' debería llevar solo minúsculas, dígitos y _." );
		}

		if ( !string.IsNullOrEmpty( BaseCar ) && !FileSystem.Mounted.FileExists( "mw_addon/cars/" + BaseCar + "/handling.csx" ) )
			Log.Error( $"{who} BaseCar '{BaseCar}' no es un auto de MW de la base (no existe mw_addon/cars/{BaseCar}/handling.csx): ¿está mal escrito, o falta activar el addon de la base?" );
		if ( !string.IsNullOrEmpty( SoundCar ) && !FileSystem.Mounted.FileExists( "mw_addon/cars/" + SoundCar + "/sound.csx" ) )
			Log.Error( $"{who} SoundCar '{SoundCar}' no tiene sonido en la base (no existe mw_addon/cars/{SoundCar}/sound.csx)." );
		if ( !FitPhysicsBox && HalfExtents.x <= 0f && HalfExtents.y <= 0f && HalfExtents.z <= 0f )
			Log.Error( $"{who} FitPhysicsBox está apagado y HalfExtents es 0: el auto no tiene caja de física." );
		if ( EngineUpgradeLevel < 0 )
			Log.Warning( $"{who} EngineUpgradeLevel {EngineUpgradeLevel} es negativo." );
	}

	/// <summary>Nombre para los mensajes.</summary>
	public string Label => !string.IsNullOrEmpty( CarId ) ? CarId : GameObject.Name;

	/// <summary>
	/// Red de seguridad: un auto hecho con una base vieja no trae un componente que la base agregó después. Se crean los
	/// que falten (con aviso; un componente apagado cuenta como presente) en el orden en que dependen unos de otros. Lo normal es el prefab completo que escribe la herramienta.
	/// </summary>
	void EnsureComponents()
	{
		if ( Components.Get<MWVehicle>( FindMode.EverythingInSelf ) == null ) Made( "MWVehicle", Components.Create<MWVehicle>() );
		if ( Components.Get<MWNetState>( FindMode.EverythingInSelf ) == null ) Made( "MWNetState", Components.Create<MWNetState>() );
		if ( Components.Get<MWResetCar>( FindMode.EverythingInSelf ) == null ) Made( "MWResetCar", Components.Create<MWResetCar>() );
		if ( Components.Get<MWSandboxCar>( FindMode.EverythingInSelf ) == null ) Made( "MWSandboxCar", Components.Create<MWSandboxCar>() );
		if ( Components.Get<MWBodyMotion>( FindMode.EverythingInSelf ) == null ) Made( "MWBodyMotion", Components.Create<MWBodyMotion>() );
		if ( Components.Get<MWCarModel>( FindMode.EverythingInSelf ) == null ) Made( "MWCarModel", Components.Create<MWCarModel>() );
		if ( Components.Get<MWCarLights>( FindMode.EverythingInSelf ) == null ) Made( "MWCarLights", Components.Create<MWCarLights>() );
		if ( Components.Get<MWExhaustFx>( FindMode.EverythingInSelf ) == null ) Made( "MWExhaustFx", Components.Create<MWExhaustFx>() );
		if ( Components.Get<MWTireEffects>( FindMode.EverythingInSelf ) == null ) Made( "MWTireEffects", Components.Create<MWTireEffects>() );
		if ( Components.Get<MWCollisionFx>( FindMode.EverythingInSelf ) == null ) Made( "MWCollisionFx", Components.Create<MWCollisionFx>() );
		if ( Components.Get<MWCarSound>( FindMode.EverythingInSelf ) == null ) Made( "MWCarSound", Components.Create<MWCarSound>() );
		if ( Components.Get<MWCollisionSound>( FindMode.EverythingInSelf ) == null ) Made( "MWCollisionSound", Components.Create<MWCollisionSound>() );
	}

	void Made( string name, Component c )
	{
		Log.Warning( $"[{MWBaseInfo.Name}] El auto '{Label}' no traía {name}: la base lo creó." );
	}

	/// <summary>La definición del auto al que pertenece este componente (raíz del prefab o un ancestro); null si no hay.</summary>
	public static MWCarDefinition Find( Component c )
	{
		return c.Components.Get<MWCarDefinition>( FindMode.EverythingInSelfAndAncestors );
	}

	/// <summary>
	/// Atajo de los componentes: el JSON de la ranura de su auto, o null (con un error claro en consola) si el auto no
	/// tiene definición o falta la ranura. Quien lo llama se apaga (Enabled = false) en vez de fallar en cada cuadro.
	/// </summary>
	public static string SlotOf( Component c, string slot )
	{
		var def = Find( c );
		if ( def == null )
		{
			Log.Error( $"[{MWBaseInfo.Name}] {c.GameObject.Name}: falta MWCarDefinition en el prefab (necesario desde el formato 1); {c.GetType().Name} se apaga." );
			return null;
		}
		return def.Slot( slot );
	}

	/// <summary>
	/// JSON de una ranura: recurso propio del auto, si no el archivo de la base (BaseCar / SoundCar). null si no está
	/// (queda un error en la consola, una sola vez por ranura; el componente que la pidió se apaga).
	/// </summary>
	public string Slot( string slot )
	{
		return SlotText( slot, true );
	}

	/// <summary>Como <see cref="Slot"/> pero sin error en consola si falta: para ranuras opcionales (Paint, tuneo 02).</summary>
	public string SlotQuiet( string slot )
	{
		return SlotText( slot, false );
	}

	string SlotText( string slot, bool report )
	{
		if ( _cache.ContainsKey( slot ) ) return _cache[slot];
		string text = null;

		// con ModelType = Prefab no se consultan el modelo ni la malla de MW
		if ( ModelType == MWModelType.Prefab && ( slot == "MwModel" || slot == "MwMesh" ) )
		{
			_cache[slot] = null;
			return null;
		}

		var own = Own( slot );
		if ( own != null && own.Source != null ) text = MWData.Strip( own.Source );
		if ( text == null )
		{
			string car = BaseCar;
			if ( ( slot == "Sound" || slot == "SoundModules" ) && !string.IsNullOrEmpty( SoundCar ) ) car = SoundCar;
			if ( string.IsNullOrEmpty( car ) ) car = CarId;
			string path = "mw_addon/cars/" + car + "/" + slot.ToLower() + ".csx";
			if ( FileSystem.Mounted.FileExists( path ) ) text = MWData.Strip( FileSystem.Mounted.ReadAllText( path ) );
			if ( text == null && report )
				Log.Error( $"[{MWBaseInfo.Name}] {Label}: falta la ranura {slot} y la base no tiene {path}" );
		}
		_cache[slot] = text;
		return text;
	}

	/// <summary>El auto trae su propio recurso para esa ranura (no la toma de BaseCar/SoundCar). Lo usa MWCarModel (tarea 06).</summary>
	public bool HasOwn( string slot )
	{
		var r = Own( slot );
		return r != null && r.Source != null;
	}

	ScriptResource Own( string slot )
	{
		if ( slot == "Handling" ) return Handling;
		if ( slot == "MwModel" ) return MwModel;
		if ( slot == "MwMesh" ) return MwMesh;
		if ( slot == "CarFx" ) return CarFx;
		if ( slot == "TireFx" ) return TireFx;
		if ( slot == "CollisionFx" ) return CollisionFx;
		if ( slot == "BodyMotion" ) return BodyMotion;
		if ( slot == "Camera" ) return Camera;
		if ( slot == "Sound" ) return Sound;
		if ( slot == "SoundModules" ) return SoundModules;
		if ( slot == "Paint" ) return Paint;
		if ( slot == "Parts" ) return Parts;
		if ( slot == "Vinyls" ) return Vinyls;
		if ( slot == "Decals" ) return Decals;
		return null;
	}
}
