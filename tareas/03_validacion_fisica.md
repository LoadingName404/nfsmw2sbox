# Tarea 03: validar la física contra el juego real

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx"), `BITACORA.md` y `PLAN.md` (Fase 4).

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

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- La física que hay que validar ahora es la de `Assets/code/` (`EngineRacer.csx`, `SuspensionRacer.csx`, `Tire.csx`,
  `MWBody.csx`, `MWVehicle.csx`): misma lógica que `Code/MW`, pero con `Vector3` en vez de `V3` y clases en vez de
  structs (ver tarea 15). Si encuentras diferencias con el juego, corrige en los `.csx`.
- En Sandbox la frecuencia del paso fijo la pone el juego Sandbox (no nuestro `Physics.config` de 60 Hz); la
  simulación usa `Time.Delta`. Mídela en Play y compárala con el juego.
- Cada `OnFixedUpdate` tiene un tope de 10 M de instrucciones: no metas bucles grandes de análisis en el auto.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `Sim::GetTimeStep` (0x6E8DA0) devuelve `*(float *)(_mSystem + 0x1c)`: el paso es un valor de tiempo de ejecución.
  Buscar quién escribe ese campo (`Scheduler::*`, `Sim::*`, `RigidBody::DoIntegration`) para saber si es 1/60 fijo;
  o leerlo en vivo con el lector de memoria.
- `SuspensionRacer::Tire::ComputeLateralForce` (0x68E090) muestra el multiplicador de PC:
  `(float)*(int *)(PTR_DAT_008f8aa8 + 8)` → leer esa dirección en vivo para confirmar el 1.
- Para el lector de telemetría: las funciones de PC confirman los offsets reales de `SuspensionRacer`,
  `SuspensionRacer::Tire`, `EngineRacer` y `RigidBody` (los accesos `this + 0x..`). `tools/mw_live.py` ya lee
  memoria del juego y sirve de base.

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
