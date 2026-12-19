---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [Assets/code/MWCarLights.csx]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 02: los destellos de los faros se separan del auto a alta velocidad

## Problema (lo vio el usuario, 2026-12-18)
Yendo rápido, las luces delanteras se separan de donde deberían estar, como si las fuera reposicionando un script en
bucle. Las traseras se ven siempre fijas en su lugar. Tienen que funcionar igual: pegadas al auto a cualquier velocidad.

**Dato del usuario (2026-12-18): se ve con la vista hacia atrás** (el `LookBack` de `MWChaseCamera`, que trae el addon):
la cámara queda mirando el frente del auto y ahí los faros se ven separados. Reproducir siempre con esa vista.
Con ella el atraso por velocidad va **hacia la cámara/desde la cámara**, así que además de la hipótesis de abajo hay que
mirar el orden contra la cámara: `SetupView()` lee `Scene.Camera` (posición y dirección) en `MWCarLights.OnUpdate`, pero
la cámara de persecución se acomoda después (`OnCameraPostSetup`); si los destellos usan la cámara del cuadro anterior,
el `ZBias` hacia la cámara, el tamaño según la distancia y el fundido por ángulo salen de una posición vieja, y con la vista
atrás (cámara delante del auto, que avanza hacia ella) ese error es grande.

## Lo que se sabe (revisado el código, sin probar en Play)
- No hay luces dinámicas (`SpotLight`/`PointLight`) en el auto: las "luces" son los **destellos** de `MWCarLights`
  (tarea 11). Delanteras y traseras salen del **mismo código**: `OnUpdate` → `RenderFlaresOnCar( pivot.WorldTransform )`
  → `FlareBatch.Add`, que cada cuadro hace `Terminate` de todas las partículas y `Emit` de nuevas en **coordenadas del
  mundo** (`ParticleEffect.LocalSpace = 0`).
- **Hipótesis principal:** la posición sale de `BodyPivot.WorldTransform` leída en `OnUpdate`, que puede ser la
  del cuadro anterior o la de antes de que el motor interpole el `Rigidbody` / dibuje el modelo. Así los destellos
  quedan atrasados `velocidad × dt` respecto de la carrocería (a 200 km/h y 60 FPS son ~0,9 m). Las traseras también se
  atrasan, pero con la cámara de persecución detrás ese corrimiento va casi en la línea de vista y no se nota; el de
  los faros sí (se ven sobre el capó o separados del frente). Por eso parecen distintas aunque el código sea el mismo.
- Otros sospechosos: la simulación propia del `ParticleEffect` (aunque `StartVelocity = 0` y `Damping = 0`) y el
  `ZBias` hacia la cámara de `eRenderLightFlare` (no depende de la velocidad, así que es menos probable).

## Qué hacer
1. Reproducir por script con la vista hacia atrás puesta (piso grande, auto a velocidad alta con `MWVehicle.OverrideControls`) y medir la distancia
   entre la posición de un destello y su marcador en el modelo **tal como se dibuja**; capturas de lado y de frente.
2. Arreglarlo para que el destello quede pegado al modelo dibujado. Opciones, de la más simple a la más cara:
   - emitir en espacio local del pivote (`LocalSpace = 1` con el objeto del efecto colgado de `BodyPivot`, posiciones
     locales);
   - dibujar más tarde en el cuadro (un callback antes de dibujar, como `OnPreRender`, si existe para componentes de
     script) o tomar la transformación interpolada que usa el modelo.
   Cuidado con la estela del nitro: usa las 3 últimas matrices **a propósito** (es del juego, `VehicleRenderConn::RenderFlares`),
   esa parte se tiene que seguir dibujando en el mundo.
3. Comprobar que no cambien los FPS (`smoke_test.py --fps`) y que en multijugador siga siendo local a cada cliente.

## Estado
- [x] Código revisado y causa probable anotada (2026-12-18)
- [ ] Reproducido y medido
- [ ] Arreglado y probado (BMW de la base; los autos aparte usan el código de la base, no hace falta regenerarlos)
- [ ] Probado por el usuario
