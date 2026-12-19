# Tareas por chat

**Enfoque nuevo (2026-12-06):** el addon deja de ser "el BMW M3 GTR" y pasa a ser una **base de vehículos con la
física de NFS Most Wanted**, como simfphys o WAC en Garry's Mod. El BMW M3 GTR viene incluido como auto de ejemplo
(como el Duke en simfphys). Para hacer otro auto al estilo MW: tomar los componentes de la base, asignar las
estadísticas (y el modelo) y listo.

Las tareas de la base (01–11), del tuneo (13, `tuneo/`) y de choques (14) se terminaron y se borraron el 2026-12-09 (están en el historial de git, commit `d0e4166f` y anteriores). Las viejas (01–18, `multijugador/`, `controles/`) se borraron el 2026-12-06; siguen en el historial de git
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
| [12](12_guia_y_publicacion.md) | Guía "cómo hacer tu auto", descripción del Workshop y publicador para base + autos | sonnet / medium | 02, 10, 11 |
| [15](15_peso_datos_multijugador.md) | **Urgente:** datos de malla/vinilos en `.csx` (~609 MB) y carga trabada al 68 % en multijugador | opus / high | — |
| [16](16_fps_nitro_choques.md) | Caídas de FPS cada vez que se usa el nitro o se choca | opus / high | — |
| [17](17_pintura_borealis.md) | Tipos de pintura cambiados con el renderizador Borealis (rugosidad/metalicidad) | sonnet / high | — |
| [18](18_sonido_turbo_mejora.md) | Sonido del turbo según la mejora de inducción (M3, Mustang) | sonnet / medium | — |
| [19](19_frenos_llantas.md) | Discos de freno y pinzas que sobresalen de la llanta | sonnet / medium | — |
| [20](20_sombras_borealis.md) | Adaptar los autos a las sombras de Borealis (el buggy se ve bien) | sonnet / high | ver la 15 |
| [CV 01](calidad_de_vida/01_brillo_materiales.md) | Calidad de vida: brillo y reflejo de los materiales del auto (falta rugosidad) | opus / medium | — |
| [CV 02](calidad_de_vida/02_luces_desfasadas.md) | Calidad de vida: destellos de los faros que se separan del auto a alta velocidad | sonnet / medium | — |
| [CV 03](calidad_de_vida/03_frenos_giran.md) | Calidad de vida: los discos de freno giran con las ruedas | sonnet / medium | — |
| [CV 04](calidad_de_vida/04_barras_tuneo.md) | Calidad de vida: barras de tuneo con el rango real de cada auto (ocultar las que solo valen 0) | opus / high | — |
| [CV 05](calidad_de_vida/05_junkman.md) | Calidad de vida: piezas Junkman como interruptor en cada mejora | opus / medium | no a la vez que CV 04 |
| [CV 06](calidad_de_vida/06_slr_salida.md) | Calidad de vida: salida del auto: el jugador aparece dentro del auto (en el SLR, en el centro del mapa) | sonnet / high | — |
| [CV 07](calidad_de_vida/07_tt_capo_invisible.md) | Calidad de vida: Audi TT con el capó y piezas de tuneo invisibles | sonnet / high | — |
| [CV 08](calidad_de_vida/08_mando.md) | Calidad de vida: manejar con mando (RT acelera, LT frena, stick dobla, cruceta cambia) | sonnet / high | — |
| [CV 09](calidad_de_vida/09_ocultar_hud.md) | Calidad de vida: opciones para ocultar el HUD y apagar el reinicio automático en la página de controles | sonnet / medium | no a la vez que CV 08 |
| [CV 10](calidad_de_vida/10_fuente_digitos_hud.md) | Calidad de vida: fuente de dígitos LCD en el HUD | sonnet / medium | — |
| [CV 11](calidad_de_vida/11_menu_c_clientes.md) | Calidad de vida: en multijugador solo el host puede cambiar el auto con la tecla C | opus / high | antes que CV 04/05 |

Las mejoras chicas y los reportes de jugadores van en [calidad_de_vida/](calidad_de_vida/README.md).

Tareas que tocan los mismos archivos (mira `toca:`) no se corren a la vez. Todas usan el mismo editor de s&box: solo
un chat en Play a la vez. Publicar lo hace solo el usuario.

## Pendientes heredados (sin tarea todavía)

Siguen en `BITACORA.md` ("Dudas abiertas / pendientes"): validación de la física con telemetría del juego,
superficies (`simsurface`), pintura y vinilos, gamepad y vibración, fuente del HUD, comparar efectos y sonido con el
juego, y las pruebas en el juego real con 2 jugadores (multijugador, ajustes, caja manual). Si alguno se retoma, se
crea una tarea nueva con el encabezado de arriba.
