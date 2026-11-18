"""
Convierte nfsmw-main/config/SPEED_EXE_1_3/symbols.json (exportado de IDA) a una tabla para ApplyMWSymbols.java.

Columnas (TSV, sin cabecera): dirección hex, tamaño hex (0 si se desconoce), es_función (1/0), espacio de nombres
("A::B" o vacío), nombre. Los nombres por defecto de IDA (sub_, loc_, unk_, off_, byte_, dword_...) se omiten para
que Ghidra ponga los suyos.

Uso: python -I make_symbols_tsv.py <symbols.json> <salida.tsv>
"""
import json
import re
import sys

DEFAULT = re.compile(r"^(sub|loc|unk|off|byte|word|dword|qword|flt|dbl|stru|asc|algn|locret|j_sub|nullsub)_[0-9A-Fa-f]+$")
BAD = re.compile(r"[^A-Za-z0-9_~.$<>,=+\-*/&|!\[\]@?]")


def split_name(full):
    full = full.split("(", 1)[0].strip()  # IDA deja parámetros cortados: "f(int"
    parts, depth, cur = [], 0, ""
    i = 0
    while i < len(full):
        c = full[i]
        if c == "<":
            depth += 1
        elif c == ">":
            depth = max(depth - 1, 0)
        if depth == 0 and full.startswith("::", i):
            parts.append(cur)
            cur = ""
            i += 2
            continue
        cur += c
        i += 1
    parts.append(cur)
    parts = [BAD.sub("_", p) for p in parts if p]
    if not parts:
        return "", ""
    return "::".join(parts[:-1]), parts[-1]


def main():
    d = json.load(open(sys.argv[1], encoding="utf-8"))
    rows = {}
    for f in d["functions"]:
        rows[int(f["start"], 16)] = [int(f["size"], 16), 1, f["name"]]
    for n in d["names"]:
        a = int(n["addr"], 16)
        size = int(n.get("size", "0") or "0", 16) if isinstance(n.get("size"), str) else int(n.get("size") or 0)
        if a in rows:
            rows[a][2] = n["name"]
            rows[a][1] = rows[a][1] or int(n["is_func"])
        else:
            rows[a] = [size, int(n["is_func"]), n["name"]]

    out, named = [], 0
    for a in sorted(rows):
        size, is_func, name = rows[a]
        if DEFAULT.match(name):
            ns, short = "", ""
        else:
            ns, short = split_name(name)
            named += bool(short)
        out.append(f"{a:08X}\t{size:X}\t{is_func}\t{ns}\t{short}\n")
    with open(sys.argv[2], "w", encoding="utf-8") as f:
        f.writelines(out)
    print(f"{len(out)} entradas, {named} con nombre -> {sys.argv[2]}")


if __name__ == "__main__":
    main()
