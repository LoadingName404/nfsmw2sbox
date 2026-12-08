---
modelo: opus
esfuerzo: high
depende: []
toca: [Assets/code/MWVehicle.csx (parte de choques), Assets/code/MWCollision.csx, prefab de la base (Rigidbody/colisionador), tools/make_addon_data.py (si cambia el prefab), BITACORA.md]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tarea 14: que la física de s&box no pelee con los choques de MW

## Problema (lo vio el usuario)
Las colisiones de s&box interfieren con las que portamos de MW: al chocar, el auto recibe **dos respuestas** (la del
`Rigidbody` + `BoxCollider` de s&box y la de `Dynamics::Collision::Moment` de MW), y el resultado no se parece al juego.

## Estado actual (leer en BITACORA, sección de choques, antigua tarea 05)
- **Detección (APROXIMACIÓN):** s&box resuelve primero el contacto del `BoxCollider`; si cambió la velocidad que
  pedimos, `MWVehicle.FindContact` barre la caja (`Scene.Trace.Sweep(Rigidbody, ...)`) hacia −Δv, corrige la normal con
  un rayo corto y elige el punto de contacto. O sea: **hoy dependemos de que s&box choque** para enterarnos del choque.
  `.csx` no tiene `Collision`/`ICollisionListener`.
- **Respuesta:** `RigidBody::ResolveWorldCollision` / `ResolveGroundCollision` + `RBVehicle::ModifyCollision` portados
  de PC (`MWCollision.csx`), aplicados **encima** de lo que ya hizo s&box. Contra cuerpos dinámicos se deja solo la
  respuesta de s&box (React de dos cuerpos no portado).
- Oyentes: suspensión (`SuspensionRacer.OnCollision`), `MWCollisionFx`, `MWCollisionSound`, cámara, `MWResetCar`.
- Solo con conductor (multijugador 04); sin conductor el auto es una prop normal de s&box (physgun, empujarlo).
- Pendiente 10 de BITACORA: en aterrizajes fuertes la caja de s&box toca el suelo (otra fuente de rebote).

## Objetivo
Mientras alguien maneja, **una sola respuesta de choque: la de MW**, con la detección propia (barridos) en lugar de
"esperar a que s&box choque". Sin conductor, que siga siendo una prop de s&box normal. Choques contra props y otros
autos razonables (no atravesarlos, no salir disparados).

## Qué hacer
1. **Reproducir y medir** en Play (piso y pared de `BoxCollider`, como en la tarea 05): de frente a ~130 km/h, roce a
   20°, caída de 3 m, aterrizaje fuerte, contra una prop dinámica y contra otro auto. Registrar por paso la velocidad
   antes/después del contacto de s&box y después de la respuesta MW, para ver cuánto aporta cada uno (rebote doble,
   pérdida de velocidad de más, giros raros).
2. **Investigar el motor** (fuente: https://github.com/Facepunch/sbox-public, con `gh` o un clon superficial fuera de
   este repo, p. ej. `C:\Users\wilia\proyectos\sbox-public`; comparar con el `EngineVersion` instalado):
   qué deja tocar `.csx` del contacto físico: `Collider.Friction`/`Elasticity`/`Surface`, `IsTrigger`, etiquetas y
   reglas de colisión (`Scene.PhysicsWorld`/collision rules del proyecto: ¿un addon puede agregar una regla o solo
   usar etiquetas existentes?), `Rigidbody` (`MotionEnabled`, `Gravity`, `RigidbodyFlags`, `EnhancedCcd`, masa/inercia
   override), `PhysicsBody` y sus contactos, y si hay alguna forma de recibir contactos sin `ICollisionListener`.
3. **Elegir el enfoque** (justificar en BITACORA). Opciones a evaluar, no exhaustivas:
   - **A. Caja de s&box sin respuesta mientras se maneja:** fricción y elasticidad 0 (o superficie propia) y la
     respuesta entera de MW; ojo, el contacto de s&box igual frena la penetración (empuje de separación).
   - **B. Cuerpo cinemático / sin colisión con el mundo mientras se maneja**, y toda la detección por barridos propios
     (`Scene.Trace.Sweep`/`Box`) cada paso, como el juego (detección de MW: ver en el decomp/Ghidra cómo busca
     contactos el RigidBody de PC: `Sim::Collision`, `WCollider`, `WCollisionMgr`). Riesgo: atravesar cosas, props que
     ya no empujan al auto, y otros jugadores/props que no lo ven como sólido.
   - **C. Mixto:** colisionador de s&box solo para props dinámicos y otros autos (dos cuerpos) y MW contra el mundo
     estático (etiquetas / reglas de colisión).
   Lo que cambie al subir o bajar del auto tiene que volver atrás limpio (y en red: lo decide quien simula).
4. **Implementar** en la base (vale para todos los autos; nada fijo al BMW). Marcar con `APROXIMACIÓN:` lo que no sea
   del juego. Si cambia el prefab de la base, correr `tools/make_addon_data.py` y revisar que los autos aparte
   (`nfsmw_<auto>/`) hereden el cambio (los regenera `make_car_project.py --regen`; avisar al usuario si hay que
   republicarlos).
5. **Pendiente 10** (aterrizajes): en el juego el choque cuerpo-suelo no usa una caja de física sino las **cajas de
   `CollisionGeometry` del auto** (primitivas `VSGROUND`, `RigidBody::DoInstanceCollision2d` → `ResolveGroundCollision`
   con empuje por la penetración más profunda). Portarlo (datos con una herramienta en `tools/`, no a mano) encaja con
   las opciones B/C; si el enfoque no lo cubre, dejarlo anotado.
6. **Multijugador:** auto contra auto con dos conductores (cada uno simula el suyo: ¿quién responde?), auto manejado
   contra auto vacío, y el physgun agarrando un auto con conductor. Probar con 2 instancias si se puede; si no, dejar
   la prueba exacta para el usuario.

## Verificación
Repetir las mediciones del paso 1 y compararlas con las de la tarea 05 (BITACORA: de frente a 137 km/h se detiene en
seco; roce a 20° baja de 133 a ~98 km/h; caída de 3 m sin rebote) y con el juego: el usuario prueba en MW lo mismo
(pared de frente, roce, salto) y compara. Sin conductor: physgun, empujar con el jugador, que caiga y quede quieto.

## Al terminar
BITACORA: actualizar la sección de choques (detección y respuesta), el pendiente 10 y "Dudas abiertas / pendientes".
Decirle al usuario qué probar en el juego real (solo y con 2 jugadores).

## Estado
- [x] Mediciones antes del cambio (2026-12-07, `tools/sbox/test_collisions.cs`; valores en BITACORA, "Choques: una sola respuesta")
- [x] Investigación del motor y enfoque elegido (BITACORA): **C, mixto**: lo estático lo detecta y resuelve MW
  (`MWWorldCollision.csx`, barridos de las primitivas VsWorld + `DoInstanceCollision2d` con la malla de suelo), lo
  dinámico lo resuelve s&box con colisionadores metidos 3 cm dentro de las cajas VsObjects.
- [x] Implementado en la base (`MWVehicle.csx`, `MWWorldCollision.csx` nuevo, `MWCarModel.csx`/`MWCarSpec.csx` (datos),
  `tools/collision_geom.py` nuevo, `make_car_model.py`, `make_carspec.py`; datos del BMW regenerados y empaquetados).
  Los autos aparte (`nfsmw_<auto>/`) heredan el código de la base y, sin regenerar, usan la caja por defecto; con
  `make_car_project.py --all --regen` tendrían la geometría del juego (hay que republicarlos). No se regeneraron.
- [x] Pendiente 10 resuelto (choque cuerpo-suelo del juego; la caja de s&box ya no toca el suelo)
- [ ] Probado: solo y sin conductor, sí (por script en el editor); **multijugador sin probar** (prueba para el usuario
  en la respuesta y en BITACORA, pendiente 23). Falta comparar con el juego.
