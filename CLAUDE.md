# NFSMW → s&box

Port personal del manejo (y del modelo, efectos y sonido) de **Need for Speed: Most Wanted PC 1.3** a **s&box**,
traduciendo el decomp comunitario con los datos reales del juego. Responde siempre en español.

- Estado técnico completo: [BITACORA.md](BITACORA.md). Plan por fases: [PLAN.md](PLAN.md).
- **Proyecto principal: el addon de Sandbox** `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/`, código en
  `Assets/code/*.csx` (C# recortado; reglas en `tareas/00_COMUN.md`). `nfsmw_handling/` (versión anterior en C#
  compilado) se borró el 2026-12-03; sigue en el historial de git. Las herramientas que escribían ahí hay que
  apuntarlas al addon.
- **Enfoque (2026-12-06):** base de vehículos con la física de MW (como simfphys/WAC); el BMW M3 GTR es el auto de
  ejemplo incluido. Un auto nuevo = componentes de la base + estadísticas.
- Trabajo repartido en un chat por tarea: [tareas/README.md](tareas/README.md). Si el usuario te asigna una tarea,
  lee su `.md`. **Cada tarea dice qué modelo la ejecuta (opus / sonnet / qwen) y con qué esfuerzo: si tu modelo no
  es el indicado, no la ejecutes, avísale al usuario y espera.** Qwen (local, Ollama) solo ahorra tokens: siempre lo
  supervisa un chat de Claude.
- **Código de PC decompilado** (Ghidra, con los nombres de `symbols.json`): `re/speed_decomp/`, un `.c` por función
  (`<dirección>_<nombre>.c`) e índice `re/speed_decomp/index.tsv`. Úsalo cuando el decomp de `nfsmw-main` no tenga
  una función, esté NonMatching o difiera de PC. Para una función puntual o regenerar: [tools/ghidra/README.md](tools/ghidra/README.md).
- Git con remoto público en GitHub (`origin` = github.com/LoadingName404/nfsmw2sbox, rama `main`). Commits pequeños
  por tarea solo si el usuario lo pide, **sin la línea `Co-Authored-By`** (el usuario no quiere que GitHub muestre a
  Claude como coautor). `push` solo si el usuario lo pide, y solo `main`. No reescribas historia. **Nunca versiones
  datos del juego** (texturas, modelos, sonidos, datos extraídos: ver `.gitignore` y README). `nfsmw-main/` y
  `nfsmw original compiled/` no se versionan ni se modifican.

@tareas/00_COMUN.md
