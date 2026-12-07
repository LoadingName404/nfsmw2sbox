# Tareas por chat

**Enfoque nuevo (2026-12-06):** el addon deja de ser "el BMW M3 GTR" y pasa a ser una **base de vehículos con la
física de NFS Most Wanted**, como simfphys o WAC en Garry's Mod. El BMW M3 GTR viene incluido como auto de ejemplo
(como el Duke en simfphys). Para hacer otro auto al estilo MW: tomar los componentes de la base, asignar las
estadísticas (y el modelo) y listo.

Las tareas viejas (01–18, `multijugador/`, `controles/`) se borraron el 2026-12-06; siguen en el historial de git
(commit `1a701c6` y anteriores). Lo que les quedaba pendiente está en `BITACORA.md`, "Dudas abiertas / pendientes".

Todas dependen de [00_COMUN.md](00_COMUN.md), que `CLAUDE.md` carga solo en cada chat. Para empezar una:
*"lee tareas/NN_xxx.md y empieza"*.

## Encabezado obligatorio de cada tarea

Cada tarea empieza con este bloque, antes del título:

```markdown
---
modelo: opus          # opus | sonnet | qwen
esfuerzo: high        # low | medium | high | xhigh | max  (los niveles de esfuerzo de Claude Code)
supervisa: sonnet     # solo en tareas qwen: qué modelo de Claude prepara, lanza y revisa
depende: [02, 03]     # tareas que tienen que estar hechas antes
toca: [Assets/code/MWVehicle.csx, tools/make_addon_data.py]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera.
```

### Regla de modelo (la cumple cada chat, sin excepción)

1. Antes de leer nada más o tocar un archivo, compara `modelo` con el modelo que eres (está en tu prompt de sistema:
   "You are powered by the model named …").
2. **Si no coincide, no ejecutes la tarea**: no edites archivos, no corras herramientas, no "adelantes un poco". Dile
   al usuario: *"Esta tarea es para <modelo> (esfuerzo <esfuerzo>) y este chat es <tu modelo>. Ábrela en un chat
   con <modelo>, o dime explícitamente que la haga igual."* Solo sigue si el usuario lo confirma en el chat.
3. Si sabes con qué esfuerzo corres y es distinto del pedido, avísalo en una línea antes de empezar (no bloquea).
4. Tareas `modelo: qwen`: las ejecuta Qwen en local, no un chat de Claude. El chat que coincide con `supervisa` **no
   escribe el código él mismo**: prepara el prompt, lanza el ejecutor de Qwen, revisa el resultado y lo corrige o lo
   rechaza (ver "Tareas de Qwen" abajo). Un chat cuyo modelo no es el de `supervisa` sigue la regla 2.
5. Si eres Qwen (por ejemplo con un agente local que lee archivos) y la tarea no es `modelo: qwen`, no la ejecutes.

### Qué modelo para qué

| Modelo | Para |
|---|---|
| **opus** | Diseño y arquitectura de la base, investigar el motor o el juego (decomp, Ghidra), red, depurar lo difícil, decidir. |
| **sonnet** | Implementar un diseño ya decidido, herramientas de Python, convertir autos, pruebas en el editor, documentación. Supervisar a Qwen. |
| **qwen** | Lo mecánico y acotado: JSON de assets desde plantilla (`.sent`, `.prefab`, `.sound`), variaciones de algo que ya funciona, componentes chicos con la API dada, comentarios de documentación. Un archivo por tarea. |

Esfuerzo: `low` para cambios mecánicos, `medium` para implementar algo claro, `high` para diseño o código con
riesgo, `xhigh`/`max` solo si la tarea lo justifica (es caro).

## Tareas de Qwen

Qwen (`qwen2.5-coder:7b` en Ollama, GPU local) está para **ahorrar tokens**, no para decidir. Resultados de la prueba
y lecciones: `C:\Users\wilia\proyectos\proyecto_de_prueba\RESULTADOS_QWEN.md` y `PLAN_MEJORA_QWEN_SBOX.md`.

- Sin la API y una plantilla en el prompt, inventa clases. La misma tarea da código distinto cada vez. Ignora las
  instrucciones secundarias. No depura.
- Por eso una tarea `qwen` trae: **un solo archivo destino**, la **plantilla** real que copia, la **API exacta** que
  puede usar, y cómo se **verifica** (JSON válido o que compile en el editor). El ejecutor (tarea 01) manda solo la
  parte de arriba del `.md` hasta la primera línea `---` del cuerpo; lo de abajo (notas para el supervisor) Qwen no lo
  ve.
- El supervisor (Claude) revisa **siempre** el diff antes de dar la tarea por hecha y anota en la tarea qué corrigió a
  mano. Qwen nunca hace commit, no borra archivos ni toca nada fuera de su destino.
- Si Qwen falla 3 veces, el supervisor restaura el `.bak` y decide: mejorar el prompt de la tarea o hacerla él (y
  anotarlo en la tarea).

## Tareas

| # | Tarea | Modelo / esfuerzo | Depende de |
|---|---|---|---|
| [01](01_qwen_ejecutor.md) | Ejecutor de Qwen en este proyecto (`tools/qwen/`) | sonnet / medium | — |
| [02](02_paquetes_base.md) | Investigar cómo se reparte código entre paquetes de s&box (base + autos) y decidir | opus / high | — |
| [03](03_diseno_base.md) | Diseño de la base: definición de auto, qué es del auto y qué de la base | opus / high | 02 |
| [04](04_definicion_auto.md) | Implementar `MWCarDefinition` y que todos los componentes lean de ahí | sonnet / high | 03 |
| [05](05_herramientas_por_auto.md) | Herramientas por auto: `make_addon_data.py` y `make_all.py` | sonnet / medium | 03, 04 |
| [06](06_modelo_propio.md) | Autos con modelo propio de s&box (ruedas, luces y escapes por objetos del prefab) | opus / high | 04 |
| [07](07_estadisticas.md) | Estadísticas editables: formato documentado y herramienta para crear un auto nuevo | sonnet / medium | 04, 05 |
| [08](08_ajustes_genericos.md) | Página de ajustes y controles comunes a todos los autos de la base | sonnet / medium | 03, paso 0 de la 04 |
| [09](09_prefab_desde_plantilla.md) | Prefab y `.sent` de un segundo auto de MW desde la plantilla del BMW | qwen / — (supervisa sonnet) | 01, 04, 05 |
| [10](10_segundo_auto_mw.md) | Segundo auto de MW completo (datos, sonido, modelo) y arreglar lo que falle | sonnet / high | 09 |
| [11](11_auto_ejemplo_propio.md) | Auto de ejemplo con modelo que no es de MW, usando solo la base | sonnet / high | 06, 07 |
| [12](12_guia_y_publicacion.md) | Guía "cómo hacer tu auto", descripción del Workshop y publicador para base + autos | sonnet / medium | 02, 10, 11 |
| [tuneo/](tuneo/README.md) | Tarea 13: color de serie y tuneo con C (pintura, rendimiento, piezas, vinilos), subtareas 01–08 | cada subtarea dice el suyo | 04, 06 |
| [14](14_colisiones_sbox.md) | Que la física de s&box no pelee con los choques de MW (una sola respuesta al manejar) | opus / high | — |

Tareas que tocan los mismos archivos (mira `toca:`) no se corren a la vez. Todas usan el mismo editor de s&box: solo
un chat en Play a la vez. Publicar lo hace solo el usuario.

## Pendientes heredados (sin tarea todavía)

Siguen en `BITACORA.md` ("Dudas abiertas / pendientes"): validación de la física con telemetría del juego,
superficies (`simsurface`), pintura y vinilos, gamepad y vibración, fuente del HUD, comparar efectos y sonido con el
juego, y las pruebas en el juego real con 2 jugadores (multijugador, ajustes, caja manual). Si alguno se retoma, se
crea una tarea nueva con el encabezado de arriba.
