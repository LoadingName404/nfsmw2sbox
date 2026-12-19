---
modelo: sonnet
esfuerzo: high
depende: []
toca: [Assets/code/MWSandboxCar.csx (ReadDriverInput, Analog), Assets/code/MWControls.csx (valores por defecto), ProjectSettings/Input.config]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 08: manejar con mando (RT acelera, LT frena)

## Problema (lo vio el usuario, 2026-12-19)
Con mando, en el juego real (Sandbox) solo sirven:
- **B**: reiniciar el auto
- **X**: subirse y bajarse
- **A**: freno de mano
- **Y**: mirar atrás

Nada más funciona. Acelerar, frenar y doblar no responden bien, y casi no quedan botones libres porque Sandbox ya usa
la mayoría. **Lo que se quiere:** RT (gatillo derecho) para acelerar y LT (gatillo izquierdo) para frenar, progresivos;
doblar con el stick izquierdo (progresivo); **cambios con la cruceta: izquierda baja de marcha, derecha sube**
(son los únicos botones libres, dice el usuario); el resto como está.

## Lo que se sabe (revisado el código, sin probar con mando)
- Los controles del auto no tienen teclas propias: cada acción (`MWControls.Ids`) apunta a una **acción de Sandbox**
  (`MWControls.DefaultAction`): Gas → `Forward`, Brake → `Backward`, SteerLeft/Right → `Left`/`Right`,
  Handbrake → `Jump`, Nitro → `Run`, cambios → `SlotNext`/`SlotPrev`, Reset → `Reload`, bajarse → `Use`,
  cámara → `View`, mirar atrás → `Duck`. Los cambios hoy van a `SlotNext`/`SlotPrev` (en el `Input.config` del addon: los
  bumpers del mando); la cruceta izquierda/derecha es `Slot1`/`Slot2` (`DpadWest`/`DpadEast`) en ese archivo: confirmar
  en el de Sandbox. El jugador las cambia en la página de controles (`MWControlsSettings`).
- `MWSandboxCar.Analog` toma cuánto se aprieta de `Player.ActionAmounts` (tarea 13). Pero `Forward`/`Backward`/
  `Left`/`Right` **no tienen botón de mando**: en el mando el movimiento es el stick (`Input.AnalogMove`), no una
  acción, así que acelerar/frenar/doblar no llegan.
- `ProjectSettings/Input.config` del addon es la copia de cuando se creó el proyecto (tarea 15, 2026-11-20). Ahí
  Duck = B, Reload = X, Use = Y, y lo que vio el usuario no coincide (B reinicia, X baja, Y mira atrás): **el juego
  usa la configuración de Sandbox, no la del addon** (comprobarlo). Ese archivo solo vale en el editor del addon:
  alinearlo con el de Sandbox o anotar que no se usa.

## Qué hacer
1. Leer la configuración de entrada real de Sandbox (su `Input.config` en el paquete, ver 00_COMUN para leer el
   código de Sandbox) y qué acciones tienen RT, LT y el stick: hoy RT = `Attack1`, LT = `Attack2`.
2. Leer el estado del mando directamente: `Input.UsingController`, `Input.GetAnalog( InputAnalog.RightTrigger /
   LeftTrigger / LeftStickX )` o `Input.AnalogMove` (ver qué existe en `.csx`). Con mando: Gas = RT, Brake = LT,
   Steering = stick izquierdo X (con una zona muerta chica), sumado a lo que den las acciones del teclado (que siga
   andando igual). Cambios: cruceta izquierda = bajar, derecha = subir (leer el botón del mando directamente o usar la acción
   de Sandbox que tenga la cruceta), sin quitar las teclas de siempre. Ojo: al manejar, `Attack1`/`Attack2` no deben disparar nada del jugador (arma/herramienta): ver si
   Sandbox ya los ignora con el jugador sentado.
3. Que la página de controles muestre lo del mando (texto "RT / LT / stick izquierdo") y, si es fácil, que se pueda
   elegir la acción de mando igual que las teclas.
4. Probar con mando en el editor y en Sandbox: acelerar/frenar progresivo, reversa con LT, doblar progresivo,
   freno de mano, nitro, cambios con la cruceta (caja manual), reiniciar, bajarse, mirar atrás. Multijugador: lo lee el cliente del conductor
   (`ReadDriverInput`), igual que hoy.

## Estado
- [x] Anotado y revisado el código (2026-12-19)
- [ ] Configuración de Sandbox leída (qué es RT/LT/stick)
- [ ] Gatillos, stick y cruceta (cambios) leídos y aplicados
- [ ] Página de controles actualizada
- [ ] Probado con mando por el usuario
