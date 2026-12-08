/// <summary>
/// Base64 → bytes. System.Convert no existe en .csx ("Name 'Convert' is unavailable", tuneo 07): los vinilos y las calcomanías
/// traen sus PNG en base64 dentro del JSON. Clase de instancia (un arreglo static readonly en una clase de script nueva falla).
/// </summary>
public sealed class MWBase64
{
	int[] _t;

	public byte[] Decode( string s )
	{
		if ( s == null ) return new byte[0];
		if ( _t == null )
		{
			_t = new int[128];
			string abc = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
			for ( int i = 0; i < abc.Length; i++ ) _t[abc[i]] = i;
		}
		var t = _t;
		int n = s.Length;
		int pad = 0;
		if ( n > 0 && s[n - 1] == '=' ) pad++;
		if ( n > 1 && s[n - 2] == '=' ) pad++;
		int len = n / 4 * 3 - pad;
		if ( len < 0 ) len = 0;
		var outb = new byte[len];
		int o = 0;
		for ( int i = 0; i + 3 < n; i += 4 )
		{
			int v = ( t[s[i] & 127] << 18 ) | ( t[s[i + 1] & 127] << 12 ) | ( t[s[i + 2] & 127] << 6 ) | t[s[i + 3] & 127];
			if ( o < len ) outb[o++] = (byte)( v >> 16 );
			if ( o < len ) outb[o++] = (byte)( ( v >> 8 ) & 255 );
			if ( o < len ) outb[o++] = (byte)( v & 255 );
		}
		return outb;
	}
}
