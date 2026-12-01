"""Copia los datos del proyecto de pruebas (nfsmw_handling) al addon de Sandbox (tarea 15).

El código del port vive en nfsmw_handling/nfsmw_handling/Code/MW (ahí trabajan las otras tareas); el addon
(nfsmw_handling_addon/nfsmw___bmw_m3_gtr) recibe una copia. El código propio del addon (asiento, cámara, red de
Sandbox) va en Code/Sandbox del addon y este script no lo toca.

Uso: python -I tools/sync_addon.py [--dry]
"""
import filecmp
import os
import shutil
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "nfsmw_handling", "nfsmw_handling")
DST = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr")

# (origen relativo, destino relativo, extensiones a copiar o None = todas salvo compilados)
DIRS = [
    # El código ya no se copia: los addons no publican C# compilado. El addon tiene su propia copia portada a
    # scripts .csx en Assets/code (tools/make_addon_csx.py + correcciones a mano, ver tareas/15_addon_sandbox.md).
    ("Assets/data", "Assets/data", None),
    ("Assets/mw", "Assets/mw", None),
    ("Assets/materials", "Assets/materials", None),
]
SKIP_EXT = {"_c", "_d"}  # archivos compilados por el editor (.vmat_c, .scene_d, ...): los genera el addon
# herramientas solo de validación que usan APIs prohibidas en paquetes publicados (lista blanca de s&box)
SKIP_FILES = {"MWMixReplay.cs"}


def skip(name):
    return name in SKIP_FILES or any(name.endswith(s) for s in SKIP_EXT)


MAX_REMOVE = 20  # protección: el 2026-11-30 el origen estaba casi vacío y la copia borró 137 archivos del addon


def sync(dry, force=False):
    if not dry and not force:
        # primero en seco: si hay que borrar muchos archivos del addon, probablemente falta el origen
        import io
        import contextlib
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            n = sync(True, True)
        if n > MAX_REMOVE:
            raise SystemExit(f"sync_addon: borraría {n} archivos del addon (¿falta {SRC}?). Revisa con --dry; "
                             "si es a propósito, usa --force.")
    copied = removed = 0
    for src_rel, dst_rel, exts in DIRS:
        src = os.path.join(SRC, src_rel)
        dst = os.path.join(DST, dst_rel)
        if not os.path.isdir(src):
            continue
        wanted = set()
        for dirpath, _, files in os.walk(src):
            for f in files:
                if skip(f) or (exts and os.path.splitext(f)[1] not in exts):
                    continue
                rel = os.path.relpath(os.path.join(dirpath, f), src)
                wanted.add(rel)
                s = os.path.join(src, rel)
                d = os.path.join(dst, rel)
                if os.path.exists(d) and filecmp.cmp(s, d, shallow=False):
                    continue
                print("copiar", os.path.join(dst_rel, rel))
                copied += 1
                if not dry:
                    os.makedirs(os.path.dirname(d), exist_ok=True)
                    shutil.copy2(s, d)
        # borrar en el destino lo que ya no existe en el origen (solo archivos fuente, no los compilados)
        if os.path.isdir(dst):
            for dirpath, _, files in os.walk(dst):
                for f in files:
                    if skip(f) or (exts and os.path.splitext(f)[1] not in exts):
                        continue
                    rel = os.path.relpath(os.path.join(dirpath, f), dst)
                    if rel not in wanted and not f.endswith(".meta"):
                        print("borrar", os.path.join(dst_rel, rel))
                        removed += 1
                        if not dry:
                            os.remove(os.path.join(dst, rel))
    print(f"{copied} copiados, {removed} borrados{' (simulado)' if dry else ''}")
    return removed


if __name__ == "__main__":
    sync("--dry" in sys.argv, "--force" in sys.argv)
