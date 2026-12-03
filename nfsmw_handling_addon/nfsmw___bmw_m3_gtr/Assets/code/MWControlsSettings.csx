using System;
using System.Collections.Generic;

/// <summary>
/// Controles del auto (tarea 18, controles 01): el lado del menú. La página <see cref="MWSettingsPage"/> muestra esta
/// clase con un UISheet de Sandbox, que dibuja cada [Property] con su editor (ClientInput → selector de teclas del
/// juego, bool → interruptor) y cada [Button]. Cada propiedad lee y escribe el archivo de <see cref="MWControls"/>
/// (ids, valores por defecto y formato están allí, no aquí).
/// </summary>
public class MWControlsSettings
{
	static ClientInput Load( string id )
	{
		return MWControls.InputFrom( MWControls.ReadFile(), id );
	}

	static void Save( string id, ClientInput value )
	{
		var map = MWControls.ReadFile();
		MWControls.PutInput( map, id, value );
		MWControls.WriteFile( map );
	}

	// ------------------------------------------------------------------ manejo
	[Property, Title( "Accelerate" ), Group( "Driving" ), Order( 0 )]
	public ClientInput Gas { get { return Load( MWControls.Gas ); } set { Save( MWControls.Gas, value ); } }

	[Property, Title( "Brake / Reverse" ), Group( "Driving" ), Order( 1 )]
	public ClientInput Brake { get { return Load( MWControls.Brake ); } set { Save( MWControls.Brake, value ); } }

	[Property, Title( "Steer Left" ), Group( "Driving" ), Order( 2 )]
	public ClientInput SteerLeft { get { return Load( MWControls.SteerLeft ); } set { Save( MWControls.SteerLeft, value ); } }

	[Property, Title( "Steer Right" ), Group( "Driving" ), Order( 3 )]
	public ClientInput SteerRight { get { return Load( MWControls.SteerRight ); } set { Save( MWControls.SteerRight, value ); } }

	[Property, Title( "Handbrake" ), Group( "Driving" ), Order( 4 )]
	public ClientInput Handbrake { get { return Load( MWControls.Handbrake ); } set { Save( MWControls.Handbrake, value ); } }

	[Property, Title( "Nitrous" ), Group( "Driving" ), Order( 5 )]
	public ClientInput Nitro { get { return Load( MWControls.Nitro ); } set { Save( MWControls.Nitro, value ); } }

	// ------------------------------------------------------------------ caja
	[Property, Title( "Manual Transmission" ), Group( "Transmission" ), Order( 10 )]
	public bool ManualTransmission
	{
		get { return MWControls.ManualFrom( MWControls.ReadFile() ); }
		set
		{
			var map = MWControls.ReadFile();
			map[MWControls.ManualKey] = value ? "1" : "0";
			MWControls.WriteFile( map );
		}
	}

	[Property, Title( "Shift Up" ), Group( "Transmission" ), Order( 11 )]
	public ClientInput ShiftUp { get { return Load( MWControls.ShiftUp ); } set { Save( MWControls.ShiftUp, value ); } }

	[Property, Title( "Shift Down" ), Group( "Transmission" ), Order( 12 )]
	public ClientInput ShiftDown { get { return Load( MWControls.ShiftDown ); } set { Save( MWControls.ShiftDown, value ); } }

	// ------------------------------------------------------------------ cámara y otros
	[Property, Title( "Change Camera" ), Group( "Camera" ), Order( 20 )]
	public ClientInput ChangeCamera { get { return Load( MWControls.ChangeCamera ); } set { Save( MWControls.ChangeCamera, value ); } }

	[Property, Title( "Look Back" ), Group( "Camera" ), Order( 21 )]
	public ClientInput LookBack { get { return Load( MWControls.LookBack ); } set { Save( MWControls.LookBack, value ); } }

	[Property, Title( "Reset Car" ), Group( "Other" ), Order( 30 )]
	public ClientInput ResetCar { get { return Load( MWControls.ResetCar ); } set { Save( MWControls.ResetCar, value ); } }

	[Property, Title( "Exit Car" ), Group( "Other" ), Order( 31 )]
	public ClientInput Leave { get { return Load( MWControls.Leave ); } set { Save( MWControls.Leave, value ); } }

	[Button( "Reset to Defaults", "refresh" ), Group( "Other" ), Order( 40 )]
	public void ResetAll()
	{
		MWControls.ResetFile();
		Revision++;
	}

	/// <summary>Sube al restablecer: los controles del UISheet no releen el valor solos, la página rearma la hoja.</summary>
	public int Revision { get; private set; }
}
