# Tarea 13: tuneo

Lee primero `tareas/00_COMUN.md` (sobre todo la regla de modelo), `tareas/README.md` y en `BITACORA.md` las secciones
"Base de vehículos" y "Autos de MW como addons aparte". Cada archivo de esta carpeta es una subtarea para un chat:
*"lee tareas/tuneo/NN_xxx.md y empieza"*. Cada una dice en su encabezado qué modelo y qué esfuerzo lleva.

## Objetivo
1. **Color de serie:** cada auto aparece con el color que trae en MW cuando se elige de serie (o se compra en la
   concesionaria). Hoy todos salen grises.
2. **Tunear desde Sandbox:** el jugador cambia la pintura, las piezas y el rendimiento editando las propiedades del
   auto con la tecla **C** (el menú de propiedades de Sandbox), igual que ya se puede con el buggy de Facepunch. Los
   demás jugadores ven el cambio.
3. **Portar, no inventar:** qué se puede tunear, los valores y cómo afecta al auto salen del juego (decomp, Ghidra,
   `attributes.bin`, archivos del juego). Lo que no se pueda portar va marcado `APROXIMACIÓN:` y en BITACORA.

## Reparto base / auto
- **La base** trae solo lo justo y necesario: los componentes que aplican pintura, piezas y rendimiento, la
  sincronización en red y lo que comparten todos los autos (tipos de pintura, por ejemplo).
- **Cada auto** (su proyecto `nfsmw_<auto>/`) trae sus propios modelos de piezas (kits de carrocería, capós, etc.) y
  sus datos. Un auto sin piezas extra igual funciona con la base.
- Un auto propio (`ModelType = Prefab`, como el buggy) también tiene que poder declarar sus piezas y su pintura.

## Cómo está hoy
- **Pintura:** `tools/make_car_model.py` pone a la carrocería un `paint.vmat` con un gris fijo (`B9BCC2`, tercer
  argumento opcional), no del juego. Por eso todos los autos son grises.
- **Modelo:** solo se exporta el kit de serie (`KIT00_*`); la geometría de MW (`CARS/<AUTO>/GEOMETRY.BIN`) trae más
  kits y piezas.
- **Estadísticas:** las de serie de cada auto (`MWCarDefinition.Handling`). No hay mejoras de rendimiento.
- **Red:** el conductor simula y manda su estado (`MWNetState`); lo visual es local (`MWCarModel.MakeLocal`).

## Subtareas (en orden)
| Archivo | Qué | Modelo / esfuerzo |
|---|---|---|
| [01_investigar.md](01_investigar.md) | Dónde guarda MW el color de serie y el tuneo; cómo edita Sandbox las propiedades con C | opus / high |
| [02_color_de_serie.md](02_color_de_serie.md) | Cada auto aparece con su color de serie | sonnet / medium |
| [03_pintura_editable.md](03_pintura_editable.md) | Color y tipo de pintura editables con C, vistos por todos | sonnet / high |
| [04_rendimiento.md](04_rendimiento.md) | Mejoras de rendimiento y ajustes finos de MW, editables con C | opus / high |
| [05_piezas_base.md](05_piezas_base.md) | Mecanismo de piezas visuales en la base (ranuras, cambio de pieza, red) | opus / high |
| [06_piezas_por_auto.md](06_piezas_por_auto.md) | Exportar las piezas de cada auto de MW a su proyecto | sonnet / high |
| [07_vinilos.md](07_vinilos.md) | Vinilos y calcomanías (opcional, después) | opus / high |
| [08_republicar.md](08_republicar.md) | Regenerar los 38 autos y dejarlos listos para publicar | sonnet / low |

La 01 va primero (decide el diseño). La 02 y la 04 no dependen entre sí. La 03 necesita la 02. La 06 necesita la 05.
La 02, la 03 y la 05 tocan `MWCarModel`: mejor una después de la otra.

## Cómo probar
En el editor (Play): aparecer cada auto, editar con C, ver el cambio y simularlo como otro jugador (`DebugAsProxy`).
El usuario lo prueba en el juego real con 2 jugadores y compara colores y piezas con MW.

## Estado
- [x] 01 investigar (2026-12-07)
- [x] 02 color de serie (2026-12-07)
- [x] 03 pintura editable (2026-12-07; falta probar con 2 jugadores y el menú de C real)
- [x] 04 rendimiento (2026-12-07; falta el menú de C real, 2 jugadores y comparar con MW)
- [x] 05 piezas en la base (2026-12-08; falta el menú de C real, 2 jugadores, llantas reales, polarizado y color de llanta)
- [~] 06 piezas por auto (2026-12-08: propias y compartidas hechas y los 37 autos regenerados; probado en Play solo el 911; falta menú de C real y 2 jugadores)
- [x] 07 vinilos y calcomanías (2026-12-08; probado en Play solo el BMW como host; falta menú de C real, 2 jugadores, otros autos/kits y comparar con MW)
- [ ] 08 republicar
