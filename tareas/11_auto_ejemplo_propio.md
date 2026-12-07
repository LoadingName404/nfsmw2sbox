---
modelo: sonnet
esfuerzo: high
depende: [06, 07]
toca: [prefab y datos del auto de ejemplo, BITACORA.md]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 11: auto de ejemplo con modelo propio

## Objetivo
Hacer un auto con un modelo que **no** es de MW siguiendo solo el camino que va a seguir un modder: componentes de la
base + estadísticas (07) + modelo con ruedas/luces/escapes como objetos (06). Lo que cueste o falte aquí es lo que hay
que arreglar en la base o explicar en la guía (12).

## Qué hacer
1. Elegir con el usuario el modelo (uno que ya tenga o uno de la nube de s&box; **no instalar ni descargar sin
   preguntar**).
2. Armar el auto sin tocar el código de la base, **como un auto de tercero**: proyecto de addon aparte (como
   `nfsmw_handling_addon/mwtest_rx8/`), todo bajo `mwcar_<org>_<auto>/`, `MWCarDefinition` con `ModelType = Prefab`,
   `Handling` propio (de `new_car.py`, 07), sonido elegido con `SoundCar`, el resto de `BaseCar`, y su `BaseCheck`
   (formato en BITACORA, "Base de vehículos: diseño"). Si al final va incluido en la base como auto de ejemplo, se
   decide con el usuario en la 12. Anotar cada paso que se hizo, en orden: esa lista es el borrador de la guía de la 12.
3. Si hace falta tocar la base, parar y anotarlo como problema de la base (y arreglarlo si es chico, o avisar).
4. En Play: se aparece desde el menú, se maneja, suena, ruedas y luces en su lugar, otro jugador lo ve bien.

## Estado
- [x] Modelo elegido con el usuario: buggy de Facepunch (2026-12-06)
- [x] Auto armado sin tocar la base: `nfsmw_handling_addon/mwcar_azx_buggy/` (problemas de herramientas anotados en BITACORA, "Auto de ejemplo con modelo propio")
- [x] Lista de pasos para la guía: en BITACORA, misma sección
- [x] Probado en Play (editor, copia temporal en la base): aparece, maneja, ruedas y luces bien, `DebugAsProxy` bien, sin errores. **Sin probar:** sonido (oído), dos jugadores reales, montaje del addon aparte desde el Workshop (pendiente 19), `.sent` en el menú de spawn.
- Decisión pendiente (12): si el Buggy va incluido en la base como auto de ejemplo.
