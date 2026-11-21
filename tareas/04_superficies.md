# Tarea 04: superficies

Lee primero `tareas/00_COMUN.md` (sobre todo "Escribir .csx") y `BITACORA.md`.

## Objetivo
Que cada superficie (asfalto, tierra, pasto, grava, agua/charcos…) tenga el agarre, el humo/polvo, las marcas y el
sonido del juego.

## Contexto
- MW usa la clase de atributos `simsurface` (`Generated/AttribSys/Classes/simsurface.h`): agarre, rozamiento,
  efectos (`TireSlipEffects`, `TireSkidEffects`, `TireDriveEffects`), `Aud_Skid_Type`, etc.
- La física lee la superficie en `Physics/Behaviors/SuspensionRacer.cpp` (buscar `SimSurface`). En el port,
  `MWVehicle.Probe(...)` devuelve un `SimSurface` y hoy todo es asfalto = 1.0.
- `tools/make_fx.py` ya exporta `simsurface` → efectos. `MWTireEffects.SetSurface(string)` existe, pero es global.

## Pasos
1. Exportar con una herramienta todas las colecciones `simsurface` con los campos que usan la física y los efectos.
2. Mapear materiales de s&box → superficie de MW: un componente o recurso con una tabla
   `surface de s&box (o tag) → colección simsurface`, que el usuario pueda editar para su mapa de circuito.
   El trace de cada rueda debe devolver la superficie (`SceneTraceResult.Surface`).
3. Superficie por rueda (no global) en física, humo, marcas y sonido de derrape.
4. Probar con un plano con 3-4 materiales y pedir al usuario que pruebe en su circuito.

## En el addon (.csx) — leer primero
Se trabaja en `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` (código `Assets/code/*.csx`, reglas en `00_COMUN.md` → "Escribir .csx"). Lo que diga abajo de `Code/MW/*.cs` describe la versión anterior en C# compilado (`nfsmw_handling/`), que queda como referencia.
- El suelo se consulta en `MWVehicle.Probe` (`Assets/code/MWVehicle.csx`), que ahora devuelve un `GroundHit`
  (`Hit`, `Normal`, `W`, `Surface`) en vez de parámetros `out`. `SimSurface` es una clase (`SimSurface.Asphalt`).
- Los datos nuevos (tabla simsurface, mapeo de materiales) van como JSON empaquetado: agrégalos a la lista `DATA` de
  `tools/make_addon_data.py` y léelos con una propiedad `ScriptResource` + `MWData.Text`.
- Comprobar qué expone el resultado de `Scene.Trace` en `.csx` (material/superficie del golpe) antes de diseñar.

## Código de PC (Ghidra)
Busca en `re/speed_decomp/index.tsv` o con Grep en `re/speed_decomp/`; una función puntual: `python -I tools/ghidra/ghidra_decomp.py func "<regex>"`. Los campos salen como offsets (`this + 0x..`): tradúcelos con los comentarios `// offset` de los `.h` del decomp.
- `SimSurface::Lookup`, `SimSurface::InitSystem`, `SimSurface::GetParentSurface`,
  `SuspensionRacer::GetWheelRoadSurface`, `WWorldPos::*` (cómo se obtiene la superficie bajo cada rueda).

## Archivos
`MWVehicle.Probe`, nuevo `MWSurfaces.cs` y datos en `Assets/data/surfaces/`. Con las tareas 01 (marcas) y
02 (sonido) solo hace falta exponer la superficie por rueda; ellas la usan.

## Estado
- [ ] Export de simsurface
- [ ] Mapeo de materiales
- [ ] Física por rueda
- [ ] Efectos por rueda
