namespace MWHandling;

public static class MWAudio
{
	/// <summary>
	/// Sin <paramref name="spatial"/>, la voz suena "en 2D" como el motor/derrape del jugador en MW (solo paneo):
	/// sin HRTF, oclusión ni absorción del aire de s&box, que colorean y ensucian el sonido.
	/// </summary>
	public static void Configure( SoundHandle h, bool spatial )
	{
		if ( h is null || spatial ) return;
		h.SpacialBlend = 0f;
		h.DistanceAttenuation = false;
		h.OcclusionEnabled = false;
		h.AirAbsorption = false;
	}
}
