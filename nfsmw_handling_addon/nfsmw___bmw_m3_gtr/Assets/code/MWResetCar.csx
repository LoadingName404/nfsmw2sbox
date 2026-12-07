using System;
using System.Collections.Generic;

/// <summary>
/// Reinicio del auto (tarea 05). Port de ResetCar (Physics/Behaviors/ResetCar.cpp, comparado con PC: TrackState @ 006948b0,
/// ShouldReset @ 006a4580, constructor @ 006a41e0):
/// - Tarea "Physics" cada 1 s (AddTask(..., 1.0, 0.0, TASK_FRAME_VARIABLE)): TrackState y, si se puede, guarda una "miga"
///   (posición y dirección) en un CookieTrail de 4; si no, mira si hay que reiniciar.
/// - Se guarda miga si el auto se movió más de 2 m desde la última (Tweak_CookieDist), el terreno es válido y las 4
///   ruedas tocan el suelo.
/// - Volcado: no todas las ruedas en el suelo, arriba·normal del suelo &lt; 0,5 y arriba.y &lt; 0,5; con más de 4 s
///   (Tweak_ResetCar_FlipTime) se reinicia. Un conductor humano también se reinicia si el terreno no es válido
///   (ValidTerrain(2): sin superficie bajo el auto y 2 o más ruedas sin superficie, p. ej. cayó fuera del mundo).
/// - ResetVehicle: va a la miga más vieja (PVehicle::SetVehicleOnGround), deja 2 s de invulnerabilidad
///   (Tweak_ResetInvulnerablitiyTime: no deja reiniciar a mano en ese tiempo) y la miga queda como única.
/// APROXIMACIONES: sin red de calles (FindNearestRoad: se usa la miga tal cual), sin zonas de reinicio de la pista
/// (CheckZone), "sin superficie" = el rayo al suelo de s&box no encuentra nada (MWVehicle.UpdateBodyGroundNormal, 50 m)
/// y la rueda no toca (Probe sin impacto). Simula solo el host.
/// </summary>
[Title( "MW Reset Car" )]
[Category( "NFSMW" )]
[Icon( "restart_alt" )]
public sealed class MWResetCar : Component
{
	[Property] public MWVehicle Vehicle { get; set; }

	const float Tweak_ResetCar_UprightDot = 0.5f;
	const float Tweak_ResetCar_GroundDot = 0.5f;
	const float Tweak_ResetCar_FlipTime = 4f;
	const float Tweak_CookieDist = 2f;
	const float Tweak_ResetInvulnerablitiyTime = 2f;
	const float CheckRate = 1f;
	const int MaxCookies = 4;

	List<MWResetCookie> _cookies = new List<MWResetCookie>(); // [0] = la más vieja
	float _taskTime;
	float _simTime;
	float _invulnerable;

	/// <summary>mFlippedOver: segundos volcado (depuración).</summary>
	public float FlippedOver { get; private set; }
	/// <summary>Reinicios automáticos hechos (depuración).</summary>
	public int ResetCount { get; private set; }
	public int CookieCount => _cookies.Count;
	public bool HasResetPosition => _cookies.Count != 0;

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
	}

	protected override void OnFixedUpdate()
	{
		if ( Vehicle == null || Vehicle.Suspension == null ) return;
		// multijugador 04: sin conductor no hay reinicio; las migas viejas se borran (en todos los clientes: el que se
		// suba no debe volver a donde lo dejó otro, ni a donde estaba antes de que lo empujaran)
		if ( !Vehicle.HasDriver )
		{
			_cookies.Clear();
			FlippedOver = 0f;
			_taskTime = 0f;
			return;
		}
		if ( IsProxy ) return;
		float dt = Time.Delta;
		_simTime += dt;
		if ( _invulnerable > 0f ) _invulnerable = MathF.Max( _invulnerable - dt, 0f );
		_taskTime += dt;
		if ( _taskTime < CheckRate ) return;
		float taskDt = _taskTime;
		_taskTime = 0f;
		Check( taskDt );
	}

	/// <summary>ResetCar::Check (sin CheckZone).</summary>
	void Check( float dT )
	{
		TrackState( dT );
		if ( CanRecord() )
		{
			var m = Vehicle.Body.Matrix;
			AddNew( new MWResetCookie { Position = m.Position, Direction = m.Forward, Time = _simTime, Flags = 1 } );
		}
		else if ( ShouldReset() )
		{
			if ( ResetVehicle( false ) ) ResetCount++;
		}
	}

	/// <summary>CookieTrail::AddNew: con 4 guardadas se pisa la más vieja.</summary>
	void AddNew( MWResetCookie c )
	{
		if ( _cookies.Count >= MaxCookies ) _cookies.RemoveAt( 0 );
		_cookies.Add( c );
	}

	/// <summary>ResetCar::ValidTerrain.</summary>
	bool ValidTerrain( int checktires )
	{
		var body = Vehicle.Body;
		bool ownerSurface = body.GroundNormalW > -1000f;
		if ( !ownerSurface )
		{
			int invalid = 0;
			foreach ( var t in Vehicle.Suspension.Tires )
				if ( t.NormalW <= -1000f ) invalid++;
			if ( invalid >= checktires ) return false;
		}
		return true;
	}

	/// <summary>ResetCar::CanRecord.</summary>
	bool CanRecord()
	{
		if ( _cookies.Count != 0 )
		{
			var newest = _cookies[_cookies.Count - 1];
			if ( (newest.Position - Vehicle.Body.Matrix.Position).LengthSquared < Tweak_CookieDist * Tweak_CookieDist ) return false;
		}
		if ( !ValidTerrain( 0 ) ) return false;
		return Vehicle.Suspension.NumWheelsOnGround == Vehicle.Suspension.Tires.Length;
	}

	/// <summary>ResetCar::ShouldReset (en Sandbox todo conductor es humano).</summary>
	bool ShouldReset()
	{
		if ( _cookies.Count == 0 ) return false;
		if ( !ValidTerrain( 2 ) ) return true;
		return Tweak_ResetCar_FlipTime < FlippedOver;
	}

	/// <summary>ResetCar::TrackState.</summary>
	void TrackState( float dT )
	{
		bool flipped = false;
		var s = Vehicle.Suspension;
		if ( s.NumWheelsOnGround != s.Tires.Length )
		{
			var body = Vehicle.Body;
			var vup = body.Matrix.Up;
			float groundDot = MWV3.Dot( vup, body.GroundNormal );
			if ( groundDot < Tweak_ResetCar_GroundDot ) flipped = vup.y < Tweak_ResetCar_UprightDot;
		}
		FlippedOver = flipped ? FlippedOver + dT : 0f;
	}

	/// <summary>
	/// ResetCar::ResetVehicle(manual): a la miga más vieja. A mano no vale durante la invulnerabilidad del reinicio
	/// anterior. Devuelve false si no hay a dónde (MWVehicle entonces endereza el auto donde está).
	/// </summary>
	public bool ResetVehicle( bool manual )
	{
		if ( Vehicle == null || _cookies.Count == 0 ) return false;
		if ( manual && _invulnerable > 0f ) return false;
		var cookie = _cookies[0];
		// (cookie.flags & 1) → FindNearestRoad: no hay red de calles en s&box
		Vehicle.ResetTo( cookie.Position, cookie.Direction );
		_cookies.Clear();
		_cookies.Add( cookie );
		FlippedOver = 0f;
		_invulnerable = Tweak_ResetInvulnerablitiyTime;
		return true;
	}
}

/// <summary>MWResetCookie: posición y dirección (MW) donde reaparecer.</summary>
public sealed class MWResetCookie
{
	public Vector3 Position;
	public Vector3 Direction;
	public float Time;
	public int Flags;
}
