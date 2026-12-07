---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [tools/qwen/]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 01: ejecutor de Qwen en este proyecto

## Objetivo
Poder delegar tareas `modelo: qwen` a `qwen2.5-coder:7b` (Ollama, ya instalado: `ollama list`) con un solo comando,
y que el resultado llegue verificado al supervisor. Es la base de las tareas `qwen` (la 09 es la primera).

## Leer antes
- `C:\Users\wilia\proyectos\proyecto_de_prueba\RESULTADOS_QWEN.md` y `PLAN_MEJORA_QWEN_SBOX.md` (fases 1, 2, 5, 7).
- `C:\Users\wilia\proyectos\proyecto_de_prueba\tareas\ejecutar.ps1` y `_contexto.txt`: el ejecutor de la prueba.
  Se adapta, no se reescribe de cero. No modificar esa carpeta.

## Qué hacer
Todo en `tools/qwen/` (y anotarlo en la tabla de herramientas de `BITACORA.md`):
1. `contexto.txt`: reglas para Qwen. Sale de `tareas/00_COMUN.md` → "Escribir `.csx` (Breen)", **resumidas** (lo que
   no existe y lo que falla al ejecutarse), más ejes MW/s&box, prefijo `MW`, "usa solo la API de la tarea", "responde
   solo con el archivo en un bloque de código". Que entre holgado en `num_ctx 8192` junto con una tarea.
2. `Modelfile` → modelo `qwen-nfsmw` (`FROM qwen2.5-coder:7b`, `temperature 0.2`, `num_ctx 8192`, `SYSTEM` =
   `contexto.txt`). Crearlo con `ollama create` **solo después de preguntarle al usuario** (ocupa disco).
3. `ejecutar.ps1 <ruta de la tarea .md>`, genérico, sin destinos escritos a mano:
   - Lee el encabezado de la tarea. Si `modelo` no es `qwen`, se niega.
   - Campos propios de tareas qwen en el encabezado: `destino` (un archivo, relativo a la raíz del repo),
     `plantillas` (archivos que se pegan como referencia), `verificar` (`json` | `compilar` | `ninguno`).
   - Manda al modelo solo el cuerpo hasta la primera línea `---` después del encabezado (sin el aviso `> **ALTO:**`,
     que es para los chats de Claude), más las plantillas.
   - Extrae el bloque de código, guarda `.bak` si el destino existe, escribe el archivo. Si el destino es `.prefab`,
     pone GUIDs nuevos (como el ejecutor de la prueba).
   - Verifica: `json` = que parsee; `compilar` = `sbox-cli` (`editor_status` hasta que no compile, luego
     `read_console '{"minimumLevel":"Warn"}'` buscando el archivo destino). Si falla, le devuelve el error exacto y
     pide el archivo completo otra vez; hasta 3 intentos; si sigue mal, restaura el `.bak`.
   - Deja `tools/qwen/respuestas/<tarea>.md` (respuesta cruda) y `tools/qwen/reportes/<tarea>.json` (ok/fallo,
     intentos, errores, segundos). Ambas carpetas en `.gitignore`.
   - `keep_alive` corto (`1m`) para no dejar 5 GB de VRAM ocupados. Ojo con el editor en Play: la VRAM es justa.
   - Desde Bash: `sbox-cli --call` con JSON; PowerShell 5.1 se come las comillas (ver la prueba).
4. Probar con una tarea trivial de verdad (por ejemplo, un `.sound` o un JSON chico desde plantilla en una carpeta
   temporal) y borrar lo de prueba después.

## Listo cuando
`powershell -ExecutionPolicy Bypass -File tools/qwen/ejecutar.ps1 tareas/09_prefab_desde_plantilla.md` corre de
punta a punta (aunque la 09 todavía no se pueda hacer, que llegue hasta llamar al modelo o falle con un mensaje claro).

## Estado
- [x] contexto.txt y Modelfile (falta `ollama create qwen-nfsmw`: espera el visto bueno del usuario; mientras, el ejecutor usa `qwen2.5-coder:7b` + `contexto.txt`)
- [x] ejecutar.ps1 con encabezado, verificación y reintentos (`json` y `compilar` probadas; la 09 llega a fallar con mensaje claro porque su `destino` aún es un marcador)
- [x] Probado con una tarea trivial (JSON desde plantilla y `.csx` de prueba; borrados después). No se probó el reintento con un error real del modelo: el modelo acertó al primer intento.
