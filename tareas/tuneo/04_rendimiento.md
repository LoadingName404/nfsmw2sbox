---
modelo: opus
esfuerzo: high
depende: [01]
toca: [Assets/code/MWCarSpec.csx, MWVehicle.csx, MWEngineRacer.csx (y lo que toque la física), componente nuevo de tuneo, tools/make_carspec.py]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tuneo 04: rendimiento

Lee `tareas/tuneo/README.md`, en `BITACORA.md` "Tuneo: investigación" (de la 01) y `PLAN.md` (toca la física).

## Objetivo
Las mejoras de rendimiento de MW (paquetes por nivel) y los ajustes finos del menú de tuneo, editables con C y
**portados 1:1**: cada mejora cambia la física como en el juego.

## Qué hacer
Todo lo encontrado está en BITACORA, "Tuneo: investigación", punto 3 (direcciones de PC y líneas del decomp).
1. Datos: `tools/vlt_extract.py --car` **ya exporta** todos los niveles (`stock`, `_base`, `_top`) de cada clase
   física. Extender `make_carspec.py` para que `handling` lleve:
   - el arreglo de piezas de cada paquete;
   - el máximo (`<x>_upgrades`).
   Hoy usa solo el de serie. Nada a mano.
2. Física de las mejoras: portar `Physics::Upgrades` de PC (el `.cpp` del decomp está vacío).
   - `SetLevel` 00678ad0 → `UpgradeInternal` 00678730 → `PUPartNode` 00677ce0, con `BlendParts_float_` 00676280.
   - Mezcla lineal de cada atributo float, `AxlePair` o int entre `_base` y `_top` (o serie y `_top`), con
     p = nivel / máximo.
   - Armar `MWCarSpec` mezclado y reconstruir lo que dependa de él.
   - Los 6 autos de bonificación, **incluido el BMW de la base**, solo tienen nitro (3 niveles): para probar las demás
     mejoras usar el 911 Turbo (`nfsmw_911turbo`).
3. Ajustes finos (`Physics::Tunings`, `PhysicsTunings.h`, sí en el decomp): 7 valores −1..1.
   - Dirección, manejo, frenos y altura en `SuspensionRacer.cpp`; aerodinámica en `Chassis.cpp`; nitro y turbo en
     `PhysicsInfo.cpp`.
   - Hoy `MWSuspensionRacer`/`MWPhysicsInfo` los dejan fuera: conectarlos.
   - Disponibilidad como `CustomTuningScreen::IsTuningAvailable` (00593f20): por ejemplo, aerodinámica solo con un
     alerón o kit que no sea de serie. Decidir si se esconden con `ShowIf` o se muestran todos con `APROXIMACIÓN:`.
   - MW no tiene mejora de peso ni ajuste de marchas.
4. Componente `MWCarTuning` **en la raíz del auto**, con `[Property, ClientEditable, Sync( SyncFlags.FromHost )]`:
   - nivel por paquete: `int` con `Range`/`Step`, escondido con `ShowIf` si el máximo es 0;
   - los 7 ajustes finos.
5. Red: el host pone el valor (menú de C de Sandbox) y llega al conductor (dueño, tarea 17), que es quien simula.
   - Al ver que cambió, recalcula la física. No hacerlo en el host si no simula.
   - Probar con 2 jugadores el tirón del refresco completo (pendiente 24).
5. Regresión: con todo en serie el BMW maneja igual que antes (mismas medidas que la tarea 04 de la base: 0–100,
   velocidad máxima).
6. Medir el efecto de un par de mejoras (0–100, velocidad máxima) y comparar con lo que dice el juego.

## Qué prueba el usuario
Subir cada mejora y sentir la diferencia; comparar contra el mismo auto con las mismas mejoras en MW.

## Estado
- [x] Datos por auto (herramienta): `make_carspec.py` escribe `Upgrades` (piezas y máximo); regenerados el BMW y `nfsmw_911turbo`. Los demás autos aparte, al regenerarlos (08).
- [x] Física portada: `MWUpgrades.csx` (mezcla de PC, con el detalle del largo de los arreglos) y los 7 ajustes finos en suspensión, chasis y `MWPhysicsInfo`.
- [x] Propiedades en el menú de C: `MWCarTuning` en la raíz (niveles + ajustes). `APROXIMACIÓN:` sin `ShowIf` (no existe en `.csx`): se muestra todo y el host recorta niveles y anula ajustes no disponibles. Aerodinámica bloqueada hasta que la 05 ponga `HasAeroParts`.
- [ ] Red: probado solo en el host con `ChangeProperty` (el camino del menú de C) con el auto andando; **falta el menú de C real y 2 jugadores** (pendiente 24).
- [x] Regresión en serie (BMW 0–100 2,58 s, 0–200 6,38 s, 369 km/h a 30 s) y medidas con mejoras (911 todo al tope 0–100 3,08 → 2,20 s, máx 296 → 364 km/h; nitro, dirección, altura). Detalle en BITACORA, "Tuneo 04". Falta que el usuario lo compare con MW.
