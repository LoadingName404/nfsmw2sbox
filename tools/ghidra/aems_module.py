"""Desensambla los módulos AEMS (código x86 dentro de un .abk de NFS:MW) con Ghidra.

Un .abk es un ModuleBank (aemsdef.h): cabecera, módulos (struct Module de 0x3C: pcode +0x28, pdata +0x2C, datasize
+0x30), muestras y tablas de fixups. El código de cada módulo es un grafo de primitivas de AEMS ya compilado: copia
valores entre los estados de los nodos y llama a sndaemsfuncs[N] (saems.c: escala, tabla, rampa, reproductor...).
En el archivo cada llamada tiene N en lugar de la dirección (fixup de funciones); aquí se anota con su nombre.

Salida: re/aems/<banco>.txt (cabecera, módulos, fixups, datos estáticos en hex, desensamblado y decompilado).
Uso: python -I tools/ghidra/aems_module.py "nfsmw original compiled/SOUND/ENGINE/CAR_TRANNY.abk"
"""
import os
import shutil
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import ghidra_decomp as gd  # noqa: E402

SNDAEMSFUNCS = [
    "UpdateClassDestructor", "UpdateClassData", "UpdateGlobalVariable", "updatecreate", "updatedestroy",
    "UpdateCallFunction", "updatecounter", "updaterandom", "updaterandomshuffle", "updaterandomweighted",
    "updaterangetrig", "updatedelaytrig", "updatestategen", "updatemerge", "updateenvelope", "updatetable",
    "updatedelayline", "updatemux", "updatedemux", "updatemin", "updatemax", "updatescale", "updateadd",
    "updatesubtract", "updatemultiply", "updatedivide", "updatemodulo", "updateplayer", "updateoscillator",
    "updateramp", "updateaddmax", "updatesubtractmin", "updatemultiplymax", "updatemin2", "updatemax2",
    "updatescale2", "updateadd2", "UpdateFunction", "UpdateControlClass", "UpdateSetGlobalVariable",
]


def main():
    src = os.path.abspath(sys.argv[1])
    name = os.path.splitext(os.path.basename(src))[0]
    out_dir = os.path.join(gd.RE, "aems")
    os.makedirs(out_dir, exist_ok=True)
    tmp = os.path.join(out_dir, name + ".bin")
    shutil.copyfile(src, tmp)  # ruta sin espacios ni '&' para los .bat de Ghidra
    b = open(src, "rb").read()
    nmod = struct.unpack_from("<H", b, 0xA)[0]
    modoff, sfxoff, ffix, sfix, iface = (struct.unpack_from("<i", b, o)[0] for o in (0x1C, 0x20, 0x30, 0x34, 0x38))
    lines = [f"{name}: {nmod} módulos, moduleoffset 0x{modoff:x}, sfxbank 0x{sfxoff:x}, fixups 0x{ffix:x}/0x{sfix:x}, interfaces 0x{iface:x}"]
    entries = []
    for m in range(nmod):
        mo = modoff + m * 0x3C
        mid = struct.unpack_from("<i", b, mo)[0]
        ng, nf = struct.unpack_from("<HH", b, mo + 0x20)
        pcode, pdata, dsize, ddoff = struct.unpack_from("<iiii", b, mo + 0x28)
        lines.append(f"módulo {m}: id 0x{mid:x} globals {ng} funcs {nf} pcode 0x{pcode:x} pdata 0x{pdata:x} datasize 0x{dsize:x} destroy 0x{ddoff:x}")
        entries.append(pcode)
        data = b[pdata:pdata + dsize]
        for o in range(0, len(data), 16):
            words = struct.unpack_from("<4i", data + b"\0" * 16, o)
            lines.append(f"  data+0x{o:03x} (0x{pdata + o:04x}): " + " ".join(f"{w:11d}" for w in words))
    n = struct.unpack_from("<i", b, ffix)[0]
    fix = {}
    for i in range(n):
        at = struct.unpack_from("<I", b, ffix + 4 + 4 * i)[0]
        # saems.c lo arma con dos ushort (alto, bajo) porque el decomp es de GameCube; en PC es un int32 normal
        idx = struct.unpack_from("<I", b, at)[0]
        fix[at] = SNDAEMSFUNCS[idx] if idx < len(SNDAEMSFUNCS) else f"func{idx}"
    lines.append("fixups de funciones (dirección del operando -> primitiva):")
    lines += [f"  0x{a:x} {f}" for a, f in sorted(fix.items())]
    n = struct.unpack_from("<i", b, sfix)[0]
    lines.append("fixups de datos estáticos (+ base del banco): " + " ".join(f"0x{struct.unpack_from('<I', b, sfix + 4 + 4 * i)[0]:x}" for i in range(n)))

    asm = os.path.join(out_dir, name + "_ghidra.txt")
    proj = os.path.join(gd.RE, "ghidra_aems")
    os.makedirs(proj, exist_ok=True)
    env = dict(os.environ, JAVA_HOME=gd.JAVA)
    env["PATH"] = os.path.join(gd.JAVA, "bin") + os.pathsep + env.get("PATH", "")
    import subprocess
    open(asm, "w").close()
    cmd = [os.path.join(gd.GHIDRA, "support", "analyzeHeadless.bat"), gd.short(proj), "aems", "-import", gd.short(tmp),
           "-overwrite", "-loader", "BinaryLoader", "-loader-baseAddr", "0", "-processor", "x86:LE:32:default",
           "-noanalysis", "-scriptPath", gd.short(HERE), "-postScript", "AemsModule.java", gd.short(asm),
           "~".join(f"{e:x}" for e in entries)]
    subprocess.call(cmd, env=env, stdout=subprocess.DEVNULL)
    text = open(asm, encoding="utf-8").read()
    # anotar llamadas con fixup: el operando de "call" está en dirección+1
    out = []
    for ln in text.split("\n"):
        parts = ln.split("  ", 1)
        try:
            addr = int(parts[0], 16)
        except ValueError:
            out.append(ln)
            continue
        if addr + 1 in fix:
            ln += f"    ; -> {fix[addr + 1]}"
        out.append(ln)
    with open(os.path.join(out_dir, name + ".txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n\n" + "\n".join(out))
    print("escrito", os.path.join(out_dir, name + ".txt"))


if __name__ == "__main__":
    main()
