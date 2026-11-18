# Ghidra para speed.exe

Código de PC (speed.exe 1.3 sin SecuROM, `nfsmw original compiled/speed.exe`) decompilado con Ghidra y con los
nombres del decomp (`nfsmw-main/config/SPEED_EXE_1_3/symbols.json`, exportado de IDA).

## Qué hay

| Ruta | Qué es | Se versiona |
|---|---|---|
| `re/speed_decomp/<Clase>/<dirección>_<nombre>.c` | Una función decompilada por archivo (cabecera con nombre completo y firma). Funciones sin clase en `_global/`. | No (regenerable) |
| `re/speed_decomp/index.tsv` | dirección, tamaño, nombre completo, archivo. | No |
| `re/ghidra_project/speed.gpr` | Proyecto analizado; se abre con la interfaz para navegar (referencias cruzadas, datos). | No |
| `re/symbols.tsv` | Nombres convertidos para Ghidra. | Sí |

## Cómo usarlo

- Buscar una función: `grep -i "ComputeLateralForce" re/speed_decomp/index.tsv`, o buscar texto con Grep en
  `re/speed_decomp/`.
- Los nombres MSVC (`?f@Clase@@...`) los demanglea Ghidra, así que las clases quedan como carpetas
  (`SuspensionRacer__Tire/` para `SuspensionRacer::Tire`).
- Funciones sin nombre en IDA quedan como `FUN_<dirección>`.
- Constantes globales: buscar la dirección (`DAT_008f8a98`) en el código, o leerla con `tools/read_pc_consts.py`.
- Comparar siempre con el `.cpp` de `nfsmw-main`: el decomp tiene nombres de variables y tipos; el de Ghidra
  es la verdad de PC (por ejemplo `pLatForceMultipliers`, que solo existe en PC).

## Comandos

```
python -I tools/ghidra/ghidra_decomp.py func "SuspensionRacer::Tire::ComputeLateralForce"   # una o varias funciones (regex)
python -I tools/ghidra/ghidra_decomp.py export    # volver a volcar todo desde el proyecto analizado
python -I tools/ghidra/ghidra_decomp.py build     # desde cero: importar, nombrar, analizar y volcar (lento)
```

Ghidra y Java portables del usuario: `E:\DriveClub-AssettoCorsa\herramientas_externas\` (`ghidra_12.1.4_PUBLIC`,
`jdk-25`). Se cambian con las variables `GHIDRA_HOME` y `JAVA_HOME`. Para la interfaz:
`ghidraRun.bat` (con `JAVA_HOME` apuntando al jdk-25) → File > Open Project → `re/ghidra_project/speed.gpr`.

Scripts: `make_symbols_tsv.py` (symbols.json → TSV), `ApplyMWSymbols.java` (preScript: crea funciones y nombres
antes del análisis), `ExportDecomp.java` (postScript: volcado en paralelo, `[regex]` opcional).

## Limitaciones (2026-11-18)

- Los campos de las clases salen como offsets (`*(float *)(this + 0x128)`): los tipos del decomp no están
  importados. Se traducen con los comentarios `// offset 0x..` de los `.h` de `nfsmw-main`. Mejora posible:
  importar esos headers como tipos de datos en Ghidra (Parse C Source) y aplicarlos a `this`.
- 65 nombres de symbols.json no se pudieron aplicar (direcciones fuera de memoria o nombres inválidos).
- Resultado del primer `build`: 51 911 funciones volcadas; análisis + volcado ≈ 5 min con 12 núcleos.
