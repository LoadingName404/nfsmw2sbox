# Guía común para todas las tareas

Léela entera antes de empezar tu tarea. Después lee `BITACORA.md` (estado técnico completo) y, si tu tarea
toca la física, `PLAN.md`.

## El proyecto

Port del manejo de **Need for Speed: Most Wanted (PC 1.3)** a **s&box**, traduciendo el decomp comunitario
C++ → C# con los mismos nombres y estructura, y usando los datos reales del juego. Proyecto personal.

| Ruta | Qué es |
|---|---|
| `nfsmw-main/` | Decomp (referencia). **No se modifica.** Código en `src/Speed/Indep/Src/`. |
| `nfsmw original compiled/` | Copia limpia del juego. Fuente de todos los datos. **No se modifica.** |
| `tools/` | Extractores en Python (ver tabla en BITACORA). |
| `nfsmw_handling/nfsmw_handling/` | Proyecto s&box. Código en `Code/MW/`, datos en `Assets/`. |
| `tareas/` | Estas instrucciones. |

## Reglas

1. **Responde siempre en español.**
2. **Portar, no inventar.** Busca primero la función del juego en el decomp y tradúcela. Si algo no está en el
   decomp (código NonMatching, lógica AEMS compilada en x86, constantes protegidas), dilo claramente, marca la
   aproximación en el código con un comentario `APROXIMACIÓN:` y anótala en BITACORA.
3. **Datos fuera del código.** Los valores del juego salen de `attributes.bin` u otros archivos mediante una
   herramienta en `tools/`, nunca escritos a mano en C#. Si haces una herramienta nueva, agrégala a la tabla de
   BITACORA y a la lista "Regenerar".
4. **Python:** ejecutar con `python -I`. No hay numpy ni PIL; usa la biblioteca estándar (hay `tpk.write_png`).
5. **Ejes:** la simulación corre en ejes MW (X derecha, Y arriba, Z adelante, metros). s&box: X adelante,
   Y izquierda, Z arriba, pulgadas. Conversión en `MWSpace.cs` (`ToSbox`, `MetersToInches`).
6. **Componentes:** cada sistema nuevo va en su propio componente/archivo en `Code/MW/` (prefijo `MW`). Evita
   editar archivos de otras tareas; si necesitas un dato de otro sistema, agrega una propiedad pública de solo
   lectura y anótalo.
7. **Multijugador:** s&box es multijugador. No hagas cosas que afecten a todos (cámara lenta global, pausar el
   tiempo). Lo visual y el sonido son locales a quien maneja salvo que se diga otra cosa.
8. **No crear repositorios, no publicar nada, no instalar paquetes** sin preguntar.

## Código de PC (Ghidra)

Cuando el decomp de `nfsmw-main` no tiene una función, está marcada NonMatching o sospechas que PC es distinto,
**no adivines: mira el código de PC.**
- `re/speed_decomp/`: todas las funciones de `speed.exe` decompiladas con Ghidra y con sus nombres reales, un `.c`
  por función. Busca en `re/speed_decomp/index.tsv` (dirección, tamaño, nombre, archivo) o con Grep en la carpeta.
- Una función puntual o con otro filtro: `python -I tools/ghidra/ghidra_decomp.py func "<regex del nombre>"`.
- Detalles y cómo regenerar: `tools/ghidra/README.md`. Si `re/speed_decomp/` no existe, pídele al usuario que lo
  regenere (`build`, tarda) en vez de hacerlo tú en medio de otra tarea.

## Git

El proyecto tiene Git local (sin remoto). Revisa `git status`/`git diff` para ver lo que cambió. Haz commit solo
si el usuario lo pide, con un mensaje que diga la tarea (`tarea 02: ...`). Nunca `reset --hard`, `push` ni
reescribir historia.

## Operar el editor de s&box

- CLI: `"C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"`, ejecutar **desde
  `nfsmw_handling/nfsmw_handling/`**. Instrucciones del motor: `sbox-cli --skill sbox-cli`.
- Llamadas útiles: `editor_status`, `compile_status`, `play_start`, `play_stop`, `camera_screenshot`,
  `read_console '{"minimumLevel":"Warn"}'`, `run_csharp '{"path":"..."}'` (cuerpo de método async; puede usar
  `await Task.Delay`).
- Tras editar C#: esperar a que `editor_status` diga `IsCompiling: false` y revisar `LastCompileErrors`.
- APIs sin documentar: reflexión vía `run_csharp`, o `Sandbox.Engine.xml` junto al CLI. **s&box no es Unity.**
- Escena por script: `Editor.SceneEditorSession.Active.HasUnsavedChanges = true` antes de `save_scene`.
- Para probar manejando por script: `MWVehicle.OverrideControls = new MWHandling.InputControls { Gas = 1f, ... }`
  y luego `null`. Ejemplo de maniobra + captura: acelerar 3 s, girar con freno de mano, frenar, `camera_screenshot`.
- **Hay un solo editor abierto y lo comparten todos los chats.** Antes de `play_start`/`play_stop` o de guardar la
  escena, mira `editor_status`; si otro chat está jugando, no lo interrumpas: avisa al usuario.

## Quién prueba qué

El usuario tiene su propio mapa de circuito y es quien maneja de verdad. Tú pruebas lo que puedas por script
(capturas, valores en consola, compilación) y al final le dices **exactamente qué probar** y qué comparar con el
juego original.

## Al terminar

- Actualiza `BITACORA.md`: solo la sección de tu sistema y la lista "Dudas abiertas / pendientes". Ediciones
  pequeñas y puntuales (otros chats también la editan).
- Marca en el `.md` de tu tarea qué quedó hecho y qué no (sección "Estado" al final).
- Resume al usuario qué cambió, qué verificaste y qué tiene que probar él.
