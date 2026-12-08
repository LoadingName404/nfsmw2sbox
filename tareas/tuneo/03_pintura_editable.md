---
modelo: sonnet
esfuerzo: high
depende: [01, 02]
toca: [Assets/code/MWCarPaint.csx (nuevo, o lo que decida la 01), Assets/code/MWCarModel.csx, prefab del BMW]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Tuneo 03: pintura editable con C

Lee `tareas/tuneo/README.md` y en `BITACORA.md` "Tuneo: investigación" (de la 01).

## Objetivo
Con el auto seleccionado con C, el jugador cambia el **color** y el **tipo de pintura** (los tipos de MW que encontró
la 01) y todos los jugadores lo ven.

## Qué hacer
1. Componente `MWCarPaint` **en la raíz del auto**: el menú de C solo lista los componentes de la raíz de red y solo
   las propiedades con `[ClientEditable]`. Propiedades:
   - `[Property, ClientEditable, Sync( SyncFlags.FromHost )]` `PaintColor` (`Color`: Sandbox muestra un selector de
     color);
   - `PaintType` (enum `Gloss`, `Metallic`, `Pearl`, `Chrome`, `Matte`: Sandbox muestra una lista);
   - si sale fácil, `RimColor` y `WindowTint`.
   Agrupar con `Group`/`Title`. Valor inicial = el de serie (02). Opcional: elegir una de las 202 pinturas de MW
   (`common/paints`) con un índice `Range`.
2. Aplicar el cambio al material de la carrocería en vivo (copia del material, no el `.vmat` compartido).
   - Brillante → metalness 0 y rugosidad baja; metalizada → metalness alto; cromo → metalness 1 y rugosidad casi 0;
     mate → rugosidad alta.
   - Perlada: color medio entre el mínimo y el máximo del material de luz.
   - Todos son `APROXIMACIÓN:`: MW no es PBR, ver BITACORA "Tuneo: investigación" punto 2. Ajustar comparando capturas.
   - Aplicarlo en `OnStart` y cada vez que el valor cambie (comparar con el último aplicado en `OnUpdate`), no solo en
     un callback.
3. Red, según la 01:
   - Sandbox pone el valor en el host (`GameManager.ChangeProperty`, `[Rpc.Host]`) y refresca el objeto; con
     `FromHost` llega a todos, también al conductor dueño, y a quien entra después.
   - Cada cliente lo aplica a su carrocería local.
   - Guardar la partida y el duplicador copian las `[Property]`.
   - **Probar con 2 jugadores** que el refresco completo no le dé un tirón al conductor (pendiente 24 de BITACORA).
4. Que funcione también con autos `Prefab` (su material de carrocería) y que no rompa los autos sin el componente.
5. Agregar el componente al prefab del BMW y a la plantilla de los autos (`make_addon_data.py` /
   `make_car_project.py`), y correr `make_addon_data.py`.

## Qué prueba el usuario
Seleccionar el auto con C, cambiar color y tipo, verlo desde otro jugador y desde alguien que entra después. Comparar el
aspecto de cada tipo con MW.

## Estado
- [x] Componente y propiedades en el menú de C (`MWCarPaint`: color, tipo, preset de MW; atributos comprobados por reflexión, **falta ver el menú de C real**)
- [x] Material en vivo por tipo (los cinco tipos, `APROXIMACIÓN:` en metalicidad/rugosidad; falta que el usuario los compare con MW)
- [ ] Red: `Sync( FromHost )` + clonado probados en el editor (host); **falta probar con 2 jugadores** (tirón del conductor tras el `Refresh()`, quien entra después). `DebugAsProxy` es de `MWVehicle` y no sirve para esto.
- [x] En el prefab del BMW y en la plantilla de los autos (`make_addon_data.py` lo agrega a cada prefab; `new_car.py` clona el del BMW)
- [x] Autos `Prefab` (por nombre de material, `PrefabMaterial`; probado con el buggy) y autos sin el componente
- [x] Pedido del usuario: el BMW sale con el gris de la historia (`METAL_L1_COLOR41`). El vinilo es de la 07.
- [ ] No hecho: `RimColor` y `WindowTint` (opcionales; necesitan los materiales de llantas y ventanas).

> **Pedido del usuario (2026-12-07):** el BMW de la base debe aparecer por defecto con el aspecto de la historia (gris `METAL_L1_COLOR41` + vinilo azul `BMW_24`, preset `M3GTRCAREERSTART`), no con la pintura de serie. Detalle en BITACORA, "Tuneo 02", "Pendiente". Aquí toca el pintura.
