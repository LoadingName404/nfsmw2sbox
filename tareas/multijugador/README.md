# Multijugador (tarea 17)

Lee primero `tareas/00_COMUN.md`, `BITACORA.md` (párrafo **Multijugador (2026-11-30)** en la sección del addon) y
`tareas/15_addon_sandbox.md`. Cada archivo de esta carpeta es una subtarea para un chat: *"lee
tareas/multijugador/NN_xxx.md y empieza"*. Si encuentras otra falla de red, agrégala como subtarea nueva aquí.

**Esto no es del juego** (MW no tiene este multijugador): no hay nada que portar 1:1. Lo que sí sale del juego (cómo se
dibujan ruedas, luces, sonido) se sigue portando como siempre; la red solo decide quién calcula qué y qué se manda.

## Cómo está hoy (2026-11-30)
- Al sentarse alguien, el host le pasa la propiedad del auto (`MWSandboxCar.UpdateOwner`: `AssignOwnership`; al
  bajarse `DropOwnership`; `NetworkOrphaned.Host` si se desconecta). El conductor lee sus teclas y simula.
- El dueño copia en `MWNetState.csx` (`[Sync]`) motor, controles, velocidades y por rueda giro, deslizamiento y
  dirección (la compresión no: cada cliente apoya las ruedas con su trazo, ver 03). En los demás `MWVehicle` no simula y `MWNetState.ApplyTo` carga esos valores en sus
  objetos de simulación (EngineRacer, SuspensionRacer, MWBody, VehicleContext), para que el resto lea igual.
- Sin conductor nadie simula: es un objeto de s&box (multijugador 04).

## Lo que vio el usuario siendo cliente en un servidor (2026-12-01)
Funciona: manejo, HUD, cámaras, sonido propio y de los demás.
Falla (en su auto y en el de otros):
1. A veces desaparece el modelo entero: queda el personaje sentado en el aire.
2. Las ruedas no giran ni doblan.
3. No se ven luces (faros, traseras, freno, reversa), humo del escape ni llamas. Sí se ven humo de neumáticos y marcas.
4. La carrocería no se mueve al acelerar ni al cambiar (siempre quieta).
5. Como cliente no se puede bajar del auto.

## Cómo lo quiere el usuario
- **Choques y simulación:** activos solo cuando hay alguien al volante; los calcula el conductor y solo manda su
  posición (sin verificación anti-trampas).
- **Sonido:** el sistema de sonido arranca solo cuando hay alguien adentro y lo calcula cada cliente. Para los autos de
  otros, cada cliente recibe datos (velocidad, marcha, RPM…) y calcula el sonido él mismo; nunca recibe sonido hecho.
- **Autos de otros:** no mandar ni calcular la suspensión. Lo mínimo para que las ruedas queden apoyadas en el suelo (y
  colgando dentro del auto cuando va en el aire), y que giren y doblen.

## Subtareas (orden sugerido)
| Archivo | Qué | Toca |
|---|---|---|
| [01_objetos_locales.md](01_objetos_locales.md) | Modelo, ruedas, carrocería y flares creados en ejecución: que sean locales de cada cliente (causa probable de las fallas 1–4) | `MWCarModel`, `MWCarLights`, `MWExhaustFx`, `MWBodyMotion` |
| [02_bajarse_cliente.md](02_bajarse_cliente.md) | Bajarse siendo cliente | `MWSandboxCar` |
| [03_ruedas_remotas.md](03_ruedas_remotas.md) | Ruedas de autos ajenos: apoyo mínimo en el suelo, giro y dirección, sin datos de suspensión | `MWNetState`, `MWCarModel` |
| [04_simular_solo_con_conductor.md](04_simular_solo_con_conductor.md) | Simulación y choques de MW solo con alguien al volante; sin conductor, objeto físico normal | `MWVehicle`, `MWSandboxCar`, `MWCollision*` |
| [05_sonido_por_cliente.md](05_sonido_por_cliente.md) | Sonido solo con conductor, calculado en cada cliente con datos recibidos | `MWCarSound` y familia, `MWNetState` |
| [06_luces_y_efectos_remotos.md](06_luces_y_efectos_remotos.md) | Luces, humo de escape y llamas en todos los clientes | `MWCarLights`, `MWExhaustFx` |
| [07_sonido_autos_ajenos.md](07_sonido_autos_ajenos.md) | Sonido de los autos de otros como en MW (`EAXAITunerCar`, canales de IA del mezclador) y costo de AEMS en `.csx` | `MWCarSound`, `MWMixer`, `MWAems` |

01 va primero: probablemente arregla gran parte de 03 y 06, que después solo afinan. 01, 03 y 06 tocan archivos
comunes (`MWCarModel`, `MWCarLights`): no correrlos a la vez. 05 lo puede tomar el chat de sonido (tarea 02).

## Cómo probar
- El editor abierto es el **host**: sirve para ver errores y el camino del dueño, no lo que ve un cliente.
- Lo que ve un cliente solo se prueba con dos instancias: el usuario con otro jugador en un servidor, o (verificar si
  sirve con addons) una segunda instancia de s&box que se una a la partida del editor. Anotar aquí el método que
  funcione.
- Para cada subtarea dejar escrito qué tiene que mirar el usuario como **conductor cliente** y como **espectador**.
- Publicar lo hace el usuario (`tools/sbox/publish_workshop.cs`); las notas de parche salen de los commits desde la
  última subida.

## Estado
- [ ] 01 objetos locales
- [ ] 02 bajarse siendo cliente (arreglado, falta probar con 2 jugadores)
- [ ] 03 ruedas remotas (hecho, falta probar con 2 jugadores)
- [ ] 04 simular solo con conductor (hecho, falta probar con 2 jugadores)
- [ ] 05 sonido por cliente (hecho, falta probar con 2 jugadores)
- [ ] 06 luces y efectos remotos (hecho, falta probar con 2 jugadores)
- [ ] 07 sonido de autos ajenos como en MW (hecho, falta probar con 2 jugadores)
