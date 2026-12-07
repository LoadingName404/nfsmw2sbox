---
modelo: sonnet
esfuerzo: medium
depende: [04, 05]
toca: [tools/new_car.py (nuevo), Assets/code/CarSpec.csx (la clase pasa a MWCarSpec en la 04; solo comentarios/validación), MWCarDefinition.csx (validación), docs/car_stats.md (nuevo)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 07: estadísticas editables

## Objetivo
Que "asignar las estadísticas" sea fácil y seguro: partir de un auto de MW y cambiar lo que se quiera, con cada
campo explicado.

## Qué hacer
Decidido en la 03 (BITACORA, "Base de vehículos: diseño", "Estadísticas"): el formato es el JSON de `CarSpec` de hoy,
en las unidades de MW; un auto propio parte siempre de una **copia completa** de un auto de MW (sin herencia ni JSON
parciales); la geometría (`WheelBase`, `TrackWidth`, `FrontAxle`) es de la física, separada de las ruedas de render.
1. Documentar el formato (el JSON que lee `CarSpec`, `data/cars/<auto>.json`): cada campo con su significado en el
   juego (de dónde sale en `attributes.bin` / decomp), unidades y rango razonable, separando los editables de los que
   se derivan o no se tocan (lista en la 03). En inglés, porque lo leen otros modders; va en el repo
   (`docs/car_stats.md`) y la 12 decide si se copia a la guía.
2. `tools/new_car.py <auto_mw_base> <org> <auto_nuevo> [--addon <carpeta Assets>] [--sound <auto_mw>]`: crea la carpeta
   del auto (`mwcar_<org>_<auto>/`) con la copia de las estadísticas (`data/handling.csx` empaquetado + el `.json`
   editable) y un prefab desde la plantilla con `MWCarDefinition` (`CarId`, `BaseCar` = el auto de partida, `SoundCar`,
   `Handling` propio, `ModelType` según el modelo), el `.sent` y el `<Org><Auto>BaseCheck.csx`. Opcional: copiar
   también la cámara (`Camera`) para ajustar alturas de capó/paragolpes. Con un auto `Prefab`, `--fit` copia la
   geometría de las ruedas del prefab al JSON (función de la 06).
3. Validación al cargar en `CarSpec`/`MWCarDefinition`: si falta un campo o un valor no tiene sentido, un aviso claro
   en la consola en vez de un `NullReferenceException` en medio de la física.
4. Si quedan comentarios `/// <summary>` mecánicos por agregar en archivos chicos, se puede sacar una tarea `qwen`
   (un archivo, supervisa sonnet) siguiendo `tareas/README.md`.

## Estado
- [x] Formato documentado: `docs/car_stats.md` (en inglés; unidades, rangos vistos en los 38 autos de MW, editable/derivado, flujo de trabajo, validación).
- [x] `tools/new_car.py` (crear, `--pack`, `--fit`; `--camera`, `--sound`, `--model prefab`, `--force`). Probado con una carpeta de prueba; no probado en el juego real un auto de tercero en otro addon (pendiente 19 de BITACORA).
- [x] Validación al cargar: `MWCarSpec.Validate`/`Load` (un error claro, devuelve null, `MWVehicle` se apaga) y `MWCarDefinition.Validate`. Probado en Play con estadísticas rotas y con `BaseCar` inexistente; el BMW sin cambios.
- [x] Tarea `qwen` de comentarios: no hace falta (los archivos chicos ya tienen `/// <summary>`).
- Pendiente (BITACORA, punto 22): un auto `--model prefab` queda sin `Body`/`Wheel_*` (se agregan a mano); las reglas de validación están duplicadas en C# y Python.
