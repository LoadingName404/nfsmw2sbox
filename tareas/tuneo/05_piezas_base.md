---
modelo: opus
esfuerzo: high
depende: [01]
toca: [Assets/code/MWCarModel.csx, MWPrefabModel.csx, componente nuevo de piezas, MWCarDefinition.csx, tools/make_addon_data.py]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tuneo 05: piezas visuales en la base

Lee `tareas/tuneo/README.md` y en `BITACORA.md` "Tuneo: investigación" (de la 01) y "Base de vehículos: modelo
propio" (tarea 06 de la base).

## Objetivo
El **mecanismo** para cambiar piezas (kit de carrocería, alerón, capó, toma de techo, llantas, polarizado... lo que
la 01 haya encontrado) eligiéndolas con C. La base no trae piezas: cada auto declara las suyas (06).

## Qué hacer
1. Formato de datos: cómo declara un auto sus ranuras y las piezas de cada una (un recurso nuevo en
   `MWCarDefinition`, empaquetado por `make_addon_data.py`). Que sirva para autos de MW (piezas de su `.mwm`) y para
   autos `Prefab` (grupos de objetos hijos que se prenden o apagan).
   Ranuras de MW (BITACORA "Tuneo: investigación" punto 4):
   - kit de carrocería `BODY` 23;
   - alerón 44: propio o universal, puesto en los marcadores `SPOILER`/`SPOILER2`;
   - capó 63;
   - toma de techo 62, en el marcador `ROOF_SCOOP`;
   - llantas 66/67, de marca, escaladas al radio del auto;
   - polarizado 81 (solo material) y color de llanta 78.
   **Los 6 autos de bonificación (el BMW de la base, entre ellos) solo tienen `KIT00`, sin capós ni marcadores.** Para
   probar kits y capós usar un auto aparte, por ejemplo el 911 Turbo.
2. Propiedades en el menú de C: componente `MWCarParts` **en la raíz** con
   `[Property, ClientEditable, Sync( SyncFlags.FromHost )]`.
   - Un enum no sirve, porque las piezas son de cada auto. Opciones: un `int` por ranura con `Range( 0, n )` (escondido
     con `ShowIf` si el auto no tiene esa ranura), o una pestaña propia del inspector (`IInspectorEditor`, sin probar en
     `.csx`: pendiente 24).
   - Un auto sin piezas no muestra nada extra.
3. Cambiar la pieza en vivo: `MWCarModel` arma la carrocería con las piezas elegidas (objetos locales de cada cliente,
   `MakeLocal`). Si cambian luces o escapes de lugar con la pieza, actualizar los marcadores.
4. Efectos en la física: en MW las piezas visuales no cambian la física. Solo habilitan el ajuste fino de
   aerodinámica (alerón o kit que no sea de serie, `IsTuningAvailable`): coordinar con la 04.
5. Red: el valor elegido viaja a todos y a quien se une después; cada cliente arma su carrocería.
6. Probarlo con el BMW con un par de piezas exportadas a mano para la prueba (la exportación de verdad es la 06), y con
   el buggy (`Prefab`) con dos grupos de prueba.

## Estado
- [x] Formato de ranuras y piezas (anotado en BITACORA, "Tuneo 05: piezas visuales"): ranura `Parts` de `MWCarDefinition`, `data/parts/parts_<auto>.json`.
- [x] Propiedades en el menú de C: `MWCarParts` en la raíz (Body, Spoiler, Hood, Roof, Wheels). `APROXIMACIÓN:` sin `ShowIf`; el host recorta; el menú muestra el número de la pieza.
- [x] Cambio en vivo (MW y `Prefab`): probado con el 911 copiado a la base (`tools/make_test_parts.py`, kits/capós/alerones/toma) y el buggy de prueba; marcadores, escapes y flares se rehacen; aero para la 04. Llantas sin mallas reales para probar; polarizado y color de llanta **no hechos** (necesitan materiales de la 06).
- [ ] Red: probado en el host con `ChangeProperty` y la copia del auto (snapshot); **falta el menú de C real y 2 jugadores / quien entra después** (pendiente 24 g).
