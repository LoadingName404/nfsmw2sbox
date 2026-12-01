# 02: bajarse del auto siendo cliente

Lee `tareas/multijugador/README.md`.

## Síntoma
Como cliente en un servidor, la tecla de usar no te baja del auto (siendo host sí).

## Cómo está
`MWSandboxCar.LockLook` apaga la mirada del jugador (`UseLookControls = false`), y con eso Sandbox deja de sacarlo con
Usar. Por eso `MWSandboxCar.OnControl` hace `Seat.AskToLeave( occupant )` al apretar `Leave` ("Use").
- `OnControl` corre **solo en el host** (`ControlSystem` de Sandbox) y lee las teclas que llegan por red
  (`ClientInput.Pressed()` → `ControlContext.Connection`).
- `BaseChair.AskToLeave` también es del host.
- Además, `_sinceSeated` solo se reinicia en `OnFixedUpdate`, y desde 2026-11-30 la lógica del conductor corre en su
  cliente: revisar en qué instancia se cuenta.

## Qué hacer
1. Averiguar por qué falla: si `OnControl` llega al host con el auto ya de otro dueño, si `Leave.Pressed()` se pierde
   por red, o si `_sinceSeated` nunca pasa de 0,5 en el host.
2. Arreglo simple sugerido: en el cliente del conductor, al apretar `Leave.LocalPressed()` (y pasado el 0,5 s), llamar
   a un `[Rpc.Host]` que haga `AskToLeave`. Verificar que `[Rpc.Host]` funciona en `.csx` y anotarlo en `00_COMUN.md`.
3. Al bajarse: que el auto vuelva al host (`DropOwnership`) y se restauren mirada y tercera persona del jugador.

## Qué debe probar el usuario
Siendo cliente: subirse, manejar, bajarse con Usar. Y lo mismo siendo host.

## Estado
- [x] Causa encontrada (2026-12-01, código del motor `sbox-public`, `BaseChair.cs`): `AskToLeave` es `[Rpc.Host]` y
  sale sin hacer nada si `player.Network.Owner != Rpc.Caller`. `OnControl` lo llamaba en el host, así que `Caller` era
  el host: con un conductor cliente se descartaba en silencio; siendo host coincidían. No era la tecla perdida por red
  ni `_sinceSeated` (se cuenta en todas las instancias, antes del `IsProxy`).
- [x] Arreglado: `MWSandboxCar.TryLeave`, en `OnFixedUpdate` del cliente del conductor (`IsLocalDriver`, antes del
  `IsProxy`): `Leave.LocalPressed()` y más de 0,5 s sentado → `Seat.AskToLeave( occupant )`. El RPC del motor viaja
  al host con el conductor como `Caller` (igual que `SitMoveMode.FailPressing` de Sandbox); no hizo falta un
  `[Rpc.Host]` propio. `OnControl` quedó vacío. `DropOwnership` (host, `UpdateOwner`) y la restauración de mirada y
  tercera persona (`Unlock`) ya estaban.
- [x] Revisado en el editor como host (2026-12-01): compila sin avisos; sentado → `UseLookControls` apagado y tercera
  persona; `AskToLeave` → se baja y vuelven mirada y primera persona. La tecla no se pudo simular por script
  (`Input.SetAction` desde `run_csharp` no llega a `LocalPressed`).
- [ ] Probado por el usuario como cliente y como host
