# 06: luces, humo de escape y llamas en todos los clientes

Lee `tareas/multijugador/README.md` y `tareas/11_efectos_auto.md`. Hacer después de la 01 (puede que con eso ya se
vean).

## Síntoma
Como cliente no se ven: faros, luces traseras (encendidas, freno, reversa), humo del escape ni llamas (nitro y
cambios). Sí se ven humo de neumáticos y marcas.

## Cómo está
- `MWCarLights` y `MWExhaustFx`: el dueño (`!IsProxy`) copia freno, reversa, nitro y blowoff a `[Sync]`
  (`NetBrake`, `NetReverse`, `NetNos`, `NetBlowoff`) y **cada cliente dibuja** con su cámara.
- Dibujan sobre `CarModel.BodyPivot` (ver 01) y con `Scene.Camera`.
- `MWCarLights` no dibuja si `ChaseCamera.HidingCar` (cámara de paragolpes del conductor local).
- La textura de freno del modelo usa `MWCarLights.NetBrake` (`MWCarModel`).

## Qué hacer
1. Después de la 01, probar de nuevo. Si siguen sin verse, revisar en un cliente: `pivot`, `_cam`, `FlaresDrawn`,
   que los objetos `fx_*` existan y que lleguen los `[Sync]`.
2. Faros y traseras encendidas no dependen de la red (siempre encendidos): si no se ven, el problema es de dibujo
   (pivot/cámara), no de datos.
3. Considerar pasar freno/reversa/nitro/cambio a `MWNetState` para tener un solo lugar con el estado de red (cuidado:
   `MWCarModel` y el escape los leen).
4. Revisar que `HidingCar` sea solo del cliente que maneja (no debe apagar los flares de los demás).

## Qué debe probar el usuario
Desde afuera, a otro jugador: faros y traseras encendidos, freno, reversa, llamas con nitro y al cambiar, humo del
escape y la estela de las traseras con nitro. Y lo mismo en su propio auto siendo cliente.

## Estado (2026-12-01)
- [x] Revisado tras la 01: con el pivote y los `fx_*` locales (01), lo que quedaba era el estado. Faros y traseras no
  dependen de la red; freno, reversa, nitro y blowoff venían de `[Sync]` propios de cada componente, duplicando lo que
  ya manda `MWNetState`.
- [x] Arreglado (punto 3): fuera `NetBrake/NetReverse/NetNos` (`MWCarLights`) y `NetNos/NetBlowoff` (`MWExhaustFx`).
  Cada cliente lee el motor y los controles (el dueño por la simulación; los demás por `MWNetState.ApplyTo` /
  `ApplyParked`: `Brake`, `Gear`, `NosOn`) y el blowoff de `MWBodyMotion.Shifting`, que cada cliente calcula del cambio
  de marcha recibido. Quedan de solo lectura `MWCarLights.BrakeOn/ReverseOn/NosOn` (`MWCarModel` usa `BrakeOn` para
  la textura de freno) y `MWExhaustFx.NosOn/BlowoffOn`.
- [x] `HidingCar` (punto 4): solo lo pone la `MWChaseCamera` del auto propio cuando corre (`RunCamera = IsLocalDriver`
  en `MWSandboxCar`); la de un auto ajeno no corre y queda en falso: no apaga sus flares.
- [x] Probado en el editor como host con `MWVehicle.DebugAsProxy` (camino del proxy, valores escritos en `MWNetState`):
  freno+reversa+nitro → `BrakeOn/ReverseOn/NosOn` y 6/6 flares, escape emitiendo; cambio 2→3 con `LinVel` 20 m/s →
  `BlowoffOn` 0,28 s; en reposo 4/6 flares (faros y traseras). Captura: se ven freno y reversa.
- [ ] Probado con dos jugadores
