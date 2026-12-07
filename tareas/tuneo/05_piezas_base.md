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
2. Propiedades en el menú de C: una por ranura, con la lista de piezas que tiene ese auto (lo que la 01 encontró que
   Sandbox puede mostrar). Un auto sin piezas no muestra nada extra.
3. Cambiar la pieza en vivo: `MWCarModel` arma la carrocería con las piezas elegidas (objetos locales de cada cliente,
   `MakeLocal`). Si cambian luces o escapes de lugar con la pieza, actualizar los marcadores.
4. Efectos en la física si el juego los tiene (por ejemplo, el alerón y la aerodinámica): coordinar con la 04.
5. Red: el valor elegido viaja a todos y a quien se une después; cada cliente arma su carrocería.
6. Probarlo con el BMW con un par de piezas exportadas a mano para la prueba (la exportación de verdad es la 06), y con
   el buggy (`Prefab`) con dos grupos de prueba.

## Estado
- [ ] Formato de ranuras y piezas (anotado en BITACORA)
- [ ] Propiedades en el menú de C
- [ ] Cambio en vivo (MW y `Prefab`)
- [ ] Red
