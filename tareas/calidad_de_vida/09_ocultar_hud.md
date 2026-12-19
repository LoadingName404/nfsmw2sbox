---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [Assets/code/MWControlsSettings.csx, Assets/code/MWControls.csx (archivo de ajustes), Assets/code/MWHud.csx, Assets/code/MWHudMulti.csx, Assets/code/MWResetCar.csx, Assets/code/MWSandboxCar.csx]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).
>
> Toca `MWControlsSettings.csx` igual que la [08](08_mando.md) (mando): **no correrlas a la vez**.

# Calidad de vida 09: opciones para ocultar el HUD y apagar el reinicio automático

## Pedido (usuario, 2026-12-19)
En el menú de configuración de controles (la página de utilidades de Sandbox, `MWControlsSettings` / `MWSettingsPage`)
agregar una opción para **ocultar el HUD** del auto (tacómetro, velocímetro, marcha, barra de nitro).

Y otra opción para **desactivar el reposicionamiento automático** del auto (cuando queda volcado, el auto vuelve
solo a la calle). El reinicio a mano (tecla Reset Car) sigue andando.

**Las dos opciones son de cada cliente (aclaración del usuario, 2026-12-19).** Si un jugador que no es el host oculta el
HUD o apaga el reinicio automático, eso vale **solo para él**: el host y los demás jugadores siguen con su HUD y con el
reinicio automático en sus autos. El ajuste vive en el archivo de controles de cada jugador (`FileSystem.Data`, local)
y nunca en una propiedad `[Sync]` del auto que pise lo de los demás.
- **HUD:** es local de quien maneja; ocultarlo es solo dibujar o no en ese cliente.
- **Reinicio automático:** se aplica al auto **mientras lo maneja ese jugador** y según **su** ajuste. Hay que confirmar
  quién corre `MWResetCar` cuando maneja un cliente que no es host (el dueño del auto que simula, o el host). Si es el
  mismo cliente del conductor, basta con pasarle su ajuste (como la caja manual). Si lo corre otro, el conductor
  tiene que mandárselo (RPC al dueño, o una propiedad del auto que ponga solo el conductor actual). Al bajarse o
  cambiar de conductor, vuelve al valor del nuevo conductor o, sin conductor, al de siempre (activado).

## Lo que se sabe
- La página ya guarda ajustes que no son teclas: "Manual Transmission" (`ManualTransmission`, grupo "Transmission")
  escribe `MWControls.ManualKey` en el archivo de controles (`MWControls.ReadFile`/`WriteFile`, `FileSystem.Data`) y
  `MWSandboxCar` lo relee cada ~1 s. La opción del HUD puede seguir exactamente ese patrón (una clave nueva, un `bool`
  con `[Property, Title( "Hide HUD" ), Group( ... )]`).
- El HUD (`MWHud`, y `MWHudMulti` si corresponde) se dibuja solo para quien maneja (`MWSandboxCar.IsLocalDriver`): es
  local, así que ocultarlo no afecta a nadie más (regla 7 de 00_COMUN).

- Reinicio automático: `MWResetCar.Check` → `ShouldReset()` (port de `ResetCar::ShouldReset`): reinicia si el auto lleva
  más de `Tweak_ResetCar_FlipTime` volcado o si el terreno no es válido (`ValidTerrain( 2 )`), y entonces
  `ResetVehicle( false )`. El reinicio a mano es `MWVehicle.ResetVehicle()` → `ResetVehicle( true )`.
  Simula quien es dueño del auto (el conductor), que es el mismo cliente que lee su archivo de controles: el ajuste se
  puede pasar como hoy `MWSandboxCar` pasa la caja manual (`Vehicle.AutomaticShift`), con una propiedad pública en
  `MWResetCar` (p. ej. `AutoResetEnabled`). Con el auto sin conductor, que siga el comportamiento de siempre.

## Qué hacer
1. Agregar la clave y la propiedad en `MWControls` / `MWControlsSettings` (grupo nuevo "HUD" u "Other"), incluida en
   "Reset to Defaults" (por defecto: visible).
2. Que `MWHud` (y lo demás del HUD) lea el ajuste y se oculte (`display: none` en el panel raíz o apagar el componente),
   sin rehacer los paneles cada cuadro; que vuelva al instante al desmarcar.
3. Reinicio automático: clave y propiedad `bool` ("Auto Reset Car", por defecto activado) en la misma página;
   `MWSandboxCar` la pasa a `MWResetCar` y `ShouldReset()` no reinicia por vuelco si está apagada. Decidir y anotar si
   el terreno inválido (caer fuera del mapa) también se apaga o se mantiene (recomendado: mantenerlo, para no quedar
   cayendo para siempre). Las migas (`CanRecord`) se siguen guardando para el reinicio a mano.
4. Probar en multijugador (host + un cliente): el cliente oculta el HUD y apaga el reinicio; el host sigue viendo su
   HUD y su auto vuelve solo al volcarse; el auto del cliente no vuelve solo; si el host maneja después el auto del
   cliente, se reinicia según el ajuste del host.
5. Probar en Play: volcar el auto con la opción apagada (no vuelve solo; la tecla Reset Car sí) y encendida (vuelve
   como siempre). Para el HUD: marcar/desmarcar con el auto andando, bajarse y subirse, y que el ajuste quede guardado al reiniciar.

## Estado
- [x] Anotado (2026-12-19)
- [ ] Opción del HUD agregada y HUD oculto/visible
- [ ] Opción del reinicio automático agregada y probada (volcado)
- [ ] Probado en multijugador (ajustes de cada cliente)
- [ ] Probado por el usuario
