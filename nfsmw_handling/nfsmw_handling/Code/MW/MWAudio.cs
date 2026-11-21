namespace MWHandling;

public static class MWAudio
{
	/// <summary>
	/// Sin <paramref name="spatial"/>, la voz suena "en 2D" como el motor/derrape del jugador en MW (solo paneo):
	/// sin HRTF, oclusión ni absorción del aire de s&box, que colorean y ensucian el sonido.
	/// </summary>
	public static void Configure( SoundHandle h, bool spatial )
	{
		if ( h is null ) return;
		// se llama cada cuadro: en Sandbox (tarea 15) el auto suena 2D para quien lo maneja y 3D para los demás
		h.SpacialBlend = spatial ? 1f : 0f;
		h.DistanceAttenuation = spatial;
		h.OcclusionEnabled = spatial;
		h.AirAbsorption = spatial;
	}
}
