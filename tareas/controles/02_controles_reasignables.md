# 02: controles reasignables

Lee `tareas/controles/README.md`. Necesita la 01.

## Objetivo
Que todas las teclas del auto salgan de los ajustes del jugador (`MWControls`), no de valores fijos.

## Acciones (las de hoy, con su tecla por defecto en Sandbox)
| Acción | Hoy | Dónde se lee |
|---|---|---|
| Acelerar | `Forward` (W) | `MWSandboxCar.ReadDriverInput` (con `Player.ActionAmounts` para el gatillo) |
| Frenar / reversa | `Backward` (S) | ídem |
| Izquierda / derecha | `Left` / `Right` (A/D) | ídem (stick por `ActionAmounts`) |
| Freno de mano | `Jump` (Espacio) | ídem |
| Nitro | `Run` (Shift) | ídem |
| Subir / bajar marcha | `SlotNext` / `SlotPrev` (rueda) | ídem → `MWVehicle.Shift` |
| Reaparecer | `Reload` (R) | ídem → `MWVehicle.ResetVehicle` |
| Bajarse | `Use` (E) | `MWSandboxCar.TryLeave` |
| Cambiar cámara | `ChangeCameraAction` (B) | `MWChaseCamera` ≈ 211 (`Input.Pressed`) |
| Mirar atrás | `LookBackAction` | `MWChaseCamera` ≈ 212 (`Input.Down`) |

## Qué hacer
1. `MWSandboxCar` y `MWChaseCamera` leen las teclas de `MWControls.Instance` (en el cliente del conductor, que es
   donde se leen hoy). Las propiedades `ClientInput` del prefab pueden quedar como valores por defecto o desaparecer
   (decidir con la 01).
2. Cámara: pasar a `ClientInput.LocalPressed`/`LocalDown` como el resto, para que acepte tecla propia o acción.
3. Que el gamepad siga funcionando (`Player.ActionAmounts`, `MWSandboxCar.Analog`): si el jugador cambia la tecla a una
   tecla suelta, el valor es 1; si la deja en una acción, se sigue usando lo analógico. Coordinar con la tarea 13.
4. Bajarse: ojo con que la tecla de bajarse no choque con la de subirse de Sandbox (`Use`), que no es nuestra.
5. Teclas repetidas en dos acciones: avisar en la página (o al menos no romper nada).
6. `MWVehicle.ReadInput` (camino viejo, `ReadLocalInput`): dejarlo o que lea lo mismo; no se usa en el addon.

## Qué debe probar el usuario
Cambiar cada acción a otra tecla (y una a una tecla suelta, por ejemplo `Q`), manejar y comprobar que responde; volver
a los valores por defecto. Con mando: que gatillos y stick sigan siendo progresivos.

## Estado
- [x] Auto y cámara leen de `MWControls` (2026-12-03). `MWSandboxCar` sin sus propiedades `ClientInput`,
  `MWChaseCamera` sin `ChangeCameraAction`/`LookBackAction` (quitadas también del prefab). Los valores por defecto
  viven solo en `MWControls`. Cámara con `LocalPressed`/`LocalDown`.
- [x] Teclas repetidas: no se bloquean; la página muestra "Same key: …" (`MWControls.Duplicates`, compara también la
  tecla que Sandbox tiene en cada acción).
- [x] Bajarse: se mantiene la espera de 0,5 s tras sentarse. Duda: la tecla de usar de Sandbox quizá también baje
  aunque "Exit Car" esté en otra tecla (no es nuestra). Ver BITACORA, pendiente 17.
- `MWVehicle.ReadInput` (camino viejo) queda igual, con teclas fijas: no se usa en el addon.
- [x] Probado en el editor (Play), por script: el auto y la cámara cargan las asignaciones del archivo y la página avisa.
- [ ] Gamepad sigue funcionando (el código no cambió: con una acción de Sandbox sigue usando `ActionAmounts`; falta
  probarlo con mando)
- [ ] Probado en el juego real
