---
modelo: opus
esfuerzo: high
depende: [02]
toca: [BITACORA.md, tareas/04..12 (solo texto)]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# 03: diseño de la base

## Objetivo
Definir qué es "un auto" para la base: el mínimo que alguien tiene que poner para tener un auto nuevo con el manejo
de MW, y qué pone la base sola. Sin código todavía (salvo pruebas chicas): el resultado es el diseño que implementan
las 04–08.

## Cómo está hoy (todo fijo al BMW)
- Cada componente tiene su propia ruta de datos con `bmwm3gtre46` adentro: `MWVehicle.CarFile`,
  `MWCarModel.ModelFile`, `MWCarLights.FxFile/ModelFile`, `MWExhaustFx`, `MWTireEffects.FxFile`,
  `MWBodyMotion.DataFile`, `MWCarSound.SoundFile/AemsModulesFile`, `MWChaseCamera.CameraFile`,
  `MWCollisionFx.FxFile` (grep `bmwm3gtre46` en `Assets/code`).
- `tools/make_addon_data.py` tiene `CAR = "bmwm3gtre46"` y el prefab fijo; su lista `DATA` es el mapa completo
  componente → propiedad → JSON.
- Página de ajustes "NFS Most Wanted > BMW M3 GTR" y archivo `nfsmw_bmw_m3_gtr_controls.txt` (`MWControls`).
- El modelo visual es la malla de MW (`MWCarModel` arma el `.mwm.json`); ruedas, luces y escapes salen de marcadores
  del modelo de MW. Un auto que no es de MW no tiene nada de eso.
- Prefab: 15 componentes en la raíz (ver `Assets/entity/nfsmw_bmw_m3_gtr.prefab`).

## Qué decidir
Ya decidido en la 02 (BITACORA, "Base de vehículos: distribución"): un addon base con todo el código, lo común y los
autos de MW nuestros; los autos de terceros son addons aparte sin código de la base. De ahí salen reglas que este
diseño tiene que respetar: rutas de cada auto bajo una carpeta propia; el prefab de un auto no referencia recursos de la
base (lo común lo carga la base sola); lo que guarda un prefab de auto (componentes, `[Property]`, campos de datos) no se
renombra ni se quita después; `MWCarDefinition` con `FormatVersion` y una constante de versión en la base; un
`<Auto>BaseCheck` en los addons de terceros; decidir si se prefijan las clases sin `MW` (`CarSpec`, `Tire`, `Gear`,
`Table`, `U`, `V3`...).

1. **Definición de auto**: un componente `MWCarDefinition` (o un recurso) que junte todo lo del auto: estadísticas
   (`CarSpec`), modelo, sonido, cámara, efectos, HUD. Los demás componentes leen de él y no tienen rutas propias.
   ¿Qué campos son obligatorios y cuáles tienen valor por defecto de la base?
2. **Dos tipos de auto**: (a) auto de MW convertido con las herramientas (malla, marcadores y datos de MW); (b) auto
   propio con un modelo de s&box, donde ruedas, luces y escapes son objetos hijos del prefab con nombre fijo y las
   estadísticas se eligen o editan. ¿Qué componentes sirven a los dos y cuáles cambian?
3. **Estadísticas**: qué campos de `CarSpec` tiene sentido que alguien edite a mano (potencia, marchas, peso, agarre,
   suspensión, dimensiones) y cuáles se derivan. Unidades. ¿Partir siempre de un auto de MW ("como el Porsche pero con
   más potencia")?
4. **Sonido**: un auto propio elige un banco de motor de MW por nombre (los que ya convierte `make_engine_loops.py`).
   ¿Qué viaja en el paquete de cada auto y qué en la base? (Regla de la 02: lo común en la base; un auto de tercero
   no puede usar un banco que la base no traiga, salvo que lo meta en su propia carpeta.)
5. **Lo común**: controles, página de ajustes, HUD, cámara, red, choques: todo de la base, una sola vez.
6. **Compatibilidad**: el BMW tiene que seguir igual (mismo manejo, sonido y aspecto) después de la refactorización.
7. **Nombre de la base**: hoy lo que debería ser de la base se llama como el BMW (menú "BMW M3 GTR", archivo
   `nfsmw_bmw_m3_gtr_controls.txt`, proyecto `nfsmw___bmw_m3_gtr` / "NFSMW - BMW M3 GTR", carpeta del addon, ítem del
   Workshop). Proponer al usuario el nombre de la base (para el menú, archivos y Workshop) y decidir qué se renombra
   y cuándo: el código en la 04, el menú en la 08, el proyecto y el Workshop en la 12. **Ojo:** cambiar el `Ident` del
   `.sbproj` o el ítem del Workshop puede cortar las actualizaciones a quienes ya lo tienen; decidirlo con la 02 y con
   el usuario.

## Resultado
Sección **"Base de vehículos: diseño"** en `BITACORA.md`: la definición de auto campo por campo, el prefab mínimo de
un auto de cada tipo, qué componente lee qué, y el orden de implementación. Ajustar el texto de las tareas 04–12 a lo
decidido.

## Estado
- [x] Diseño escrito en BITACORA (2026-12-06, "Base de vehículos: diseño"): `MWCarDefinition` campo por campo, ranuras
  con caída a `BaseCar`/`SoundCar` de la base, tipos `Mw`/`Prefab`, prefab de cada tipo, qué componente lee qué,
  `[Property]` que se quitan o degradan, estadísticas, sonido, compatibilidad y orden de implementación.
- [x] Nombre de la base elegido por el usuario: **MW Vehicle Base** (no cambian `Ident`, carpeta ni ítem del Workshop).
- [x] Clases sin prefijo: se prefijan todas con `MW` (paso 0 de la 04).
- [x] Prueba chica: `FileSystem.Mounted.ReadAllText` de un `.csx` de datos anda en el editor y el paquete publicado
  3843708092 guarda los `.csx` como archivos sueltos. Falta confirmarlo en el juego real (pendiente 19 de BITACORA).
- [x] Tareas 04–12 ajustadas (05 ahora depende de la 04; 08 del paso 0 de la 04) y `README.md`.
