# 01: objetos visuales locales de cada cliente

Lee `tareas/multijugador/README.md`.

## Síntomas (cliente en un servidor, en su auto y en el de otros)
- A veces desaparece el modelo entero: el personaje queda sentado en el aire.
- Las ruedas no giran ni doblan.
- La carrocería no se mueve (`MWBodyMotion`).
- No se ven flares de luces ni llamas/humo del escape.

## Causa probable (verificar primero)
`MWCarModel` arma el modelo **en ejecución** como hijos del auto, que es un objeto de red:
`new Sandbox.GameObject( GameObject, true, "Model" )` (≈ línea 74), `BodyPivot` (≈ 78), las cuatro ruedas (≈ 89) y
cada pieza (≈ 101). Si s&box replica esos hijos (el host/dueño los crea y viajan en la red), cada cliente termina con:
- copias que vienen del dueño, cuyo movimiento no se manda (ruedas y carrocería quietas), además de las propias;
- al cambiar de dueño (alguien se sube o se baja) la red refresca el objeto y puede borrar o duplicar esos hijos:
  el modelo desaparece y `MWCarModel` queda apuntando a objetos destruidos.

`MWCarLights` y `MWExhaustFx` dibujan sobre `CarModel.BodyPivot`: si es un objeto que no se mueve o ya no existe, no
hay flares ni llamas (`MWCarLights.OnUpdate` sale si `pivot == null`). El humo de neumáticos y las marcas sí se ven
porque crean sus objetos en la raíz de la escena (`scene.CreateObject()`, `new Sandbox.GameObject( true, "skid" )`).

## Qué hacer
1. Confirmarlo: en Play, mirar la jerarquía del auto (nombres y `Network` de los hijos "Model", "BodyPivot", ruedas) y
   si `NetworkMode` de esos hijos es distinto de `Never`. Si se puede, probar con un cliente (ver README).
2. Que todo objeto visual creado en ejecución sea **local**: `NetworkMode = NetworkMode.Never` (o la API que exista en
   `.csx`, verificar) antes de colgarlo del auto; o crearlo en la raíz de la escena y seguir al auto cada cuadro, como
   hacen las partículas. Lo mismo en cualquier otro componente que cree objetos (buscar `new Sandbox.GameObject`,
   `CreateObject`, `Components.Create`).
3. Revisar que al cambiar de dueño no se rehaga ni se pierda nada (subirse y bajarse varias veces).
4. Anotar en `00_COMUN.md` (sección "Escribir .csx") lo que se aprenda sobre objetos creados en ejecución dentro de un
   objeto de red.

## Qué debe probar el usuario
Con otro jugador: subirse y bajarse varias veces (los dos) y mirar desde afuera y desde adentro: el modelo no
desaparece, las ruedas giran y doblan, la carrocería se mueve al acelerar o cambiar, y se ven faros, traseras y llamas.

## Estado
- [x] Causa confirmada (2026-12-01) en el código del motor (`sbox-public`, `GameObject.Serialize.cs`): los hijos nuevos son
  `NetworkMode.Snapshot`; el dueño los mandaba en su snapshot y `NetworkRefresh` hace `DestroyImmediate` de los hijos
  `Snapshot` del cliente ausentes del refresco. Los `NotNetworked` / `NetworkMode.Never` no se serializan y el refresco
  los salta. (Cambiar de dueño por sí solo no refresca la jerarquía; lo que dispare el refresco en Sandbox no se vio.)
  No se miró la jerarquía en Play: el editor no estaba abierto.
- [x] Arreglado: `MWCarModel.MakeLocal` (Model, BodyPivot, ruedas y piezas) y lo mismo en los
  objetos de `MWCarLights` (FlareBatch), `MWParticles` y `MWTireEffects` (marcas), que están en la raíz de la escena y
  entraban en el snapshot de la escena para quien se une. `MWCarModel.OnUpdate` además sale si `_root` ya no es válido.
  `MWBodyMotion` y `MWExhaustFx` no crean objetos (usan el pivote y `MWParticles`).
- [x] Revisado en el editor (2026-12-01, como host): compila sin avisos; en Play, "Model", "BodyPivot", ruedas y piezas, y
  los `fx_*` de la raíz salen `NetworkMode Never` + `NotNetworked`. Lo que ve un cliente no se pudo probar desde el editor.
- [ ] Probado con dos jugadores
