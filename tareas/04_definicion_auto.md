---
modelo: sonnet
esfuerzo: high
depende: [03]
toca: [Assets/code/*.csx (prefijo MW en todas), Assets/code/MWCarDefinition.csx y MWBaseInfo.csx (nuevos), Assets/entity/nfsmw_bmw_m3_gtr.prefab, tools/make_addon_data.py (mínimo), tools/make_test_rx8_addon.py]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 04: implementar la definición de auto

## Objetivo
Implementar lo que decidió la 03 (**"Base de vehículos: diseño" en `BITACORA.md`, leerla entera antes**): un solo
lugar con los datos del auto (`MWCarDefinition`) y que todos los componentes lean de ahí en vez de tener rutas con
`bmwm3gtre46`. La base se llama **MW Vehicle Base**.

## Qué hacer
0. **Prefijo `MW` en todas las clases** que no lo tienen (~120: `CarSpec`, `Tire`, `Gear`, `Table`, `U`, `V3`,
   `EngineRacer`, `NFSMixMap`…; lista con `grep -ohE "^(public )?(static |sealed )*(class|enum) [A-Za-z0-9_]+"`). Con un
   script de Python que reemplace por palabra completa en `Assets/code/*.csx`, revisando a mano los nombres cortos o
   comunes (`U`, `Table`, `Graph`, `Gear`, `Controls`, `Basis`) para no tocar miembros del motor ni texto. Comprobar en
   el editor que todo compila (`read_console`) y que el BMW anda. Commit aparte si el usuario lo pide. Avisar al chat de
   la 08 cuando esté hecho (la 08 espera este paso).
1. `MWBaseInfo.csx` (constante `FormatVersion = 1`) y `MWCarDefinition.csx` con los campos de la tabla de la 03, el enum
   `MWModelType { Mw, Prefab }`, la resolución de ranuras (recurso propio → `mw_addon/cars/<BaseCar|SoundCar>/<ranura>.csx`
   por `FileSystem.Mounted` → error claro y componente desactivado), caché por ranura, aviso si `FormatVersion` > la de
   la base, y la red de seguridad que crea los componentes que falten (`Components.GetOrCreate`, aviso en consola).
   Reglas de `.csx` en `00_COMUN.md` (valores iniciales literales, sin `{ get; }`, enum sin inicializador, etc.).
2. `MWCarModel`: lee `ModelType`, `MwModel`, `MwMesh`, `FitPhysicsBox`, `HalfExtents` de la definición y expone
   `Markers` (lista de `MWMarker`). `MWCarLights` y `MWExhaustFx` toman los marcadores de `MWCarModel.Markers` en vez de
   leer el modelo. El tipo `Prefab` es de la 06: aquí basta con que `ModelType = Prefab` no intente leer la malla de MW.
3. El resto de los componentes leen su ranura de la definición (tabla "Qué componente lee qué"). Lo común (`mixmap`,
   `hud`, `collision_sound`, `aems_fx_scrape`) lo lee la base por ruta en `mw_addon/common/`. Quitar de los componentes
   las `[Property]` de datos y pasar a propiedades sin `[Property]` las de depuración/ajustes (listas en la 03).
   `MWData` sigue siendo el lector (agregar la lectura de un `.csx` por ruta quitando el comentario).
4. `tools/make_addon_data.py`, solo lo necesario: empaquetar los datos del BMW en `mw_addon/cars/bmwm3gtre46/<ranura>.csx`
   y los comunes en `mw_addon/common/<nombre>.csx` (borrar los viejos de `mw_addon/data/`), poner `MWCarDefinition` en
   el prefab del BMW con todos sus recursos (`CarId`/`BaseCar` = `bmwm3gtre46`, `DisplayName` "BMW M3 GTR") y quitar
   las propiedades viejas del prefab. La generalización por auto es de la 05 (va después: mismo archivo).
5. **Quitar el BMW de lo que es de la base**: ningún componente de la base debe llamarse ni decir que es del BMW
   (`grep -rniI "bmw\|m3 gtr\|m3gtr" Assets/code/*.csx`). Hoy aparece en comentarios de `MWCarSfx` (turbo, caja recta,
   módulo AEMS) y `MWExhaustFx` (marcadores): dejarlos como ejemplo ("p. ej. el M3 GTR…") solo si explican un caso
   concreto. El menú y el archivo de controles son de la 08. Lo que es del auto de ejemplo (prefab, `.sent`, datos
   `bmwm3gtre46`) sí conserva el nombre.
6. **Regresión:** el BMW tiene que comportarse igual. En Play, por script: mismos valores de `CarSpec` cargados,
   velocidad máxima y aceleración 0–100 parecidas a antes (**medirlas antes de cambiar nada**), sonido y luces
   presentes, sin errores en consola. Probar también con `MWVehicle.DebugAsProxy`.
7. **Ranuras por ruta:** en el editor, un prefab de prueba con `MWCarDefinition` que solo trae `Handling` (p. ej. el del
   RX-8) y `BaseCar = bmwm3gtre46`: tiene que verse, sonar y manejar como el BMW con otras estadísticas. Probar también
   quitarle un componente al prefab de prueba (lo crea la red de seguridad) y una ranura con un `BaseCar` que no existe
   (error claro, sin errores por cuadro).
8. Regenerar `mwtest_rx8` (`tools/make_test_rx8_addon.py`) con el formato nuevo: solo `MWCarDefinition` con `Handling`
   propio y nada que apunte a archivos de la base. Lo publica el usuario junto con la base en el formato nuevo (es la
   prueba del pendiente 19 de BITACORA); no hace falta esperarla para seguir con 05–08.

## Listo cuando
No queda ninguna ruta de datos de auto escrita en los componentes, el BMW anda igual que antes en Play y un auto con
solo `Handling` propio anda tomando lo demás de la base.

## Estado
- [x] Paso 0: prefijo MW (145 clases, 8 archivos renombrados; el chat de la 08 ya puede seguir)
- [x] MWBaseInfo y MWCarDefinition
- [x] Componentes leen de la definición; `[Property]` quitadas/degradadas
- [x] make_addon_data.py y prefab del BMW
- [x] Regresión en Play: `MWCarSpec` idéntico (hash 417277618); 0–100 km/h antes 2,9–4,0 s, después 2,6–3,9 s (ruido de ±0,5 s
  del tiempo real del editor); vmáx antes 390–395, después 353–359 en 25 s (todavía acelerando); marcadores 12, flares 6,
  escapes 2; sin errores; `DebugAsProxy` sin errores
- [x] Auto con solo `Handling` (por ruta), componente faltante (red de seguridad) y `BaseCar` inexistente probados en el editor
- [x] mwtest_rx8 regenerado (0 rutas de la base). **Falta (usuario):** publicarlo con la base y probar en el juego real
  (BITACORA, pendiente 20)
