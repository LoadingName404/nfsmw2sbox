---
modelo: sonnet
esfuerzo: medium
depende: [03, 04 (solo su paso 0, prefijo MW)]
toca: [Assets/code/MWSettingsPage.csx, MWControlsSettings.csx, MWControls.csx, (opcional) MWHud.csx, MWChaseCamera.csx]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 08: ajustes y controles comunes a todos los autos

## Objetivo
La página de ajustes y los controles son de la **base**, no del BMW: un solo lugar para todos los autos de la base.

## Cómo está
- `MWSettingsPage.csx`: `UtilityPage` con `[Group( "NFS Most Wanted" )]`, `[Title( "BMW M3 GTR" )]`.
- `MWControls.FileName = "nfsmw_bmw_m3_gtr_controls.txt"` en `FileSystem.Data`; `MWControlsSettings` lo edita.
- `MWSandboxCar.ReadDriverInput` y `MWChaseCamera` leen `MWControls`; la caja manual llega a
  `MWVehicle.AutomaticShift`.

## Qué hacer
Nombre decidido en la 03 (el usuario): la base se llama **MW Vehicle Base**. Se puede correr en paralelo con la 04
**después de su paso 0** (prefijo `MW` en las clases, que toca todos los `.csx`).
1. **Sacar "BMW M3 GTR" del menú**: `[Group( "MW Vehicle Base" )]`, `[Title( "Settings" )]`, también en comentarios y
   textos de `MWSettingsPage`, `MWControlsSettings` y `MWControls`.
2. Archivo de ajustes `mw_vehicle_base_controls.txt` en `FileSystem.Data`. **Migración:** si existe el archivo viejo
   (`nfsmw_bmw_m3_gtr_controls.txt`) y no el nuevo, copiarlo para que los jugadores no pierdan sus teclas.
3. Solo hay **una** página aunque haya varios autos instalados (vive en la base: los autos de terceros no traen código
   de la base, decisión de la 02).
4. Opcional (la 03 sacó estas opciones de los `[Property]` del prefab): km/h o mph del HUD (`MWHud.Metric`) y la cámara
   inicial (`MWChaseCamera.PovType`) como opciones del jugador en la página.
5. Probar en Play: la página aparece una vez, cambia una tecla, el BMW la respeta, migración desde el archivo viejo.

## Estado
- [x] Página y archivo de la base (`MW Vehicle Base` / `Settings`, `mw_vehicle_base_controls.txt`)
- [x] Migración del archivo viejo (`MWControls.MigrateOldFile`: copia y borra el viejo; `ResetFile` borra ambos)
- [ ] Probado en Play (sin errores en consola tras recargar; falta que el usuario lo vea en el menú)
- [ ] Opcional (km/h-mph, cámara inicial en la página): no hecho
