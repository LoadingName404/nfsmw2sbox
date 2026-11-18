# Plan: manejo de NFS Most Wanted en s&box

Objetivo: un componente de s&box que haga que un auto se maneje igual que en NFS:MW (PC 1.3),
portando el código del decomp (`nfsmw-main`) y usando los datos reales de la copia limpia
(`nfsmw original compiled`). Proyecto personal; los modelos de MW se reemplazarán antes de publicar
cualquier cosa.

## Decisiones de diseño

1. **Portar, no reinventar.** Traducir C++ → C# manteniendo la estructura y los nombres del juego
   (`Chassis`, `SuspensionRacer`, `Tire`, `EngineRacer`, `Differential`…). Así cada función en C#
   se puede comparar 1:1 con el decomp y con `speed.exe` en Ghidra.
2. **Simular en unidades de MW.** Internamente todo en metros, kg, segundos y ejes de MW.
   La conversión a s&box (pulgadas, Z arriba) ocurre solo en una capa de borde.
3. **Paso fijo.** La física de MW corre a paso fijo (`Sim::GetTimeStep()`, del Scheduler).
   Confirmar el valor exacto y configurar el fixed update de s&box igual, o subdividir dentro del
   componente.
4. **Cuerpo rígido: empezar con el de s&box.** Usar `Rigidbody` de s&box y aplicar las fuerzas de
   MW en `OnFixedUpdate`. Si las mediciones muestran diferencias por la integración, pasar al
   integrador propio portado de `RigidBody.cpp` y usar s&box solo para colisiones y raycasts.
5. **Ruedas con raycasts.** MW consulta el mundo con su propio sistema de colisiones (WCollider);
   aquí se reemplaza por un raycast/shape-trace por rueda, que devuelve normal, distancia y
   superficie.
6. **Datos fuera del código.** Los parámetros de cada auto viven en un recurso (JSON o
   `GameResource`) generado desde `attributes.bin`, no escritos a mano.

## Fases

### Fase 0: preparación
- [x] Crear el proyecto de s&box (`.sbproj`) dentro de `nfsmw2s&box/` → `nfsmw_handling/nfsmw_handling/`.
- [ ] Cargar `speed.exe` (sin SecuROM) en Ghidra con los símbolos de `config/SPEED_EXE_1_3/symbols.json`,
      para verificar funciones del decomp que estén marcadas como NonMatching.
- [x] Elegir **un auto de referencia**: BMW M3 GTR de la historia = colección `bmwm3gtre46`
      (`bmwm3gtr` es una versión más débil del mismo auto).

### Fase 1: extraer los datos
- [x] Leer `GLOBAL/attributes.bin` (base VLT) de la copia limpia. Guía: el código de
      `AttribSys` del decomp, más `symbols/vlt.txt` y `symbols/hashes.txt` para resolver nombres.
- [x] Exportar a JSON las clases que usa la física: `pvehicle`, `chassis`, `tires`, `brakes`,
      `engine`, `transmission`, `induction`, `nos`, `rigidbodyspecs`.
      Las estructuras están en `src/Speed/Indep/Src/Generated/AttribSys/Classes/*.h`.
- [ ] (parcial: M3 GTR y M3 GTR e46 hechos) Empezar solo con el auto de referencia y, cuando funcione, exportar todos.

### Fase 2: núcleo de la simulación en C# (sin s&box)
Biblioteca C# pura, para poder probarla sin el motor:
- [x] Tipos de matemática y unidades (`UMath`, Vector3/Matrix con la convención de MW).
- [x] `Chassis::State` y `ComputeState`.
- [x] `SuspensionRacer::Tire`: `ComputeLateralForce`, `UpdateLoaded`, `UpdateFree`,
      `CheckForBrakeLock`, `GetPilotFactor`.
- [x] `SuspensionRacer`: `DoAerodynamics`, `DoDriveForces`, `DoWheelForces`, `TuneWheelParams`,
      `DoDrifting`, `CalcYawControlLimit`, `Differential::CalcSplit`, `DoTireHeat`.
- [x] `EngineRacer`: curva de torque, `DoThrottle`, `DoShifting` / `AutoShift`, `DoInduction`,
      `DoNos`, `LimitFreeWheels`, velocímetro.
- [x] Dirección: `DoHumanSteering`, `CalculateMaxSteering`, `CalculateSteeringSpeed`
      y las ayudas de `PInput`.

### Fase 3: integración con s&box
- [x] Componente `MWVehicle`: lee el recurso del auto, crea el estado y llama a la simulación en
      cada paso fijo.
- [x] Capa de conversión de unidades y ejes (MW ↔ s&box).
- [x] Raycasts de ruedas y suspensión. (pendiente: tabla de superficies; hoy todo es asfalto = 1.0)
- [x] Input (teclado y mando) → `PInput`.
- [x] Cámara de persecución sencilla y HUD de depuración (velocidad, RPM, marcha, slip por rueda).

### Fase 4: validación contra el juego real
- [ ] **Lector de telemetría externo** (app C# que lee la memoria de `speed.exe` mientras corre la
      copia limpia; no se instala nada en el juego). Registra cada frame la velocidad, las RPM, la
      marcha, el slip por rueda y la velocidad de guiñada.
- [ ] Maniobras de prueba en el juego y en s&box, comparando las curvas:
      aceleración 0–max, frenada, curva a radio constante, derrape con freno de mano,
      cambio de marchas.
- [ ] Ajustar hasta que las curvas coincidan. Si no coinciden por la integración → decisión 4
      (integrador propio).

### Fase 5: extras (después)
- [ ] Speedbreaker (`mGameBreaker`, ya está en `SuspensionRacer`).
- [ ] Todos los autos y las piezas de tuning (`PhysicsUpgrades`, `Physics::Tunings`).
- [ ] Colisiones contra paredes (`DoWallSteer`, `OnCollision`), aerobatics y reset.
- [ ] Sonido del motor, daños, IA y tráfico: fuera del alcance inicial.

## Riesgos
- **Código NonMatching:** el decomp puede tener errores en estas funciones. Ante comportamientos
  raros, verificar contra Ghidra.
- **Diferencias de colisión:** el mundo y los colliders de s&box no son los de MW; afecta los
  choques más que el manejo en sí.
- **Coma flotante:** la PC usaba x87, así que no habrá igualdad bit a bit; el objetivo es que las
  curvas coincidan dentro de un margen pequeño.

## Estado (2026-11-17)

Lo que hay hoy:
- `tools/vlt_extract.py`: lector de `attributes.bin` (formato VPAK/vault deducido del decomp). Lista colecciones
  (`--list-class pvehicle`) y exporta un auto completo con herencia resuelta (`--car bmwm3gtre46`).
- `tools/make_carspec.py`: convierte esa salida al JSON que lee s&box (`Assets/data/cars/*.json`).
- `tools/read_pc_consts.py`: lee constantes de `speed.exe` usando `config/SPEED_EXE_1_3/symbols.json`.
- `nfsmw_handling/.../Code/MW/`: el port. `MWVehicle` es el componente; la física corre en ejes de MW y
  se integra como `RigidBody::DoIntegration`, pero s&box mueve el cuerpo (y resuelve choques) con esas velocidades.
- Escena `minimal`: suelo grande, auto (caja azul) y cámara de persecución. Paso fijo a 60 Hz.

Controles: W/S gas/freno (S en parado = reversa), A/D dirección, Espacio freno de mano, Shift nitro,
R reiniciar, rueda del ratón = cambio manual (en automático hace "sport shift").

Hallazgos:
- `GripFactor = 2.5` confirmado en `speed.exe` (el decomp lo marcaba como dudoso).
- En PC, `ComputeLateralForce` multiplica además por `pLatForceMultipliers[2]` (entero protegido por SecuROM).
  En disco vale -2 (sabotaje: invierte la fuerza lateral) y el código protegido lo corrige al arrancar.
  Se asume 1 (= fórmula de consola). Verificar en fase 4 leyendo `0x8F8A98+8` con el juego corriendo.
- El paso de simulación del juego no está en el decomp; se asume 60 Hz (las ventanas de promedio usan 60).
  Verificar en fase 4.

Pendientes conocidos (aproximaciones):
- Dimensiones de la caja del auto (`HalfExtentsMeters`) estimadas a mano; afectan inercia, COG y posición
  de las ruedas. Sacarlas de la geometría de `CARS/BMWM3GTRE46`.
- `MaxInductedTorque` aproximado (no está decompilado). No afecta a autos sin turbo como el M3 GTR.
- Impulso de choques (`OnCollision`) convertido a m/s de forma aproximada.
- Sin superficies (todo asfalto), sin speedbreaker conectado a una tecla, sin tunings ni piezas.

## Modelos, partículas y sonido (2026-11-17)

Nuevas herramientas (todas leen la copia limpia del juego):
- `tools/bchunk.py`: árbol de bChunks de cualquier .BIN/.BUN.
- `tools/ealz.py`: descompresores JDLZ / HUFF / RAWW / COMP (portados de Misc/LZCompress.cpp).
- `tools/tpk.py`: paquetes de texturas (comprimidos y normales), DXT1/3/5, ARGB y P8 → PNG.
- `tools/geometry.py`: geometría PC (vértices de 36 bytes, triángulos u16, grupos por textura).
- `tools/make_car_model.py <assets> <auto> [color]`: modelo .mwm + texturas + .vmat + posiciones de ruedas.
- `tools/make_fx.py <assets> <auto>`: efectos de neumáticos (simsurface, emittergroup, emitterdata) y sprites.
- `tools/make_sound.py <assets> <auto>`: motor GINSU + parámetros de mezcla + chirridos.
- `tools/abk.py`: muestras de bancos AEMS (.abk, EA-XA v2) → WAV.

Componentes nuevos en el auto: `MWCarModel`, `MWTireEffects`, `MWEngineSound`, `MWSkidSound`.

Fieles al juego:
- Modelo LOD A con todas sus piezas; ruedas en `ecar.TireOffsets`, giran, doblan y siguen la suspensión;
  luces de freno con textura apagada/encendida. La caja de la física ahora sale del modelo (4,58 × 1,87 × 1,26 m).
- Humo: emisores reales (`fxtd_sl_asphalt`, `fxtd_sk_asphalt`) con sus umbrales, curvas de color/tamaño/rotación,
  arrastre y gravedad; sprites recortados del atlas del juego.
- Marcas: reglas de CarRenderConn (intensidad, ancho por rueda, textura SKID_ROAD).
- Motor: GINSU completo (decodificador EA-XA + síntesis por ciclos) con la grabación del juego (el M3 GTR usa la del
  TVR Cerbera) y la mezcla aceleración/desaceleración de SFXCTL_HybridMotor.

Aproximaciones / pendientes:
- Pintura: color liso; falta el vinilo de la historia (VINYLS.BIN) y el shader de pintura del juego.
- Colores de partículas y alfa de marcas con la convención PS2 (0x80 = 1.0): verificar contra el juego.
- Marcas con TrailRenderer: alfa por tramo, no por segmento como el juego.
- Motor: falta la capa AEMS (bancos CAR_66_ENG_MB_*.abk, su lógica es código x86 compilado) y el "torque" del
  sonido se aproxima con el acelerador.
- Chirridos: muestras reales, pero la lógica del módulo FX_SKID está aproximada.
- Sin sonidos de cambios, nitro, turbo ni viento todavía (mismos bancos AEMS).
