# NFS Most Wanted → s&box

**English:** a personal fan project that ports the handling, sound, effects and tuning of *Need for Speed: Most
Wanted* (PC 1.3, 2005) to [s&box](https://sbox.game), by translating the community decompilation of the game to
C#. The result is a vehicle base for s&box's Sandbox mode: the cars drive, sound and look like Most Wanted, and they
can be tuned in game. The cars are on the Steam Workshop (the base includes the BMW M3 GTR; each other car is a
separate addon). **This repository contains only code, tools and documentation: no game files.** To rebuild the
car data you need your own copy of the game. Not affiliated with EA or Facepunch.

---

Proyecto personal que porta a s&box el manejo, el sonido, los efectos y el tuneo de *Need for Speed: Most Wanted*
(PC 1.3), traduciendo a C# el decomp comunitario del juego con los mismos nombres y estructura, y usando los datos
reales del juego.

El resultado es una **base de vehículos para el modo Sandbox de s&box** (como simfphys o WAC en Garry's Mod): el
BMW M3 GTR viene incluido en la base y los otros 37 autos de MW son addons aparte que usan su código.

- Base en el Workshop: <https://steamcommunity.com/sharedfiles/filedetails/?id=3843708092>

## Qué hay aquí y qué no

| Ruta | Qué es |
|---|---|
| `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` | La base: proyecto de addon de s&box. Código en `Assets/code/*.csx`, entidad en `Assets/entity/`. |
| `nfsmw_handling_addon/nfsmw_<auto>/` | Un proyecto de addon por auto de MW (prefab, `.sbproj`, aviso de "falta la base"). |
| `tools/` | Herramientas en Python que leen los archivos del juego y generan los datos de cada auto; utilidades del editor de s&box en `tools/sbox/`; Ghidra en `tools/ghidra/`. |
| `BITACORA.md` | Estado técnico completo, sistema por sistema, con las aproximaciones y lo pendiente. |
| `PLAN.md`, `tareas/` | Plan y tareas (el trabajo se hizo repartido en tareas). |
| `re/symbols.tsv` | Nombres de funciones usados con Ghidra. |

**No se versiona nada del juego.** Texturas, modelos, sonidos y los datos extraídos (`Assets/mw/`,
`Assets/mw_addon/`, `Assets/data/` de cada addon, `data/*.json`) se generan con las herramientas desde una copia
propia del juego y están en `.gitignore`. Tampoco se versionan el juego ni el decomp.

## Regenerar los datos

Requisitos: Python 3 (solo biblioteca estándar), s&box, y una copia de **NFS Most Wanted PC 1.3** en
`nfsmw original compiled/` (en la raíz del repo; no se modifica). El decomp comunitario va en `nfsmw-main/`, solo
como referencia para leer el código.

```
python -I tools/make_all.py --list              # autos disponibles
python -I tools/make_all.py bmwm3gtre46         # la base (BMW M3 GTR): toda la cadena
python -I tools/make_car_project.py --all       # los demás autos, cada uno en su proyecto de addon
```

Después, abrir `nfsmw_handling_addon/nfsmw___bmw_m3_gtr/` en el editor de s&box. Detalle de cada herramienta y del
orden de la cadena: `BITACORA.md` (tabla de herramientas y lista "Regenerar").

## Cosas útiles para otros proyectos de s&box

- `tareas/00_COMUN.md`: lo que se aprendió de los scripts `.csx` de los addons (intérprete Breen): qué no compila,
  qué crashea, qué es lento, qué APIs del motor no están y cómo operar el editor por consola (`sbox-cli`).
- `tools/sbox/`: pruebas por script (aparecer y manejar un auto, medir el tiempo de cada cuadro, capturas) y
  publicadores con prueba en seco.

## Aviso

Proyecto de fans, sin fines de lucro y sin relación con Electronic Arts, Criterion ni Facepunch. *Need for Speed* y
todos los datos, modelos y sonidos del juego pertenecen a sus dueños.
