# Tarea 04: superficies

Lee primero `tareas/00_COMUN.md` y `BITACORA.md`.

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

## Archivos
`MWVehicle.Probe`, nuevo `MWSurfaces.cs` y datos en `Assets/data/surfaces/`. Con las tareas 01 (marcas) y
02 (sonido) solo hace falta exponer la superficie por rueda; ellas la usan.

## Estado
- [ ] Export de simsurface
- [ ] Mapeo de materiales
- [ ] Física por rueda
- [ ] Efectos por rueda
