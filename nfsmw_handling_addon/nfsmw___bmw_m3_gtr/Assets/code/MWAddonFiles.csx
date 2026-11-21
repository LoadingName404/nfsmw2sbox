using System.Collections.Generic;

/// <summary>
/// Lista de archivos del addon (tarea 15). No hace nada en el juego: al publicar un .sent solo se suben el prefab y
/// sus dependencias, y los scripts, materiales, texturas y sonidos que el código carga por ruta no lo son. Con estas
/// listas el prefab depende de todos ellos. La rellena tools/make_addon_data.py.
/// </summary>
[Title( "MW Addon Files" )]
[Category( "NFSMW" )]
[Icon( "inventory_2" )]
public sealed class MWAddonFiles : Component
{
	[Property] public List<ScriptResource> Scripts { get; set; }
	[Property] public List<Material> Materials { get; set; }
	[Property] public List<Texture> Textures { get; set; }
	[Property] public List<SoundFile> Sounds { get; set; }
}
