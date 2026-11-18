using System;

/// <summary>Cámara de persecución simple detrás de un <see cref="MWVehicle"/>. No intenta copiar la cámara del juego.</summary>
[Title( "MW Chase Camera" )]
[Category( "NFSMW" )]
[Icon( "videocam" )]
public sealed class MWChaseCamera : Component
{
	[Property] public MWVehicle Target { get; set; }
	[Property] public float Distance { get; set; } = 260f;
	[Property] public float Height { get; set; } = 80f;
	[Property] public float LookAhead { get; set; } = 60f;
	[Property] public float Smoothing { get; set; } = 8f;

	protected override void OnUpdate()
	{
		if ( !Target.IsValid() ) return;

		var car = Target.WorldTransform;
		var fwd = car.Rotation.Forward.WithZ( 0 );
		if ( fwd.Length < 0.01f ) fwd = Vector3.Forward;
		fwd = fwd.Normal;

		var desired = car.Position - fwd * Distance + Vector3.Up * Height;
		float t = 1f - MathF.Exp( -Smoothing * Time.Delta );
		WorldPosition = Vector3.Lerp( WorldPosition, desired, t );

		var lookAt = car.Position + fwd * LookAhead + Vector3.Up * 30f;
		WorldRotation = Rotation.LookAt( lookAt - WorldPosition, Vector3.Up );
	}
}
