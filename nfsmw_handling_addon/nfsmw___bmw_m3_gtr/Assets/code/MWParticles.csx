using System;
using System.Collections.Generic;


/// <summary>
/// Simulación de partículas del EmitterSystem de MW (Ecstasy/EmitterSystem.cpp) dibujada con un ParticleEffect de s&box.
/// La física de cada partícula (arrastre, gravedad, curvas de color/tamaño/rotación) se calcula aquí;
/// el ParticleEffect solo dibuja.
/// </summary>
public sealed class MWParticleRenderer
{

	MWEmitterFx _def;
	ParticleEffect _effect;
	List<MWParticleLive> _live = new List<MWParticleLive>();
	float[] _keys = new float[4];
	Random _rng = new Random();

	public GameObject GameObject { get; private set; }

	public MWParticleRenderer( Scene scene, string name, MWEmitterFx def, bool additive )
	{
		_def = def;
		for ( int i = 0; i < 4; i++ ) _keys[i] = def.KeyPositions[i] / 3f;

		GameObject = scene.CreateObject();
		GameObject.Name = "fx_" + name;
		GameObject.Flags |= GameObjectFlags.NotSaved;
		// multijugador 01: objeto visual local de cada cliente (no viaja en la red ni lo borra una actualización de red)
		GameObject.Flags |= GameObjectFlags.NotNetworked;
		GameObject.NetworkMode = NetworkMode.Never;

		_effect = GameObject.Components.Create<ParticleEffect>();
		_effect.MaxParticles = 1024;
		_effect.Lifetime = 1000f;
		_effect.ApplyColor = false;
		_effect.ApplyAlpha = false;
		_effect.ApplyShape = false;
		_effect.ApplyRotation = false;
		_effect.Damping = 0f;
		_effect.StartVelocity = 0f;
		_effect.LocalSpace = 0f;

		var sprite = GameObject.Components.Create<ParticleSpriteRenderer>();
		sprite.Sprite = Sprite.FromTexture( Texture.Load( def.Sprite ) );
		sprite.Additive = additive;
		sprite.Lighting = false;
		sprite.Shadows = false;
		sprite.DepthFeather = 8f;
		sprite.Scale = 1f;
	}

	float R( float range ) => (float)_rng.NextDouble() * range;

	/// <summary>Emitter::SpawnParticles para una posición/orientación dadas. Devuelve el resto acumulado.</summary>
	public float Spawn( float dt, float intensity, float accumulation, Vector3 groundPosInches, Rotation orient, Vector3 inheritVelMps )
	{
		var d = _def;
		float num = intensity * d.NumParticles;
		float numVar = d.NumParticlesVariance * num;
		float life = d.Life;
		float lifeVar = d.LifeVariance * life;
		float inherit = d.MotionInherit;
		float inheritVar = d.MotionInheritVariance * inherit;

		float speed = d.Speed;
		float speedVar = d.SpeedVariance * speed;
		float fnum = (num - numVar) * dt;
		life -= lifeVar;
		inherit -= inheritVar;
		speed -= speedVar;

		int now = (int)fnum;
		if ( now == 0 )
		{
			accumulation += fnum;
			if ( accumulation > 1f )
			{
				now = 1;
				accumulation -= 1f;
			}
		}

		var fwd = orient.Forward;
		var left = orient.Left;
		var up = orient.Up;
		var origin = groundPosInches * MWSpace.InchesToMeters;
		float angleRange = d.InitialAngleRange;

		for ( int i = 0; i < now; i++ )
		{
			if ( _live.Count >= 1024 ) break;

			var vs = d.VelocityStart;
			var vd = d.VelocityDelta;
			var acs = d.AccelStart;
			var acd = d.AccelDelta;
			Vector3 vel;
			Vector3 acc = Vector3.Zero;
			if ( d.Speed != 0f )
			{
				// tarea 11 (Emitter::SpawnParticles): con Speed la dirección sale de GetConeVelocity/GetDiscVelocity
				float pspeed = speed + R( speedVar );
				vel = (d.SpreadAsDisc != 0 ? DiscVelocity( orient ) : ConeVelocity( up )) * pspeed;
			}
			else if ( d.EliminateUnnecessaryRandomness != 0 )
			{
				// tarea 11: en esta rama el juego no gira la velocidad con la matriz del emisor (ejes del mundo)
				vel = new Vector3( vs[0] + R( vd[0] ), vs[1] + R( vd[1] ), vs[2] + R( vd[2] ) );
				acc = new Vector3( acs[0] + R( acd[0] ), acs[1] + R( acd[1] ), acs[2] + R( acd[2] ) );
			}
			else
			{
				float vz = vs[2] - vd[2] + 2f * R( vd[2] );
				float vy = vs[1] - vd[1] + 2f * R( vd[1] );
				float vx = vs[0] - vd[0] + 2f * R( vd[0] );
				vel = up * vz + left * vy + fwd * vx;
				acc = new Vector3( acs[0] - acd[0] + 2f * R( acd[0] ), acs[1] - acd[1] + 2f * R( acd[1] ), acs[2] - acd[2] + 2f * R( acd[2] ) );
			}

			var vc = d.VolumeCenter;
			var ve = d.VolumeExtent;
			var lp = new Vector3( vc[0] + R( ve[0] ) - ve[0] * 0.5f, vc[1] + R( ve[1] ) - ve[1] * 0.5f, vc[2] + R( ve[2] ) - ve[2] * 0.5f );
			var pos = origin + fwd * lp.x + left * lp.y + up * lp.z;

			if ( inherit != 0f && d.MotionLive == 0 )
				vel += inheritVelMps * Math.Clamp( inherit + R( inheritVar ), 0f, 1f );

			var live = new MWParticleLive
			{
				Pos = pos,
				Vel = vel,
				Acc = acc,
				Life = MathF.Min( life + R( lifeVar ), 60f ),
				Angle0 = -angleRange * 0.5f + R( angleRange ),
				RotSign = d.RandomRotationDirection != 0 && _rng.Next( 2 ) == 1 ? -1f : 1f,
				RotOffset = Math.Clamp( R( d.RotationVariance ), 0f, 1f ),
			};
			live.P = _effect.Emit( pos * MWSpace.MetersToInches, 0f );
			if ( live.P is null ) break;
			_live.Add( live );
			Apply( live );
		}
		return accumulation;
	}

	/// <summary>
	/// Emitter::GetConeVelocity: la dirección Z del emisor (v2) girada por ángulos al azar en ±SpreadAngle/2 alrededor de
	/// X, Y y Z. APROXIMACIÓN: ejes de giro del mundo de s&box (el juego usa los del mundo de MW); con los ángulos
	/// simétricos y chicos de los datos no cambia la distribución.
	/// </summary>
	Vector3 ConeVelocity( Vector3 dirZ )
	{
		float full = _def.SpreadAngle;
		if ( full == 0f ) return dirZ;
		float half = full * 0.5f;
		float ax = R( full ) - half;
		float ay = R( full ) - half;
		float az = R( full ) - half;
		var rot = Rotation.FromAxis( Vector3.Forward, ax ) * Rotation.FromAxis( Vector3.Left, ay ) * Rotation.FromAxis( Vector3.Up, az );
		return rot * dirZ;
	}

	/// <summary>Emitter::GetDiscVelocity: dirección en el plano XY del emisor, inclinada ±SpreadAngle/2 alrededor de Y.</summary>
	Vector3 DiscVelocity( Rotation orient )
	{
		float full = _def.SpreadAngle;
		float t = R( full ) - full * 0.5f;
		float z = (R( 360f ) - 180f).DegreeToRadian();
		var pdir = new Vector3( MathF.Cos( z ), MathF.Sin( z ), 0f );
		pdir = Rotation.FromAxis( Vector3.Left, t ) * pdir;
		return orient * pdir;
	}

	/// <summary>Curva cúbica que pasa por las 4 claves (equivale a hermite_basis del juego).</summary>
	float Curve( float t, float a, float b, float c, float e )
	{
		// tarea 16: sin arreglo temporal (antes `new float[] { a, b, c, e }` en cada llamada: 7 por partícula y cuadro)
		return a * Basis( t, 0 ) + b * Basis( t, 1 ) + c * Basis( t, 2 ) + e * Basis( t, 3 );
	}

	/// <summary>Polinomio de Lagrange de la clave i (mismo cálculo que antes hacía el bucle de Curve).</summary>
	float Basis( float t, int i )
	{
		var k = _keys;
		float l = 1f;
		for ( int j = 0; j < 4; j++ )
		{
			if ( i == j ) continue;
			float den = k[i] - k[j];
			if ( MathF.Abs( den ) < 1e-6f ) continue;
			l *= (t - k[j]) / den;
		}
		return l;
	}

	/// <returns>false si la partícula debe morir por alfa.</returns>
	bool Apply( MWParticleLive l )
	{
		var d = _def;
		float t = 1f - l.Life / d.Life;
		// tarea 16: las 4 bases de la curva una vez por partícula (las 7 curvas usan el mismo t; mismo resultado)
		float k0 = Basis( t, 0 ), k1 = Basis( t, 1 ), k2 = Basis( t, 2 ), k3 = Basis( t, 3 );

		float half = d.Size[0] * 0.5f * k0 + d.Size[1] * 0.5f * k1 + d.Size[2] * 0.5f * k2 + d.Size[3] * 0.5f * k3;
		float rel = d.RelativeAngle[0] * k0 + d.RelativeAngle[1] * k1 + d.RelativeAngle[2] * k2 + d.RelativeAngle[3] * k3;
		float angle = l.Angle0 + l.RotSign * (rel + l.RotOffset * rel);

		float r = d.Color1[0] * k0 + d.Color2[0] * k1 + d.Color3[0] * k2 + d.Color4[0] * k3;
		float g = d.Color1[1] * k0 + d.Color2[1] * k1 + d.Color3[1] * k2 + d.Color4[1] * k3;
		float b = d.Color1[2] * k0 + d.Color2[2] * k1 + d.Color3[2] * k2 + d.Color4[2] * k3;
		float a = Math.Clamp( d.Color1[3] * k0 + d.Color2[3] * k1 + d.Color3[3] * k2 + d.Color4[3] * k3, 0f, 255f );

		// Los colores de partículas siguen la convención de PS2: 0x80 = 1.0 (por eso alfas de ~30/255 en los datos).
		r *= 2f; g *= 2f; b *= 2f;
		float a2 = Math.Clamp( a * 2f, 0f, 255f );

		var p = l.P;
		p.Position = l.Pos * MWSpace.MetersToInches;
		p.Velocity = Vector3.Zero;
		p.Size = Vector3.One * MathF.Max( half * 2f, 0f ) * MWSpace.MetersToInches;
		p.Angles = new Angles( 0, 0, angle );
		p.Color = new Color( Math.Clamp( r, 0f, 255f ) / 255f, Math.Clamp( g, 0f, 255f ) / 255f, Math.Clamp( b, 0f, 255f ) / 255f, 1f );
		p.Alpha = a2 / 255f;

		return d.NoKillAtAlpha != 0 || a > d.AlphaToKillAt;
	}

	/// <summary>Bucle de actualización de partículas del EmitterSystem.</summary>
	public void Update( float dt )
	{
		var d = _def;
		for ( int i = _live.Count - 1; i >= 0; i-- )
		{
			var l = _live[i];
			bool alive = l.Life > dt;
			if ( alive )
			{
				if ( d.Drag > 0f )
				{
					float drag = MathF.Max( -1f, -dt * d.Drag * l.Vel.Length );
					l.Vel += l.Vel * drag;
				}
				if ( d.Gravity != 0f ) l.Vel = l.Vel.WithZ( l.Vel.z - d.Gravity * dt );
				else l.Vel += l.Acc * dt;

				l.Pos += l.Vel * dt;
				l.Life -= dt;
				alive = Apply( l );
			}

			if ( !alive )
			{
				_effect.Terminate( l.P );
				_live.RemoveAt( i );
			}
		}
	}
}

/// <summary>Instancia de un emisor (Emitter): rango de intensidad y acumulador propios.</summary>
public sealed class MWEmitterInstance
{
	public MWParticleRenderer Renderer;
	public float MinIntensity;
	public float MaxIntensity = 999999f;
	public float Accumulation;

	public void Spawn( float dt, float intensity, Vector3 groundPos, Rotation orient, Vector3 inheritVel )
	{
		if ( intensity <= 0f || intensity > MaxIntensity || intensity < MinIntensity ) return;
		Accumulation = Renderer.Spawn( dt, intensity, Accumulation, groundPos, orient, inheritVel );
	}
}

public sealed class MWParticleLive
{
	public Particle P;
	public Vector3 Pos;   // metros, mundo s&box
	public Vector3 Vel;
	public Vector3 Acc;
	public float Life;
	public float Angle0;  // grados
	public float RotSign;
	public float RotOffset;
}

