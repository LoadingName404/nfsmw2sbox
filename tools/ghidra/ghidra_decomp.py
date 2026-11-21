"""
Ghidra sin interfaz para speed.exe (NFS:MW PC 1.3).

  python -I tools/ghidra/ghidra_decomp.py build
      Importa "nfsmw original compiled/speed.exe" en re/ghidra_project, aplica los nombres de symbols.json,
      analiza y vuelca todas las funciones a re/speed_decomp/ (tarda: correr en segundo plano).
  python -I tools/ghidra/ghidra_decomp.py export
      Solo vuelve a volcar re/speed_decomp/ desde el proyecto ya analizado.
  python -I tools/ghidra/ghidra_decomp.py func <regex>
      Decompila las funciones cuyo nombre completo coincida (p. ej. "SuspensionRacer::Tire::Compute") en
      re/decomp_tmp/ y las imprime. Usa el proyecto ya analizado; no lo modifica.
  python -I tools/ghidra/ghidra_decomp.py disasm <regex>
      Desensamblado de las funciones cuyo nombre o dirección (p. ej. "0047d3c0") coincida (varios separados por ~), en
      re/decomp_tmp/disasm.txt (útil cuando el decompilador pierde el `this` de una llamada).

Rutas: GHIDRA_HOME y JAVA_HOME (variables de entorno) o los valores por defecto de abajo (Ghidra 12.1.4 y JDK 25
portables del usuario). El proyecto de Ghidra también se puede abrir con la interfaz (ghidraRun.bat →
File > Open Project → re/ghidra_project/speed.gpr) para navegar a mano.
"""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
EXT = r"E:\DriveClub-AssettoCorsa\herramientas_externas"
GHIDRA = os.environ.get("GHIDRA_HOME", os.path.join(EXT, "ghidra_12.1.4_PUBLIC"))
JAVA = os.environ.get("JAVA_HOME", os.path.join(EXT, "jdk-25"))

EXE = os.path.join(ROOT, "nfsmw original compiled", "speed.exe")
SYMS_JSON = os.path.join(ROOT, "nfsmw-main", "config", "SPEED_EXE_1_3", "symbols.json")
RE = os.path.join(ROOT, "re")
PROJ = os.path.join(RE, "ghidra_project")
TSV = os.path.join(RE, "symbols.tsv")
OUT = os.path.join(RE, "speed_decomp")


def short(path):
    """Ruta 8.3 de Windows: los .bat de Ghidra fallan con el '&' de 'nfsmw2s&box'."""
    import ctypes
    buf = ctypes.create_unicode_buffer(1024)
    n = ctypes.windll.kernel32.GetShortPathNameW(path, buf, 1024)
    return buf.value if n else path


def headless(args, log):
    env = dict(os.environ, JAVA_HOME=JAVA)
    env["PATH"] = os.path.join(JAVA, "bin") + os.pathsep + env.get("PATH", "")
    for d in (PROJ, OUT, os.path.join(RE, "decomp_tmp")):
        os.makedirs(d, exist_ok=True)  # GetShortPathName solo funciona con rutas que existen
    args = [short(a) if os.path.isabs(a) else a for a in args]
    re_s = short(RE)
    cmd = [os.path.join(GHIDRA, "support", "analyzeHeadless.bat"), short(PROJ), "speed"] + args + [
        "-scriptPath", short(HERE), "-log", os.path.join(re_s, log), "-scriptlog", os.path.join(re_s, "script_" + log)]
    print(" ".join(f'"{c}"' if " " in c else c for c in cmd), flush=True)
    return subprocess.call(cmd, env=env)


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 1
    mode = sys.argv[1]
    if mode == "build":
        subprocess.check_call([sys.executable, "-I", os.path.join(HERE, "make_symbols_tsv.py"), SYMS_JSON, TSV])
        return headless(["-import", EXE, "-overwrite", "-max-cpu", str(os.cpu_count() or 4),
                         "-preScript", "ApplyMWSymbols.java", TSV,
                         "-postScript", "ExportDecomp.java", OUT], "build.log")
    if mode == "export":
        return headless(["-process", "speed.exe", "-noanalysis", "-postScript", "ExportDecomp.java", OUT], "export.log")
    if mode == "func" and len(sys.argv) > 2:
        tmp = os.path.join(RE, "decomp_tmp")
        rc = headless(["-process", "speed.exe", "-noanalysis", "-readOnly",
                       "-postScript", "ExportDecomp.java", tmp, sys.argv[2]], "func.log")
        idx = os.path.join(tmp, "index_parcial.tsv")
        if rc == 0 and os.path.exists(idx):
            for line in open(idx, encoding="utf-8").read().splitlines()[1:]:
                path = os.path.join(tmp, line.split("\t")[3])
                print("=" * 100)
                print(open(path, encoding="utf-8").read())
        return rc
    if mode == "disasm" and len(sys.argv) > 2:
        out = os.path.join(RE, "decomp_tmp", "disasm.txt")
        os.makedirs(os.path.dirname(out), exist_ok=True)
        rc = headless(["-process", "speed.exe", "-noanalysis", "-readOnly",
                       "-postScript", "DumpDisasm.java",
                       os.path.join(short(os.path.dirname(out)), "disasm.txt"), sys.argv[2]], "disasm.log")
        if rc == 0 and os.path.exists(out):
            print(open(out, encoding="utf-8").read())
        return rc
    print(__doc__)
    return 1


if __name__ == "__main__":
    sys.exit(main())
