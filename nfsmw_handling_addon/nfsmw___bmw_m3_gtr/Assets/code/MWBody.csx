
/// <summary>
/// Estado del cuerpo rígido en espacio MW. Equivale a la parte de RigidBody/RBVehicle que usa la
/// física del auto (IRigidBody + ICollisionBody): acumula fuerzas/torques y los integra como
/// RigidBody::DoIntegration (Euler semi-implícito, sin término giroscópico).
///
/// Se integra entero aquí a 1/60 s (el paso del juego); s&box solo sigue esta pose y resuelve los choques.
/// Ver <see cref="MWVehicle"/>.
/// </summary>
public sealed class MWBody
{
	/// <summary>Orientación + posición del origen del cuerpo (state.matrix).</summary>
	public MWBasis Matrix;

	/// <summary>Velocidad lineal del centro de gravedad, mundo.</summary>
	public Vector3 LinearVel;

	/// <summary>Velocidad angular, mundo.</summary>
	public Vector3 AngularVel;

	public Vector3 Force;
	public Vector3 Torque;

	public float Mass;
	public float OneOverMass => 1f / Mass;

	/// <summary>Medias dimensiones de la caja del auto (RigidBody::mDimension).</summary>
	public Vector3 Dimension;

	/// <summary>Tensor de inercia diagonal, local (Dynamics::Inertia::Box * TENSOR_SCALE).</summary>
	public Vector3 InertiaTensor;

	/// <summary>Centro de gravedad local respecto al origen del cuerpo (mCOG).</summary>
	public Vector3 COG;

	public float Gravity;

	/// <summary>Se activa cuando s&box reporta un choque en este paso (RigidBody::HasHadCollision).</summary>
	public bool HasHadCollision;

	/// <summary>Hay contacto de la carrocería con el suelo (IsInGroundContact).</summary>
	public bool InGroundContact;

	/// <summary>Normal del suelo bajo el cuerpo; W = -altitud (RigidBody::GetGroundNormal).</summary>
	public Vector3 GroundNormal = new Vector3( 0f, 1f, 0f );
	public float GroundNormalW;

	/// <summary>Desplazamiento vertical pedido por la suspensión al tocar fondo (ModifyYPos).</summary>
	public float PendingYOffset;

	public float Speed => LinearVel.Length;

	public Vector3 Position => Matrix.Position;

	public void SetCenterOfGravity( Vector3 cog ) => COG = cog;

	/// <summary>Util_GenerateCarTensor: caja sólida de 2*dim escalada por TENSOR_SCALE.</summary>
	public void SetupInertia( float mass, Vector3 dimension, Vector3 tensorScale )
	{
		Mass = mass;
		Dimension = dimension;
		float w = 2f * dimension.x, h = 2f * dimension.y, l = 2f * dimension.z;
		float x2 = w * w, y2 = h * h, z2 = l * l;
		var t = new Vector3( (y2 + z2) / 12f, (x2 + z2) / 12f, (x2 + y2) / 12f ) * mass;
		InertiaTensor = MWV3.Scale( t, tensorScale );
	}

	public Vector3 ConvertWorldToLocal( Vector3 v ) => Matrix.InvRotate( v );
	public Vector3 ConvertLocalToWorld( Vector3 v ) => Matrix.Rotate( v );

	/// <summary>Centro de gravedad en mundo.</summary>
	public Vector3 WorldCOG => Matrix.Rotate( COG ) + Matrix.Position;

	public void Resolve( Vector3 force, Vector3 torque )
	{
		Force += force;
		Torque += torque;
	}

	public void ResolveForce( Vector3 force ) => Force += force;

	public void ResolveTorque( Vector3 torque ) => Torque += torque;

	/// <summary>RigidBody::ResolveForce(force, p): fuerza aplicada en un punto del mundo.</summary>
	public void ResolveForce( Vector3 force, Vector3 p )
	{
		var r = p - WorldCOG;
		Torque += MWV3.Cross( r, force );
		Force += force;
	}

	public void Damp( float amount )
	{
		float scale = 1f - amount;
		LinearVel *= scale;
		AngularVel *= scale;
		Force *= scale;
		Torque *= scale;
	}

	public void ModifyYPos( float delta ) => PendingYOffset += delta;

	/// <summary>RigidBody::OnBeginFrame: limpia acumuladores y aplica gravedad.</summary>
	public void BeginFrame()
	{
		Force = MWV3.Zero;
		Torque = MWV3.Zero;
		Force = new Vector3( Force.x, Force.y + (Gravity * Mass), Force.z ); // Breen 1.0.12: sin mutar un campo de Vector3
		PendingYOffset = 0f;
	}

	/// <summary>
	/// Parte de velocidades de RigidBody::DoIntegration (después va <see cref="IntegratePose"/>).
	/// </summary>
	public void IntegrateVelocities( float dT )
	{
		LinearVel += Force * (dT * OneOverMass);

		// torque al espacio local, dividir por el tensor diagonal y volver a mundo (GetInverseWorldTensor)
		var tl = Matrix.InvRotate( Torque * dT );
		var dw = new Vector3(
			InertiaTensor.x > MWU.Epsilon ? tl.x / InertiaTensor.x : tl.x * InertiaTensor.x,
			InertiaTensor.y > MWU.Epsilon ? tl.y / InertiaTensor.y : tl.y * InertiaTensor.y,
			InertiaTensor.z > MWU.Epsilon ? tl.z / InertiaTensor.z : tl.z * InertiaTensor.z );
		AngularVel += Matrix.Rotate( dw );

		LinearVel = new Vector3( MWU.Bound( LinearVel.x, 300f ), MWU.Bound( LinearVel.y, 300f ), MWU.Bound( LinearVel.z, 300f ) );
		AngularVel = new Vector3( MWU.Bound( AngularVel.x, 30f ), MWU.Bound( AngularVel.y, 30f ), MWU.Bound( AngularVel.z, 30f ) );
	}

	/// <summary>
	/// Parte de posición de RigidBody::DoIntegration (PC @ 006978f0), con las velocidades ya integradas:
	/// position += linearVel·dT; orientation += ½·(angularVel·dT, 0)·orientation y se normaliza; el cuerpo gira
	/// alrededor del COG (position += R0·COG − R1·COG). Más el ModifyYPos pendiente (tope de suspensión).
	/// El cuaternión se integra en ejes de s&box (la velocidad angular se convierte con AngularToSbox: misma
	/// rotación física, mismo resultado que hacerlo en ejes MW).
	/// </summary>
	public void IntegratePose( float dT )
	{
		var cg0 = Matrix.Rotate( COG );
		var pos = Matrix.Position + LinearVel * dT;
		pos = new Vector3( pos.x, pos.y + (PendingYOffset), pos.z ); // Breen 1.0.12: sin mutar un campo de Vector3
		PendingYOffset = 0f;

		if ( AngularVel.LengthSquared != 0f )
		{
			var q = MWSpace.ToRotation( Matrix );
			var a = MWSpace.AngularToSbox( AngularVel ) * dT;
			// (a, 0) ⊗ q
			float tw = -(a.x * q.x + a.y * q.y + a.z * q.z);
			float tx = q.w * a.x + (a.y * q.z - a.z * q.y);
			float ty = q.w * a.y + (a.z * q.x - a.x * q.z);
			float tz = q.w * a.z + (a.x * q.y - a.y * q.x);
			float nx = q.x + 0.5f * tx, ny = q.y + 0.5f * ty, nz = q.z + 0.5f * tz, nw = q.w + 0.5f * tw;
			float rlen = 1f / System.MathF.Sqrt( nx * nx + ny * ny + nz * nz + nw * nw );
			var nq = new Rotation( nx * rlen, ny * rlen, nz * rlen, nw * rlen );
			Matrix = MWSpace.ToBasis( nq, Vector3.Zero );
		}
		var cg1 = Matrix.Rotate( COG );
		Matrix.Position = pos + (cg0 - cg1);
	}
}

/// <summary>
/// Resultado de la consulta de suelo (MWVehicle.Probe, sustituye a WWorldPos / WCollider del juego).
/// En .csx no hay interfaces ni out: en Code/MW era IGroundProbe.Probe(point, tol, out normal, out w, out surface).
/// W = altura del suelo - altura del punto (positivo si el punto está bajo el suelo).
/// </summary>
public sealed class MWGroundHit
{
	public bool Hit;
	public Vector3 Normal;
	public float W;
	public MWSimSurface Surface;
}

/// <summary>Propiedades de superficie (clase simsurface). El asfalto del juego tiene todo en 1.0.</summary>
public sealed class MWSimSurface
{
	public float LateralGrip;
	public float DriveGrip;
	public float RollingResistance;

	public static readonly MWSimSurface Asphalt = new MWSimSurface { LateralGrip = 1f, DriveGrip = 1f, RollingResistance = 1f };
}

