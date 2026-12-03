# 03: caja manual como en MW

Lee `tareas/controles/README.md`. Necesita la 01 (el interruptor) y conviene después de la 02.

## Objetivo
Opción **Caja manual** en la página de ajustes. Con ella, el auto se maneja como en MW con transmisión manual.
**Portar 1:1**: buscar en el decomp y en el código de PC qué cambia el juego con la caja manual y traducirlo; nada
"a ojo". Lo que no se pueda portar va marcado `APROXIMACIÓN:` y en BITACORA.

## Cómo está
- `VehicleContext.AutomaticShift` (de `MWVehicle.AutomaticShift`, fijo `true` en el prefab) → `EngineRacer` solo llama a
  `AutoShift()` si es automática (≈ 542).
- `MWVehicle.Shift( dir )` (≈ 544): con automática usa `Engine.SportShift`; revisar qué hace con manual.
- El HUD ya muestra el potencial de cambio (luz de cambio, cambio perfecto) y se probó en manual (tarea 08).
- `InputPlayer::DoAutoReverse` está portado en `MWVehicle.ReadInput`.

## Qué buscar en el juego
En `nfsmw-main/src/Speed/Indep/Src/` y en `re/speed_decomp/` (Ghidra):
- De dónde sale la opción: `PlayerSettings` / `IPlayer::GetSettings` (`Transmission`, `AutomaticShift` o
  `GetTransmissionType`) y cómo llega a `EngineRacer` (`IVehicle`/`ITransmission`).
- `EngineRacer`: `DoShifting`, `AutoShift`, `Shift`, `SportShift`, `GetShiftPotential`, cambio perfecto
  (`ShiftPotential.Perfect`) y fallido (`Miss`, `E_MISS_SHIFT`), y qué pasa en manual al llegar al corte.
- `InputPlayer`: teclas de subir y bajar marcha, y **la reversa en manual** (si `DoAutoReverse` sigue valiendo o hay
  que bajar de 1.ª a reversa).
- Otros efectos del modo manual: sonido de cambio (`SFXCTL_Shifting`), cámara (tirón al cambiar), llamas al cambiar
  (`CF_BLOWOFF`, tarea 11), luz de cambio del HUD.

## Qué hacer
1. Leer `MWControls.ManualTransmission` (local del conductor) y pasarlo a `MWVehicle.AutomaticShift` / `Context`
   **en el cliente del conductor**, que es el que simula. Al cambiar de dueño se toma el ajuste del nuevo conductor.
   Los demás clientes no lo necesitan.
2. Portar lo que falte del modo manual según lo encontrado arriba (`MWVehicle.Shift`, `EngineRacer`, reversa).
3. Que cambiar el ajuste en medio de un manejo funcione (o que se aplique al subirse, si el juego no lo permite en
   carrera; anotarlo).
4. Actualizar la descripción del Workshop: ya no diría "todavía no está la opción de caja manual".

## Qué debe probar el usuario
Con la caja manual: subir y bajar marchas con las teclas, cortar en el limitador sin que cambie solo, cambios
perfectos con la luz del HUD, poner reversa y salir de ella. Comparar con MW en manual. Volver a automática.

## Estado
- [x] Código del juego encontrado (2026-12-03): `InputPlayer::IsAutomaticShift` (PC @ 0068d090),
  `InputPlayer::DoShifting` (@ 0069ce20), `EngineRacer::DoShifting` (@ 006af670), `EngineRacer::Shift` →
  `DoGearChange`, manejador de `EPlayerShift` (@ 0063a890). Resumen en BITACORA ("Controles 03"): la caja solo cambia
  si corre `AutoShift` y si los cambios van por `Shift` (manual, deja bajar a N) o `SportShift`. Reversa igual en los
  dos modos (`DoAutoReverse`). Cambio perfecto/fallido y motor fundido son de `EngineDragster` (drag), no aplican.
- [x] Interruptor conectado: `MWSandboxCar.ReadDriverInput` → `MWVehicle.AutomaticShift` (cliente del conductor, ≤ 1 s
  tras cambiarlo en la página; vale en medio del manejo, como en MW).
- [x] Manual portado: ya estaba casi todo; se agregó el tope de la largada en `MWVehicle.Shift`. Probado en Play por
  script (limitador sin cambio, subir, bajar a N, reversa, volver a automática).
- [ ] Descripción del Workshop: no está en el repo; la cambia el usuario en la página del Workshop.
- [ ] Probado en el juego real
