using System;

/// <summary>
/// Sim::Collision::Info (COLLISION_INFO): lo que el juego manda a los "listeners" de choques (ECollision →
/// MWSuspensionRacer::OnCollision, Effects::OnCollision, la cámara, el sonido). Ejes y unidades MW.
/// </summary>
public sealed class MWCollisionInfo
{
	public const int OBJECT = 1;
	public const int WORLD = 2;
	public const int GROUND = 3;

	public int Type;
	public Vector3 Position;      // punto de contacto, mundo
	public Vector3 Normal;        // normal del plano (sale del otro hacia el auto)
	public Vector3 ObjAVel;       // velocidad del auto antes de la respuesta
	public Vector3 ClosingVel;    // Moment::GetClosingVelocity (componente normal de la velocidad del punto)
	public Vector3 SlidingVel;    // Moment::GetSlidingVelocity (componente tangencial)
	public Vector3 ArmA;          // punto de contacto en ejes locales del auto, desde su origen
	public float Force;           // |Moment::GetForce()| (impulso acumulado, kg·m/s)
	public float ImpulseA;        // Force / masa (m/s)
	public bool Sliding;          // fricción dinámica
	public bool ObjAImmobile;
	public string OtherSurface = "default"; // colección simsurface del otro (APROXIMACIÓN: ver MWVehicle.DetectCollision)
	public bool OtherIsCar;       // el otro objeto es un auto (superficie carbody)
}

/// <summary>Dynamics::Collision::Plane: punto, normal y fricción (mUk, mUs).</summary>
public sealed class MWCollisionPlane
{
	public Vector3 Point;
	public Vector3 Normal;
	public float Uk;
	public float Us;
}

/// <summary>
/// Dynamics::Collision::Moment. No está en el decomp (Collision.cpp vacío): portado del código de PC.
/// - Moment(const IEntity*) = FUN_00487160: inercia, CG, velocidades, posición y masa del cuerpo, escala de inercia 1.
/// - React(const Plane&, int nSteps) = FUN_00488830 (con FUN_00486e30 = brazo desde el CG del mundo, FUN_004886f0 =
///   impulso de fricción, FUN_00486da0 = Δv/Δω de un impulso, Tensor::GetInverseWorldTensor @ 00486bd0).
/// Solo la reacción contra un plano inmóvil (paredes y suelo). La de dos cuerpos (React(Moment&, ...)) no se porta:
/// los choques con otros objetos los resuelve s&box.
/// </summary>
public sealed class MWCollisionMoment
{
	public MWBasis Orientation;
	public Vector3 Inertia;          // mInertiaP (diagonal, local)
	public Vector3 CG;               // mCG (local, desde el origen del cuerpo)
	public Vector3 LinearVelocity;
	public Vector3 AngularVelocity;
	public Vector3 Position;         // origen del cuerpo
	public Vector3 InertialScale = new Vector3( 1f, 1f, 1f );
	public bool Immobile;
	public float BrakingForce;
	public float Mass;
	public float MassInv;
	public Vector3 ClosingVelocity;
	public Vector3 SlidingVelocity;
	public Vector3 Force;
	public Vector3 Friction;
	public int FrictionState;        // Friction::State: 0 None, 1 Static, 2 Dynamic
	public float Elasticity;

	public float OOMass => Mass > 0f ? 1f / Mass : 0f;

	/// <summary>Moment(const IEntity *rb) (FUN_00487160).</summary>
	public static MWCollisionMoment FromBody( MWBody b )
	{
		var m = new MWCollisionMoment();
		m.Inertia = b.InertiaTensor;
		m.CG = b.COG;
		m.LinearVelocity = b.LinearVel;
		m.AngularVelocity = b.AngularVel;
		m.Position = b.Matrix.Position;
		m.Orientation = b.Matrix.Copy();
		m.Mass = b.Mass;
		m.MassInv = 1f / b.Mass;
		return m;
	}

	public void SetInertia( Vector3 i ) => Inertia = i;
	public void SetMass( float mass ) { Mass = mass; MassInv = 1f / mass; }
	public void SetCG( Vector3 cg ) => CG = cg;

	/// <summary>Tensor::GetInverseWorldTensor (@ 00486bd0) aplicado a un vector: los valores ≤ 1e-6 no se invierten.</summary>
	Vector3 InvWorldTensor( Vector3 tensor, Vector3 v )
	{
		var l = Orientation.InvRotate( v );
		float ix = tensor.x > 1e-6f ? 1f / tensor.x : tensor.x;
		float iy = tensor.y > 1e-6f ? 1f / tensor.y : tensor.y;
		float iz = tensor.z > 1e-6f ? 1f / tensor.z : tensor.z;
		return Orientation.Rotate( new Vector3( l.x * ix, l.y * iy, l.z * iz ) );
	}

	/// <summary>
	/// FUN_004886f0: impulso de fricción. pn = momento normal (&lt; 0 si se acerca). Devuelve el estado (0 nada, 1 estática,
	/// 2 dinámica) y deja el impulso en <see cref="_frictionOut"/>.
	/// </summary>
	Vector3 _frictionOut;
	int FrictionImpulse( float uk, float us, Vector3 p, float pn, Vector3 n )
	{
		float p3 = -pn;
		_frictionOut = MWV3.Zero;
		if ( p3 <= 0f ) return 0;
		var f = p + n * p3; // componente tangencial del momento
		float len = f.Length;
		if ( len > 0f )
		{
			if ( p3 * us < len )
			{
				_frictionOut = f * (-(p3 * uk) / len);
				return 2;
			}
			f = -f;
		}
		_frictionOut = f;
		return 1;
	}

	/// <summary>
	/// Moment::React(const Plane&amp;, int nSteps) (FUN_00488830). En el paso 0 solo mide (velocidad de cierre, de
	/// deslizamiento y fricción); en cada paso i ≥ 1 aplica la fracción i/n del impulso que frena el punto de contacto
	/// (impulso = −masa·v_n, sin masa efectiva de rotación) más la fricción, y lo repite hasta que el punto deja de
	/// acercarse. Al final suma a las velocidades originales lo acumulado, con la parte normal × (1 + elasticidad).
	/// </summary>
	public bool React( MWCollisionPlane plane, int nSteps )
	{
		var n = plane.Normal;
		float nl = n.Length;
		if ( nl != 0f ) n = n * (1f / nl);

		var r = plane.Point - (Orientation.Rotate( CG ) + Position);
		var tensor = MWV3.Scale( Inertia, InertialScale );
		float mass = Mass;

		var w = AngularVelocity;
		var v = LinearVelocity;
		var accV = MWV3.Zero;
		var accW = MWV3.Zero;
		float accN = 0f;
		float e = Elasticity;

		int i = 0;
		for ( ; i < nSteps; i++ )
		{
			var vp = v + MWV3.Cross( w, r );
			var p = vp * mass;
			float pn = MWV3.Dot( p, n );
			if ( pn >= 0f ) break;

			var j = n * (-pn);
			int state = FrictionImpulse( plane.Uk, plane.Us, p, pn, n );
			var f = _frictionOut;

			if ( i == 0 )
			{
				ClosingVelocity = n * MWV3.Dot( n, vp );
				SlidingVelocity = vp - ClosingVelocity;
				Friction = f;
				FrictionState = state;
			}
			else
			{
				float frac = (float)i / nSteps;
				j *= frac;
				f *= frac;
				accN -= frac * pn;

				var dvN = j * MassInv;
				var dwN = InvWorldTensor( tensor, MWV3.Cross( r, j ) );
				var dvF = f * MassInv;
				var dwF = InvWorldTensor( tensor, MWV3.Cross( r, f ) );

				v += dvN + dvF;
				w += dwN + dwF;
				accV += dvN * e + dvF + dvN;
				accW += dwN * e + dwF + dwN;
			}
		}

		if ( i == 0 ) return false;
		Force = n * accN;
		LinearVelocity += accV;
		AngularVelocity += accW;
		return true;
	}
}

/// <summary>
/// Respuesta del auto a los choques con el mundo, portada de RigidBody/RBVehicle (verificada contra PC):
/// RigidBody::ResolveWorldCollision (@ 00699410), RigidBody::ResolveGroundCollision (decomp; en PC está dentro de
/// DoInstanceCollision2d) y RBVehicle::ModifyCollision(const MWSimSurface&amp;, ...) (@ 0068bd60).
/// </summary>
public static class MWCollision
{
	/// <summary>
	/// RBVehicle::ModifyCollision(MWSimSurface) (@ 0068bd60): escala de inercia WORLD_MOMENT_SCALE; si es el jugador,
	/// contra paredes de frente se multiplica la inercia de guiñada por (rampa(nariz, −1, 1)·rampa(cierre, 0, 5)·8 + 1)
	/// y la elasticidad pasa a 0 (Tweak_HeadOnDot = −1: vale siempre); el CG sube/baja a la altura del origen (y = 0).
	/// </summary>
	public static void ModifyCollisionSurface( MWBody body, MWRigidBodySpec specs, bool isPlayer, MWCollisionPlane plane, MWCollisionMoment mo )
	{
		mo.InertialScale = Vec( specs.WorldMomentScale );
		if ( isPlayer )
		{
			float noseDot = -MWV3.Dot( plane.Normal, body.Matrix.Forward );
			if ( noseDot >= -1f )
			{
				float closing = MWU.Ramp( -MWV3.Dot( plane.Normal, body.LinearVel ), 0f, 5f );
				float damp = MWU.Ramp( noseDot, -1f, 1f );
				var inertia = mo.Inertia;
				mo.Elasticity = damp * closing * 0f;
				inertia = new Vector3( inertia.x, inertia.y * (closing * damp * 8f + 1f), inertia.z ); // Breen 1.0.12: sin mutar un campo de Vector3
				mo.SetInertia( inertia );
			}
		}
		var cog = mo.CG;
		cog = new Vector3( cog.x, 0f, cog.z ); // Breen 1.0.12: sin mutar un campo de Vector3
		mo.SetCG( cog );
	}

	/// <summary>
	/// RigidBody::ResolveWorldCollision (@ 00699410): pared estática (worldVel = 0). Fricción WALL_FRICTION × WORLD_FRICTION
	/// de la superficie, elasticidad |normal local × WALL_ELASTICITY|, React con 16 pasos. Devuelve la fuerza (0 si no
	/// hubo reacción) y deja las velocidades nuevas en el cuerpo.
	/// </summary>
	public static float ResolveWorldCollision( MWBody body, MWRigidBodySpec specs, bool isPlayer, Vector3 cn, Vector3 cp, float surfaceWorldFriction, MWCollisionInfo info )
	{
		var mo = MWCollisionMoment.FromBody( body );
		var plane = new MWCollisionPlane();
		plane.Uk = MathF.Min( specs.WallFriction[1], specs.WallFriction[0] ) * surfaceWorldFriction;
		plane.Us = specs.WallFriction[0] * surfaceWorldFriction;
		plane.Normal = cn;
		plane.Point = cp;

		var e = MWV3.Scale( body.Matrix.InvRotate( cn ), Vec( specs.WallElasticity ) );
		mo.Elasticity = e.Length;
		ModifyCollisionSurface( body, specs, isPlayer, plane, mo );

		if ( !mo.React( plane, 16 ) ) return 0f;
		float force = mo.Force.Length;
		if ( info != null )
		{
			info.Type = MWCollisionInfo.WORLD;
			info.Normal = cn;
			info.Position = cp;
			info.ObjAVel = body.LinearVel;
			info.Sliding = mo.FrictionState == 2;
			info.SlidingVel = mo.SlidingVelocity;
			info.ClosingVel = mo.ClosingVelocity;
			info.Force = force;
			info.ImpulseA = force * mo.OOMass;
			info.ArmA = body.Matrix.InvRotate( cp - body.Matrix.Position );
		}
		body.AngularVel = mo.AngularVelocity;
		body.LinearVel = mo.LinearVelocity;
		return force;
	}

	/// <summary>
	/// RigidBody::ResolveGroundCollision (un contacto): fricción GROUND_FRICTION × GROUND_FRICTION de la superficie,
	/// elasticidad |normal local × GROUND_ELASTICITY|, escala de inercia GROUND_MOMENT_SCALE (sin ModifyCollision),
	/// React con 16 pasos.
	/// </summary>
	public static bool ResolveGroundCollision( MWBody body, MWRigidBodySpec specs, Vector3 normal, Vector3 point, float surfaceGroundFriction, MWCollisionInfo info )
	{
		var mo = MWCollisionMoment.FromBody( body );
		var plane = new MWCollisionPlane();
		plane.Us = specs.GroundFriction[0] * surfaceGroundFriction;
		plane.Uk = MathF.Min( specs.GroundFriction[1], specs.GroundFriction[0] ) * surfaceGroundFriction;
		plane.Point = point;
		plane.Normal = normal;

		var e = MWV3.Scale( body.Matrix.InvRotate( normal ), Vec( specs.GroundElasticity ) );
		mo.Elasticity = e.Length;
		mo.InertialScale = Vec( specs.GroundMomentScale );
		if ( !mo.React( plane, 16 ) ) return false;

		float force = mo.Force.Length;
		if ( info != null )
		{
			info.Type = MWCollisionInfo.GROUND;
			info.Normal = normal;
			info.Position = point;
			info.ObjAVel = body.LinearVel;
			info.Sliding = mo.FrictionState == 2;
			info.SlidingVel = mo.SlidingVelocity;
			info.ClosingVel = mo.ClosingVelocity;
			info.Force = force;
			info.ImpulseA = force * mo.OOMass;
			info.ArmA = body.Matrix.InvRotate( point - body.Matrix.Position );
		}
		body.AngularVel = mo.AngularVelocity;
		body.LinearVel = mo.LinearVelocity;
		return true;
	}

	static Vector3 Vec( float[] a ) => new Vector3( a[0], a[1], a[2] );
}
