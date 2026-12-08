using System;
using System.Collections.Generic;

/// <summary>
/// Geometría de choque del auto tal como la guarda tools/collision_geom.py en la ranura MwModel ("Collision"):
/// CollisionGeometry del juego (GLOBALB.BUN, Collection::AddTo). Ejes del cuerpo de MW (X derecha, Y arriba, Z adelante),
/// metros, desde el origen del RigidBody de MW; Pivot = ese origen en los ejes del modelo.
/// </summary>
public sealed class MWCollisionGeomData
{
	public string Model { get; set; }
	public float[] Pivot { get; set; }
	public float[] RootHalf { get; set; }
	public List<MWCollisionPrimData> Prims { get; set; }
	public List<float[]> Hull { get; set; }
}

/// <summary>Una primitiva (RigidBody::AddCollisionPrimitive): caja o esfera con sus banderas VsWorld/VsObjects/VsGround.</summary>
public sealed class MWCollisionPrimData
{
	public string Shape { get; set; }
	public float[] Pos { get; set; }
	public float[] Half { get; set; }
	public float Radius { get; set; }
	public float[] Quat { get; set; }
	public bool World { get; set; }
	public bool Objects { get; set; }
	public bool Ground { get; set; }
	public bool Disabled { get; set; }
}

/// <summary>Primitiva de choque ya en el origen del cuerpo de s&amp;box (ejes MW, metros) y su estado de detección.</summary>
public sealed class MWCollisionPrim
{
	public bool IsBox;
	public Vector3 Offset;      // centro, ejes del cuerpo (MW)
	public Vector3 Half;        // media caja (MW: x ancho, y alto, z largo)
	public float Radius;
	public Rotation LocalRot = Rotation.Identity; // giro de la primitiva en ejes locales de s&box
	public bool World;
	public bool Objects;
	public bool Ground;
	public bool Disabled;
	// forma con la que se barre contra paredes (MWWorldCollider.PrepareSweepShapes): la misma, levantada sobre el suelo
	public Vector3 SweepOffset;
	public Vector3 SweepHalf;
	public float SweepRadius;
	// última normal de pared que tocó (MW) y pasos desde entonces (para el barrido de salida cuando empieza dentro)
	public Vector3 LastNormal;
	public int StepsSinceContact = 1000;
}

/// <summary>Geometría de choque de un auto: primitivas y puntos de suelo (esquinas de las cajas VsGround + la malla).</summary>
public sealed class MWCollisionGeom
{
	public List<MWCollisionPrim> Prims = new List<MWCollisionPrim>();
	/// <summary>Puntos que chocan con el suelo (DoInstanceCollision2d), ejes del cuerpo (MW).</summary>
	public List<Vector3> GroundPoints = new List<Vector3>();
	/// <summary>Sale de los datos del juego (si no, es la caja por defecto de RigidBody::CreateGeometries).</summary>
	public bool FromGame;
	public string Model = "";

	/// <summary>
	/// Desde los datos del juego, corrida al origen del cuerpo en s&amp;box: shift = origen de MW − origen de s&amp;box, los
	/// dos en los ejes del modelo (MW). COLLISION_BOX_PAD se suma a las cajas (RigidBody::AddCollisionBox).
	/// </summary>
	public static MWCollisionGeom FromData( MWCollisionGeomData d, Vector3 shift, Vector3 boxPad )
	{
		var g = new MWCollisionGeom { FromGame = true, Model = d.Model ?? "" };
		if ( d.Prims != null )
		{
			foreach ( var pd in d.Prims )
			{
				var p = new MWCollisionPrim();
				p.IsBox = pd.Shape == "box";
				p.Offset = V( pd.Pos ) + shift;
				p.Half = V( pd.Half ) + (p.IsBox ? boxPad : Vector3.Zero);
				p.Radius = pd.Radius;
				p.World = pd.World;
				p.Objects = pd.Objects;
				p.Ground = pd.Ground;
				p.Disabled = pd.Disabled;
				if ( pd.Quat != null && pd.Quat.Length == 4 )
				{
					// cuaternión de MW → s&box: el eje es un seudovector (como MWSpace.AngularToSbox): (−z, x, −y)
					var q = new Rotation( -pd.Quat[2], pd.Quat[0], -pd.Quat[1], pd.Quat[3] );
					p.LocalRot = q.Normal;
				}
				g.Prims.Add( p );
				if ( p.Ground && p.IsBox && !p.Disabled ) g.AddBoxCorners( p );
			}
		}
		if ( d.Hull != null )
			foreach ( var h in d.Hull ) g.GroundPoints.Add( V( h ) + shift );
		return g;
	}

	/// <summary>
	/// RigidBody::CreateGeometries sin datos (autos con modelo propio): una caja de la dimensión del cuerpo con las tres
	/// banderas (AddCollisionBox(mDimension, ..., 7)).
	/// </summary>
	public static MWCollisionGeom DefaultBox( Vector3 half )
	{
		var g = new MWCollisionGeom();
		var p = new MWCollisionPrim { IsBox = true, Offset = Vector3.Zero, Half = half, Radius = half.Length, World = true, Objects = true, Ground = true };
		g.Prims.Add( p );
		g.AddBoxCorners( p );
		return g;
	}

	/// <summary>Esquinas de una caja VsGround (DoInstanceCollision2d: diagnols × ortho_scaled_matrix).</summary>
	void AddBoxCorners( MWCollisionPrim p )
	{
		for ( int i = 0; i < 8; i++ )
		{
			float sx = (i & 1) != 0 ? 1f : -1f;
			float sy = (i & 2) != 0 ? 1f : -1f;
			float sz = (i & 4) != 0 ? 1f : -1f;
			var local = new Vector3( p.Half.x * sx, p.Half.y * sy, p.Half.z * sz );
			GroundPoints.Add( p.Offset + RotateMW( p.LocalRot, local ) );
		}
	}

	/// <summary>Altura (MW, y) del punto de suelo más bajo.</summary>
	public float LowestGroundY()
	{
		float y = 0f;
		bool any = false;
		foreach ( var pt in GroundPoints )
		{
			if ( !any || pt.y < y ) y = pt.y;
			any = true;
		}
		return y;
	}

	/// <summary>
	/// Altura (MW, y) por encima de la cual una caja plana no baja de la carrocería que toca el suelo: el mayor de los
	/// puntos más bajos de cada cuadrante (adelante/atrás, izquierda/derecha). Con el auto cabeceado o inclinado, la
	/// caja sigue por encima de la línea entre los puntos de suelo de cada extremo (tarea 14, colisionadores de s&amp;box).
	/// </summary>
	public float BodyFloorY()
	{
		var low = new float[4];
		var has = new bool[4];
		foreach ( var pt in GroundPoints )
		{
			int q = (pt.z >= 0f ? 2 : 0) + (pt.x >= 0f ? 1 : 0);
			if ( !has[q] || pt.y < low[q] ) low[q] = pt.y;
			has[q] = true;
		}
		float y = LowestGroundY();
		for ( int i = 0; i < 4; i++ )
			if ( has[i] && low[i] > y ) y = low[i];
		return y;
	}

	/// <summary>Gira un vector en ejes MW con un giro expresado en ejes de s&amp;box.</summary>
	public static Vector3 RotateMW( Rotation sboxRot, Vector3 mw ) => MWSpace.DirToMW( sboxRot * MWSpace.DirToSbox( mw ) );

	static Vector3 V( float[] a ) => a == null || a.Length < 3 ? Vector3.Zero : new Vector3( a[0], a[1], a[2] );
}

/// <summary>Contacto con el suelo (CollisionPacket de DoInstanceCollision2d).</summary>
public sealed class MWGroundPacket
{
	public Vector3 Lever;       // brazo en el mundo (punto − posición del cuerpo)
	public Vector3 Arm;         // punto en ejes del cuerpo
	public Vector3 Normal;
	public float Penetration;   // normal.w
	public string Surface = "asphalt";
}

/// <summary>
/// Detección y respuesta de choques con el mundo estático (tarea 14), port de RigidBody::OnEndFrame → DoWorldCollisions
/// (PC @ 006bb4d0): primero las paredes (DoBarrierCollision → WCollisionMgr::Collide → OnWCollide → ResolveWorldCollision)
/// y después el suelo (DoInstanceCollision2d @ 006ba510 → ResolveGroundCollision). Corre dentro de cada paso de 1/60 s de
/// la simulación de MW, después de los behaviors y antes de la integración, como el juego.
///
/// El mundo de MW (barreras, caras de la ruta, WCollider/WWorldPos) no existe en s&amp;box: se consulta con trazas contra los
/// colisionadores **estáticos** de la escena (los dinámicos y los cinemáticos, como props y otros autos, los resuelve
/// s&amp;box con los colisionadores del auto). APROXIMACIONES:
/// - Paredes: cada primitiva VsWorld se barre (caja girada o esfera, levantada sobre el suelo: PrepareSweepShapes) desde
///   su posición del paso anterior hasta la actual; el primer obstáculo con normal de pared (arriba &lt;
///   <see cref="MWVehicle.GroundNormalMinUp"/>) da la normal y la penetración (lo que le falta recorrer, sobre la normal);
///   el punto es el centro del parche que toca (ContactPoint). El juego intersecta la primitiva con cada barrera
///   (Geometry::FindIntersection) y resuelve todas; aquí una por primitiva y paso. Si el barrido empieza dentro (giró
///   contra la pared), se barre desde afuera según la última normal que tocó.
/// - Suelo: WWorldPos::Update de cada punto = rayo vertical desde "tolerancia" arriba del punto; penetración = distancia
///   del punto al plano de la cara (como MWVehicle.Probe). Superficie fija (asfalto, fricción 1).
/// </summary>
public sealed class MWWorldCollider
{
	MWVehicle _veh;
	public MWCollisionGeom Geom;
	MWBasis _from;          // pose después de los choques del paso anterior (desde dónde barrer)
	bool _hasFrom;
	List<MWGroundPacket> _packets = new List<MWGroundPacket>();

	/// <summary>Tope de resultados de suelo (Tweak_MaxGroundCollisionResults).</summary>
	public const int MaxGroundResults = 16;
	/// <summary>Retroceso del inicio del barrido para no empezar tocando (metros).</summary>
	public float Skin { get; set; } = 0.01f;
	/// <summary>Separación extra al sacar la primitiva de la pared (metros). APROXIMACIÓN: el juego la deja justo tocando.</summary>
	public float Separation { get; set; } = 0.001f;
	/// <summary>Distancia del barrido de salida cuando el barrido normal empieza dentro (metros).</summary>
	public float Backoff { get; set; } = 0.25f;
	/// <summary>Pasos durante los que vale la última normal para el barrido de salida.</summary>
	public int RecentSteps { get; set; } = 30;

	public int WallContacts { get; private set; }
	public int GroundContacts { get; private set; }
	/// <summary>Barridos que empezaron dentro y no pudieron resolverse (los toma la red de seguridad de s&amp;box).</summary>
	public int StuckSweeps { get; private set; }
	/// <summary>Puntos de suelo tocando en el último paso (Volatile::leversInContact).</summary>
	public int LeversInContact { get; private set; }

	/// <summary>
	/// Cuánto (metros) por encima de <see cref="MWCollisionGeom.BodyFloorY"/> empiezan las formas de barrido de paredes.
	/// </summary>
	public float WallSweepLift { get; set; } = 0.05f;

	public MWWorldCollider( MWVehicle vehicle, MWCollisionGeom geom )
	{
		_veh = vehicle;
		Geom = geom;
		PrepareSweepShapes();
	}

	/// <summary>
	/// APROXIMACIÓN: en el juego las primitivas VsWorld solo chocan con barreras (paredes), nunca con la ruta, y pueden
	/// quedar metidas en ella (las esferas bajas del frente del BMW llegan unos 5 cm bajo el piso). En s&amp;box el suelo y las
	/// paredes son el mismo tipo de colisionador y un barrido que empieza dentro del suelo no ve la pared: para el barrido,
	/// cada primitiva sin giro se levanta hasta <see cref="WallSweepLift"/> sobre los puntos de suelo (la caja se recorta
	/// por abajo; la esfera sube su centro). Las paredes más bajas que eso (cordones) quedan para la suspensión y el suelo.
	/// </summary>
	public void PrepareSweepShapes()
	{
		float floor = Geom.BodyFloorY() + WallSweepLift;
		foreach ( var p in Geom.Prims )
		{
			p.SweepOffset = p.Offset;
			p.SweepHalf = p.Half;
			p.SweepRadius = p.Radius;
			bool aligned = Rotation.Difference( p.LocalRot, Rotation.Identity ).Angle() < 1f;
			if ( !aligned ) continue;
			if ( p.IsBox )
			{
				float top = p.Offset.y + p.Half.y;
				float bottom = p.Offset.y - p.Half.y;
				if ( bottom < floor && top > floor + 0.05f )
				{
					p.SweepOffset = new Vector3( p.Offset.x, (top + floor) * 0.5f, p.Offset.z );
					p.SweepHalf = new Vector3( p.Half.x, (top - floor) * 0.5f, p.Half.z );
				}
			}
			else if ( p.Offset.y - p.Radius < floor )
				p.SweepOffset = new Vector3( p.Offset.x, floor + p.Radius, p.Offset.z );
		}
	}

	/// <summary>La pose actual pasa a ser el origen de los barridos (al aparecer, reiniciar, teletransportar o tras s&amp;box).</summary>
	public void ResetFrom( MWBasis m )
	{
		_from = m.Copy();
		_hasFrom = true;
	}

	/// <summary>RigidBody::DoWorldCollisions: paredes y después suelo. Devuelve si hubo algún choque.</summary>
	public bool DoWorldCollisions( float dT )
	{
		var body = _veh.Body;
		if ( !_hasFrom ) ResetFrom( body.Matrix );
		bool hit = DoBarrierCollision();
		if ( DoInstanceCollision2d( dT ) ) hit = true;
		_from = body.Matrix.Copy();
		return hit;
	}

	// ------------------------------------------------------------------ paredes
	bool DoBarrierCollision()
	{
		bool hit = false;
		foreach ( var p in Geom.Prims )
		{
			if ( !p.World || p.Disabled ) continue;
			if ( p.StepsSinceContact < 100000 ) p.StepsSinceContact++;
			if ( SweepPrimitive( p ) ) hit = true;
		}
		return hit;
	}

	SceneTraceResult Trace( MWCollisionPrim p, Vector3 from, Vector3 to, Rotation rot )
	{
		float m2i = MWSpace.MetersToInches;
		if ( p.IsBox )
		{
			var h = new Vector3( p.SweepHalf.z, p.SweepHalf.x, p.SweepHalf.y ) * m2i;
			return _veh.Scene.Trace.Box( new BBox( -h, h ), from, to ).Rotated( rot )
				.IgnoreGameObjectHierarchy( _veh.GameObject ).IgnoreDynamic().IgnoreKeyframed().Run();
		}
		return _veh.Scene.Trace.Sphere( p.SweepRadius * m2i, from, to )
			.IgnoreGameObjectHierarchy( _veh.GameObject ).IgnoreDynamic().IgnoreKeyframed().Run();
	}

	bool SweepPrimitive( MWCollisionPrim p )
	{
		var body = _veh.Body;
		var m = body.Matrix;
		float m2i = MWSpace.MetersToInches;
		var c1 = MWSpace.ToSbox( m.RotateTranslate( p.SweepOffset ) );
		var c0 = MWSpace.ToSbox( _from.RotateTranslate( p.SweepOffset ) );
		var rot = MWSpace.ToRotation( m ) * p.LocalRot;
		var delta = c1 - c0;
		float len = delta.Length;

		var start = c0;
		var tr = new SceneTraceResult();
		bool ok = false;
		bool solid = false;
		if ( len > 0.01f )
		{
			var dir = delta / len;
			start = c0 - dir * (Skin * m2i);
			tr = Trace( p, start, c1, rot );
			if ( tr.StartedSolid ) solid = true;
			else if ( tr.Hit ) ok = true;
			else return false;
		}
		if ( !ok )
		{
			// empezó dentro (giró contra la pared) o casi no se movió: barrido corto desde afuera según la última normal
			if ( p.StepsSinceContact > RecentSteps ) { if ( solid ) StuckSweeps++; return false; }
			var n0 = MWSpace.DirToSbox( p.LastNormal );
			start = c1 + n0 * ((Skin + Backoff) * m2i);
			tr = Trace( p, start, c1, rot );
			if ( !tr.Hit || tr.StartedSolid ) { if ( solid ) StuckSweeps++; return false; }
		}

		var n = tr.Normal;
		if ( n.z >= _veh.GroundNormalMinUp ) return false; // cara de suelo: la resuelve DoInstanceCollision2d
		var path = c1 - start;
		var after = path * (1f - tr.Fraction);
		float depth = -Vector3.Dot( after, n ) * MWSpace.InchesToMeters;
		if ( depth <= 0f ) return false;

		var nMW = MWV3.Normalize( MWSpace.DirToMW( n ) );
		// punto donde tocó, llevado con la primitiva hasta su posición actual (metida en la pared)
		var pointMW = ContactPoint( p, nMW, MWSpace.ToMW( tr.HitPosition + after ) );
		p.LastNormal = nMW;
		p.StepsSinceContact = 0;
		if ( _veh.RecordContacts )
		{
			var lp = body.Matrix.InvRotate( pointMW - body.Matrix.Position );
			_veh.LogNote( $"prim{Geom.Prims.IndexOf( p )} {(p.IsBox ? "caja" : "esfera")} prof={depth:0.000} punto=({lp.x:0.00},{lp.y:0.00},{lp.z:0.00}) frac={tr.Fraction:0.00} salida={!ok}" );
		}
		OnWCollide( nMW, depth, pointMW, tr.GameObject );
		return true;
	}

	/// <summary>
	/// Punto de contacto de la primitiva (pose actual, metida en la pared) contra un plano de normal n (MW). Esfera: el
	/// punto más metido (centro − n·radio). Caja: APROXIMACIÓN: el juego lo saca de Geometry::FindIntersection (rutina
	/// de PC sin nombre, no portada); aquí el centro del parche que toca: en los ejes que apuntan a la pared, la cara
	/// (±media caja); en los paralelos a ella, lo que dio el barrido si cae dentro de la cara, y si dio un borde (con cara
	/// contra cara s&amp;box devuelve una esquina cualquiera del parche) el centro. Como MWVehicle.ContactPoint (tarea 05).
	/// </summary>
	Vector3 ContactPoint( MWCollisionPrim p, Vector3 n, Vector3 hitMW )
	{
		var m = _veh.Body.Matrix;
		var center = m.RotateTranslate( p.SweepOffset );
		if ( !p.IsBox ) return center - n * p.SweepRadius;
		var rot = MWSpace.ToRotation( m ) * p.LocalRot;
		var ax = MWSpace.DirToMW( rot * MWSpace.DirToSbox( new Vector3( 1f, 0f, 0f ) ) );
		var ay = MWSpace.DirToMW( rot * MWSpace.DirToSbox( new Vector3( 0f, 1f, 0f ) ) );
		var az = MWSpace.DirToMW( rot * MWSpace.DirToSbox( new Vector3( 0f, 0f, 1f ) ) );
		var d = -n;
		var rel = hitMW - center;
		float ox = PatchAxis( MWV3.Dot( ax, d ), p.SweepHalf.x, MWV3.Dot( rel, ax ) );
		float oy = PatchAxis( MWV3.Dot( ay, d ), p.SweepHalf.y, MWV3.Dot( rel, ay ) );
		float oz = PatchAxis( MWV3.Dot( az, d ), p.SweepHalf.z, MWV3.Dot( rel, az ) );
		return center + ax * ox + ay * oy + az * oz;
	}

	static float PatchAxis( float s, float half, float hit )
	{
		if ( MathF.Abs( s ) > 0.1f ) return MathF.Sign( s ) * half;
		return MathF.Abs( hit ) < 0.9f * half ? hit : 0f;
	}

	/// <summary>
	/// RigidBody::OnWCollide (decomp): marca el choque con el mundo, saca el cuerpo por la penetración y resuelve con
	/// ResolveWorldCollision; si hubo reacción, ECollision a los oyentes.
	/// </summary>
	void OnWCollide( Vector3 normal, float penetration, Vector3 point, GameObject other )
	{
		var body = _veh.Body;
		_veh.MarkCollision();
		body.Matrix.Position = body.Matrix.Position + normal * (penetration + Separation);
		point = point + normal * (penetration + Separation);
		var info = new MWCollisionInfo();
		float force = MWCollision.ResolveWorldCollision( body, _veh.Spec.RigidBody, _veh.IsPlayer, normal, point, 1f, info );
		WallContacts++;
		if ( force > 0f )
		{
			info.OtherSurface = "concrete";
			_veh.RaiseCollision( info );
		}
	}

	// ------------------------------------------------------------------ suelo
	/// <summary>
	/// RigidBody::DoInstanceCollision2d (decomp + PC @ 006ba510): cada punto de suelo busca la cara del mundo con una
	/// tolerancia que depende de la velocidad; los que penetran se ordenan de más a menos profundo (std::sort por
	/// CollisionPacket+0x1c) y ResolveGroundCollision reacciona con el primero que se acerca; después el cuerpo sube por
	/// la normal la penetración más profunda.
	/// </summary>
	bool DoInstanceCollision2d( float dT )
	{
		var body = _veh.Body;
		var m = body.Matrix;
		LeversInContact = 0;
		_packets.Clear();

		var v = body.LinearVel;
		var w = body.AngularVel;
		float speedXZ = MWV3.LengthXZ( v );
		var cog = m.Rotate( body.COG );
		var dim = body.Dimension;
		var yExtent = new Vector3( m.Right.y * dim.x, m.Up.y * dim.y, m.Forward.y * dim.z );
		float depth = yExtent.Length;
		float ceiling = depth + m.Position.y;

		MWGroundPacket deepest = null;
		int counter = 0;
		foreach ( var local in Geom.GroundPoints )
		{
			if ( counter >= MaxGroundResults ) break;
			var arm = m.Rotate( local );
			var wp = arm + m.Position;
			float tol = speedXZ * dT + MathF.Max( (w.x * (arm.z - cog.z) - (w.z * (arm.x - cog.x) + v.y)) * dT, 0f ) + depth;
			if ( ceiling - wp.y <= tol ) tol = ceiling - wp.y;
			if ( tol < 0.25f ) tol = 0.25f;

			// WWorldPos::Update: cara del mundo en el punto (APROXIMACIÓN: rayo vertical contra lo estático de s&box)
			var ps = MWSpace.ToSbox( wp );
			var tr = _veh.Scene.Trace.Ray( ps + Vector3.Up * (tol * MWSpace.MetersToInches), ps - Vector3.Up * 0.5f )
				.IgnoreGameObjectHierarchy( _veh.GameObject ).IgnoreDynamic().IgnoreKeyframed().Run();
			if ( !tr.Hit || tr.StartedSolid ) continue;
			float pen = (tr.HitPosition.z - ps.z) * tr.Normal.z * MWSpace.InchesToMeters;
			if ( pen <= MWU.Epsilon ) continue;

			var pk = new MWGroundPacket { Lever = arm, Arm = local, Normal = MWV3.Normalize( MWSpace.DirToMW( tr.Normal ) ), Penetration = pen };
			if ( deepest == null || pen > deepest.Penetration ) deepest = pk;
			_packets.Add( pk );
			counter++;
		}
		if ( counter == 0 ) return false;

		LeversInContact = counter;
		_packets.Sort( ( a, b ) => b.Penetration.CompareTo( a.Penetration ) );
		bool reacted = ResolveGroundCollision();
		if ( deepest != null && deepest.Penetration > 0f )
			body.Matrix.Position = body.Matrix.Position + deepest.Normal * deepest.Penetration;
		return reacted;
	}

	/// <summary>RigidBody::ResolveGroundCollision(packets): el primero que reacciona manda el COLLISION_INFO y corta.</summary>
	bool ResolveGroundCollision()
	{
		var body = _veh.Body;
		foreach ( var pk in _packets )
		{
			var info = new MWCollisionInfo();
			var point = pk.Lever + body.Matrix.Position;
			if ( MWCollision.ResolveGroundCollision( body, _veh.Spec.RigidBody, pk.Normal, point, 1f, info ) )
			{
				info.ArmA = pk.Arm;
				info.OtherSurface = pk.Surface;
				GroundContacts++;
				_veh.RaiseCollision( info );
				return true;
			}
		}
		return false;
	}
}
