# 07: sonido de los autos de otros (como los autos de IA de MW)

Lee `tareas/multijugador/README.md`, `05_sonido_por_cliente.md` y `tareas/02_sonido.md`. Lo puede tomar el chat de
sonido (tarea 02).

## Por qué
Desde la 05, un auto ajeno corre el sonido del auto del jugador **sin el mezclador** (APROXIMACIÓN). En MW los otros
autos no usan ese camino: son `EAXAITunerCar` (`EAXAITunerCar.cpp`), con su gestor `CSTATEMGR_AICar`, `SFXCTL_AIPhysics`
(`SFXCTL_Physics.cpp`), su lógica en `SFXCTL_Engine`/`SFXCTL_AccelTrans` (`m_eStateType == eMM_AIRACECAR`), el woosh al
pasar cerca (`UpdatAIDriveBy`, `AI_WOOSH_DIST`) y sus propios canales en el mezclador (`eMM_AIRACECAR`, `NFSMixMap.cpp`).

Además es caro: en el editor, con 4 autos ajenos cerca el cuadro sube a ~29 ms y con 8 a ~59 ms; casi todo es el
intérprete de módulos AEMS (`MWAems.csx`, 50 Hz por módulo, ~7 módulos por auto).

## Qué hacer
1. Ver en el decomp y en `re/speed_decomp/` qué SFX objetos y controladores arma MW para un `EAXAITunerCar` (patrones de
   `STATE_Base`/registro) y qué entradas/salidas del mezclador usa `eMM_AIRACECAR`.
2. Portar ese camino para los autos ajenos (mismos datos de `MWNetState`), con el mezclador si el mapa de IA lo permite
   sin el costo del de jugador.
3. Abaratar AEMS en `.csx` si hace falta (menos módulos en autos ajenos si MW no los tiene, o el intérprete). Nota del usuario: solo hacerlo si es asi en el NFSMW original
4. Medir como en la 05 (script de costo: N autos con `HasDriver` y `MWSandboxCar` apagado) y revisar
   `RemoteMaxDistance` / `MaxTicksPerUpdate`.

## Estado (2026-12-01)
- [x] 1. Camino de MW (PC + decomp): en MW el rival online es `CONTEXT_AIRACER` (`SoundRacer::Construct`: todo auto sin
  conductor humano local). `CSTATEMGR_AICar` crea hasta 4 `EAXAITunerCar` con SFX 0x91 (`CARSFX_AEMSEngine`, `Turbo`,
  `Skids`) o 0x92 con GINSU (`CARSFX_SingleGinsuEng`, si hacen falta menos de 3 motores) y controladores
  `SFXCTL_AIPhysics`, `Wheel`, `AIShifting`, `AccelTrans` (no corre en IA), `Engine`, `HybridMotor` (solo GINSU),
  `Tunnel`, `3DCarPos`. Conecta autos a menos de 135 m de la cámara. `UpdatAIDriveBy` (woosh) solo lo llaman
  `EAXCopCar`/`EAXTruck`: los rivales no tienen woosh. Mezclador: estado `eMM_AIRACECAR` (3D "AI Car Pos" 8–130 m).
- [x] 2. Portado: `MWSndAI.csx` (`SndAITrigger`, `SndAIStateManager`, `SfxAIPhysics`: RPM y marcha inventadas con la
  velocidad, como en MW), `MWAiCarSound.csx` (`CSTATEMGR_AICar` + mezclador eMM_MAIN/eMM_AIRACECAR, objeto local creado
  en ejecución), modo IA en `MWCarSound` (`RemoteAsAICar`, por defecto sí; apagado = camino de la 05), `MWMixer` con
  instancias de IA y sin auto propio, `CarSfxAiAemsEngine`, `SfxEngine.IsAI`. Detalle y aproximaciones en BITACORA.
- [x] 3. AEMS: menos módulos porque MW tiene menos (motor + chirrido; sin caja, cambios, sweeteners, nitro, viento ni
  rodadura). El intérprete no se tocó.
- [x] 4. Medido (editor, host, `DebugAsProxy`, autos ajenos andando; 13,3 ms sin autos): 1 auto 13,9 ms (antes 14,1),
  4 autos 21,5 ms (antes 25,8), 8 autos 22,8 ms (antes 59,1; suenan 4). `RemoteMaxDistance` ya no se usa en el camino
  nuevo (lo reemplaza la distancia de conexión de MW, 135 m); `MaxTicksPerUpdate` = 3 también en el gestor.
- [ ] Probado con dos jugadores.

### Qué tiene que probar el usuario
- **Como espectador** (otro jugador maneja): el auto ajeno suena más bajo que el propio y se apaga del todo a ~130 m (se
  desconecta a 135 m). La RPM ya **no** sigue al motor del otro: sube y cambia sola según cómo acelera el auto (como los
  rivales de IA en MW); al frenar fuerte baja a ~4000. Sin nitro, viento, rodadura ni golpes de cambio en autos ajenos;
  sí chirrido. Con 1-2 autos ajenos suena la grabación GINSU + AEMS; con 3 o más, solo AEMS (más "sintético").
- Al subirse alguien, su auto puede acelerar en vacío ~1 s (estado inicial ACCEL de MW).
- Comparar con un rival de IA en MW: volumen a distancia, Doppler al pasar, cambios.
- Si algo no convence, `MWCarSound.RemoteAsAICar = false` en el prefab vuelve al sonido completo de la 05.
