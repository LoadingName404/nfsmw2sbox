using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.UI;

/// <summary>
/// HUD de manejo de MW (tarea 08): tacómetro con zona roja, marcha, luz de cambio, velocímetro, nitro y turbo.
///
/// Port de Frontend/HUD: Tachometer::Update (FeTachometer.cpp, CalcAngleForRPM, GetLetterForGear),
/// Speedometer::Update (FeSpeedometer.cpp), NitrousGauge::Update/SetNos (FeNitrousGauge.cpp), TurboMeter
/// (FeTurboMeter.cpp), HudResourceManager::ChooseLoadableTextures (textura de líneas y giro de la zona roja,
/// FEPkg_Hud.cpp) y de lo que les pasa LocalPlayer::UpdateHud (PC @ 006f13f0): RPM, redline/máx. RPM, marcha,
/// potencial de cambio, cambio en curso, velocidad (IVehicle::GetSpeed), capacidad de nitro y PSI del turbo.
/// Layout, colores y animaciones (scripts FEng) salen de HUD_SingleRace.fng con tools/make_hud.py
/// (data/hud/hud_singlerace.json); texturas en mw/textures/hud/ (se reemplazan cambiando los PNG).
///
/// Dibujo: en .csx no hay Razor ni HudPainter (tipo no disponible); el HUD es un PanelComponent (con un ScreenPanel en
/// el mismo objeto) que crea por código un panel Image o Label por objeto de FEng, en el orden de dibujo (mayor z
/// primero), con posición, tamaño, giro (transform: rotate) y color (background-tint) de FEng. Las multiimágenes
/// (zona roja, barra de nitro) = textura × máscara con las UV giradas (cFEngRender::RenderMultiImage / rotate_uvs):
/// se componen en CPU en una textura dinámica cuando cambia el ángulo.
///
/// Red: la simulación corre en el host; los valores que usa el HUD se copian a propiedades [Sync] para que el
/// conductor los vea aunque no sea el host. El HUD se dibuja solo para quien maneja (MWSandboxCar.IsLocalDriver).
///
/// APROXIMACIONES:
/// - Fuente: TAC_NUMBERS.ffn (dígitos LCD) no está portada (formato de fuente de FEng); se usa el texto del motor con
///   la altura de DigitFontSize.
/// - RPM de la aguja: en el juego es ICarAudio::GetRPM (las RPM del sonido, suavizadas en los cambios) salvo en la
///   largada; aquí, las RPM del motor (el addon no tiene SFXCTL).
/// - SetGear(…, hasGoodEnoughTraction): se pasa true (el decompilado de UpdateHud no deja ver el argumento).
/// - Sin rango de largada perfecta (no hay largada/staging en Sandbox) ni piezas de HUD personalizadas (colores de
///   CARSLOTID_HUD_*): HUD de serie (HUDS_Custom_00, colores del .fng).
/// - Posición: el .fng es de 640×480 con origen en el centro; el grupo se ancla abajo a la derecha de la pantalla
///   (en pantallas anchas el juego también lo corre a la derecha con un script del grupo raíz).
/// - Aparecer/desaparecer: se usan los scripts de fundido (600 ms) del grupo raíz al subir/bajar del auto.
/// </summary>
[Title( "MW Hud" )]
[Category( "NFSMW" )]
[Icon( "speed" )]
public sealed class MWHud : PanelComponent
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public MWSandboxCar SandboxCar { get; set; }
	/// <summary>FEDatabase SpeedoUnits: km/h o mph.</summary>
	public bool Metric { get; set; } = true;
	public float Scale { get; set; } = 1f;
	/// <summary>APROXIMACIÓN: altura de los dígitos (TAC_NUMBERS a escala 1) en unidades de la pantalla de 480.</summary>
	public float DigitFontSize { get; set; } = 28f;
	/// <summary>
	/// APROXIMACIÓN: avance de TAC_NUMBERS (fuente monoespaciada del juego) en unidades de 480 a escala 1 = separación
	/// de SPEED_DIGIT_1..3 en el .fng. Cada carácter va en su celda para que los "8" de fondo calcen con los dígitos.
	/// </summary>
	public float DigitAdvance { get; set; } = 17f;
	/// <summary>Dibujar aunque nadie maneje (pruebas).</summary>
	public bool AlwaysShow { get; set; } = false;

	// ---- valores del host (LocalPlayer::UpdateHud)
	[Sync] public float NetRpm { get; set; }
	[Sync] public float NetSpeed { get; set; }
	[Sync] public int NetGear { get; set; } = 1; // Gear.Neutral (los valores iniciales de propiedades deben ser literales)
	[Sync] public int NetPotential { get; set; }
	[Sync] public bool NetShifting { get; set; }
	[Sync] public float NetNos { get; set; }
	[Sync] public float NetPsi { get; set; }

	MWHudLayout _layout;
	List<MWHudElement> _draw;
	Dictionary<string, MWHudElement> _byName;
	Dictionary<string, Texture> _tex;
	MWHudMulti _redline;
	MWHudMulti _nosBar;
	MWHudScriptPlayer _root;
	MWHudScriptPlayer _shiftLight;
	MWHudScriptPlayer _nosIconGroup;
	MWHudScriptPlayer _nosIcon;
	bool _hasTurbo;
	int _specVersion; // MWVehicle.SpecVersion con el que se calculó _hasTurbo (tuneo 04)
	float _maxRpm;
	float _redlineRpm;
	string _linesTex;

	// estado de los elementos del juego
	int _gear = MWGear.Neutral;          // Tachometer::mGear
	int _shiftPotential;               // Tachometer::mShiftPotential
	float _nos;                        // NitrousGauge::mNos
	bool _visible;
	bool _fadingOut;
	List<MWHudView> _views;
	bool _rootShown = true;

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>( FindMode.EverythingInSelfAndAncestors );
		if ( SandboxCar == null ) SandboxCar = Components.Get<MWSandboxCar>( FindMode.EverythingInSelfAndAncestors );
		_layout = Json.Deserialize<MWHudLayout>( MWData.Common( "hud" ) );
		if ( _layout == null || _layout.Elements == null ) { Log.Warning( "MWHud: no se pudo leer el dato común hud" ); return; }
		_draw = _layout.Elements.OrderByDescending( e => e.Z ).ToList(); // FEng: mayor z = más atrás
		_byName = new Dictionary<string, MWHudElement>();
		foreach ( var e in _layout.Elements ) if ( !_byName.ContainsKey( e.Name ) ) _byName[e.Name] = e;
		_tex = new Dictionary<string, Texture>();

		_root = new MWHudScriptPlayer( FindScripts( "HUD_ROOT" ) );
		_shiftLight = new MWHudScriptPlayer( FindScripts( "Shift_light" ) );
		_nosIconGroup = new MWHudScriptPlayer( FindScripts( "NOS_ICON_GROUP" ) );
		_nosIcon = new MWHudScriptPlayer( FindScripts( "NOS_ICON" ) );
		_shiftLight.Set( MWHudIds.Init );
		_nosIconGroup.Set( MWHudIds.Init );
		_nosIcon.Set( MWHudIds.Init );
	}

	List<MWHudScript> FindScripts( string obj )
	{
		if ( _layout.Scripts != null )
			foreach ( var s in _layout.Scripts ) if ( s.Object == obj ) return s.List;
		return new List<MWHudScript>();
	}

	/// <summary>Datos que dependen del auto (HudResourceManager::ChooseLoadableTextures con los atributos del motor).</summary>
	bool SetupCar()
	{
		if ( _linesTex != null )
		{
			// tuneo 04: la mejora de turbo (inducción) puede agregar el turbo a un auto que no lo tenía
			if ( Vehicle.IsValid() && Vehicle.Spec != null && Vehicle.SpecVersion != _specVersion )
			{
				_specVersion = Vehicle.SpecVersion;
				_hasTurbo = MWPhysicsInfo.GetInductionType( Vehicle.Spec.Induction ) != MWInductionType.None;
			}
			return true;
		}
		if ( !Vehicle.IsValid() || Vehicle.Spec == null ) return false;
		_specVersion = Vehicle.SpecVersion;
		var eng = Vehicle.Spec.Engine;
		_maxRpm = eng.MaxRpm;
		_redlineRpm = eng.RedLine;
		_hasTurbo = MWPhysicsInfo.GetInductionType( Vehicle.Spec.Induction ) != MWInductionType.None; // FEngHud::SetHasTurbo
		_linesTex = _layout.LinesTexture.Replace( "%d", ((int)ChooseMaxRpmTextureNumber( _maxRpm )).ToString() );
		if ( _byName.ContainsKey( "RPM_REDLINE" ) )
		{
			_redline = MakeMulti( _byName["RPM_REDLINE"] );
			if ( _redline != null ) _redline.Update( RedlineRotation( _maxRpm, _redlineRpm ) );
		}
		if ( _byName.ContainsKey( "NOS_BAR" ) ) _nosBar = MakeMulti( _byName["NOS_BAR"] );
		return true;
	}

	MWHudMulti MakeMulti( MWHudElement e )
	{
		var b = GetTexture( e.Texture );
		var m = GetTexture( e.Mask );
		if ( b == null || m == null ) return null;
		var multi = new MWHudMulti();
		if ( !multi.Init( b, m, e ) ) { Log.Warning( "MWHud: no se pudieron leer los píxeles de " + e.Texture ); return null; }
		return multi;
	}

	Texture GetTexture( string name )
	{
		if ( string.IsNullOrEmpty( name ) ) return null;
		if ( _tex.ContainsKey( name ) ) return _tex[name];
		var t = Texture.Load( _layout.TextureFolder + name + ".png" );
		_tex[name] = t;
		return t;
	}

	// ------------------------------------------------------------------ host: valores de la simulación
	protected override void OnFixedUpdate()
	{
		if ( IsProxy || !Vehicle.IsValid() || Vehicle.Engine == null || Vehicle.Context == null ) return;
		var e = Vehicle.Engine;
		NetRpm = e.RPM;
		NetSpeed = Vehicle.Context.Speed;
		NetGear = e.CurrentGear;
		NetPotential = (int)e.Potential;
		NetShifting = e.IsGearChanging;
		NetNos = e.NOSCapacity;
		NetPsi = e.PSI;
	}

	// ------------------------------------------------------------------ dibujo (cada cliente)
	protected override void OnUpdate()
	{
		if ( _layout == null || !SetupCar() ) return;
		bool want = AlwaysShow || (SandboxCar.IsValid() && SandboxCar.IsLocalDriver);
		float dt = Time.Delta;
		if ( want && (!_visible || _fadingOut) )
		{
			_visible = true;
			_fadingOut = false;
			_root.Set( MWHudIds.FadeIn );
		}
		else if ( !want && _visible && !_fadingOut )
		{
			_fadingOut = true;
			_root.Set( MWHudIds.FadeOut );
		}
		if ( !_visible ) { SetRootVisible( false ); return; }
		_root.Advance( dt );
		if ( _fadingOut && _root.Finished )
		{
			_visible = false;
			_fadingOut = false;
			SetRootVisible( false );
			return;
		}
		SetRootVisible( true );

		UpdateTachometer();
		UpdateNos( NetNos );
		_shiftLight.Advance( dt );
		_nosIconGroup.Advance( dt );
		_nosIcon.Advance( dt );

		Draw();
	}

	/// <summary>Tachometer::SetGear (potencial a 0 al cambiar de marcha o sin tracción suficiente).</summary>
	void UpdateTachometer()
	{
		int gear = NetGear;
		if ( gear != _gear )
		{
			_gear = gear;
			_shiftPotential = 0;
		}
		else _shiftPotential = NetPotential; // hasGoodEnoughTraction = true (APROXIMACIÓN)

		// luz de cambio: mShiftPotential > 1 (Up, Perfect, Miss) → script 0x02DDC8F0; si no, Init
		_shiftLight.SetIfNot( _shiftPotential > 1 ? MWHudIds.ShiftOn : MWHudIds.Init );
	}

	/// <summary>NitrousGauge::SetNos: script del ícono según si no queda, se está gastando o está disponible.</summary>
	void UpdateNos( float nos )
	{
		string id;
		if ( nos <= 0f ) id = MWHudIds.Init;
		else if ( nos < _nos ) id = MWHudIds.NosDraining;
		else id = MWHudIds.NosAvailable;
		_nosIconGroup.SetIfNot( id );
		_nosIcon.SetIfNot( _nosIcon.Has( id ) ? id : MWHudIds.Init ); // el script del grupo llega a los hijos que lo tienen
		_nos = nos;
		if ( _nosBar != null ) _nosBar.Update( nos * -175f + 175f ); // NitrousGauge::Update (min_angle 175)
	}

	void SetRootVisible( bool on )
	{
		if ( Panel == null || on == _rootShown ) return;
		_rootShown = on;
		Panel.Style.Set( "display", on ? "flex" : "none" );
	}

	/// <summary>Crea un panel por objeto de FEng (en orden de dibujo).</summary>
	bool Build()
	{
		if ( _views != null ) return true;
		if ( Panel == null ) return false;
		Panel.Style.Set( "position", "absolute" );
		Panel.Style.Set( "left", "0px" );
		Panel.Style.Set( "top", "0px" );
		Panel.Style.Set( "width", "100%" );
		Panel.Style.Set( "height", "100%" );
		Panel.Style.Set( "pointer-events", "none" );
		_views = new List<MWHudView>();
		foreach ( var e in ExpandCells( _draw ) )
		{
			Panel p;
			if ( e.Type == "String" )
			{
				var l = new Label();
				l.Style.Set( "white-space", "nowrap" );
				l.Style.Set( "font-weight", "bold" );
				l.Style.Set( "text-align", (e.Justify & 2) != 0 ? "right" : ((e.Justify & 1) != 0 ? "center" : "left") );
				p = l;
			}
			else
			{
				var img = new Image();
				Texture tex = null;
				if ( e.Name == "TACH_LINES" ) tex = GetTexture( _linesTex );
				else if ( e.Name == "RPM_REDLINE" ) tex = _redline != null ? _redline.Output : null;
				else if ( e.Name == "NOS_BAR" ) tex = _nosBar != null ? _nosBar.Output : null;
				else tex = GetTexture( e.Texture );
				if ( tex == null ) continue;
				img.Texture = tex;
				p = img;
			}
			p.Parent = Panel;
			p.Style.Set( "position", "absolute" );
			_views.Add( new MWHudView( e, p ) );
		}
		return true;
	}

	static bool IsCellFont( MWHudElement e ) => e.Type == "String" && e.Font != null && e.Font.ToUpper().Contains( "TAC_NUMBERS" );

	/// <summary>"888" de TAC_NUMBERS → tres elementos de un carácter, separados por DigitAdvance según la justificación.</summary>
	List<MWHudElement> ExpandCells( List<MWHudElement> list )
	{
		var outList = new List<MWHudElement>();
		foreach ( var e in list )
		{
			if ( !IsCellFont( e ) || e.Text == null || e.Text.Length < 2 ) { outList.Add( e ); continue; }
			int n = e.Text.Length;
			float adv = DigitAdvance * e.Sx;
			for ( int i = 0; i < n; i++ )
			{
				var c = e.Copy();
				c.Text = e.Text.Substring( i, 1 );
				if ( (e.Justify & 2) != 0 ) c.X = e.X - (n - 1 - i) * adv;          // HRIGHT: el último en X
				else if ( (e.Justify & 1) != 0 ) c.X = e.X + (i - (n - 1) * 0.5f) * adv; // HCENTER
				else c.X = e.X + i * adv;
				outList.Add( c );
			}
		}
		return outList;
	}

	void Draw()
	{
		if ( !Build() ) return;
		float sc = Panel.ScaleToScreen > 0f ? Panel.ScaleToScreen : 1f;
		float sw = Panel.Box.Rect.Width / sc;   // tamaño de la pantalla en unidades de estilo
		float sh = Panel.Box.Rect.Height / sc;
		if ( sw <= 0f || sh <= 0f ) return;
		float k = sh / _layout.ScreenHeight * Scale;
		Color rootCol = _root.GetColor( new Color( 1f, 1f, 1f, 1f ) );
		float speed = MathF.Abs( NetSpeed );
		speed = Metric ? speed * 3.6f : speed * 2.23693629f; // MPS2KPH / MPS2MPH
		int digit3 = (int)(speed * 0.01f);
		int digit2 = (int)((speed - digit3 * 100f) * 0.1f);
		int digit1 = (int)(speed - digit3 * 100f - digit2 * 10f);

		foreach ( MWHudView v in _views )
		{
			MWHudElement e = v.Element;
			bool show = true;
			if ( e.Parent == "TURBO_GROUP" && !_hasTurbo ) show = false;
			Color col = Col( e.Color );
			float rot = e.Rot;
			float sx = e.Sx;
			float sy = e.Sy;
			string text = e.Text;

			if ( e.Parent == "NOS_ICON_GROUP" ) col = Mul( col, _nosIconGroup.GetColor( new Color( 1f, 1f, 1f, 1f ) ) );
			string name = e.Name;
			switch ( name )
			{
				case "TACH_NEEDLE":
					rot = CalcAngleForRPM( NetRpm, _maxRpm ); // FEngSetRotationZ
					break;
				case "Shift_light":
					col = _shiftLight.GetColor( col );
					break;
				case "NOS_ICON":
					{
						var size = _nosIcon.GetSize( new Vector3( sx, sy, 0f ) );
						sx = size.x;
						sy = size.y;
						break;
					}
				case "TURBO_NEEDLE":
					rot = TurboNeedleAngle( NetPsi );
					break;
				case "3rdPersonGear":
					// FEPrintf("%c", GetLetterForGear); color 0xFF000000, o 0x88000000 durante el cambio
					text = GetLetterForGear( _gear ).ToString();
					col = new Color( 0f, 0f, 0f, NetShifting ? 0x88 / 255f : 1f );
					break;
				case "3rdPersonSpeedUnits":
					text = Metric ? "KM/H" : "MPH";
					break;
				case "SPEED_DIGIT_3":
					show = show && digit3 > 0;
					text = digit3.ToString();
					break;
				case "SPEED_DIGIT_2":
					show = show && (digit3 > 0 || digit2 > 0);
					text = digit2.ToString();
					break;
				case "SPEED_DIGIT_1":
					text = digit1.ToString();
					break;
			}
			col = Mul( col, rootCol );
			if ( col.a <= 0f ) show = false;
			v.SetVisible( show );
			if ( !show ) continue;

			float x = sw - (_layout.ScreenWidth * 0.5f - e.X) * k; // ancla abajo a la derecha
			float y = sh - (_layout.ScreenHeight * 0.5f - e.Y) * k;
			if ( e.Type == "String" )
			{
				if ( IsCellFont( e ) ) CellBox( v, x, y, DigitFontSize * sy * k, DigitAdvance * sx * k, e.Justify );
				else FontBox( v, x, y, DigitFontSize * sy * k, e.Justify );
				v.Set( "color", Css( col ) );
				v.SetText( text );
			}
			else
			{
				float w = MathF.Abs( sx ) * k;
				float h = MathF.Abs( sy ) * k;
				v.Set( "left", Px( x - w * 0.5f ) );
				v.Set( "top", Px( y - h * 0.5f ) );
				v.Set( "width", Px( w ) );
				v.Set( "height", Px( h ) );
				// FEng gira alrededor del centro del cuadrado (transform-origin por defecto: centro); Size negativo = espejo
				v.Set( "transform", "rotate(" + Num( rot ) + "deg) scale(" + (sx < 0f ? "-1" : "1") + "," + (sy < 0f ? "-1" : "1") + ")" );
				v.Set( "background-tint", Css( col ) );
			}
		}
	}

	/// <summary>Caja del texto: arriba en y; x = borde izquierdo, centro o borde derecho según FESTRING_JUSTIFY.</summary>
	static void FontBox( MWHudView v, float x, float y, float size, int justify )
	{
		float boxW = size * 6f;
		float left = x;
		if ( (justify & 2) != 0 ) left = x - boxW;               // FESTRING_JUSTIFY_HRIGHT
		else if ( (justify & 1) != 0 ) left = x - boxW * 0.5f;   // FESTRING_JUSTIFY_HCENTER
		v.Set( "left", Px( left ) );
		v.Set( "top", Px( y ) );
		v.Set( "width", Px( boxW ) );
		v.Set( "font-size", Px( size ) );
	}

	/// <summary>Un carácter monoespaciado: celda de ancho adv junto a x según la justificación, texto centrado.</summary>
	static void CellBox( MWHudView v, float x, float y, float size, float adv, int justify )
	{
		float center = x + adv * 0.5f;
		if ( (justify & 2) != 0 ) center = x - adv * 0.5f;
		else if ( (justify & 1) != 0 ) center = x;
		float boxW = size * 2f;
		v.Set( "left", Px( center - boxW * 0.5f ) );
		v.Set( "top", Px( y ) );
		v.Set( "width", Px( boxW ) );
		v.Set( "font-size", Px( size ) );
		v.Set( "text-align", "center" );
	}

	static string Num( float f ) => f.ToString( "0.###" ).Replace( ",", "." );

	static string Px( float f ) => Num( f ) + "px";

	static string Css( Color c )
	{
		return "rgba(" + (int)(c.r * 255f + 0.5f) + "," + (int)(c.g * 255f + 0.5f) + "," + (int)(c.b * 255f + 0.5f) + "," + Num( c.a ) + ")";
	}

	static Color Mul( Color a, Color b ) => new Color( a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a );

	static Color Col( float[] c )
	{
		if ( c == null || c.Length < 4 ) return new Color( 1f, 1f, 1f, 1f );
		return new Color( c[0] / 255f, c[1] / 255f, c[2] / 255f, c[3] / 255f );
	}

	// ------------------------------------------------------------------ funciones del juego
	/// <summary>FEngHud::ChooseMaxRpmTextureNumber.</summary>
	public static float ChooseMaxRpmTextureNumber( float maxRpm )
	{
		if ( maxRpm < 7000f ) return 7000f;
		if ( maxRpm < 8000f ) return 8000f;
		if ( maxRpm < 9000f ) return 9000f;
		return 10000f;
	}

	/// <summary>FeTachometer.cpp CalcAngleForRPM (66°..294°, sobre el máximo de la textura de líneas).</summary>
	public static float CalcAngleForRPM( float rpm, float maxRpm )
	{
		float factor = rpm / ChooseMaxRpmTextureNumber( maxRpm );
		if ( factor < 0f ) factor = 0f;
		if ( factor > 1f ) factor = 1f;
		float minAngle = 66f;
		float maxAngle = 294f;
		float angle = factor * (maxAngle - minAngle) + minAngle;
		if ( angle > 360f ) angle -= 360f;
		if ( angle < 0f ) angle = 360f - angle;
		return angle;
	}

	/// <summary>TurboMeter::CalcNeedleAngle(psi, −45, 45) (carrera; −20..20 psi).</summary>
	public static float TurboNeedleAngle( float psi )
	{
		float minAngle = -45f;
		float maxAngle = 45f;
		float boost = (psi - -20f) / (20f - -20f);
		return -(minAngle + boost * (maxAngle - minAngle));
	}

	/// <summary>Tachometer::GetLetterForGear (GearID: 0 = R, 1 = N, 2.. = 1..8).</summary>
	public static char GetLetterForGear( int gear )
	{
		if ( gear >= MWGear.First && gear <= MWGear.First + 7 ) return (char)('1' + (gear - MWGear.First));
		if ( gear == MWGear.Reverse ) return 'R';
		return 'N';
	}

	/// <summary>HudResourceManager::ChooseLoadableTextures: giro de la máscara de la zona roja (HUD de carrera).</summary>
	public static float RedlineRotation( float maxRpm, float redLine )
	{
		if ( maxRpm < 7000f )
		{
			if ( redLine >= 6500f ) return 164.5f;
			if ( redLine >= 6000f ) return 149.5f;
			if ( redLine >= 5500f ) return 131.5f;
			return 113.5f;
		}
		if ( maxRpm < 8000f )
		{
			if ( redLine >= 7500f ) return 165f;
			if ( redLine >= 7000f ) return 152f;
			if ( redLine >= 6500f ) return 138f;
			if ( redLine >= 6000f ) return 123f;
			return 110f;
		}
		if ( maxRpm < 9000f )
		{
			if ( redLine >= 8500f ) return 166f;
			if ( redLine >= 8000f ) return 154f;
			if ( redLine >= 7500f ) return 140.5f;
			if ( redLine >= 7000f ) return 127f;
			return 115f;
		}
		if ( redLine >= 9500f ) return 167f;
		if ( redLine >= 9000f ) return 156f;
		if ( redLine >= 8500f ) return 145f;
		if ( redLine >= 8000f ) return 134f;
		return 123f;
	}
}

/// <summary>Ids de los scripts FEng (hash FEHashUpper) que usa el HUD.</summary>
public static class MWHudIds
{
	public const string Init = "001744B3";
	public const string ShiftOn = "02DDC8F0";
	public const string NosDraining = "77031C70";
	public const string NosAvailable = "03826A28";
	public const string FadeIn = "5B0D9106";
	public const string FadeOut = "BCBFCC87";
}

/// <summary>
/// Multiimagen de FEng (cFEngRender::RenderMultiImage): alfa de la textura × alfa de la máscara, con las UV de la
/// máscara giradas PivotRot.z grados alrededor de (PivotRot.x, PivotRot.y) (rotate_uvs). Se compone en CPU solo en
/// los píxeles con alfa de la textura base y solo cuando cambia el ángulo.
/// </summary>
public sealed class MWHudMulti
{
	/// <summary>Textura compuesta (se llama distinto que la clase Texture: en .csx la propiedad la tapaba).</summary>
	public Texture Output { get; private set; }
	Color32[] _base;
	Color32[] _mask;
	int _w;
	int _h;
	int _mw;
	int _mh;
	int[] _idx;
	Color[] _out;
	Bitmap _bmp;
	float _cx;
	float _cy;
	float _angle = float.NaN;

	public bool Init( Texture baseTex, Texture maskTex, MWHudElement e )
	{
		_base = baseTex.GetPixels( 0 );
		_mask = maskTex.GetPixels( 0 );
		_w = baseTex.Width;
		_h = baseTex.Height;
		_mw = maskTex.Width;
		_mh = maskTex.Height;
		if ( _base == null || _mask == null || _base.Length < _w * _h || _mask.Length < _mw * _mh ) return false;
		var list = new List<int>();
		for ( int i = 0; i < _w * _h; i++ ) if ( _base[i].a > 0 ) list.Add( i );
		_idx = list.ToArray();
		_out = new Color[_w * _h];
		for ( int i = 0; i < _out.Length; i++ ) _out[i] = new Color( 0f, 0f, 0f, 0f );
		_bmp = new Bitmap( _w, _h, false );
		Output = Texture.Create( _w, _h, ImageFormat.RGBA8888 ).WithDynamicUsage().Finish();
		// rotate_uvs: centro = mitad del rectángulo de UV + (ancho·PivotRot.x − ancho·0,5)
		_cx = _mw * e.PivotRotX;
		_cy = _mh * e.PivotRotY;
		return true;
	}

	public void Update( float angleDeg )
	{
		if ( MathF.Abs( angleDeg - _angle ) < 0.25f ) return;
		_angle = angleDeg;
		float a = angleDeg * (MathF.PI / 180f);
		float c = MathF.Cos( a );
		float s = MathF.Sin( a );
		float sxu = (float)_mw / _w;
		float syv = (float)_mh / _h;
		for ( int n = 0; n < _idx.Length; n++ )
		{
			int i = _idx[n];
			int px = i % _w;
			int py = i / _w;
			float du = (px + 0.5f) * sxu - _cx;
			float dv = (py + 0.5f) * syv - _cy;
			float u = du * c + dv * s + _cx;
			float v = dv * c - du * s + _cy;
			float m = SampleMaskAlpha( u - 0.5f, v - 0.5f );
			var b = _base[i];
			_out[i] = new Color( b.r / 255f, b.g / 255f, b.b / 255f, b.a / 255f * m );
		}
		_bmp.SetPixels( _out );
		Output.Update( _bmp );
	}

	/// <summary>Alfa bilineal de la máscara (bordes fijos).</summary>
	float SampleMaskAlpha( float x, float y )
	{
		int x0 = (int)MathF.Floor( x );
		int y0 = (int)MathF.Floor( y );
		float fx = x - x0;
		float fy = y - y0;
		float a00 = MaskA( x0, y0 );
		float a10 = MaskA( x0 + 1, y0 );
		float a01 = MaskA( x0, y0 + 1 );
		float a11 = MaskA( x0 + 1, y0 + 1 );
		float top = a00 + (a10 - a00) * fx;
		float bot = a01 + (a11 - a01) * fx;
		return (top + (bot - top) * fy) / 255f;
	}

	float MaskA( int x, int y )
	{
		if ( x < 0 ) x = 0;
		if ( y < 0 ) y = 0;
		if ( x >= _mw ) x = _mw - 1;
		if ( y >= _mh ) y = _mh - 1;
		return _mask[y * _mw + x].a;
	}
}

/// <summary>
/// Script FEng activo de un objeto (FEScript): pistas con clave base + claves delta interpoladas linealmente
/// (FEKeyInterpLinear), tiempo en ms, en bucle si el script es SF_PlayLoop.
/// </summary>
public sealed class MWHudScriptPlayer
{
	List<MWHudScript> _scripts;
	MWHudScript _cur;
	float _timeMs;

	public MWHudScriptPlayer( List<MWHudScript> scripts )
	{
		_scripts = scripts ?? new List<MWHudScript>();
	}

	public bool Has( string id ) => Find( id ) != null;

	MWHudScript Find( string id )
	{
		foreach ( var s in _scripts ) if ( s.Id == id ) return s;
		return null;
	}

	/// <summary>FEngSetScript(obj, id, true): empieza el script desde 0.</summary>
	public void Set( string id )
	{
		_cur = Find( id );
		_timeMs = 0f;
	}

	/// <summary>"if (!FEngIsScriptSet(obj, id)) FEngSetScript(obj, id, true)".</summary>
	public void SetIfNot( string id )
	{
		if ( _cur != null && _cur.Id == id ) return;
		Set( id );
	}

	public void Advance( float dt )
	{
		if ( _cur == null ) return;
		_timeMs += dt * 1000f;
		if ( _cur.Loop && _cur.Length > 0f ) _timeMs %= _cur.Length;
	}

	public bool Finished => _cur == null || _timeMs >= _cur.Length;

	MWHudTrack Track( string field )
	{
		if ( _cur == null || _cur.Tracks == null ) return null;
		foreach ( var t in _cur.Tracks ) if ( t.Field == field ) return t;
		return null;
	}

	float[] Eval( MWHudTrack tr )
	{
		var keys = tr.Keys;
		var baseV = keys[0].V;
		var v = new float[baseV.Length];
		for ( int i = 0; i < v.Length; i++ ) v[i] = baseV[i];
		if ( keys.Count < 2 ) return v;
		// claves delta (desde la 2.ª): lineal entre la anterior y la siguiente; antes de la primera / después de la
		// última, se mantiene la del extremo
		int k = 1;
		while ( k + 1 < keys.Count && keys[k + 1].T <= _timeMs ) k++;
		var d0 = keys[k].V;
		float[] d = d0;
		if ( k + 1 < keys.Count && _timeMs > keys[k].T )
		{
			var d1 = keys[k + 1].V;
			float span = keys[k + 1].T - keys[k].T;
			float f = span > 0f ? (_timeMs - keys[k].T) / span : 1f;
			d = new float[d0.Length];
			for ( int i = 0; i < d.Length; i++ ) d[i] = d0[i] + (d1[i] - d0[i]) * f;
		}
		for ( int i = 0; i < v.Length && i < d.Length; i++ ) v[i] += d[i];
		return v;
	}

	public Color GetColor( Color fallback )
	{
		var tr = Track( "Color" );
		if ( tr == null || tr.Keys == null || tr.Keys.Count == 0 ) return fallback;
		var v = Eval( tr );
		return new Color( Clamp255( v[0] ), Clamp255( v[1] ), Clamp255( v[2] ), Clamp255( v[3] ) );
	}

	public Vector3 GetSize( Vector3 fallback )
	{
		var tr = Track( "Size" );
		if ( tr == null || tr.Keys == null || tr.Keys.Count == 0 ) return fallback;
		var v = Eval( tr );
		return new Vector3( v[0], v[1], v[2] );
	}

	static float Clamp255( float x ) => Math.Clamp( x, 0f, 255f ) / 255f;
}

// ------------------------------------------------------------------ data/hud/hud_singlerace.json (tools/make_hud.py)
public sealed class MWHudLayout
{
	public string Source { get; set; }
	public float ScreenWidth { get; set; }
	public float ScreenHeight { get; set; }
	public string TextureFolder { get; set; }
	public string LinesTexture { get; set; }
	public List<MWHudElement> Elements { get; set; }
	public List<MWHudScriptSet> Scripts { get; set; }
}

public sealed class MWHudElement
{
	public string Name { get; set; }
	public string Type { get; set; }
	public string Parent { get; set; }
	public float X { get; set; }
	public float Y { get; set; }
	public float Z { get; set; }
	public float Rot { get; set; }
	public float Sx { get; set; }
	public float Sy { get; set; }
	public float[] Color { get; set; }
	public string Texture { get; set; }
	public string Mask { get; set; }
	public float PivotRotX { get; set; }
	public float PivotRotY { get; set; }
	public float PivotRotZ { get; set; }
	public string Text { get; set; }
	public int Justify { get; set; }
	public string Font { get; set; }

	public MWHudElement Copy()
	{
		var c = new MWHudElement();
		c.Name = Name; c.Type = Type; c.Parent = Parent; c.X = X; c.Y = Y; c.Z = Z; c.Rot = Rot; c.Sx = Sx; c.Sy = Sy;
		c.Color = Color; c.Texture = Texture; c.Mask = Mask; c.PivotRotX = PivotRotX; c.PivotRotY = PivotRotY;
		c.PivotRotZ = PivotRotZ; c.Text = Text; c.Justify = Justify; c.Font = Font;
		return c;
	}
}

public sealed class MWHudScriptSet
{
	public string Object { get; set; }
	public List<MWHudScript> List { get; set; }
}

public sealed class MWHudScript
{
	public string Id { get; set; }
	public float Length { get; set; }
	public bool Loop { get; set; }
	public List<MWHudTrack> Tracks { get; set; }
}

public sealed class MWHudTrack
{
	public string Field { get; set; }
	public List<MWHudKey> Keys { get; set; }
}

public sealed class MWHudKey
{
	public float T { get; set; }
	public float[] V { get; set; }
}

/// <summary>Panel de un objeto de FEng; solo toca el estilo cuando cambia el valor.</summary>
public sealed class MWHudView
{
	public MWHudElement Element { get; private set; }
	public Panel Panel { get; private set; }
	Dictionary<string, string> _last = new Dictionary<string, string>();
	string _text;
	bool _visible = true;

	public MWHudView( MWHudElement e, Panel p )
	{
		Element = e;
		Panel = p;
	}

	public void Set( string prop, string value )
	{
		if ( _last.ContainsKey( prop ) && _last[prop] == value ) return;
		_last[prop] = value;
		Panel.Style.Set( prop, value );
	}

	public void SetText( string text )
	{
		if ( text == _text ) return;
		_text = text;
		var l = Panel as Label;
		if ( l != null ) l.Text = text;
	}

	public void SetVisible( bool on )
	{
		if ( on == _visible ) return;
		_visible = on;
		Panel.Style.Set( "display", on ? "flex" : "none" );
	}
}
