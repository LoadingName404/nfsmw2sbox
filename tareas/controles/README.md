# Controles y caja manual (tarea 18)

Lee primero `tareas/00_COMUN.md`, `BITACORA.md` y `tareas/15_addon_sandbox.md`. Cada archivo de esta carpeta es una
subtarea para un chat: *"lee tareas/controles/NN_xxx.md y empieza"*. Si aparece algo más, agrégalo aquí como subtarea.

## Objetivo
1. Una **página propia en el menú de Sandbox** (menú Q / utilidades) donde cada jugador cambia las teclas del auto.
2. En esa misma página, una opción **caja manual / automática** (sí/no). La caja manual se porta 1:1 de MW.

## La referencia: el addon de Junior
Un amigo del usuario ya lo hizo en su addon del avión (Workshop `3848484778`, instalado en
`C:\Program Files (x86)\Steam\steamapps\workshop\content\590830\3848484778\scripts\`). Leer **solo** estos tres:
- `juniorssettingspage.csx`: la página. Clase que hereda de `UtilityPage` con `[Icon]`, `[Title( "Config" )]`,
  `[Group( "Junior's Base" )]`, `[Order( 1000 )]`. Dentro, un `UISheet` con `Target = JuniorsControlsSettings.Instance` y
  `PropertyFilter = UISheet.PropertiesAndButtons`: Sandbox dibuja solo cada `[Property]` con su editor (los
  `ClientInput` salen con el selector de teclas del juego, `ClientInputControl`; los `bool` como interruptor; los
  `float` con `[Range]`/`[Step]`) y cada `[Button]`.
- `juniorscontrolssettings.csx`: el lado del menú. Cada propiedad lee y escribe un archivo de texto `clave=valor` en
  `FileSystem.Data` (`<id>.key`, `<id>.action`, `opt.<nombre>`), con valores por defecto por id. Botón "Reset All".
- `juniorscontrols.csx`: el lado del vehículo. Relee el mismo archivo como mucho una vez por segundo, con caché, y
  expone un `ClientInput` por acción. El vehículo usa `Instance.X.LocalDown()` / `LocalPressed()`.

Es código de otra persona: se usa como guía para escribir el nuestro, no se copia tal cual ni se edita su carpeta.

**Ojo:** esos scripts usan cosas que `00_COMUN.md` lista como prohibidas en `.csx`: `TryGetValue( out var )`,
`int.TryParse( out )`, propiedades `=>` y campos `static readonly` en clases nuevas. Puede que Breen haya cambiado o
que solo funcionen en esa forma. Verificarlo en el editor antes de copiar el patrón y anotar en `00_COMUN.md` lo que se
confirme.

## Cómo está hoy en nuestro addon
- **Teclas:** fijas en `MWSandboxCar` (`ClientInput` por propiedad: Forward, Backward, Left, Right, Jump = freno de
  mano, Run = nitro, SlotNext/SlotPrev = cambios, Reload = reiniciar, Use = bajarse). Se leen en el cliente del
  conductor con `LocalDown`/`LocalPressed` (`ReadDriverInput`, `TryLeave`). La cámara lee aparte `Input.Pressed(
  ChangeCameraAction )` (cambiar cámara, B en Sandbox) e `Input.Down( LookBackAction )` (`MWChaseCamera` ≈ 211). El
  camino viejo `MWVehicle.ReadInput` (`ReadLocalInput`, apagado en el addon) también tiene teclas fijas.
- **Caja:** `MWVehicle.AutomaticShift` (propiedad del prefab, `true`) → `VehicleContext.AutomaticShift` →
  `EngineRacer` (≈ 542: `if ( _vehicle.AutomaticShift ) AutoShift();`). `MWVehicle.Shift( ±1 )` con automática llama a
  `Engine.SportShift`. El HUD ya tiene la luz de cambio (potencial) y se probó en manual (tarea 08).
- **Red:** el conductor simula su auto en su propia PC (tarea 17). Las teclas y la caja son **del jugador que maneja**
  (su archivo local); no hace falta mandarlas a nadie. Los demás ven la marcha por `MWNetState`.

## Subtareas (en orden)
| Archivo | Qué | Toca |
|---|---|---|
| [01_pagina_ajustes.md](01_pagina_ajustes.md) | Página en el menú de Sandbox y guardado de ajustes por jugador | nuevos `MWSettingsPage.csx`, `MWControlsSettings.csx`, `MWControls.csx` |
| [02_controles_reasignables.md](02_controles_reasignables.md) | Que el auto y la cámara lean las teclas de los ajustes | `MWSandboxCar`, `MWChaseCamera` |
| [03_caja_manual.md](03_caja_manual.md) | Caja manual 1:1 de MW y el interruptor en la página | `MWVehicle`, `EngineRacer`, `MWSandboxCar` |

La 01 va primero (las otras dos dependen de ella). La 02 y la 03 tocan `MWSandboxCar`: mejor una después de la otra.
Se cruza con la tarea 13 (gamepad): los gatillos y el stick llegan por `Player.ActionAmounts` y no deben romperse.

## Cómo probar
En el editor (Play) se ve la página del menú y se puede cambiar una tecla y manejar. Además, el usuario lo prueba en
el juego real con el addon publicado (lo publica él), y con otro jugador para confirmar que los ajustes de uno no
cambian los del otro.

## Estado
- [x] 01 página de ajustes (hecha en el editor; falta probarla en el juego real)
- [x] 02 controles reasignables (hecha en el editor; falta manejar con teclas cambiadas y con mando en el juego real)
- [x] 03 caja manual (hecha en el editor; falta probarla en el juego real)
