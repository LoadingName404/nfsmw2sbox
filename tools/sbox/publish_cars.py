"""Publica en el Workshop los proyectos de autos (nfsmw_handling_addon/nfsmw_<auto>/) uno tras otro, sin tocar nada a mano.

Para cada auto: abre su editor con sbox-cli (o usa el que ya esté abierto en ese proyecto), espera a que compile,
corre tools/sbox/publish_car.cs y cierra el editor que abrió. La configuración va en tools/sbox/publish_cars_config.json
(la escribe este script). Los ids del Workshop quedan en el .sbproj de cada auto (lo guarda el editor) y en
tools/sbox/autos_workshop.json (para los links de la descripción de la base).

Por defecto es PRUEBA EN SECO: abre, compila y lista lo que subiría. Para subir de verdad: --publicar.

Uso:
  python -I tools/sbox/publish_cars.py --list
  python -I tools/sbox/publish_cars.py <auto> [<auto> ...]   [--publicar] [opciones]
  python -I tools/sbox/publish_cars.py --all                 [--publicar] [opciones]
Opciones:
  --visibilidad Unlisted|Public|FriendsOnly|Private   (por defecto Unlisted)
  --cambios "texto"          notas de la versión (pestaña Change Notes)
  --solo-nuevos              solo los autos que todavía no tienen ítem en el Workshop
  --sin-requerido            no intentar marcar la base como ítem requerido
Conviene cerrar antes el editor de la base (dos editores abiertos usan mucha memoria). Ojo: un editor que este script
abre se cierra solo al terminar con ese auto, descartando cambios sin guardar de ESE proyecto.
"""
import glob
import json
import os
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
ADDONS = os.path.join(ROOT, "nfsmw_handling_addon")
CLI = os.path.join(os.environ.get("FACEPUNCH_ENGINE", r"C:\Program Files (x86)\Steam\steamapps\common\sbox"),
                   "bin", "managed", "sbox-cli.exe")
SCRIPT = os.path.join(HERE, "publish_car.cs")
CONFIG = os.path.join(HERE, "publish_cars_config.json")
REGISTRY = os.path.join(HERE, "autos_workshop.json")
LOGS = os.path.join(ROOT, "tools", "logs")
BASE_ID = 3843708092
DESC = ("{name} from Need for Speed: Most Wanted, with the game's handling, sound and effects.\n\n"
        "[b]Requires the NFS Most Wanted base addon:[/b] https://steamcommunity.com/sharedfiles/filedetails/?id={base}\n"
        "Subscribe to both (the host of the game needs both). Spawn it from Entities > Vehicle and get in with the "
        "use key. Controls and options: Sandbox menu > NFS Most Wanted.\n\n"
        "Personal fan project, not affiliated with EA. All car data, models and sounds belong to their owners.")


def projects():
    out = {}
    for sb in sorted(glob.glob(os.path.join(ADDONS, "nfsmw_*", "nfsmw_*.sbproj"))):
        ident = os.path.splitext(os.path.basename(sb))[0]
        if ident == "nfsmw___bmw_m3_gtr":
            continue
        with open(sb, encoding="utf-8") as f:
            cfg = json.load(f)
        out[ident[len("nfsmw_"):]] = {"dir": os.path.dirname(sb), "sbproj": sb, "title": cfg.get("Title", ident),
                                      "id": int((cfg.get("Metadata") or {}).get("WorkshopId") or 0)}
    return out


class Mcp:
    """Conexión MCP por stdio con sbox-cli (una línea JSON-RPC por mensaje)."""

    def __init__(self, args, log):
        self.log = log
        self.p = subprocess.Popen([CLI, *args, "--startup-timeout", "600", "--request-timeout", "3600",
                                   "--idle-timeout", "3600"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                  stderr=log, text=True, encoding="utf-8")
        self.n = 0
        self.request("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
                                    "clientInfo": {"name": "publish_cars", "version": "1"}})
        self.send({"jsonrpc": "2.0", "method": "notifications/initialized"})

    def send(self, msg):
        self.p.stdin.write(json.dumps(msg) + "\n")
        self.p.stdin.flush()

    def request(self, method, params):
        self.n += 1
        self.send({"jsonrpc": "2.0", "id": self.n, "method": method, "params": params})
        while True:
            line = self.p.stdout.readline()
            if not line:
                raise RuntimeError("sbox-cli se cerró (ver el log)")
            try:
                msg = json.loads(line)
            except ValueError:
                continue
            if msg.get("id") == self.n:
                if "error" in msg:
                    raise RuntimeError(f"{method}: {msg['error']}")
                return msg.get("result")

    def tool(self, name, args=None):
        res = self.request("tools/call", {"name": name, "arguments": args or {}})
        texts = [c.get("text", "") for c in (res or {}).get("content", []) if c.get("type") == "text"]
        text = "\n".join(texts)
        if (res or {}).get("isError"):
            raise RuntimeError(f"{name}: {text}")
        return text

    def close(self):
        try:
            self.p.stdin.close()
        except OSError:
            pass
        try:
            self.p.wait(timeout=120)
        except subprocess.TimeoutExpired:
            self.p.kill()


def wait_compiled(mcp, log):
    t0 = time.time()
    while True:
        st = json.loads(mcp.tool("editor_status") or "{}")
        if not st.get("IsCompiling"):
            if not st.get("LastCompileSucceeded", True):
                log.write(f"aviso: la última compilación tuvo {st.get('LastCompileErrors')} errores\n")
            return st
        if time.time() - t0 > 900:
            raise RuntimeError("el editor sigue compilando después de 15 min")
        time.sleep(3)


def publish_one(car, info, publicar, log):
    mcp = Mcp(["--project", info["dir"]], log)
    try:
        st = wait_compiled(mcp, log)
        if st.get("Project") != f"nfsmw_{car}":
            raise RuntimeError(f"el editor abrió {st.get('Project')}, no nfsmw_{car}")
        time.sleep(5)  # que el sistema de assets termine de registrar los archivos nuevos
        out = mcp.tool("run_csharp", {"path": SCRIPT.replace("\\", "/")})
    finally:
        mcp.close()
    return out


def save_id(car, info, wid):
    reg = {}
    if os.path.isfile(REGISTRY):
        with open(REGISTRY, encoding="utf-8") as f:
            reg = json.load(f)
    reg[car] = {"id": wid, "title": info["title"],
                "url": f"https://steamcommunity.com/sharedfiles/filedetails/?id={wid}"}
    with open(REGISTRY, "w", encoding="utf-8", newline="") as f:
        json.dump(dict(sorted(reg.items())), f, indent=2, ensure_ascii=False)
    # el editor ya lo guarda en el .sbproj al publicar; por las dudas (el editor ya está cerrado aquí)
    with open(info["sbproj"], encoding="utf-8") as f:
        cfg = json.load(f)
    meta = cfg.setdefault("Metadata", {})
    if not meta.get("WorkshopId"):
        meta["WorkshopId"] = wid
        with open(info["sbproj"], "w", encoding="utf-8", newline="") as f:
            json.dump(cfg, f, indent=2, ensure_ascii=False)


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help"):
        print(__doc__)
        return

    def opt(name, default):
        if name in args:
            i = args.index(name)
            v = args[i + 1]
            del args[i:i + 2]
            return v
        return default

    def flag(name):
        if name in args:
            args.remove(name)
            return True
        return False

    vis = opt("--visibilidad", "Unlisted")
    cambios = opt("--cambios", "")
    publicar, solo_nuevos, sin_req = flag("--publicar"), flag("--solo-nuevos"), flag("--sin-requerido")
    projs = projects()
    if args and args[0] == "--list":
        for car, p in projs.items():
            print(f"{car:14} {p['id'] or '-':>12}  {p['title']}")
        return
    cars = list(projs) if args and args[0] == "--all" else args
    for c in cars:
        if c not in projs:
            raise SystemExit(f"no hay proyecto para «{c}» (tools/make_car_project.py {c})")
    if solo_nuevos:
        cars = [c for c in cars if not projs[c]["id"]]
    open_editors = subprocess.run([CLI, "--list"], capture_output=True, text=True).stdout
    if "nfsmw___bmw_m3_gtr" in open_editors:
        print("Aviso: el editor de la base está abierto; con dos editores la PC va más cargada.")

    os.makedirs(LOGS, exist_ok=True)
    ok, failed = [], []
    for i, car in enumerate(cars, 1):
        info = projs[car]
        name = info["title"].replace("NFSMW - ", "")
        with open(CONFIG, "w", encoding="utf-8", newline="") as f:
            json.dump({"Publicar": publicar, "Visibilidad": vis, "Cambios": cambios, "BaseWorkshopId": BASE_ID,
                       "MarcarBaseRequerida": not sin_req, "DescripcionNueva": DESC.format(name=name, base=BASE_ID)},
                      f, indent=2, ensure_ascii=False)
        print(f"[{i}/{len(cars)}] {car} ({'PUBLICAR' if publicar else 'en seco'}) ...", flush=True)
        t0 = time.time()
        logpath = os.path.join(LOGS, f"publish_{car}.log")
        with open(logpath, "w", encoding="utf-8") as log:
            try:
                out = publish_one(car, info, publicar, log)
            except Exception as e:  # noqa: BLE001 (seguir con el próximo auto)
                out = f"ERROR: {e}"
            log.write("\n" + out + "\n")
        print("   " + out.strip().replace("\n", "\n   ") + f"\n   ({time.time() - t0:.0f} s, log {os.path.relpath(logpath, ROOT)})",
              flush=True)
        if "PUBLICADO WorkshopId=" in out:
            wid = int(out.split("PUBLICADO WorkshopId=")[1].split()[0])
            save_id(car, info, wid)
            ok.append(car)
        elif out.startswith("ERROR") or "ERROR:" in out:
            failed.append(car)
        else:
            ok.append(car)
    print(f"\n{len(ok)} bien, {len(failed)} con error" + (f": {' '.join(failed)}" if failed else ""))
    if publicar and os.path.isfile(REGISTRY):
        print(f"ids en {os.path.relpath(REGISTRY, ROOT)}")
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
