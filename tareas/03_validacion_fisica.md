# Tarea 03: validar la física contra el juego real

Lee primero `tareas/00_COMUN.md`, `BITACORA.md` y `PLAN.md` (Fase 4).

## Objetivo
Medir el juego original mientras corre y compararlo con s&box, para confirmar lo supuesto y corregir diferencias.

## Pasos
1. **Lector de telemetría externo** (`tools/telemetry/`, app C# de consola o Python con `ctypes`). Abre el proceso
   `speed.exe` de la copia limpia **solo lectura** (`OpenProcess` + `ReadProcessMemory`), sin inyectar ni
   modificar nada. Guarda por frame en CSV: tiempo, velocidad, RPM, marcha, acelerador/freno/dirección, slip y
   carga por rueda, velocidad de guiñada, posición.
   - Direcciones: `nfsmw-main/config/SPEED_EXE_1_3/symbols.json` (lista `names`, campo `addr`). Encontrar el
     vehículo del jugador (`PVehicle`, `SuspensionRacer`, `EngineRacer`) y seguir punteros con los offsets de los
     `.h` del decomp (comentarios `// offset 0x..`).
2. **Confirmar:**
   - El paso de simulación (se asume 60 Hz).
   - `pLatForceMultipliers[2]` en `0x8F8A98+8` con el juego corriendo (en disco vale -2; se asume 1).
3. **Maniobras.** El usuario maneja en el juego; tú le das la lista exacta: aceleración 0–máx en recta, frenada
   desde 150 km/h, curva a radio constante, freno de mano, cambios. Las mismas en s&box reproduciendo el input
   grabado con `OverrideControls`.
4. **Comparar** curvas (gráfico PNG en `previews/` o tabla) y corregir el port. Si la diferencia viene de la
   integración, ver la decisión 4 de PLAN.md (integrador propio).

## Cuidado
- Medir con la copia limpia (`nfsmw original compiled/speed.exe`, 1.3 sin SecuROM), no con la instalación con mods.
- No escribir en la memoria del juego.
- Pendientes de física de BITACORA (dimensiones, `MaxInductedTorque`) se pueden cerrar aquí.

## Archivos
`tools/telemetry/*`, gráficos en `previews/`. Correcciones en `Code/MW/` (física), documentadas una por una.

## Estado
- [ ] Lector de telemetría
- [ ] 60 Hz confirmado
- [ ] pLatForceMultipliers confirmado
- [ ] Maniobras comparadas
- [ ] Ajustes aplicados
