# Tarea 02: sonido del auto (lo que falta)

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md` (sección de sonido y la herramienta `tools/abk.py`).

## Objetivo
Completar el sonido del auto del jugador como en NFS:MW, por prioridad:
1. **Cambios de marcha** (`SOUND/SHIFTING/GEAR_{SML,MED,BIG,LRG}_{Base,Lev1..3}.abk`). Lógica en
   `EAXSound/CARSFX/CARSFX_Shifting.cpp`. Qué banco usa cada auto sale de sus atributos de audio (`engineaudio`,
   ver `tools/make_sound.py`).
2. **Turbo** (`SOUND/TURBO/`, `CARSFX_Turbo.cpp`) y **nitro** (`SOUND/NOS/`, `CARSFX_Nitrous.cpp`). El M3 GTR no
   tiene turbo: probar con otro auto o dejarlo listo y documentado.
3. **Viento** (`CARSFX_WindNoise.cpp`) y **ruido de rodadura** (`CARSFX_Roadnoise.cpp`).
4. **Capa AEMS del motor** (bancos `CAR_66_ENG_MB_*.abk` del TVR Cerbera). Su lógica es código x86 dentro del `.abk`
   (AEMS ModuleBank). Investigar si se puede aproximar con los parámetros de `SFXCTL_HybridMotor`
   (`AEMSMix_*`, `AEMSVol`, `DECEL_AEMS*`, ya en `Assets/data/sound/engine_bmwm3gtre46.json`).
5. **Chirrido real** (`CARSFX_Skids.cpp`): reemplazar la lógica aproximada de `MWSkidSound.cs`.

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- **`SoundStream` no existe en `.csx`**: todo el sonido de esta tarea (GINSU, `MWResampler`, mezclador, `MWCarSfx` y
  sus voces) **no se puede portar**; vive solo en `nfsmw_handling` como referencia.
- En el addon suena `Assets/code/MWCarSound.csx` (2026-11-20): port a `.csx` de todo el sonido de `nfsmw_handling`
  (controladores SFXCTL, mezcla dual GINSU, CARSFX y el mezclador dinámico). Lo único distinto: GINSU se toca con
  bucles cortos precalculados cada 3 % de RPM (`tools/make_engine_loops.py`, aceleración y desaceleración) fundidos de
  a dos con `SoundHandle.Pitch` ≤ ±1,5 % (ver BITACORA). `MWSimpleSound.csx` se borró.
- Solo hay `Sound.PlayFile( SoundFile.Load( ruta ) )` y `SoundHandle` (Volume, Pitch, Position, SpacialBlend,
  DistanceAttenuation, Stop). Un WAV hace bucle si su `.meta` tiene `"loop": true` (conviene `"compress": false`);
  `make_engine_loops.py` lo escribe. El bloque `smpl` del WAV no basta.
- Pendientes que sí caben en `.csx`: la grabación de desaceleración (`gin_tvr_cerbera_dcl.gin`) sin acelerador; más
  bucles o más largos; los one-shots del juego con `Sound.PlayFile` (golpe de cambio, sweeteners, nitro, turbo); las
  curvas del mezclador como funciones de volumen (los datos de `mixmap_*.json` sirven). Muestras nuevas: WAV en
  `mw_addon/`, y agregarlas al prefab con `make_addon_data.py`.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `CARSFX_Shifting::*`, `CARSFX_Turbo::*` (incluye `PlayBlowoff`, `ResetSpool`), `CARSFX_Nitrous::*`, `CARSFX_Skids::*`,
  `CARSFX_SparkChatter::*`, `SFXCTL_*`: comparar con el decomp, que puede estar incompleto o NonMatching.
- **Capa AEMS:** el lado del juego que llama a los módulos (`Csis::*`, `Csis::CacheHandles*_AEMS*`, funciones con
  `AEMS` en el nombre) está en PC. El código de los módulos vive dentro de cada `.abk`, no en `speed.exe`: si hace
  falta, se puede cargar un `.abk` en Ghidra como binario x86 (base y punto de entrada según `tools/abk.py`).

## Estado actual
- Motor GINSU completo: `Ginsu.cs`, `MWEngineSound.cs`. La saturación ya se corrigió: el audio pasa por
  `SincResampler` (`MWResampler.cs`), que entrega 48 kHz con pitch 1 a s&box, y `MWAudio.Configure` deja la voz en 2D.
  **Usa ese mismo camino para cualquier voz nueva.** No uses `SoundHandle.Pitch`: el remuestreo de s&box suena áspero.
- `tools/abk.py` ya decodifica muestras AEMS (EA-XA v2) a WAV; `make_sound.py` copia los archivos al proyecto.
- Mezcla del juego: `SFXCTL_*` en `EAXSound/sfxctl/`. Volúmenes 0..32767, luego `>> 8` a 0..127.

## Datos útiles
- Estado del motor: `Vehicle.Engine` (RPM, Throttle, marcha). Si necesitas eventos (cambio empezado/terminado,
  nitro activo), agrega propiedades/eventos de solo lectura en `EngineRacer`/`MWVehicle` y anótalo.
- El usuario no puede describir bien el audio: genera también WAV de prueba en `previews/` para que compare.

## Archivos
Componentes nuevos (`MWShiftSound`, `MWTurboSound`… o un `MWCarSfx`) y herramientas en `tools/`.
No reescribir `Ginsu.cs` ni `MWResampler.cs` salvo bugs.

## Estado
- [x] Cambios — `SFXCTL_Shifting` portado completo (también modula RPM/torque/volumen del motor), `MWShiftSound`:
  golpe de cambio (GEAR_MED_Lev3 en el M3), sweeteners > 7000 RPM de sonido, whine de reversa, pisotón de freno.
- [x] Turbo — `MWTurboSound` (CARSFX_Turbo). El M3 GTR no tiene turbo (TurboSND = default → el juego lo desactiva);
  probar con `make_sound.py ... --turbo turbo_sml1_00`. Silbido aproximado (módulo AEMS).
- [x] Nitro — `MWNitrousSound` (arranque/loop/cola deducidos de la forma de las muestras; purge aproximado).
- [x] Viento / rodadura — `MWWindSound` (capas supuestas), `MWRoadNoiseSound` (port completo de GenerateRoadNoise;
  siempre asfalto hasta que SimSurface tenga nombre).
- [x] Silbido de la caja recta (pedido del usuario, fuera de la lista original) — en el addon (2026-11-21) corre el
  **módulo CAR_TRANNY real** (`tools/aems_sim.py` + `MWAems.csx`): las dos muestras mezcladas según la velocidad,
  pitch 1,0 a ~60 km/h y 1,47 a 200 km/h, y durante el cambio una caída de ~3 dB con temblor (no silencio). Lo de antes
  (muestra 0 sola, pitch = Magnitude/600, silencio de 60 ms en el cambio) eran suposiciones. `MWTrannySound.cs` de
  `nfsmw_handling` quedó con la versión vieja. Falta que el usuario lo escuche (`previews/sonido/caja_*.wav`).
- [x] Capa AEMS (addon, 2026-11-25) — el módulo `Csis::CAR` real de `CAR_66_ENG_MB_EE.abk` corre en `MWAems.csx`
  (`CarSfxAemsEngine`), con las entradas de `SetEngineParams` de PC y la mezcla AEMS de `UpdateDualMixEng`; el corte
  (`UpdateVolumeRedlining`) ya baja GINSU y sube la muestra 7. Falta escucharlo (`previews/sonido/motor_aems_*.wav`).
  Antes: investigada, no portada: ver BITACORA "Dudas abiertas" 5. Los parámetros AEMSMix_*/AEMSVol están en el JSON y su
  mezcla sería la misma de `UpdateDualMixEng` (ya portada para GINSU), pero falta saber qué muestra y pitch elige el módulo x86 para cada RPM.
- [~] Chirrido real — `MWSkidSound` reescrito: entradas de CARSFX_Skids/SFXCTL_Wheel exactas; el módulo FX_SKID
  y el mezclador dinámico siguen aproximados (volumen = entrada del mezclador). Falta probarlo en el editor.
  Desde 2026-11-17 sus volúmenes (VOL_Fwd/Back/Side) y pitch salen del mezclador.
- [x] Mezclador dinámico (2026-11-17) — `tools/mixmap.py` → `Assets/data/sound/mixmap_*.json`; `MWMixShape.cs`,
  `MWMixMap.cs` (NFSMixMap/NFSMixMapState), `MWMixer.cs` (NFSMixMaster + SFXCTL_MasterVol/Physics/Shifting/Engine/
  HybridMotor/Tunnel/3D*). Todos los `DMIX = 0x7FFF` reemplazados por `GetDMixOutput` (motor GINSU, caja, cambios,
  freno, turbo, nitro, chirrido, rodadura, viento). Compila y corre en el editor; falta que el usuario lo escuche.
  Aproximaciones en BITACORA "Dudas abiertas" 5. `UseMixer` en MWEngineSound lo apaga para comparar.
  Validado contra el juego real con `tools/mw_live.py` + `MWMixReplay` (2026-11-18): maestros del auto ≈0,6 dB de error medio.
  Verificado contra el código de PC (Ghidra): corregida la interpolación de GetCurveOutput (`& 0x1E`), reverb y bASin
  desde tablas del exe. Módulos AEMS (código x86 dentro de cada .abk): `tools/aems_sim.py` los decodifica y emula, y `MWAems.csx`
  los corre en el addon. Hecho CAR_TRANNY; faltan FX_WIND, FX_SKID, FX_NITROUS, FX_TURBO_01, CAR_WHINE, CAR_SWTN,
  FX_SHIFTING_01. Hechos: CAR_TRANNY y la capa AEMS del motor.
- [~] Resto de módulos AEMS (2026-11-30) — FX_SHIFTING_01, CAR_SWTN, CAR_WHINE, FX_NITROUS, FX_PURGE, FX_WIND,
  FX_ROADNOISE y FX_SKID corren el módulo real (`aems_modules_<auto>.json`, `MWCarSound.NewModule`). Emulados en
  Python; **falta compilar y probar en el editor** (estaba cerrado) y que el usuario lo escuche. Turbo sin portar (el M3
  no tiene).
- [x] Addon .csx (2026-11-20) — `MWCarSound` + `MWSfxCtl`/`MWSndUtil`/`MWMixShape`/`MWMixMap`/`MWMixer`/`MWCarSfx` (.csx);
  probado en Play por script (valores de controladores, mezclador, cambios, nitro, derrape). Falta que el usuario lo
  escuche manejando y lo compare con el juego; WAV del motor del addon en `previews/sonido/addon_motor_*.wav`.
  Pendiente de red: en clientes que no son el host el motor no se simula (tarea 15), así que su sonido queda quieto.
- WAV de prueba: `previews/sonido/` (`tools/sound_previews.py`).
