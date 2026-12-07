using System;
using System.Collections.Generic;

/// <summary>
/// Auto con modelo de s&amp;box (MWCarDefinition.ModelType = Prefab, tarea 06; formato en BITACORA, "Modelo propio").
/// Nombres fijos y permanentes de los hijos del prefab y las cuentas que hace MWCarModel con ellos: búsqueda por nombre,
/// cajas en reposo y matriz de marcador de MW. Todo en ejes de la raíz del auto (X adelante, Y izquierda, Z arriba), que
/// son los ejes del modelo de MW (ver MWMarker), en pulgadas salvo que diga metros.
/// </summary>
public static class MWPrefabModel
{
	/// <summary>Carrocería: uno o más ModelRenderer (con hijos si quiere). La gira y levanta MWBodyMotion.</summary>
	public const string BodyName = "Body";
	/// <summary>Opcional: objeto que se prende mientras están encendidas las luces de freno (en MW, la textura BRAKELIGHT_ON).</summary>
	public const string BrakeLightOnName = "BRAKELIGHT_ON";

	/// <summary>Ruedas en el orden físico del port (FL, FR, RL, RR).</summary>
	public static string[] WheelNames() => new string[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };

	/// <summary>Marcadores con los nombres de MW (los que leen MWCarLights y MWExhaustFx).</summary>
	public static string[] MarkerNames() => new string[] {
		"LEFT_HEADLIGHT", "RIGHT_HEADLIGHT", "CENTRE_HEADLIGHT",
		"LEFT_BRAKELIGHT", "CENTRE_BRAKELIGHT", "RIGHT_BRAKELIGHT",
		"LEFT_REVERSE", "RIGHT_REVERSE",
		"EXHAUST", "LEFT_EXHAUST", "RIGHT_EXHAUST" };

	/// <summary>
	/// Primer objeto con ese nombre exacto bajo <paramref name="root"/> (sin contarlo), a cualquier profundidad, recorriendo
	/// en profundidad en el orden de los hijos. null si no hay.
	/// </summary>
	public static GameObject Find( GameObject root, string name )
	{
		foreach ( var c in root.Children )
		{
			if ( c.Name == name ) return c;
			var d = Find( c, name );
			if ( d != null ) return d;
		}
		return null;
	}

	/// <summary>Todos los objetos con ese nombre bajo root (para avisar de repetidos y borrar copias).</summary>
	public static void FindAll( GameObject root, string name, List<GameObject> into )
	{
		foreach ( var c in root.Children )
		{
			if ( c.Name == name ) into.Add( c );
			FindAll( c, name, into );
		}
	}

	/// <summary>go es <paramref name="ancestor"/> o cuelga de él.</summary>
	public static bool IsUnder( GameObject go, GameObject ancestor )
	{
		var p = go;
		while ( p != null )
		{
			if ( p == ancestor ) return true;
			p = p.Parent;
		}
		return false;
	}

	/// <summary>Transformación de go en los ejes locales de root (posición en pulgadas).</summary>
	public static Transform RootLocal( GameObject root, GameObject go )
	{
		var rt = root.WorldTransform;
		var pos = rt.PointToLocal( go.WorldPosition );
		var rot = rt.Rotation.Inverse * go.WorldRotation;
		var rs = root.WorldScale;
		var gs = go.WorldScale;
		return new Transform( pos, rot, new Vector3( gs.x / rs.x, gs.y / rs.y, gs.z / rs.z ) );
	}

	/// <summary>
	/// Caja en ejes de root (pulgadas) de los ModelRenderer de <paramref name="part"/> y sus hijos, también los apagados
	/// (en los clientes las piezas originales llegan apagadas), sin los que cuelgan de un objeto de <paramref name="exclude"/>.
	/// Usa la caja del modelo (Model.Bounds) llevada por la transformación de cada renderer: no depende de cómo esté girado el auto.
	/// </summary>
	public static MWPartBounds Bounds( GameObject root, GameObject part, List<GameObject> exclude )
	{
		var b = new MWPartBounds();
		var rt = root.WorldTransform;
		foreach ( var mr in part.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( mr.Model == null ) continue;
			bool skip = false;
			if ( exclude != null )
				foreach ( var ex in exclude ) if ( ex != null && ex != part && IsUnder( mr.GameObject, ex ) ) { skip = true; break; }
			if ( skip ) continue;
			var mb = mr.Model.Bounds;
			var tr = mr.WorldTransform;
			for ( int k = 0; k < 8; k++ )
			{
				var corner = new Vector3( (k & 1) == 0 ? mb.Mins.x : mb.Maxs.x, (k & 2) == 0 ? mb.Mins.y : mb.Maxs.y, (k & 4) == 0 ? mb.Mins.z : mb.Maxs.z );
				b.Add( rt.PointToLocal( tr.PointToWorld( corner ) ) );
			}
		}
		return b;
	}

	/// <summary>
	/// Matriz de marcador de MW (filas v0..v3, ejes del modelo, metros) desde la transformación del objeto en ejes del
	/// modelo (pulgadas). Convención del formato Prefab: el +X del objeto (adelante, flecha roja del editor) es hacia donde
	/// apunta la luz o sale la llama = v2 (MWCarLights usa v2 como dirección del flare; MWExhaustFx/MWParticles echan las
	/// partículas por v2); v0 = +Z del objeto (arriba) y v1 = su derecha, como en los faros del juego (v0 × v1 = v2).
	/// </summary>
	public static MWMarker Marker( string name, Transform modelLocal )
	{
		var r = modelLocal.Rotation;
		var v0 = r.Up;
		var v1 = r.Right;
		var v2 = r.Forward;
		var p = modelLocal.Position * MWSpace.InchesToMeters;
		var m = new MWMarker();
		m.Name = name;
		m.Solid = null;
		m.Matrix = new float[] { v0.x, v0.y, v0.z, 0f, v1.x, v1.y, v1.z, 0f, v2.x, v2.y, v2.z, 0f, p.x, p.y, p.z, 1f };
		return m;
	}

	/// <summary>
	/// Multijugador 01: objeto visual solo de este cliente, con todos sus hijos (ver MWCarModel.Build): fuera del snapshot
	/// de red y de lo que guarda Sandbox.
	/// </summary>
	public static void MakeLocalTree( GameObject go )
	{
		go.Flags |= GameObjectFlags.NotSaved;
		go.Flags |= GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
		foreach ( var c in go.Children ) MakeLocalTree( c );
	}

	/// <summary>Número para JSON y mensajes (Windows en español pone coma).</summary>
	public static string F( float v ) => v.ToString( "0.####" ).Replace( ",", "." );
}

/// <summary>Caja que se arma punto a punto (MWPrefabModel.Bounds).</summary>
public sealed class MWPartBounds
{
	public Vector3 Min;
	public Vector3 Max;
	public bool Any;

	public void Add( Vector3 p )
	{
		if ( !Any ) { Min = p; Max = p; Any = true; return; }
		Min = new Vector3( MathF.Min( Min.x, p.x ), MathF.Min( Min.y, p.y ), MathF.Min( Min.z, p.z ) );
		Max = new Vector3( MathF.Max( Max.x, p.x ), MathF.Max( Max.y, p.y ), MathF.Max( Max.z, p.z ) );
	}

	public void Union( MWPartBounds o )
	{
		if ( o == null || !o.Any ) return;
		Add( o.Min );
		Add( o.Max );
	}

	public Vector3 Center => (Min + Max) * 0.5f;
	public Vector3 Size => Max - Min;
}
