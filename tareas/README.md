# Tareas por chat

Cada archivo es una tarea independiente para un chat nuevo. Para empezar: *"lee tareas/NN_xxx.md y empieza"*.
Todas dependen de [00_COMUN.md](00_COMUN.md) (reglas, editor de s&box, cómo probar).

| Archivo | Tarea | Comparte archivos con |
|---|---|---|
| [01_marcas.md](01_marcas.md) | Marcas de neumático (tamaño, opacidad) | 04 |
| [02_sonido.md](02_sonido.md) | Cambios, turbo, nitro, viento, capa AEMS, chirrido | 04, 05 |
| [03_validacion_fisica.md](03_validacion_fisica.md) | Telemetría del juego real y ajuste de la física | — |
| [04_superficies.md](04_superficies.md) | Agarre/efectos por superficie | 01, 02 (`MWVehicle.Probe`) |
| [05_colisiones.md](05_colisiones.md) | Respuesta a choques, chispas, sonido, reinicio | 02 (`MWVehicle.cs`) |
| [07_camaras.md](07_camaras.md) | Cámaras de MW | — |
| [08_hud.md](08_hud.md) | Velocímetro, tacómetro, marcha, nitro | — |
| [10_pintura_vinilos.md](10_pintura_vinilos.md) | Pintura y vinilo | 11 (`MWCarModel.cs`) |
| [11_efectos_auto.md](11_efectos_auto.md) | Faros, luces, llamas del escape | 10 |
| [12_mas_autos.md](12_mas_autos.md) | Conversión de todos los autos y selector | todas (conviene al final) |
| [13_mandos.md](13_mandos.md) | Gamepad y vibración | 07 (tecla de cámara) |

Descartadas: speedbreaker (s&box es multijugador) y pista de prueba (el usuario tiene su circuito).

Tareas que comparten archivos: mejor no correrlas a la vez. Todas usan el mismo editor de s&box abierto, así que
solo un chat debería estar en modo juego a la vez.
