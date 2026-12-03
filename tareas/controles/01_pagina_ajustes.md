# 01: página de ajustes en el menú de Sandbox

Lee `tareas/controles/README.md` (sobre todo "La referencia: el addon de Junior").

## Objetivo
Una página en el menú de utilidades de Sandbox, en un grupo propio (por ejemplo `NFS Most Wanted` → `BMW M3 GTR` o
`Controles`), con:
- un selector de tecla por acción del auto (lista en la 02);
- el interruptor **Caja manual** (la 03 lo usa; aquí solo se guarda);
- un botón para volver todo a los valores por defecto.

Los ajustes son **de cada jugador** y quedan guardados entre partidas.

## Qué hacer
1. **Verificar en el editor** qué partes del patrón de Junior andan en nuestro `.csx` antes de escribir nada grande:
   - que `UtilityPage`, `UISheet`, `UISheet.PropertiesAndButtons` y `[Button]` se puedan usar desde un script de addon
     (son del juego Sandbox: `ParentPackage: facepunch.sandbox`);
   - `FileSystem.Data` (`FileExists`, `ReadAllText`, `WriteAllText`) desde `.csx`;
   - lo que `00_COMUN.md` marca como prohibido y Junior usa (`TryGetValue( out var )`, `int.TryParse`, propiedades
     `=>`, `static readonly` en clase nueva). Si falla, usar la alternativa de siempre (`ContainsKey` + indexador,
     `{ get; private set; }`, campos de instancia). Anotar el resultado en `00_COMUN.md`.
2. Tres archivos nuevos en `Assets/code/` (prefijo `MW`):
   - `MWSettingsPage.csx`: la página (`UtilityPage` + `UISheet` apuntando a la instancia de ajustes).
   - `MWControlsSettings.csx`: el lado del menú. Una propiedad por ajuste que lee y escribe el archivo.
   - `MWControls.csx`: el lado del auto. Lee el archivo con caché (relee cada ~1 s, o cuando el menú avise), con un
     `ClientInput` por acción y `ManualTransmission` (bool).
   Un solo lugar para los ids y los valores por defecto, que hoy son los `ClientInput` de `MWSandboxCar` (no
   duplicarlos a mano en dos archivos como Junior; si Breen no deja compartir una clase estática, que uno llame al otro).
3. Archivo propio en `FileSystem.Data`, con nombre que no choque con otros addons (por ejemplo
   `nfsmw_bmw_m3_gtr_controls.txt`).
4. Que se publique: los `.csx` de `code/` ya viajan (`publish_workshop.cs`). Correr `make_addon_data.py` si la página
   necesita algo por ruta. La página no va en el prefab: Sandbox la encuentra por su tipo (verificar que aparece en el
   juego real y no solo en el editor).
5. Textos de la página en inglés y español, si Sandbox lo permite; si no, en inglés.

## Qué debe probar el usuario
Abrir el menú de Sandbox, encontrar la página, cambiar una tecla, cerrar y volver a abrir el juego: el cambio sigue.
Botón de restablecer. Con otro jugador: sus ajustes no cambian los tuyos.

## Estado
- [x] Patrón de Junior verificado en el editor (2026-12-03; resultado en `00_COMUN.md`, "Controles 01")
- [x] Página y guardado: `MWSettingsPage.csx`, `MWControlsSettings.csx`, `MWControls.csx`. Archivo
  `nfsmw_bmw_m3_gtr_controls.txt` en `FileSystem.Data`. Probado en el editor (Play): la página se arma con los 12
  selectores, el interruptor y el botón; guardar, leer, restablecer y la lectura con caché de `MWControls` andan.
- [ ] Probado en el juego real (página en el menú, que el cambio quede al reabrir el juego, 2 jugadores)
- Textos solo en inglés: los títulos son atributos literales y los tokens `#...` de Sandbox salen de su carpeta
  `Localization`, que el addon no publica.
- Pendiente: correr `tools/make_addon_data.py` cuando Python vuelva a funcionar (en esta PC está roto), para que la
  lista `MWAddonFiles.Scripts` tenga los tres archivos. La publicación igual los sube (toma toda la carpeta `code`).
- Para la 02/03: nadie lee `MWControls` todavía. Uso: una instancia por componente (`new MWControls()` en `OnAwake`),
  `Controls.Get( MWControls.Gas ).LocalDown()`, `Controls.ManualTransmission`.
