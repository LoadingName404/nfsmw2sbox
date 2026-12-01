# 05: sonido calculado en cada cliente

Lee `tareas/multijugador/README.md` y `tareas/02_sonido.md`. Coordinar con el chat de sonido (tarea 02): toca
`MWCarSound`, `MWCarSfx`, `MWAems`, `MWMixer`.

## Lo que quiere el usuario
- El sistema de sonido del auto **arranca solo cuando hay alguien adentro** y se apaga al bajarse.
- Cada cliente calcula el sonido él mismo; el host no calcula ni manda sonido de nadie.
- Para los autos de otros, cada cliente recibe **datos** (velocidad, marcha, RPM, acelerador, nitro, derrape…) y con eso
  corre los mismos controladores; nunca recibe audio ni "qué reproducir".

## Cómo está
- `MWCarSound` corre en todos los clientes siempre que exista el auto (también vacío): 2D para quien maneja, 3D para los
  demás. En los que no simulan, lee los objetos de simulación que llena `MWNetState.ApplyTo`.
- El usuario confirma que hoy se escucha su auto y el de los demás.

## Qué hacer
1. Apagar `MWCarSound` (y sus voces, `MWCollisionSound`) mientras el asiento esté vacío; arrancar limpio al subirse
   (sin cola de sonidos viejos).
2. Listar qué lee el sonido de la simulación (`SfxPhysics`, `SfxShifting`, `SfxEngine`, CARSFX_*, mezclador) y
   asegurarse de que `MWNetState` manda solo eso (con la 03 se saca la suspensión: revisar rodadura y chirrido, que usan
   ruedas en el suelo y deslizamiento).
3. Revisar el costo: con varios autos ocupados, cada cliente corre el sonido completo de cada uno (tope de 10 M de
   instrucciones por llamada). Si hace falta, versión simple para autos lejanos y marcarla `APROXIMACIÓN:`.
4. Eventos que hoy salen del host por RPC (golpes de choque, `MWCollisionFx`) siguen viniendo del que simula: confirmar.

## Qué debe probar el usuario
Auto vacío: no suena. Subirse: arranca el motor. Mirar y escuchar a otro jugador acelerar, cambiar, derrapar y usar
nitro, de cerca y de lejos; bajarse: el sonido se corta.

## Estado (2026-12-01)
- [x] Apagado sin conductor: `MWCarSound` mira `MWVehicle.HasDriver` (todos los clientes). Sin conductor, `Shutdown` corta
  todas las voces (GINSU, CARSFX, módulos AEMS) y `MWCollisionSound.StopAll` suelta golpes y roce; los golpes que lleguen
  con el sonido apagado se ignoran. Al subirse `Init` rearma todo de cero (estado reiniciado, JSON en caché). Probado
  en el editor (host): vacío `IsRunning=False`; sentado arranca; bajado se apaga; al volver a subir `RunningTime` empieza en 0.
- [x] Datos mínimos: el sonido lee motor (RPM, marcha, NOS y su carga), gas y freno, velocidad, y por rueda
  deslizamiento, velocidad lateral, MaxSlip, en el suelo y carga (estas dos del trazo local de la 03), dirección
  delantera y tracción. Faltaba la **tracción** (la rodadura sube volumen y pitch con ella; en el auto ajeno
  `Tire.Traction` queda en 0 para que el giro recibido se use tal cual): nuevo `Trac0..3` en `MWNetState`, que
  `MWCarSound.WheelTraction` lee en los autos ajenos. Lo demás de `MWNetState` (Throttle, Shifting, Psi, HandBrake,
  Steering, AngVel, Av) no lo usa el sonido pero sí HUD, luces, carrocería, ruedas y la simulación al cambiar de dueño:
  no se sacó.
- [x] Costo revisado (editor como host, 13,3 ms/cuadro sin autos, autos "ocupados" por script):
  - Antes: 1 auto cabe; 2 autos 32 ms; 4 autos 211 ms; 8 autos ~470 ms. El mezclador es lo más caro, después los
    módulos AEMS. Con 8 autos se iba en espiral: el bucle de recuperación hacía hasta 15 pasos de 60 Hz por cuadro.
  - Cambios (`APROXIMACIÓN:` en el código): tope `MaxTicksPerUpdate` = 3 pasos por cuadro; un auto ajeno corre sin
    mezclador (el portado es el del auto del jugador, `eMM_PLAYERCAR`; en MW los otros autos son `EAXAITunerCar`); se
    apaga a más de `RemoteMaxDistance` = 150 m de la cámara (vuelve a 135 m).
  - Después: 2 ajenos 13,4 ms, 4 ajenos 29 ms, 8 ajenos 59 ms (16 ms con los AEMS apagados). Sigue caro con muchos
    autos cerca: ver `07_sonido_autos_ajenos.md`.
- [x] Choques: los golpes vienen de quien simula (RPC `[Rpc.Broadcast]` de `MWCollisionFx`, detectados solo donde
  `!IsProxy`, es decir el conductor) y el roce por sus `[Sync]`. Confirmado en el código; el comentario de cabecera de
  `MWCollisionFx` todavía dice "host".
- [ ] Probado con dos jugadores.

### Qué tiene que probar el usuario
- **Como conductor** (cliente o host): auto vacío no suena; al subirse arranca el ralentí; al bajarse se corta todo (sin
  colas de cambios, chirridos ni nitro). Bajarse y volver a subir varias veces seguidas.
- **Como espectador**: otro jugador acelera, cambia, derrapa y usa nitro, de cerca y a 100-150 m; a más de 150 m deja
  de sonar y vuelve al acercarse. Comparar con su propio auto: el ajeno suena sin el mezclador (puede sonar distinto
  en volumen y en el balance de capas). La rodadura del ajeno ya no debería sonar más grave que la del propio.
- Con 3-4 jugadores manejando cerca, mirar los FPS.
