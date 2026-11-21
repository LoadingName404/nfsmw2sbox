# Tarea 08: HUD

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

## Objetivo
HUD de conducción al estilo MW: velocímetro, tacómetro con zona roja, marcha y barra de nitro (y medidor de turbo
si el auto lo tiene). Sin speedbreaker (descartado: s&box es multijugador).

## Contexto
- Juego: `Frontend/HUD/` (`FEPkg_Hud.cpp`, `FeNitrousGauge.cpp`, `FeEngineTempGauge.cpp`; buscar el tacómetro y el
  velocímetro ahí). Texturas del HUD en `FRONTEND/` del juego (paquetes TPK; `tools/tpk.py` las exporta).
  Las pantallas FEng (`FEng/`) sirven como referencia de posiciones.
- Hoy existe el HUD de depuración de `MWVehicle` (`ShowDebug`): no tocarlo, el HUD nuevo va aparte.
- s&box: UI con Razor (`PanelComponent`, `.razor` + `.scss`). Ver la skill del motor.
- Datos: `Vehicle.SpeedKph`, `Vehicle.Engine` (RPM, marcha, redline, nitro).

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- Verificar primero qué se puede hacer en `.csx`: los addons no llevan C# compilado ni Razor (`.razor`). Opciones a
  probar: `DebugOverlay.ScreenText` (funciona), un `ScreenPanel` con paneles creados por código desde un `.csx`, o
  ActionGraph. El HUD es local del conductor (`MWSandboxCar.IsLocalDriver`).
- Datos: `MWVehicle.Engine` (RPM, CurrentGear, NOSCapacity), `MWVehicle.SpeedKph`.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `POGauges::Act` / `POGauges::Draw` (dibujo de los medidores), `ISpeedometer`, `ITachometer`,
  `ITachometerDrag`, y lo que encuentres con `Gauge`, `Nitrous`, `Tach` en el índice: de ahí salen escalas,
  rangos y suavizado de las agujas.

## Cuidado
Local al jugador que maneja. Las texturas de MW se reemplazarán antes de publicar: que sean fáciles de cambiar.

## Archivos
`Code/UI/MWHud.razor` (+ `.scss`), texturas en `Assets/mw/textures/hud/`.

## Estado
Hecho el 2026-11-20 en el addon: `Assets/code/MWHud.csx` (PanelComponent en el hijo "Hud" del prefab, sin Razor ni
HudPainter, que no existen en `.csx`), datos con `tools/make_hud.py` (+ `tools/feng.py`), texturas en
`Assets/mw/textures/hud/`. Detalle y aproximaciones en BITACORA (sección HUD).
- [x] Velocímetro (km/h o mph, propiedad `Metric`)
- [x] Tacómetro con zona roja (multiimagen compuesta en CPU)
- [x] Marcha y luz de cambio
- [x] Nitro (barra + ícono con sus scripts FEng)
- [x] Turbo (solo si el auto tiene; el M3 no: sin probar en pantalla)
- [ ] Probar con un conductor que no sea el host; fuente TAC_NUMBERS (no portada).
