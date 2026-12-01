using System;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Modelo del auto exportado de NFS:MW (tools/make_car_model.py). Construye las mallas en tiempo de ejecución,
/// las alinea con la caja de la física y anima ruedas (giro, dirección, suspensión) y luces de freno
/// como World/CarRenderConn.cpp.
/// </summary>
[Title( "MW Car Model" )]
[Category( "NFSMW" )]
[Icon( "directions_car_filled" )]
public sealed class MWCarModel : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public string ModelFile { get; set; } = "mw/cars/bmwm3gtre46/bmwm3gtre46.json";
	[Property] public ScriptResource ModelData { get; set; }
	/// <summary>La malla (.mwm en JSON, tools/make_mwm_json.py) empaquetada para publicar.</summary>
	[Property] public ScriptResource MeshData { get; set; }

	/// <summary>Ajusta la caja de la física (MWVehicle.HalfExtentsMeters) a la caja del modelo, como hace el juego.</summary>
	[Property] public bool FitPhysicsBox { get; set; } = true;

	/// <summary>Tarea 16: dibujar el conductor de MW (pieza "driver"). Apagado: en Sandbox va sentado el personaje
	/// del jugador.</summary>
	[Property] public bool ShowDriver { get; set; } = false;


	MWModelInfo _info;
	GameObject _root;
	GameObject _body; // pivote de la carrocería (tarea 14: lo mueve MWBodyMotion; las ruedas no son hijas)
	MWBodyMotion _motion;
	MWCarLights _lights; // tarea 16: estado de luces (CarRenderInfo::mLights) para la textura de freno
	Vector3[] _wheelPos = new Vector3[4]; // centro de cada rueda en ejes del modelo (m)
	float[] _wheelRadius = new float[4];  // radio de render (ecar.TireOffsets.w, mín. 0,1)

	/// <summary>Carrocería (todo menos las ruedas): la gira/levanta MWBodyMotion (CarRenderConn::UpdateRenderMatrix).</summary>
	public GameObject BodyPivot => _body;
	ModelRenderer _brakeLights;
	Material _brakeOn;
	GameObject[] _wheels; // se crea en OnAwake (en .csx el inicializador "new GameObject[4]" choca con la propiedad GameObject)
	float[] _roll = new float[4];
	Vector3 _modelOffset; // origen del modelo respecto al GameObject del auto (pulgadas)

	// índice de rueda física (FL, FR, RL, RR) -> orden de ecar.TireOffsets (FL, FR, RR, RL)
	static readonly int[] RenderIndex = new int[] { 0, 1, 3, 2 };

	protected override void OnAwake()
	{
		_wheels = new Sandbox.GameObject[4];
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		_motion = Components.Get<MWBodyMotion>();
		_lights = Components.Get<MWCarLights>();
		_info = Json.Deserialize<MWModelInfo>( MWData.Text( ModelData, ModelFile ) );
		if ( _info is null ) { Log.Warning( $"MWCarModel: no se pudo leer {ModelFile}" ); return; }

		var min = _info.BoundsMin;
		var max = _info.BoundsMax;
		var half = new Vector3( (max[1] - min[1]) * 0.5f, (max[2] - min[2]) * 0.5f, (max[0] - min[0]) * 0.5f );
		if ( FitPhysicsBox && Vehicle is not null )
			Vehicle.HalfExtentsMeters = half;

		// origen del modelo: centro de la caja en X, fondo de la caja de la física en Z (SuspensionRacer: brazo en -dim.y)
		float halfHeight = Vehicle != null ? Vehicle.HalfExtentsMeters.y : half.y;
		_modelOffset = new Vector3( -(min[0] + max[0]) * 0.5f, 0f, -halfHeight ) * MWSpace.MetersToInches;

		Build();
	}

	void Build()
	{
		var parts = ReadMwm( MeshData, _info.Mesh );

		// Multijugador 01: el auto es un objeto de red y estos hijos se crean en ejecución en cada cliente. Sin marcarlos,
		// el dueño los mandaba en su snapshot (copias quietas, con mallas que no viajan) y una actualización de red
		// (GameObject.NetworkRefresh) borraba los propios del cliente (hijos en modo Snapshot ausentes del snapshot):
		// desaparecía el modelo y ruedas/carrocería/flares quedaban apuntando a objetos destruidos.
		// NotNetworked + NetworkMode.Never: fuera del snapshot y respetados al refrescar (código del motor, GameObject.Serialize.cs).
		_root = new Sandbox.GameObject( GameObject, true, "Model" );
		MakeLocal( _root );
		_root.LocalPosition = _modelOffset;

		_body = new Sandbox.GameObject( _root, true, "BodyPivot" );
		MakeLocal( _body );
		AddPart( _body, "Body", parts, "body" );
		_brakeLights = AddPart( _body, "BrakeLights", parts, "brakelights" );
		if ( ShowDriver ) AddPart( _body, "Driver", parts, "driver" );
		if ( !string.IsNullOrEmpty( _info.BrakeLightOn ) ) _brakeOn = Material.Load( _info.BrakeLightOn );

		string[] names = new string[] { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };
		for ( int i = 0; i < 4; i++ )
		{
			bool left = i == 0 || i == 2;
			bool front = i < 2;
			var w = new Sandbox.GameObject( _root, true, names[i] );
			MakeLocal( w );
			AddPart( w, "Tire", parts, left ? "tire_left" : "tire_right" );
			AddPart( w, "Brake", parts, (front ? "brake_front_" : "brake_rear_") + (left ? "left" : "right") );
			_wheels[i] = w;
		}
		UpdateWheels( 0f );
	}

	/// <summary>Multijugador 01: objeto visual solo de este cliente (ver Build).</summary>
	static void MakeLocal( GameObject go )
	{
		go.Flags |= GameObjectFlags.NotSaved;
		go.Flags |= GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
	}

	ModelRenderer AddPart( GameObject parent, string name, Dictionary<string, Model> parts, string part )
	{
		if ( !parts.ContainsKey( part ) ) return null;
		var model = parts[part];
		var go = new Sandbox.GameObject( parent, true, name );
		MakeLocal( go );
		var mr = go.Components.Create<ModelRenderer>();
		mr.Model = model;
		return mr;
	}

	/// <summary>
	/// Lee el modelo y crea un Model por parte (una malla por material). En .csx no se pueden leer binarios: se usa
	/// la versión JSON del .mwm (tools/make_mwm_json.py) en mw_addon/&lt;archivo&gt;.mwm.json.
	/// </summary>
	static Dictionary<string, Model> ReadMwm( ScriptResource res, string path )
	{
		var result = new Dictionary<string, Model>();
		string file = path.Substring( path.LastIndexOf( '/' ) + 1 );
		var data = Json.Deserialize<MwmFile>( MWData.Text( res, "mw_addon/" + file + ".json" ) );
		if ( data == null || data.Parts == null ) throw new Exception( "no se pudo leer mw_addon/" + file + ".json" );

		foreach ( var part in data.Parts )
		{
			var builder = Model.Builder.WithName( part.Name );
			foreach ( var grp in part.Groups )
			{
				var mat = Material.Load( grp.Material );
				int nv = grp.C.Length;
				int ni = grp.I.Length;
				var v = grp.V;
				var verts = new Vertex[nv];
				var bbox = new BBox( Vector3.One * float.MaxValue, Vector3.One * float.MinValue );
				for ( int i = 0; i < nv; i++ )
				{
					int o = i * 8;
					var pos = new Vector3( v[o], v[o + 1], v[o + 2] );
					var nrm = new Vector3( v[o + 3], v[o + 4], v[o + 5] );
					uint c = grp.C[i];
					// tangente cualquiera perpendicular a la normal (el .mwm no trae): con (0,0,0) el sombreado da NaN y
					// la malla sale negra en algunas escenas (tarea 15, dentro de Sandbox)
					var tan = Vector3.Cross( nrm, MathF.Abs( nrm.z ) < 0.9f ? Vector3.Up : Vector3.Forward ).Normal;
					verts[i] = new Vertex( pos, nrm, tan, new Vector4( v[o + 6], v[o + 7], 0f, 0f ) )
					{
						Color = new Color32( (byte)(c & 255u), (byte)((c >> 8) & 255u), (byte)((c >> 16) & 255u), (byte)(c >> 24) )
					};
					bbox = bbox.AddPoint( pos );
				}

				var mesh = new Mesh( mat );
				mesh.CreateVertexBuffer<Vertex>( nv, new List<Vertex>( verts ) ); // en .csx solo acepta List
				mesh.CreateIndexBuffer( ni, new List<int>( grp.I ) );
				mesh.Bounds = bbox;
				builder.AddMesh( mesh );
			}
			result[part.Name] = builder.Create();
		}
		return result;
	}

	protected override void OnUpdate()
	{
		if ( _root is null || !_root.IsValid() || Vehicle == null || Vehicle.Suspension == null || Vehicle.Engine == null ) return;
		// orden de CarRenderConn::Update: UpdateTires (salto de ruedas) -> ... -> UpdateRenderMatrix
		_motion?.BeginFrame( Time.Delta );
		UpdateWheels( Time.Delta );
		_motion?.EndFrame( Time.Delta, _body, i => _wheelPos[i], i => _wheelRadius[i] );

		// CarRenderInfo::UpdateLightStateTextures (PC @ 00737e30): BRAKELIGHT_ON si la luz de freno está encendida y no
		// rota (bits LIGHT_LBRAKE/RBRAKE/CBRAKE de mLights, que pone PVehicle::OnTaskFX = MWCarLights.BrakeOn, también
		// en los clientes). La reversa no cambia texturas en el juego: solo enciende sus flares (MWCarLights).
		if ( _brakeLights is not null )
		{
			bool brake = _lights != null ? _lights.BrakeOn : Vehicle.Engine.Controls.Brake > 0f;
			_brakeLights.MaterialOverride = brake ? _brakeOn : null;
		}
	}

	/// <summary>CarRenderConn: posición, compresión, giro y dirección de cada rueda.</summary>
	void UpdateWheels( float dt )
	{
		var susp = Vehicle?.Suspension;
		for ( int i = 0; i < 4; i++ )
		{
			var w = _wheels[i];
			if ( w is null ) continue;
			var off = _info.TireOffsets[RenderIndex[i]];

			float renderRadius = MathF.Max( off[3], 0.1f ); // Tweak_MinRenderTireRadius
			float z = off[2] + renderRadius;
			if ( susp is not null )
			{
				var tire = susp.Tires[i];
				// DrawCar.cpp: compresión del paquete = compresión - altura de manejo + radio físico;
				// UpdateTires (PC @ 00746750): + (radio de render - radio físico) + TireOffsets.z (+ salto de rueda)
				float compression = tire.Compression - susp.GetRideHeight( i ) + tire.Radius;
				compression += renderRadius - tire.Radius;
				// .csx: Breen no asigna float? a float ("Cannot assign Nullable`1 to Single"): sin ?. ni ??
				if ( _motion != null ) compression += _motion.GetTireHopCompression( i );
				z = off[2] + compression;
				// giro: dW = velocidad de la rueda / radio de render · dT, limitado a 17° por cuadro
				float speed = susp.GetWheelAngularVelocity( i ) * tire.Radius;
				float dW = Math.Clamp( speed / renderRadius * dt, -17f.DegreeToRadian(), 17f.DegreeToRadian() );
				_roll[i] = (_roll[i] + dW) % MathF.Tau;
			}

			_wheelPos[i] = new Vector3( off[0], off[1], z );
			_wheelRadius[i] = renderRadius;
			w.LocalPosition = _wheelPos[i] * MWSpace.MetersToInches;
			float steer = susp is not null && i < 2 ? -susp.GetWheelSteerDegrees( i ) : 0f;
			w.LocalRotation = Rotation.FromYaw( steer ) * Rotation.FromPitch( _roll[i].RadianToDegree() );
		}
	}
}

public sealed class MWModelInfo
{
	public string Mesh { get; set; }
	public List<float[]> TireOffsets { get; set; }
	public float[] BoundsMin { get; set; }
	public float[] BoundsMax { get; set; }
	public string BrakeLightOff { get; set; }
	public string BrakeLightOn { get; set; }
}

/// <summary>Modelo .mwm en JSON (tools/make_mwm_json.py).</summary>
public sealed class MwmFile
{
	public List<MwmPart> Parts { get; set; }
}

public sealed class MwmPart
{
	public string Name { get; set; }
	public List<MwmGroup> Groups { get; set; }
}

public sealed class MwmGroup
{
	public string Material { get; set; }
	/// <summary>Por vértice: pos(3) normal(3) uv(2).</summary>
	public float[] V { get; set; }
	/// <summary>Color RGBA por vértice (uint32).</summary>
	public uint[] C { get; set; }
	public int[] I { get; set; }
}


