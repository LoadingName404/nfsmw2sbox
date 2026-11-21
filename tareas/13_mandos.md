# Tarea 13: mandos (gamepad) y vibración

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

## Objetivo
Manejar con gamepad como en MW: gatillos analógicos para gas y freno, stick con la zona muerta y la curva del juego,
botones de freno de mano, nitro, cambio de cámara y cambios manuales; y vibración como el juego.

## Contexto
- Hoy: teclado → `InputControls` en `MWVehicle.cs` (W/S, A/D, Espacio, Shift, R, rueda del ratón).
- Juego: `Physics/Behaviors/PInput.cpp` (filtros y ayudas de dirección, ya portado), `Input/` (`ActionData.h`,
  `IFeedBack.h`), `Misc/Rumble.cpp` (vibración), `Sim/Entities/LocalPlayer.cpp`.
- s&box: entrada analógica (`Input.AnalogMove`, gatillos), acciones en `ProjectSettings/Input.config`, vibración del
  mando. Verificar los nombres exactos en `Sandbox.Engine.xml`; no adivinar.

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- La entrada ya no la lee `MWVehicle`: en Sandbox la da el asiento. `MWSandboxCar.csx` implementa
  `IPlayerControllable` y lee propiedades `ClientInput` (`Forward`, `Back`, `Left`, `Right`, `Handbrake` = Jump,
  `Nitro` = Run, `ShiftUp`/`ShiftDown` = rueda, `ResetCar` = Reload); el `ControlSystem` de Sandbox las llama en el
  host con las teclas del conductor. `ClientInput.GetAnalog()` ya da valores analógicos: revisar gatillos/stick ahí.
- Verificar qué API de vibración existe en `.csx` antes de diseñar.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `ActionQueue::*` (`FetchCurrentValues`, `GetAction`), `InputDevice::*`, y lo que haya con `Rumble`/`FeedBack`
  en el índice (intensidad y duración de la vibración por evento). `PInput::*` para comparar con `PInput.cs`.

## Cuidado
No romper el teclado. Las acciones nuevas deben quedar configurables en `Input.config`.

## Estado
- [ ] Gatillos y stick
- [ ] Botones
- [ ] Vibración
