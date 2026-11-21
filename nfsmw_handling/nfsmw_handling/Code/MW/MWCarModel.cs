using System;
using System.Collections.Generic;
using System.IO;
using MWHandling;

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

	/// <summary>Ajusta la caja de la física (MWVehicle.HalfExtentsMeters) a la caja del modelo, como hace el juego.</summary>
	[Property] public bool FitPhysicsBox { get; set; } = true;

	sealed class ModelInfo
	{
		public string Mesh { get; set; }
		public List<float[]> TireOffsets { get; set; }
		public float[] BoundsMin { get; set; }
		public float[] BoundsMax { get; set; }
		public string BrakeLightOff { get; set; }
		public string BrakeLightOn { get; set; }
	}

	ModelInfo _info;
	GameObject _root;
	GameObject _body; // pivote de la carrocería (tarea 14: lo mueve MWBodyMotion; las ruedas no son hijas)
	MWBodyMotion _motion;
	readonly Vector3[] _wheelPos = new Vector3[4]; // centro de cada rueda en ejes del modelo (m)
	readonly float[] _wheelRadius = new float[4];  // radio de render (ecar.TireOffsets.w, mín. 0,1)

	/// <summary>Carrocería (todo menos las ruedas): la gira/levanta MWBodyMotion (CarRenderConn::UpdateRenderMatrix).</summary>
	public GameObject BodyPivot => _body;
	ModelRenderer _brakeLights;
	Material _brakeOn;
	readonly GameObject[] _wheels = new GameObject[4];
	readonly float[] _roll = new float[4];
	Vector3 _modelOffset; // origen del modelo respecto al GameObject del auto (pulgadas)

	// índice de rueda física (FL, FR, RL, RR) -> orden de ecar.TireOffsets (FL, FR, RR, RL)
	static readonly int[] RenderIndex = { 0, 1, 3, 2 };

	protected override void OnAwake()
	{
		Vehicle ??= Components.Get<MWVehicle>();
		_motion = Components.Get<MWBodyMotion>();
		_info = FileSystem.Mounted.ReadJson<ModelInfo>( ModelFile );
		if ( _info is null ) { Log.Warning( $"MWCarModel: no se pudo leer {ModelFile}" ); return; }

		var min = _info.BoundsMin;
		var max = _info.BoundsMax;
		var half = new Vector3( (max[1] - min[1]) * 0.5f, (max[2] - min[2]) * 0.5f, (max[0] - min[0]) * 0.5f );
		if ( FitPhysicsBox && Vehicle is not null )
			Vehicle.HalfExtentsMeters = half;

		// origen del modelo: centro de la caja en X, fondo de la caja de la física en Z (SuspensionRacer: brazo en -dim.y)
		float halfHeight = Vehicle?.HalfExtentsMeters.y ?? half.y;
		_modelOffset = new Vector3( -(min[0] + max[0]) * 0.5f, 0f, -halfHeight ) * MWSpace.MetersToInches;

		Build();
	}

	void Build()
	{
		var parts = ReadMwm( _info.Mesh );

		_root = new GameObject( GameObject, true, "Model" );
		_root.Flags |= GameObjectFlags.NotSaved;
		_root.LocalPosition = _modelOffset;

		_body = new GameObject( _root, true, "BodyPivot" );
		AddPart( _body, "Body", parts, "body" );
		_brakeLights = AddPart( _body, "BrakeLights", parts, "brakelights" );
		if ( !string.IsNullOrEmpty( _info.BrakeLightOn ) ) _brakeOn = Material.Load( _info.BrakeLightOn );

		string[] names = { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };
		for ( int i = 0; i < 4; i++ )
		{
			bool left = i == 0 || i == 2;
			bool front = i < 2;
			var w = new GameObject( _root, true, names[i] );
			AddPart( w, "Tire", parts, left ? "tire_left" : "tire_right" );
			AddPart( w, "Brake", parts, (front ? "brake_front_" : "brake_rear_") + (left ? "left" : "right") );
			_wheels[i] = w;
		}
		UpdateWheels( 0f );
	}

	ModelRenderer AddPart( GameObject parent, string name, Dictionary<string, Model> parts, string part )
	{
		if ( !parts.TryGetValue( part, out var model ) ) return null;
		var go = new GameObject( parent, true, name );
		var mr = go.Components.Create<ModelRenderer>();
		mr.Model = model;
		return mr;
	}

	/// <summary>Lee el .mwm y crea un Model por parte (una malla por material).</summary>
	static Dictionary<string, Model> ReadMwm( string path )
	{
		var result = new Dictionary<string, Model>();
		var bytes = FileSystem.Mounted.ReadAllBytes( path ).ToArray();
		using var br = new BinaryReader( new MemoryStream( bytes ) );
		if ( new string( br.ReadChars( 4 ) ) != "MWM1" ) throw new Exception( "formato .mwm desconocido" );

		string Str() => System.Text.Encoding.UTF8.GetString( br.ReadBytes( br.ReadUInt16() ) );

		int nparts = br.ReadInt32();
		for ( int p = 0; p < nparts; p++ )
		{
			string name = Str();
			int ngroups = br.ReadInt32();
			var builder = Model.Builder.WithName( name );
			for ( int g = 0; g < ngroups; g++ )
			{
				var mat = Material.Load( Str() );
				int nv = br.ReadInt32();
				int ni = br.ReadInt32();
				var verts = new Vertex[nv];
				var bbox = new BBox( Vector3.One * float.MaxValue, Vector3.One * float.MinValue );
				for ( int i = 0; i < nv; i++ )
				{
					var pos = new Vector3( br.ReadSingle(), br.ReadSingle(), br.ReadSingle() );
					var nrm = new Vector3( br.ReadSingle(), br.ReadSingle(), br.ReadSingle() );
					var uv = new Vector2( br.ReadSingle(), br.ReadSingle() );
					uint c = br.ReadUInt32();
					// tangente cualquiera perpendicular a la normal (el .mwm no trae): con (0,0,0) el sombreado da NaN y
					// la malla sale negra en algunas escenas (tarea 15, dentro de Sandbox)
					var tan = Vector3.Cross( nrm, MathF.Abs( nrm.z ) < 0.9f ? Vector3.Up : Vector3.Forward ).Normal;
					verts[i] = new Vertex( pos, nrm, tan, new Vector4( uv.x, uv.y, 0, 0 ) )
					{
						Color = new Color32( (byte)(c & 255), (byte)((c >> 8) & 255), (byte)((c >> 16) & 255), (byte)(c >> 24) )
					};
					bbox = bbox.AddPoint( pos );
				}
				var idx = new int[ni];
				for ( int i = 0; i < ni; i++ ) idx[i] = (int)br.ReadUInt32();

				var mesh = new Mesh( mat );
				mesh.CreateVertexBuffer<Vertex>( nv, verts );
				mesh.CreateIndexBuffer( ni, idx );
				mesh.Bounds = bbox;
				builder.AddMesh( mesh );
			}
			result[name] = builder.Create();
		}
		return result;
	}

	protected override void OnUpdate()
	{
		if ( _root is null || Vehicle?.Suspension is null ) return;
		// orden de CarRenderConn::Update: UpdateTires (salto de ruedas) -> ... -> UpdateRenderMatrix
		_motion?.BeginFrame( Time.Delta );
		UpdateWheels( Time.Delta );
		_motion?.EndFrame( Time.Delta, _body, i => _wheelPos[i], i => _wheelRadius[i] );

		if ( _brakeLights is not null )
			_brakeLights.MaterialOverride = Vehicle.Engine.Controls.Brake > 0f ? _brakeOn : null;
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
				compression += _motion?.GetTireHopCompression( i ) ?? 0f;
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
