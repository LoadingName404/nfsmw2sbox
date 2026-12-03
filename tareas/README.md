# Tareas por chat

Cada archivo es una tarea independiente para un chat nuevo. Para empezar: *"lee tareas/NN_xxx.md y empieza"*.
Todas dependen de [00_COMUN.md](00_COMUN.md) (reglas, cómo escribir `.csx`, código de PC con Ghidra, Git, editor de
s&box, cómo probar y publicar), que `CLAUDE.md` ya carga solo en cada chat nuevo.

**Desde el 2026-11-20 se trabaja en el addon de Sandbox** `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`, con el código
en `Assets/code/*.csx`. Cada tarea tiene una sección "En el addon (.csx) — leer primero" con lo que cambia para ella
(sobre todo sonido, choques, cámara y HUD, porque esas APIs no existen en `.csx`). `nfsmw_handling/` (C# compilado)
queda como referencia y origen de datos. Cada tarea tiene además una sección "Código de PC (Ghidra)" con las
funciones de `speed.exe` que le sirven.

| Archivo | Tarea | Comparte archivos con |
|---|---|---|
| [01_marcas.md](01_marcas.md) | Marcas de neumático (tamaño, opacidad) | 04 |
| [02_sonido.md](02_sonido.md) | Sonido (en el addon: `MWSimpleSound`, sin `SoundStream`) | 04, 05 |
| [03_validacion_fisica.md](03_validacion_fisica.md) | Telemetría del juego real y ajuste de la física | — |
| [04_superficies.md](04_superficies.md) | Agarre/efectos por superficie | 01, 02 (`MWVehicle.Probe`) |
| [05_colisiones.md](05_colisiones.md) | Respuesta a choques, chispas, sonido, reinicio | 02 (`MWVehicle.csx`) |
| [07_camaras.md](07_camaras.md) | Cámaras de MW (en Sandbox: punto de ojos del asiento, FOV) | 15 (`MWSandboxCar.csx`) |
| [08_hud.md](08_hud.md) | Velocímetro, tacómetro, marcha, nitro | — |
| [10_pintura_vinilos.md](10_pintura_vinilos.md) | Pintura y vinilo | 11 (`MWCarModel.csx`) |
| [11_efectos_auto.md](11_efectos_auto.md) | Flares de luces, llamas (nitro y cambios), rastro con nitro | 10 |
| [12_mas_autos.md](12_mas_autos.md) | Conversión de todos los autos (un `.sent` por auto) | todas (conviene al final) |
| [13_mandos.md](13_mandos.md) | Gamepad y vibración (entrada por `ClientInput` del asiento) | 07, 15 |
| [14_suspension.md](14_suspension.md) | Suspensión: física vs PC y movimiento visual de la carrocería | 04 (`Probe`), 10/11 (`MWCarModel.csx`) |
| [15_addon_sandbox.md](15_addon_sandbox.md) | El addon: entidad, asiento, red, cámara, publicación | 01, 02, 05, 07 |
| [16_modelado.md](16_modelado.md) | Errores del modelo: conductor, transparencias, luces, reversa | 10, 11 (`MWCarModel.csx`), 15 (asiento) |
| [multijugador/](multijugador/README.md) | Tarea 17: multijugador (subtareas 01–06: objetos locales, bajarse, ruedas remotas, simular con conductor, sonido, luces) | 02, 05, 11, 15, 16 |
| [controles/](controles/README.md) | Tarea 18: página de ajustes en el menú de Sandbox, controles reasignables y caja manual (subtareas 01–03) | 08, 13, 15, 17 (`MWSandboxCar`, `MWVehicle`) |

Descartadas: speedbreaker (s&box es multijugador) y pista de prueba (el usuario tiene su circuito).

Tareas que comparten archivos: mejor no correrlas a la vez. Todas usan el mismo editor de s&box (con el addon
abierto), así que solo un chat debería estar en modo juego a la vez. Publicar lo hace solo el usuario.
