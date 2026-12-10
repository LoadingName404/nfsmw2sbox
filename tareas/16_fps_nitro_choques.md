---
modelo: opus
esfuerzo: high
depende: []
toca: [Assets/code/MWCarSfx.csx, Assets/code/MWCarSound.csx, Assets/code/MWCollisionSound.csx, Assets/code/MWCollisionFx.csx, Assets/code/MWExhaustFx.csx, Assets/code/MWParticles.csx, tools/sbox/test_spawn_drive.cs]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tarea 16: caídas de FPS con el nitro y los choques

## Problema (lo vio el usuario, 2026-12-09)
Tras la update de s&box 26.12.08 + nuestra última update: al aparecer el auto y empezar a manejar bajan los FPS un rato y
después anda bien, **pero cada vez que activa el nitro o el auto choca, bajan los FPS, sin importar cuántas veces lo
haga**. Que se repita descarta la "carga del código" de Breen (eso pasa una vez por método).

## Pistas (sin medir)
- `MWCarSfx` (línea ~28): cada voz que arranca hace `Sound.PlayFile( SoundFile.Load( file ), ... )`. El nitro y los
  choques arrancan varias voces por evento.
- Efectos del nitro (`MWExhaustFx`: llamas) y de choque (`MWCollisionFx`, `MWFxEmitter`, `MWParticles`): revisar si
  crean objetos, componentes, texturas o materiales por evento.
- Excepciones atrapadas o `Log.Info` en esos caminos (lentos si se repiten).
- Memoria: strings y JSON enormes (tarea 15: `mwmesh.csx` ~14 MB por auto) que provoquen recolecciones de basura.
- Breen 1.0.12 (DirectIL): ver si algún método se "des-optimiza" y recompila cada vez (consola / logs).

## Qué hacer
1. **Medir:** extender la prueba de humo (`tools/sbox/test_spawn_drive.cs` + `tools/sbox/smoke_test.py`) con nitro
   varias veces y choques contra una pared (ver `tools/sbox/test_collisions.cs`), registrando el tiempo de cada cuadro
   (`Time.Delta`) y marcando picos. Repetir el evento 5 veces: ¿el pico sigue igual?
2. **Aislar** apagando sistemas uno a uno en Play (sonido de nitro/choque, llamas, chispas, cámara, HUD) hasta encontrar
   el responsable. Contrastar con el código del motor si hace falta (`C:\Users\wilia\proyectos\sbox-public`).
3. **Arreglar** (cachear `SoundFile`, precargar en `OnStart`, reutilizar objetos, quitar trabajo repetido), sin
   cambiar lo que se ve ni se oye. Marcar con `APROXIMACIÓN:` si algo deja de ser como el juego.
4. Repetir la medición del paso 1 y anotar antes/después en BITACORA.

## Para el usuario
Probar en el juego real: nitro y choques repetidos con varios autos; comparar con la versión anterior.

## Estado
- [x] Medido (picos por evento): `tools/sbox/test_fps_events.cs` (`smoke_test.py --fps`). Nitro: 7 → 28 ms por cuadro
  mientras está activo, igual las 5 veces; choques: 18-38 cuadros lentos por choque.
- [x] Causa encontrada: Breen 1.0.12 deja interpretado todo método que lee una `const` de otra clase (`MathF.PI`,
  `MWSpace.MetersToInches`, valores de enum…). Con nitro: barra del HUD ~9 ms, llamas ~7 ms, sonido ~5 ms, luces ~1 ms.
- [x] Arreglado y medido de nuevo: nitro 6,7-7,1 ms (igual que sin eventos), choques 1-4 cuadros lentos (peor 13-15 ms).
  Detalle en BITACORA "Caídas de FPS con nitro y choques". No se cambió nada de lo que se ve ni se oye.
- [ ] Probado por el usuario
- Aparte (no es de esta tarea): pico de ~130 ms por GC completa cada 1-2 min; el resto del addon tiene más métodos calientes
  con enums/`const` de otras clases (BITACORA, pendiente 28).
