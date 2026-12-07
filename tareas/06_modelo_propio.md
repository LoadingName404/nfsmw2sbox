---
modelo: opus
esfuerzo: high
depende: [04]
toca: [Assets/code/MWCarModel.csx, MWCarLights.csx, MWExhaustFx.csx, MWVehicle.csx (ruedas), MWNetState.csx, componentes nuevos]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# 06: autos con modelo propio de s&box

## Objetivo
Que un auto pueda usar **cualquier modelo de s&box** (no la malla de MW) con el manejo de MW: la carrocería es un
`ModelRenderer` normal y las ruedas, luces y escapes son objetos hijos del prefab. Es lo que permite "agarra los
componentes, asigna las estadísticas y listo".

## Cómo está
- `MWCarModel` arma la malla de MW desde `.mwm.json` y conoce las piezas (ruedas, frenos, carrocería, vidrios).
- Posición de ruedas: de `CarSpec` (datos de MW) y del modelo; `MWVehicle` gira y ubica las ruedas visuales;
  `MWNetState`/`PlaceWheels` las mueve en los demás clientes.
- Luces (`MWCarLights`) y escapes (`MWExhaustFx`) salen de los marcadores del modelo de MW (`EmitterPositionList`).
- Choques y caja de colisión: `MWCollision*`, `BoxCollider` del prefab.

## Qué hacer (según el diseño de la 03)
Decidido en la 03 (BITACORA, "Base de vehículos: diseño", "Prefab de un auto" y "Estadísticas"): el auto propio tiene
`MWCarDefinition.ModelType = Prefab` y estos hijos con **nombre fijo y permanente**: `Body` (carrocería, pivote de
`MWBodyMotion`), `Wheel_FL`, `Wheel_FR`, `Wheel_RL`, `Wheel_RR` y los marcadores con los nombres de MW
(`LEFT_HEADLIGHT`, `RIGHT_HEADLIGHT`, `CENTRE_HEADLIGHT`, `LEFT_BRAKELIGHT`, `CENTRE_BRAKELIGHT`, `RIGHT_BRAKELIGHT`,
`LEFT_REVERSE`, `RIGHT_REVERSE`, `EXHAUST`, `LEFT_EXHAUST`, `RIGHT_EXHAUST`). `MWCarModel` es la única puerta al
modelo: expone `BodyPivot`, las ruedas y `Markers` igual para los dos tipos (la 04 ya hizo que luces y escapes lean de
ahí). Ningún otro componente debería distinguir el tipo.
1. `MWCarModel` en modo `Prefab`: tomar `Body` y las ruedas del prefab (no crearlas), armar `Markers` desde los objetos
   marcador (posición y dirección del objeto → matriz del marcador de MW en ejes del modelo; documentar qué eje del
   objeto es la dirección del flare/escape) y la caja (`FitPhysicsBox`: bounds de `Body`; si no, `HalfExtents`).
   Decidir cómo se buscan los hijos (nombre exacto, en cualquier nivel bajo la raíz) y qué pasa si falta uno (aviso,
   sin luces/escape; sin ruedas = error).
2. Geometría física: como en MW, la física sale de `CarSpec` (`WheelBase`, `TrackWidth`, `FrontAxle`, medidas de
   neumático) y las ruedas del prefab son solo el render (`TireOffsets`, radio de render = tamaño del modelo de rueda).
   Aviso al cargar si la geometría de `CarSpec` y la de las ruedas difieren más de unos cm, y una forma de copiar la de
   las ruedas al JSON (función para la herramienta de la 07 o botón). Lo que aquí sale de otro lado que en MW va
   marcado `APROXIMACIÓN:` y en BITACORA. Decidir también la luz de freno con textura (opcional) y su campo.
3. Que el auto de MW (BMW) siga usando su camino de siempre, sin cambios visibles.
4. Red: las ruedas de un auto propio se ven girar y apoyarse en los demás clientes igual que las del BMW.
5. Probar con un modelo cualquiera que ya esté en el juego (un modelo de auto de Facepunch o de la nube de s&box; **no
   instalar paquetes sin preguntar**) y estadísticas del BMW: que se maneje, ruedas giren y apoyen, luces y escapes
   aparezcan donde están los objetos.

## Estado
- [x] Detalle del formato `Prefab` (ejes de marcadores y ruedas, búsqueda de hijos, luz de freno) anotado en BITACORA
  ("Base de vehículos: modelo propio"): hijos por nombre exacto a cualquier nivel; copias locales y originales apagados;
  raíz en el centro de la caja (si no, `PrefabShift` + aviso); marcador v2 = +X del objeto; `BRAKELIGHT_ON` = objeto
  que se prende al frenar (sin campo nuevo).
- [x] Ruedas, luces y escapes desde objetos del prefab (`MWCarModel` + `MWPrefabModel.csx`). Geometría medida en
  `MWCarModel.PrefabGeometryJson` y aviso si difiere > 5 cm de `Handling` (la función para la 07).
- [x] BMW sin cambios (mismo árbol y marcadores, textura de freno, `BodyMotion` intacto, prefab igual byte a byte).
- [x] Probado en Play con un modelo que no es de MW (buggy de Facepunch, `tools/make_test_prefab_car.py`): maneja,
  ruedas giran/doblan/apoyan, flares, `BRAKELIGHT_ON`, llamas en los cambios, copia "entra tarde" y `DebugAsProxy`.
- [ ] Falta (usuario): 2 jugadores reales y ver flares/llamas a ojo (BITACORA, pendiente 21).
