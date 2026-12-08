using System;
using System.Collections.Generic;

/// <summary>
/// Destellos (flares) de las luces del auto y su rastro con nitro (tarea 11). Port de:
/// - CarRenderInfo::CreateCarLightFlares (PC @ 0074df10): un eLightFlare por marcador de luz del modelo
///   (LEFT/RIGHT/CENTRE_HEADLIGHT = tipo 0, _BRAKELIGHT = 1, LEFT/RIGHT_REVERSE = 3; Flags = 4).
/// - PVehicle::OnTaskFX (@ 006703b0): faros siempre encendidos (GlareOn(LIGHT_HEADLIGHTS) cada cuadro salvo en NIS),
///   freno con el pedal (jugador: en el acto; si no, tras 0,5 s) y reversa con la marcha atrás.
/// - CarRenderInfo::RenderFlaresOnCar (@ 00742950): intensidades (faros 1; traseras 0,5 siempre encendidas y
///   + BrakeLightScaleFactor al frenar; reversa 1 + 16), limitadas a 1.
/// - eRenderLightFlare (@ 00505380, FLARE_NORM): por cada capa del tipo (LightFlareParameterIndicies) con los
///   parámetros de light_flares_cg: intensidad × (dirección·cámara)^Power, tamaño = lerp(MinSize, MaxSize),
///   × clamp(z de vista / H, MinScale, Maxscale), corrido ZBias m hacia la cámara, color·intensidad y alfa·2·fundido
///   (distancia² 32000..40000), girado FlareSweep·x de pantalla. Textura aditiva (TEXBLEND_ADDATIVE).
/// - VehicleRenderConn::RenderFlares (@ 00744e20): guarda las 3 últimas matrices de render y, con nitro y
///   |v| > 0,2 m/s, dibuja las luces de freno (renderFlareFlags 2) en FlareDiv puntos entre ellas: la estela.
///
/// Dibujo: un ParticleEffect por textura (sprites que miran a la cámara, aditivos), recreados cada cuadro.
/// Red (multijugador 06): cada cliente lee freno, reversa y nitro del motor (en los demás lo carga MWNetState) y dibuja
/// con su cámara.
/// </summary>
[Title( "MW Car Lights" )]
[Category( "NFSMW" )]
[Icon( "highlight" )]
public sealed class MWCarLights : Component
{
	[Property] public MWVehicle Vehicle { get; set; }
	[Property] public MWCarModel CarModel { get; set; }
	[Property] public MWChaseCamera ChaseCamera { get; set; }

	/// <summary>Luces de freno encendidas (IsGlareOn(LIGHT_BRAKELIGHTS)). La lee MWCarModel (textura de freno).</summary>
	public bool BrakeOn { get; private set; }
	/// <summary>Luces de reversa (LIGHT_REVERSE).</summary>
	public bool ReverseOn { get; private set; }
	/// <summary>CarRenderInfo::NOSstate (Pkt_Car_Service.mNos).</summary>
	public bool NosOn { get; private set; }

	// VehicleFX::ID
	const int LIGHT_LHEAD = 1, LIGHT_RHEAD = 2, LIGHT_LBRAKE = 8, LIGHT_RBRAKE = 16, LIGHT_CBRAKE = 32;
	const int LIGHT_LREVERSE = 64, LIGHT_RREVERSE = 128;
	const int LIGHT_HEADLIGHTS = 7, LIGHT_BRAKELIGHTS = 56, LIGHT_REVERSE = 192;
	// PVehicle::OnTaskFX: sin jugador, el freno enciende las luces tras 0,5 s
	const float BrakeLightDelay = 0.5f;

	MWLightFlareData _lf;
	List<MWCarLightFlare> _flares = new List<MWCarLightFlare>();
	int _markersVersion;
	MWFlareBatch[] _batches;
	int _lights;          // CarRenderInfo::mLights
	float _brakeTime;     // PVehicle +0x150

	// LastFewMatrices / LastFewPositions / matrixIndex
	Transform[] _lastMatrices;
	Vector3[] _lastPositions;
	int _matrixIndex = -1;

	Vector3 _lastPos;
	bool _hasLastPos;

	// vista de este cuadro
	Vector3 _camPos, _camFwd;
	float _H;
	CameraComponent _cam;

	/// <summary>Flares dibujados el último cuadro (depuración).</summary>
	public int FlaresDrawn { get; private set; }
	public int FlareCount => _flares.Count;

	protected override void OnStart()
	{
		if ( Vehicle == null ) Vehicle = Components.Get<MWVehicle>();
		if ( CarModel == null ) CarModel = Components.Get<MWCarModel>();
		if ( ChaseCamera == null ) ChaseCamera = Components.GetInDescendantsOrSelf<MWChaseCamera>();
		_lastMatrices = new Transform[3];
		_lastPositions = new Vector3[3];

		string fx = MWCarDefinition.SlotOf( this, "CarFx" );
		if ( fx == null ) { Enabled = false; return; }
		var data = MWCarFxData.Load( fx );
		_lf = data.LightFlares;
		if ( _lf is null ) { Log.Warning( "MWCarLights: el JSON no tiene LightFlares" ); return; }
		CreateCarLightFlares( CarModel != null ? CarModel.Markers : new List<MWMarker>() );
		_markersVersion = CarModel != null ? CarModel.MarkersVersion : 0;

		_batches = new MWFlareBatch[_lf.Textures.Count];
		for ( int i = 0; i < _batches.Length; i++ )
			_batches[i] = new MWFlareBatch( Scene, "flare" + i, _lf.Textures[i] );
	}

	protected override void OnDestroy()
	{
		if ( _batches is null ) return;
		foreach ( var b in _batches ) b.GameObject.Destroy();
		_batches = null;
	}

	/// <summary>CarRenderInfo::CreateCarLightFlares.</summary>
	void CreateCarLightFlares( List<MWMarker> markers )
	{
		// El juego recorre las piezas del auto de la última ranura a la primera y, si un marcador de reversa está en
		// más de una, usa la primera que encontró (en el M3 están en BASE y KIT00_BODY, en la misma posición).
		// APROXIMACIÓN: sin la tabla de ranuras, se toma el primero de cada nombre recorriendo las piezas que no son BASE
		// antes que BASE (BODY tiene ranura mayor que BASE).
		var ordered = new List<MWMarker>();
		foreach ( var m in markers ) if ( m.Solid == null || !m.Solid.Contains( "_BASE_" ) ) ordered.Add( m );
		foreach ( var m in markers ) if ( m.Solid != null && m.Solid.Contains( "_BASE_" ) ) ordered.Add( m );

		bool leftReverse = false, rightReverse = false;
		foreach ( var m in ordered )
		{
			int type = -1;
			int slot = -1; // qué intensidad usa en RenderFlaresOnCar (switch por NameHash)
			string n = m.Name;
			if ( n == "LEFT_HEADLIGHT" ) { type = 0; slot = 0; }
			else if ( n == "RIGHT_HEADLIGHT" ) { type = 0; slot = 1; }
			else if ( n == "CENTRE_HEADLIGHT" ) { type = 0; slot = -1; } // sin caso en el switch: intensidad 0
			else if ( n == "LEFT_BRAKELIGHT" ) { type = 1; slot = 2; }
			else if ( n == "CENTRE_BRAKELIGHT" ) { type = 1; slot = 3; }
			else if ( n == "RIGHT_BRAKELIGHT" ) { type = 1; slot = 4; }
			else if ( n == "LEFT_REVERSE" ) { if ( leftReverse ) continue; leftReverse = true; type = 3; slot = 5; }
			else if ( n == "RIGHT_REVERSE" ) { if ( rightReverse ) continue; rightReverse = true; type = 3; slot = 6; }
			if ( type < 0 ) continue; // las luces de policía (tipos 5-12) no se usan en este auto

			var f = new MWCarLightFlare();
			f.Name = n;
			f.Type = type;
			f.Slot = slot;
			f.Flags = 4;
			f.Pos = m.Row( 3 );
			f.Dir = m.Row( 2 );
			_flares.Add( f );
		}
	}

	protected override void OnUpdate()
	{
		if ( _lf is null || _batches is null ) return;

		// tuneo 05: otra pieza (kit) con otras luces: rehacer los flares con los marcadores nuevos
		if ( CarModel != null && CarModel.MarkersVersion != _markersVersion )
		{
			_markersVersion = CarModel.MarkersVersion;
			_flares.Clear();
			CreateCarLightFlares( CarModel.Markers );
		}

		// ---- PVehicle::OnTaskFX, en cada cliente. Multijugador 06: el motor y los controles los tiene el dueño por la
		// simulación y los demás por MWNetState.ApplyTo / ApplyParked (Brake, Gear, NosOn), así que no hacen falta
		// [Sync] propios: un solo lugar con el estado de red.
		if ( Vehicle != null && Vehicle.Engine != null )
		{
			var engine = Vehicle.Engine;
			bool braking = engine.Controls != null && engine.Controls.Brake > 0f;
			// APROXIMACIÓN: en Sandbox todo auto es de un jugador (ISimable::IsPlayer): luces de freno en el acto.
			// El retardo de 0,5 s de los autos sin jugador queda en _brakeTime por si hace falta.
			_brakeTime = braking ? _brakeTime + Time.Delta : 0f;
			BrakeOn = braking;
			ReverseOn = engine.CurrentGear == MWGear.Reverse;
			NosOn = engine.IsNOSEngaged;
		}
		_lights = LIGHT_HEADLIGHTS | (BrakeOn ? LIGHT_BRAKELIGHTS : 0) | (ReverseOn ? LIGHT_REVERSE : 0);

		foreach ( var b in _batches ) b.Begin();
		FlaresDrawn = 0;

		float dt = Time.Delta;
		var pos = WorldPosition;
		float speed = _hasLastPos && dt > 0f ? (pos - _lastPos).Length * MWSpace.InchesToMeters / dt : 0f;
		_lastPos = pos;
		_hasLastPos = true;

		var pivot = CarModel != null ? CarModel.BodyPivot : null;
		_cam = Scene.Camera;
		if ( pivot == null || _cam == null || _lf.DrawLightFlares == 0 ) return;

		// VehicleRenderConn::RenderFlares: con una cámara que no dibuja el auto propio (RenderCarPOV falso) no hay flares
		if ( ChaseCamera != null && ChaseCamera.HidingCar ) return;

		SetupView();
		var renderMatrix = pivot.WorldTransform;
		RenderFlaresOnCar( renderMatrix.Position, renderMatrix, 0, 0 );

		// ---- rastro con nitro
		if ( _matrixIndex < 0 )
		{
			// primer cuadro: historia llena con la matriz actual (el juego arranca con la memoria del objeto)
			for ( int k = 0; k < 3; k++ ) { _lastMatrices[k] = renderMatrix; _lastPositions[k] = renderMatrix.Position; }
			_matrixIndex = 0;
		}
		_matrixIndex++;
		if ( _matrixIndex > 2 ) _matrixIndex = 0;
		_lastMatrices[_matrixIndex] = renderMatrix;
		_lastPositions[_matrixIndex] = renderMatrix.Position;

		// APROXIMACIÓN (igual que el juego): la estela cubre los 2 últimos cuadros de render, así que su largo depende
		// de los cuadros por segundo.
		if ( _lf.StreakMinSpeed < speed && NosOn )
		{
			int div = _lf.FlareDiv;
			for ( int i = 3; i > 0; --i )
			{
				int mIndex = (i + _matrixIndex + 1) % 3;
				int mIndex2 = (i + _matrixIndex + 2) % 3;
				var delta = _lastPositions[mIndex2] - _lastPositions[mIndex];
				for ( int j = 0; j < div; j++ )
				{
					float mul = (float)(j + 1) / (float)div;
					var d2 = _lastPositions[mIndex] + delta * mul;
					RenderFlaresOnCar( d2, _lastMatrices[mIndex], 8, 2 );
				}
			}
		}
	}

	/// <summary>Cámara local: posición, dirección y eView::H = (ancho de ventana / 2) / tan(FOV horizontal / 2)
	/// (FUN_006be9f0 de PC).</summary>
	void SetupView()
	{
		_camPos = _cam.WorldPosition;
		_camFwd = _cam.WorldRotation.Forward;
		float w = Screen.Width, h = Screen.Height;
		float tanHalf = MathF.Tan( _cam.FieldOfView * MathF.PI / 360f );
		if ( _cam.FovAxis == CameraComponent.Axis.Vertical && h > 0f ) tanHalf *= w / h;
		_H = tanHalf != 0f ? (w * 0.5f) / tanHalf : 10f;
	}

	bool IsLightOn( int id ) => (_lights & id) != 0;

	/// <summary>CarRenderInfo::RenderFlaresOnCar (sin reflejo; auto que no es de tráfico ni policía, sin NIS).</summary>
	void RenderFlaresOnCar( Vector3 position, Transform bodyMatrix, int forceLightState, int renderFlareFlags )
	{
		var localWorld = new Transform( position, bodyMatrix.Rotation, bodyMatrix.Scale );

		float baseHead = _lf.BaseHeadlightIntensity;
		float baseBrake = _lf.BaseBrakelightIntensity;
		float headL = baseHead, headR = baseHead;
		float brakeL = baseBrake, brakeC = 0f, brakeR = baseBrake;
		float revL = 0f, revR = 0f;

		if ( (forceLightState & 1) != 0 ) { headL += 1f; headR += 1f; }
		else if ( (forceLightState & 8) != 0 ) { headL = 0f; headR = 0f; }
		if ( (forceLightState & 2) != 0 ) { brakeL += 1f; brakeC += 1f; brakeR += 1f; }

		float k = _lf.BrakeLightScaleFactor;
		if ( IsLightOn( LIGHT_LHEAD ) ) headL = baseHead;
		if ( IsLightOn( LIGHT_RHEAD ) ) headR = baseHead;
		// así está en el juego: las dos reversas miran LIGHT_LREVERSE para el +1
		if ( IsLightOn( LIGHT_LREVERSE ) ) revL += 1f;
		if ( IsLightOn( LIGHT_LREVERSE ) ) revR += 1f;
		if ( IsLightOn( LIGHT_LBRAKE ) ) brakeL += k;
		if ( IsLightOn( LIGHT_RBRAKE ) ) brakeR += k;
		if ( IsLightOn( LIGHT_CBRAKE ) ) brakeC = k + baseBrake;
		if ( IsLightOn( LIGHT_LREVERSE ) ) revL += k;
		if ( IsLightOn( LIGHT_RREVERSE ) ) revR += k;

		foreach ( var f in _flares )
		{
			if ( (renderFlareFlags & 2) != 0 && f.Type != 1 ) continue;

			float intensity = 0f;
			int s = f.Slot;
			if ( s == 0 ) intensity = headL;
			else if ( s == 1 ) intensity = headR;
			else if ( s == 2 ) intensity = brakeL;
			else if ( s == 3 ) intensity = brakeC;
			else if ( s == 4 ) intensity = brakeR;
			else if ( s == 5 ) intensity = revL;
			else if ( s == 6 ) intensity = revR;

			if ( intensity > 0f )
			{
				if ( intensity > 1f ) intensity = 1f;
				RenderLightFlare( f, localWorld, intensity, 1f );
			}
		}
	}

	/// <summary>eRenderLightFlare con FLARE_NORM y REF_NONE.</summary>
	void RenderLightFlare( MWCarLightFlare f, Transform localWorld, float intensityScale, float sizeScale )
	{
		float m2i = MWSpace.MetersToInches; // .csx: sin const local
		float i2m = MWSpace.InchesToMeters;

		var worldPos = localWorld.PointToWorld( f.Pos * m2i );
		// visibilidad: el juego descarta el punto fuera del frustum; aquí lo hace el motor al dibujar

		var toCam = (_camPos - worldPos) * i2m;
		float distSq = toCam.LengthSquared;
		if ( distSq > _lf.FadeEndDistSq ) return;
		float fade = 1f;
		if ( _lf.FadeStartDistSq < distSq ) fade = 1f - (distSq - _lf.FadeStartDistSq) / (_lf.FadeEndDistSq - _lf.FadeStartDistSq);
		var dirToCam = toCam.Normal;

		var dirWorld = localWorld.Rotation * f.Dir;
		float dot = Vector3.Dot( dirToCam, dirWorld );
		if ( (f.Flags & 1) == 0 ) { if ( dot < 0f ) dot = 0f; }
		else dot = MathF.Abs( dot );

		// z de vista / H (local_344): se va limitando capa por capa con MinScale/Maxscale, sin volver a calcularse
		float scale = Vector3.Dot( worldPos - _camPos, _camFwd ) * i2m / _H;

		// FlareRot = x de pantalla / ancho · FlareSweep (grados) alrededor del eje de la vista.
		// APROXIMACIÓN: el sentido del giro (signo) no se pudo confirmar.
		float screenX = _cam.PointToScreenNormal( worldPos ).x;
		float flareRot = screenX * _lf.FlareSweep;

		// En PC los vectores derecha/arriba del cuadrado se giran y escalan en el lugar, así que cada capa hereda el
		// giro y el tamaño de las anteriores (la 2.ª capa del faro mide tamaño₁·tamaño₂).
		float accumSize = 1f;
		float accumRot = 0f;

		if ( f.Type < 0 || f.Type >= _lf.Types.Count ) return;
		foreach ( int idx in _lf.Types[f.Type] )
		{
			if ( idx < 0 || idx >= _lf.Params.Count ) continue;
			var p = _lf.Params[idx];
			if ( p.FlareTexture < 0 || p.FlareTexture >= _batches.Length ) continue;

			float intensity = intensityScale;
			if ( (f.Flags & 4) != 0 )
			{
				// APROXIMACIÓN: __CIpow(dot, Power): el orden de los argumentos sale de la pila x87 (no se ve en el decompilado)
				float pw = MathF.Pow( dot, p.Power ) * intensityScale;
				intensity = pw > 1f ? 1f : pw;
			}

			float size = (p.MaxSize - p.MinSize) * intensity + p.MinSize;
			if ( !(size > 0f) ) continue;

			var center = worldPos + dirToCam * (p.ZBias * m2i);
			if ( scale < p.MinScale ) scale = p.MinScale;
			if ( p.Maxscale < scale ) scale = p.Maxscale;
			size = size * scale * sizeScale;

			float r = intensity * p.Colour[0] * 255f;
			float g = intensity * p.Colour[1] * 255f;
			float b = intensity * p.Colour[2] * 255f;
			float a = intensity * p.Colour[3] * 255f * fade;
			a = a + a;
			if ( 255f < a ) a = 255f;

			accumRot += flareRot;
			accumSize *= size;

			// TEXBLEND_ADDATIVE: destino + textura·color·alfa. El alfa del vértice se aplica al color (el sprite aditivo
			// de s&box suma color·alfa de la textura).
			float va = a / 255f;
			var col = new Color( Math.Clamp( r / 255f, 0f, 1f ) * va, Math.Clamp( g / 255f, 0f, 1f ) * va, Math.Clamp( b / 255f, 0f, 1f ) * va, 1f );
			// el cuadrado va de −tamaño a +tamaño en derecha y arriba: lado = 2·tamaño (metros)
			_batches[p.FlareTexture].Add( center, accumSize * 2f * m2i, col, accumRot );
			FlaresDrawn++;
		}
	}
}

/// <summary>eLightFlare de un auto (posición y dirección en ejes del modelo, metros).</summary>
public sealed class MWCarLightFlare
{
	public string Name;
	public int Type;
	public int Slot;
	public int Flags;
	public Vector3 Pos;
	public Vector3 Dir;
}

/// <summary>Sprites de flare de una textura: un ParticleEffect aditivo que se rehace cada cuadro.</summary>
public sealed class MWFlareBatch
{
	ParticleEffect _effect;
	List<Particle> _live = new List<Particle>();

	public GameObject GameObject { get; private set; }

	public MWFlareBatch( Scene scene, string name, string texture )
	{
		GameObject = scene.CreateObject();
		GameObject.Name = "fx_" + name;
		GameObject.Flags |= GameObjectFlags.NotSaved;
		// multijugador 01: objeto visual local de cada cliente (no viaja en la red ni lo borra una actualización de red)
		GameObject.Flags |= GameObjectFlags.NotNetworked;
		GameObject.NetworkMode = NetworkMode.Never;

		_effect = GameObject.Components.Create<ParticleEffect>();
		_effect.MaxParticles = 512;
		_effect.Lifetime = 1000f;
		_effect.ApplyColor = false;
		_effect.ApplyAlpha = false;
		_effect.ApplyShape = false;
		_effect.ApplyRotation = false;
		_effect.Damping = 0f;
		_effect.StartVelocity = 0f;
		_effect.LocalSpace = 0f;

		var sprite = GameObject.Components.Create<ParticleSpriteRenderer>();
		sprite.Sprite = Sprite.FromTexture( Texture.Load( texture ) );
		sprite.Additive = true;
		sprite.Lighting = false;
		sprite.Shadows = false;
		sprite.DepthFeather = 0f;
		sprite.Scale = 1f;
	}

	public void Begin()
	{
		foreach ( var p in _live ) _effect.Terminate( p );
		_live.Clear();
	}

	public void Add( Vector3 posInches, float sizeInches, Color color, float rollDegrees )
	{
		var p = _effect.Emit( posInches, 0f );
		if ( p is null ) return;
		p.Position = posInches;
		p.Velocity = Vector3.Zero;
		p.Size = Vector3.One * sizeInches;
		p.Angles = new Angles( 0, 0, rollDegrees );
		p.Color = color;
		p.Alpha = 1f;
		_live.Add( p );
	}
}
