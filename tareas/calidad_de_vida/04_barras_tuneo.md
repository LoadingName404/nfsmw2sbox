---
modelo: opus
esfuerzo: high
depende: []
toca: [Assets/code/MWCarTuning.csx, quizás un componente o panel nuevo de UI]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 04: barras de tuneo con el rango real de cada auto

## Problema (lo vio el usuario, 2026-12-18)
En el menú de tuneo (tecla C de Sandbox) las barras permiten más de lo que el auto acepta:
- El BMW M3 GTR no tiene mejoras de rendimiento salvo el nitro, pero las barras de Tires, Brakes, Suspension,
  Transmission, Engine y Turbo aparecen y se pueden mover; siempre vuelven a 0.
- Nitrous llega a 4, pero el máximo del auto es 3 (al soltar en 4 baja a 3).
- Los ajustes finos ("Tuning") están bien bloqueados hasta tener la mejora equivalente, pero se muestran igual.

**Lo que se quiere:** que no aparezcan las barras que solo pueden estar en 0 (mejoras sin niveles, ajustes no
disponibles) y que cada barra tenga como tope el máximo real del auto.

## Por qué está así (encabezado de `MWCarTuning.csx`, tuneo 04)
- El menú de C es el inspector de Sandbox: muestra las `[Property, ClientEditable]` de los componentes de la raíz del
  auto, con `Range( 0, 4 )` fijo en el atributo (los atributos solo aceptan literales: no pueden depender del auto).
- `[ShowIf]` no existe en `.csx` ("Attribute type 'ShowIf' is unavailable"), así que se dejó todo visible y el host
  corrige el valor (`ClampLevels`, `MaxLevel` por tipo con `MWUpgrades.GetMaxLevel`; ajuste no disponible → 0).
- MW esconde lo que no se puede tunear (`CustomTuningScreen::IsTuningAvailable`, PC 00593f20).

## Qué investigar (en orden)
1. **Cómo arma Sandbox el menú de C:** leer el código de Sandbox (`.bin/package.facepunch.sandbox.cll` del ítem
   3832911306, gzip con los fuentes en JSON; ver 00_COMUN) y ver qué mira para listar y dibujar cada propiedad:
   ¿respeta `[Hide]`, `[ReadOnly]`, `[Range]` dinámico, `IsEditable`, algún atributo condicional que **sí** exista en
   `.csx`, o una interfaz/evento para decidir por instancia qué se muestra? ¿Lista los componentes desactivados?
2. **Opciones según lo que salga** (de la más barata a la más cara):
   - un atributo o interfaz que Sandbox ya respete para ocultar/limitar por instancia;
   - repartir las propiedades en componentes chicos (uno por mejora o grupo) que el auto agregue solo si tiene
     niveles, si el menú solo lista lo que existe en la raíz (ojo: `[Sync]`, guardado de partida y duplicador);
   - rango por nivel discreto: como el máximo real es 0..4 y entero, quizá un `enum` por cantidad de niveles no sirve
     (atributos fijos), pero vale explorarlo;
   - un panel propio de tuneo (como `MWSettingsPage` con `UISheet`, o un `PanelComponent`) que reemplace al menú de C
     para estas propiedades, mandando los cambios al host por `[Rpc.Host]` con el mismo chequeo que hoy.
3. Elegir, implementarlo para la base y comprobar en multijugador (un cliente que no es host cambiando niveles), con el
   guardado de partida y el duplicador. Actualizar la `APROXIMACIÓN:` del encabezado de `MWCarTuning`.

## Estado
- [x] Problema y límite actual anotados (2026-12-18)
- [ ] Menú de C de Sandbox leído
- [ ] Opción elegida e implementada
- [ ] Probado (un jugador y multijugador)
- [ ] Probado por el usuario
