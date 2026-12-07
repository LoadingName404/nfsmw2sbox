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
1. Datos: extender `tools/make_carspec.py` (o una herramienta nueva) para sacar de `attributes.bin` los valores de cada
   nivel de mejora y los rangos de los ajustes finos, por auto. Nada a mano.
2. Física: portar del decomp/Ghidra cómo se aplican (`Physics/PhysicsUpgrades.cpp`, `PhysicsTunings.cpp`, y quien los
   lea en `EngineRacer`, `SuspensionRacer`, neumáticos, nitro, turbo). Las estadísticas de serie quedan como base; las
   mejoras se aplican encima al cargar o al cambiar.
3. Componente de la base con las propiedades para el menú de C (nivel de cada paquete y cada ajuste fino, con sus
   rangos). Cambiarlas recalcula la física del auto.
4. Red: la física la simula el conductor (dueño del auto, tarea 17). El valor tiene que llegarle al cliente que
   simula, aunque lo edite otro jugador (según lo que la 01 encontró sobre quién edita con C).
5. Regresión: con todo en serie el BMW maneja igual que antes (mismas medidas que la tarea 04 de la base: 0–100,
   velocidad máxima).
6. Medir el efecto de un par de mejoras (0–100, velocidad máxima) y comparar con lo que dice el juego.

## Qué prueba el usuario
Subir cada mejora y sentir la diferencia; comparar contra el mismo auto con las mismas mejoras en MW.

## Estado
- [ ] Datos por auto (herramienta)
- [ ] Física portada
- [ ] Propiedades en el menú de C y red
- [ ] Regresión en serie y medidas con mejoras
