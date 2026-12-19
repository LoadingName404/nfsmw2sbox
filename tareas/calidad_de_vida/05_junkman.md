---
modelo: opus
esfuerzo: medium
depende: []
toca: [Assets/code/MWCarTuning.csx, Assets/code/MWUpgrades.csx, tools/vlt_extract.py o tools/make_addon_data.py (datos de junkman)]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **medium**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).
>
> Toca `MWCarTuning.csx` igual que la [04](04_barras_tuneo.md) (barras de tuneo): **no correrlas a la vez**. Si la 04 ya
> cambió cómo se muestra el tuneo (panel propio, componentes por mejora), los interruptores van con ese diseño.

# Calidad de vida 05: piezas Junkman como interruptor

## Pedido (comentario de un jugador, 2026-12-19; el usuario está de acuerdo)
> "Only thing I can even find that's missing on these cars is just the junkman upgrades. [...] an extra stat multiplier
> that's applied the same across every car independently of base upgrades... it could just be something added as a toggle."

Debajo de cada mejora de rendimiento (Tires, Brakes, Suspension, Transmission, Engine, Turbo, Nitrous), un interruptor
"Junkman" que aplique la pieza Junkman de ese tipo.

## Lo que ya se sabe
- No está portado: `MWUpgrades.csx` ("Junkman (multiplicadores de los premios) no se porta") y BITACORA, "Tuneo 04",
  punto (3).
- En el juego: `Physics::Upgrades::Package` tiene `int32 Junkman` (máscara de bits por tipo,
  `nfsmw-main/src/Speed/Indep/Src/Physics/PhysicsUpgrades.hpp`); `SetJunkman( pvehicle, type )` y
  `CanInstallJunkman( pvehicle, type )`; `VehicleDB.hpp` (`Get/SetInstalledJunkman`); en el garaje, `CarCustomize.cpp`
  y `CustomizeManager.cpp` (`PPL_LEVEL_JUNKMAN`, `IsJunkmanInstalled`, condiciones en la "back room").
- Datos: BITACORA (investigación del tuneo) anota `junkman.default` con arreglos `*_package` de multiplicadores (p. ej.
  ×1,15). Hay que exportarlos con las herramientas (nada escrito a mano en el código).

## Qué hacer
1. Leer `SetJunkman` / `CanInstallJunkman` y cómo se aplican los multiplicadores (código de PC en `re/speed_decomp/` si
   el decomp está NonMatching): qué atributos multiplica cada tipo, si se aplica después de la mezcla de niveles
   (`UpgradeInternal`), si exige algún nivel instalado y qué pasa con los autos que no tienen niveles de ese tipo (los
   6 de bonificación, incluido el BMW de la base, solo tienen nitro).
2. Exportar `junkman.default` (común a todos los autos) a los datos comunes del addon (`MWData.Common`).
3. Agregar los 7 interruptores en `MWCarTuning` (`[Property, ClientEditable, Sync( FromHost )]`, como los niveles), con
   el mismo chequeo en el host que los niveles (`CanInstallJunkman`), y aplicar el multiplicador en `MWUpgrades.Apply`.
4. Medir como en el tuneo 04 (0-100, 0-200, velocidad punta) con y sin Junkman, y anotar en BITACORA.

## Estado
- [x] Pedido anotado (2026-12-19)
- [ ] Regla del juego leída (SetJunkman / CanInstallJunkman)
- [ ] Datos exportados
- [ ] Interruptores y aplicación hechos
- [ ] Medido y probado (también en multijugador)
- [ ] Probado por el usuario
