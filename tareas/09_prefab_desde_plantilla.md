---
modelo: qwen
esfuerzo: —
supervisa: sonnet
depende: [01, 04, 05]
destino: nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets/entity/nfsmw_911turbo_qwen.prefab
plantillas: [nfsmw_handling_addon/nfsmw___bmw_m3_gtr/Assets/entity/nfsmw_bmw_m3_gtr.prefab]
verificar: json
toca: [el prefab y el .sent del segundo auto]
---
> **ALTO:** esta tarea la ejecuta **Qwen** (local) y la supervisa **Sonnet**. Si eres un chat de Claude y tu modelo no
> es Sonnet, no hagas nada: díselo al usuario y espera. Si eres Sonnet, **no escribas el prefab tú**: completa la
> sección del supervisor, lanza `tools/qwen/ejecutar.ps1` y revisa (regla en `tareas/README.md`).

# 09: prefab del segundo auto desde la plantilla del BMW

(El supervisor reemplaza `911turbo`, `<CARPETA>` y los valores de la definición antes de lanzar; este bloque es lo que
ve Qwen.)

Copia el prefab de la plantilla (`nfsmw_bmw_m3_gtr.prefab`) para el auto `911turbo`. Cambia **solo**:
- en el componente `MWCarDefinition`: `CarId` y `BaseCar` → `911turbo`, `DisplayName` → `911turbo`, y en cada recurso
  (`Handling`, `MwModel`, `MwMesh`, `CarFx`, `TireFx`, `CollisionFx`, `BodyMotion`, `Camera`, `Sound`, `SoundModules`)
  la ruta `mw_addon/cars/bmwm3gtre46/...` → `mw_addon/cars/911turbo/...` (mismo nombre de archivo);
- el nombre del objeto raíz: `911turbo`;
- las posiciones de los hijos `Seat` y `Eye`: (no se dan: déjalas como están).
No cambies ningún otro componente ni valor. No inventes campos. Deja los `__guid` como están (el ejecutor pone
GUIDs nuevos). Responde solo con el JSON completo en un bloque de código.

---

## Notas para el supervisor (Qwen no ve esto)
1. Elegir el segundo auto con la 10 (uno de tracción o motor distinto al BMW), correr `tools/make_all.py <auto>` (05).
2. Completar el encabezado (`destino`) y el bloque de arriba con los valores reales. Si el prefab es muy largo para
   `num_ctx 8192`, partir: que Qwen escriba solo el componente `MWCarDefinition` y el supervisor lo inserta.
3. Lanzar: `powershell -ExecutionPolicy Bypass -File tools/qwen/ejecutar.ps1 tareas/09_prefab_desde_plantilla.md`.
4. Revisar el diff contra la plantilla: solo deben cambiar los campos pedidos. Después, `make_addon_data.py <auto>`
   para rellenar recursos y `MWAddonFiles` (si la 05 ya hace el prefab entero, esta tarea solo mide si Qwen sirve para
   esto: decidir con el usuario si vale la pena correrla).
   El `.sent` y el prefab de un auto de MW de la base van en `entity/` (como el BMW); los de terceros, en su carpeta.
5. El `.sent`: segunda pasada con `destino` = el `.sent` y plantilla `bmw_m3_gtr.sent` (JSON corto: Qwen lo hizo
   idéntico en la prueba).
6. Anotar aquí qué corrigió el supervisor a mano y cuántos intentos hizo Qwen (sirve para medir si vale la pena).

## Estado
- [x] Prefab del 911 Turbo (`entity/nfsmw_911turbo.prefab`) lo generó `make_addon_data.py` (05): ids, rutas, nombre y GUIDs correctos, revisado con diff. Qwen NO se necesita para esto.
- [ ] Prueba de Qwen con el prefab entero (14,5 KB): intento 1 agotó el tiempo de espera (>10 min) sin respuesta. 
- [x] Prueba con solo el componente `MWCarDefinition` (JSON inline, ~1 KB): OK al 1.er intento, 11,5 s, idéntico al de `make_addon_data.py`, sin correcciones a mano. Conclusión: Qwen sirve para fragmentos chicos; no para el prefab entero (num_ctx 8192). Prueba en `tools/qwen/respuestas/09b_def.md`.
- [x] `.sent` del 911 Turbo: OK al 1.er intento, 83,9 s, solo cambian `Prefab`, `Title` y `Description`, sin correcciones. Queda en `tools/qwen/respuestas/911turbo.sent` (tarea en `09c_sent.md`), copiado a `Assets/entity/911turbo.sent`.
- [x] Correcciones a mano: ninguna (2 de 2 fragmentos chicos al 1.er intento; prefab entero: timeout).
