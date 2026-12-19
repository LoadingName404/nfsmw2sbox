---
modelo: opus
esfuerzo: high
depende: []
toca: [Assets/code/MWCarTuning.csx, Assets/code/MWCarParts.csx, Assets/code/MWCarPaint.csx, Assets/code/MWCarDecals.csx, Assets/code/MWCarVinyl.csx]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).
>
> Toca los mismos componentes que la [04](04_barras_tuneo.md) y la [05](05_junkman.md): **no correrlas a la vez**.
> Conviene hacer esta primero: si la 04 termina con un panel propio, la forma de mandar los cambios al host es la de aquí.

# Calidad de vida 11: en multijugador solo el host puede cambiar el auto con la tecla C

## Problema (lo vio el usuario, 2026-12-19)
Con el menú de la tecla C de Sandbox, **solo el host** puede cambiar las propiedades de los autos (tuneo, piezas,
pintura, calcomanías, vinilos). Un cliente las mueve y no pasa nada.

**Datos del usuario (2026-12-19):**
- Un cliente **no puede cambiar ni su propio auto**, aunque lo haya aparecido él.
- El host **sí puede** cambiar los autos de los demás.

O sea: no depende de quién apareció el auto ni (por lo visto) de quién lo maneja; falla **todo cambio que viene de un
cliente**. Eso apunta a cómo se aplica el cambio (sospechas 1 y 2 de abajo), no a la propiedad de red del auto.

## Lo que se sabe (revisado el código, sin probar en multijugador)
- Las propiedades editables son `[Property, ClientEditable, Sync( SyncFlags.FromHost )]` en los componentes de la raíz
  del auto: `MWCarTuning`, `MWCarParts`, `MWCarPaint`, `MWCarDecals`, `MWCarVinyl`.
- El encabezado de `MWCarTuning` (tuneo 04) dice que Sandbox pone el valor en el host (`GameManager.ChangeProperty`) y
  refresca el objeto, y que con `Sync( FromHost )` llega a todos. Eso se probó con el host; **con un cliente que no es
  host no se había probado**.
- Sospechas, en orden (reordenadas con los datos del usuario):
  1. `GameManager.ChangeProperty` (Sandbox) solo acepta el cambio del host o de un admin (`Rpc.Caller`), y descarta el
     de cualquier otro jugador, como pasa con `BaseChair.AskToLeave` (ver 00_COMUN, multijugador 02).
  2. El menú de C de un cliente cambia el valor **en su copia local** y espera que la sincronización lo lleve, pero
     `Sync( SyncFlags.FromHost )` hace que solo valga lo que manda el host: el host pisa el valor del cliente con el
     suyo y el cambio se pierde. (El host sí puede porque él es la fuente.)
  3. (Menos probable ahora) el dueño de red del auto no es el host y eso choca con `Sync( FromHost )`: no explica que
     el cliente falle con un auto que no maneja.
  4. (Menos probable ahora) el cambio llega al host pero el refresco (`NetworkRefresh`) no se manda.

## Qué hacer
1. Leer `GameManager.ChangeProperty` y el menú de C en el código de Sandbox (`.bin/package.facepunch.sandbox.cll` del
   ítem 3832911306, gzip con los fuentes en JSON; ver 00_COMUN): qué RPC usa, qué chequea y cómo aplica el valor.
2. Reproducir con host + un cliente (dos instancias de s&box o un amigo): el cliente cambia nivel de nitro, pieza y
   pintura de su propio auto (sin manejar y manejando). Leer la consola del host y del cliente, y si el valor cambia
   un instante en el cliente y vuelve (sospecha 2) o no cambia nunca (sospecha 1). Comparar con una propiedad de
   prueba sin `Sync( FromHost )`.
3. Arreglarlo para que cualquier jugador pueda cambiar los autos (o al menos el que apareció / está manejando, según
   lo que Sandbox permita y lo que decida el usuario), manteniendo los chequeos del host (`ClampLevels`, ajustes no
   disponibles). Si Sandbox no deja hacerlo con `ClientEditable`, mandar el cambio al host con un `[Rpc.Host]` propio.
4. Probar en multijugador que el cambio lo vean todos, también quien entra después, y que el guardado de partida y el
   duplicador sigan funcionando.

## Estado
- [x] Anotado y revisado el código (2026-12-19); el usuario confirmó que falla todo cambio de un cliente, también en su
  propio auto, y que el host puede cambiar los de todos
- [ ] Menú de C / ChangeProperty de Sandbox leídos
- [ ] Reproducido con host + cliente
- [ ] Arreglado
- [ ] Probado en multijugador por el usuario
