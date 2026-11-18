# Tarea 08: HUD

Lee primero `tareas/00_COMUN.md` y `BITACORA.md`.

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

## Cuidado
Local al jugador que maneja. Las texturas de MW se reemplazarán antes de publicar: que sean fáciles de cambiar.

## Archivos
`Code/UI/MWHud.razor` (+ `.scss`), texturas en `Assets/mw/textures/hud/`.

## Estado
- [ ] Velocímetro
- [ ] Tacómetro
- [ ] Marcha
- [ ] Nitro
