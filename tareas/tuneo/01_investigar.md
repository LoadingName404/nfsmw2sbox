---
modelo: opus
esfuerzo: high
depende: []
toca: [BITACORA.md, tareas/tuneo/*.md (solo texto)]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tuneo 01: investigar el juego y Sandbox

Lee `tareas/tuneo/README.md`. Esta subtarea **no implementa**: responde con evidencia y deja el diseño para las demás.

## Preguntas sobre MW
1. **Color de serie:** de dónde sale el color con que aparece cada auto al elegirlo de serie o comprarlo en la
   concesionaria. Pistas: `RideInfo` / `SetStockParts` (`World/CarInfo.cpp`), `CustomizeManager.cpp`,
   `Frontend/Database/VehicleDB.cpp`, `pvehicle.DefaultPresetRide` (vacío en los 39 autos de `data/*.json`), la base de
   datos de piezas (`CarPartDatabase`, `GLOBAL/GlobalB.lzc`), los presets del frontend y las ranuras `CARSLOTID_*PAINT*`.
   Si el color sale de una pieza de pintura, leer su color (y tipo) del archivo donde esté.
2. **Tipos de pintura:** qué tipos tiene MW (brillante, metálica, perlada, etc.), cuántos colores, y qué parámetros
   de material usa cada uno (shader de la carrocería en PC: Ghidra). Qué se puede imitar con el material `complex` de
   s&box (`metalness`, `roughness`, tinte) y qué no.
3. **Tuneo de rendimiento:** las mejoras por paquete (motor, caja, suspensión, nitro, turbo, neumáticos, frenos,
   peso; niveles) y los ajustes finos del menú de MW (`CustomTuning.cpp`: dirección, manejo, frenos, altura, aerodinámica,
   nitro, turbo, marchas). Dónde están los datos (`attributes.bin`: `Physics/PhysicsUpgrades.cpp`,
   `PhysicsTunings.cpp`) y cómo cambian la física que ya portamos (`MWCarSpec`, `MWEngineRacer`, etc.).
4. **Piezas visuales:** qué ranuras se pueden cambiar en MW (kits de carrocería, alerones, capós, tomas de techo,
   llantas y su tamaño, polarizado de vidrios, luces, etc.), dónde vive cada modelo (en `CARS/<AUTO>/GEOMETRY.BIN` o en
   carpetas compartidas como alerones o llantas de marca) y qué pieza de qué auto es compatible con cuál. Tamaño
   aproximado por auto si se exporta todo.
5. **Vinilos y calcomanías:** solo ubicar los datos (`VINYLS.BIN` u otros) y estimar el trabajo, para la 07.

## Preguntas sobre s&box / Sandbox

**Código fuente del motor:** https://github.com/Facepunch/sbox-public (lo indicó el usuario). Leerlo con `gh` (`gh api
repos/Facepunch/sbox-public/contents/<ruta>`, `gh search code --repo Facepunch/sbox-public "<texto>"`) o con un clon
superficial **fuera de este repo** (por ejemplo `git clone --depth 1 https://github.com/Facepunch/sbox-public
C:\Users\wilia\proyectos\sbox-public`; no meterlo en `nfsmw2s&box`). Es el motor y el editor (componentes, `[Property]`,
red, `[Sync]`, serialización, `ProjectPublisher`); el código del **juego Sandbox** (el menú de C, el buggy) no está ahí:
ese se lee en `.bin/package.facepunch.sandbox.cll` del ítem 3832911306 (BITACORA). Comprobar que la versión del repo
coincide con la instalada (`editor_status` → `EngineVersion`) antes de sacar conclusiones finas.

6. **Editar con C:** cómo muestra Sandbox las propiedades de una entidad al seleccionarla con C (el buggy de
   Facepunch es el ejemplo): qué componentes y propiedades aparecen (`[Property]`, algún atributo propio de Sandbox,
   grupos, rangos, colores, listas para elegir), si se puede limitar qué se muestra, y quién puede editar. Leer el
   código de Sandbox (BITACORA explica cómo leer `.bin/package.facepunch.sandbox.cll` del ítem 3832911306) y probarlo
   en el editor con el BMW.
7. **Red:** cuando un jugador edita una propiedad con C, ¿quién la cambia (host, dueño del objeto, el que edita)? ¿Llega
   a los demás (`[Sync]`, snapshot)? ¿Qué pasa si el auto lo maneja otro jugador (el conductor es dueño, tarea 17)?
8. **Guardado:** ¿las propiedades editadas se guardan si el jugador guarda la partida o duplica el auto (duplicador,
   physgun)? ¿Qué hace falta para que se conserven?

## Resultado
Sección **"Tuneo: investigación"** en `BITACORA.md` con las respuestas y la evidencia (archivo y función), y el diseño
propuesto: qué componentes nuevos van en la base, qué datos genera cada herramienta y qué va en cada proyecto de auto.
Ajustar el texto de las subtareas 02–08 a lo decidido (y su modelo/esfuerzo si cambia la dificultad).

## Estado
- [x] Preguntas 1–5 (MW): BITACORA "Tuneo: investigación".
- [x] Preguntas 6–8 (Sandbox): leído en el código de Sandbox y del motor. En el editor solo se comprobó que un `.csx`
  con `[ClientEditable]`/`Sync(FromHost)`/`Range` analiza bien. Falta probar el menú de C en Play con el BMW (necesita
  un componente con `[ClientEditable]`: lo hará la 03 o la 04) y `[InspectorEditor]` (pendiente 24).
- [x] Diseño en BITACORA y subtareas 02–07 ajustadas (modelo y esfuerzo sin cambios). El lector de la base de piezas
  quedó en `tools/carparts.py` (solo lee; la 02 le agrega la salida de datos).
