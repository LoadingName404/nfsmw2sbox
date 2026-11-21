"""Primera conversión (mecánica) de Code/MW a scripts .csx para el addon de Sandbox (tarea 15).

Los addons de s&box no pueden publicar C# compilado: solo scripts .csx (lenguaje "Breen", un subconjunto de C#;
reglas en tareas/15_addon_sandbox.md). Este script hace las transformaciones mecánicas; el resto (out/ref, tuplas,
structs, operadores, parámetros opcionales, Dir de MWSpace...) se corrige a mano sobre la salida, que desde ese
momento es una copia propia del addon (Assets/code/*.csx). Por eso NO sobrescribe archivos existentes sin --force.

Uso: python -I tools/make_addon_csx.py [--force] [archivo.cs ...]
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "nfsmw_handling", "nfsmw_handling", "Code", "MW")
DST = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets", "code")

# Sin sonido propio: SoundStream no existe en scripts (ver tarea 15).
FILES = [
    "MWMath.cs", "CarSpec.cs", "MWBody.cs", "PhysicsInfo.cs", "Controls.cs", "Tire.cs", "SuspensionRacer.cs",
    "EngineRacer.cs", "MWSpace.cs", "MWVehicle.cs", "MWChaseCamera.cs", "MWCubic.cs", "MWCameraData.cs",
    "MWCarModel.cs", "MWBodyMotion.cs", "TireFxData.cs", "MWParticles.cs", "MWTireEffects.cs",
]


def convert(text):
    lines = text.split("\n")
    out = []
    for ln in lines:
        s = ln
        if re.match(r"^\s*namespace MWHandling;\s*$", s) or re.match(r"^\s*using MWHandling;\s*$", s):
            continue
        # campos readonly de instancia -> campo normal (static readonly sí se admite)
        s = re.sub(r"^(\s*)((?:public|private|protected) )?readonly (?!struct)", r"\1\2", s)
        s = re.sub(r"\binternal\b", "public", s)
        # const local (dentro de métodos: indentación de 2+ tabs) -> variable
        s = re.sub(r"^(\t\t+)const ", r"\1", s)
        # { get; } -> { get; private set; }
        s = re.sub(r"\{ get; \}", "{ get; private set; }", s)
        # T[] x = { ... } -> T[] x = new T[] { ... }
        s = re.sub(r"\b([A-Za-z0-9_]+)\[\] ([A-Za-z0-9_]+) = \{", r"\1[] \2 = new \1[] {", s)
        # V3 -> Vector3 (V3 queda como clase estática de ayudas: V3.Dot, V3.Cross, V3.Zero...)
        s = re.sub(r"\bnew V3\(", "new Vector3(", s)
        s = re.sub(r"\bV3(?=[ \[\]?>,)])", "Vector3", s)
        s = re.sub(r"\.Normalized\b", ".Normal", s)
        out.append(s)
    return "\n".join(out)


def main():
    force = "--force" in sys.argv
    names = [a for a in sys.argv[1:] if a.endswith(".cs")] or FILES
    os.makedirs(DST, exist_ok=True)
    for name in names:
        dst = os.path.join(DST, name[:-3] + ".csx")
        if os.path.exists(dst) and not force:
            print("ya existe (usar --force):", dst)
            continue
        with open(os.path.join(SRC, name), encoding="utf-8") as f:
            text = f.read()
        with open(dst, "w", encoding="utf-8", newline="") as f:
            f.write(convert(text))
        print("->", os.path.relpath(dst, ROOT))


if __name__ == "__main__":
    main()
