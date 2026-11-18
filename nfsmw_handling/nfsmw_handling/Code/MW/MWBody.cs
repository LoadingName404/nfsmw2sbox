namespace MWHandling;

/// <summary>
/// Estado del cuerpo rígido en espacio MW. Equivale a la parte de RigidBody/RBVehicle que usa la
/// física del auto (IRigidBody + ICollisionBody): acumula fuerzas/torques y los integra como
/// RigidBody::DoIntegration (Euler semi-implícito, sin término giroscópico).
///
/// La posición y la rotación las integra s&box (para tener colisiones); aquí solo se integran
/// velocidades. Ver <see cref="MWVehicle"/>.
/// </summary>
public sealed class MWBody
{
	/// <summary>Orientación + posición del origen del cuerpo (state.matrix).</summary>
	public Basis Matrix;

	/// <summary>Velocidad lineal del centro de gravedad, mundo.</summary>
	public V3 LinearVel;

	/// <summary>Velocidad angular, mundo.</summary>
	public V3 AngularVel;

	public V3 Force;
	public V3 Torque;

	public float Mass;
	public float OneOverMass => 1f / Mass;

	/// <summary>Medias dimensiones de la caja del auto (RigidBody::mDimension).</summary>
	public V3 Dimension;

	/// <summary>Tensor de inercia diagonal, local (Dynamics::Inertia::Box * TENSOR_SCALE).</summary>
	public V3 InertiaTensor;

	/// <summary>Centro de gravedad local respecto al origen del cuerpo (mCOG).</summary>
	public V3 COG;

	public float Gravity;

	/// <summary>Se activa cuando s&box reporta un choque en este paso (RigidBody::HasHadCollision).</summary>
	public bool HasHadCollision;

	/// <summary>Hay contacto de la carrocería con el suelo (IsInGroundContact).</summary>
	public bool InGroundContact;

	/// <summary>Normal del suelo bajo el cuerpo; W = -altitud (RigidBody::GetGroundNormal).</summary>
	public V3 GroundNormal = new( 0, 1, 0 );
	public float GroundNormalW;

	/// <summary>Desplazamiento vertical pedido por la suspensión al tocar fondo (ModifyYPos).</summary>
	public float PendingYOffset;

	public float Speed => LinearVel.Length;

	public V3 Position => Matrix.Position;

	public void SetCenterOfGravity( V3 cog ) => COG = cog;

	/// <summary>Util_GenerateCarTensor: caja sólida de 2*dim escalada por TENSOR_SCALE.</summary>
	public void SetupInertia( float mass, V3 dimension, V3 tensorScale )
	{
		Mass = mass;
		Dimension = dimension;
		float w = 2f * dimension.x, h = 2f * dimension.y, l = 2f * dimension.z;
		float x2 = w * w, y2 = h * h, z2 = l * l;
		var t = new V3( (y2 + z2) / 12f, (x2 + z2) / 12f, (x2 + y2) / 12f ) * mass;
		InertiaTensor = V3.Scale( t, tensorScale );
	}

	public V3 ConvertWorldToLocal( V3 v ) => Matrix.InvRotate( v );
	public V3 ConvertLocalToWorld( V3 v ) => Matrix.Rotate( v );

	/// <summary>Centro de gravedad en mundo.</summary>
	public V3 WorldCOG => Matrix.Rotate( COG ) + Matrix.Position;

	public void Resolve( V3 force, V3 torque )
	{
		Force += force;
		Torque += torque;
	}

	public void ResolveForce( V3 force ) => Force += force;

	public void ResolveTorque( V3 torque ) => Torque += torque;

	/// <summary>RigidBody::ResolveForce(force, p): fuerza aplicada en un punto del mundo.</summary>
	public void ResolveForce( V3 force, V3 p )
	{
		var r = p - WorldCOG;
		Torque += V3.Cross( r, force );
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
		Force = V3.Zero;
		Torque = V3.Zero;
		Force.y += Gravity * Mass;
		PendingYOffset = 0f;
	}

	/// <summary>
	/// Parte de velocidades de RigidBody::DoIntegration. La posición/rotación las avanza s&box con estas velocidades.
	/// </summary>
	public void IntegrateVelocities( float dT )
	{
		LinearVel += Force * (dT * OneOverMass);

		// torque al espacio local, dividir por el tensor diagonal y volver a mundo (GetInverseWorldTensor)
		var tl = Matrix.InvRotate( Torque * dT );
		var dw = new V3(
			InertiaTensor.x > U.Epsilon ? tl.x / InertiaTensor.x : tl.x * InertiaTensor.x,
			InertiaTensor.y > U.Epsilon ? tl.y / InertiaTensor.y : tl.y * InertiaTensor.y,
			InertiaTensor.z > U.Epsilon ? tl.z / InertiaTensor.z : tl.z * InertiaTensor.z );
		AngularVel += Matrix.Rotate( dw );

		LinearVel = new V3( U.Bound( LinearVel.x, 300f ), U.Bound( LinearVel.y, 300f ), U.Bound( LinearVel.z, 300f ) );
		AngularVel = new V3( U.Bound( AngularVel.x, 30f ), U.Bound( AngularVel.y, 30f ), U.Bound( AngularVel.z, 30f ) );
	}
}

/// <summary>Consulta de suelo bajo un punto (sustituye a WWorldPos / WCollider del juego).</summary>
public interface IGroundProbe
{
	/// <summary>
	/// Busca el suelo bajo <paramref name="point"/> (espacio MW).
	/// <paramref name="w"/> = altura del suelo - altura del punto (positivo si el punto está bajo el suelo).
	/// </summary>
	bool Probe( V3 point, float tolerance, out V3 normal, out float w, out SimSurface surface );
}

/// <summary>Propiedades de superficie (clase simsurface). El asfalto del juego tiene todo en 1.0.</summary>
public struct SimSurface
{
	public float LateralGrip;
	public float DriveGrip;
	public float RollingResistance;

	public static readonly SimSurface Asphalt = new() { LateralGrip = 1f, DriveGrip = 1f, RollingResistance = 1f };
}
