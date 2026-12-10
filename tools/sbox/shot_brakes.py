"""Tarea 19: abre un editor propio de la base, aparece un auto (prefab entity/nfsmw_<auto>.prefab ya copiado a la base con
make_test_parts.py copy <auto>) con luz y capturas de cerca de la rueda delantera izquierda. Uso: python -I tools/sbox/shot_brakes.py <auto>"""
import sys, os, re, time, base64
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import publish_cars as pc
ROOT = os.path.dirname(os.path.dirname(HERE))
PROJ = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr")
car = sys.argv[1]
src = open(os.path.join(HERE, "shot_brakes.cs"), encoding="utf-8").read()
src = re.sub(r'var PREFAB = ".*?";', 'var PREFAB = "entity/nfsmw_%s.prefab";' % car, src)
log = open(os.path.join(ROOT, "tools", "logs", "shot_brakes.log"), "w", encoding="utf-8")
mcp = pc.Mcp(["--project", PROJ], log)
try:
    pc.wait_compiled(mcp, log)
    print(mcp.tool("play_start"))
    time.sleep(25)
    for view in ("side", "angle"):
        r = mcp.tool("run_csharp", {"code": src.replace('var VIEW = "side";', 'var VIEW = "%s";' % view)})
        print(view, r)
        m = re.search(r"CAMID=([0-9a-f-]+)", r)
        if m:
            res = mcp.request("tools/call", {"name": "camera_screenshot", "arguments": {"camera": m.group(1), "includeUi": False}})
            for c in res.get("content", []):
                if c.get("type") == "image":
                    f = os.path.join(ROOT, "tools", "logs", "shot_%s_%s.png" % (car, view))
                    open(f, "wb").write(base64.b64decode(c["data"]))
                    print("captura:", f)
                elif c.get("type") == "text":
                    print(c["text"][:300])
    w = mcp.tool("read_console", {"minimumLevel": "Warn"})
    print("\n".join(l for l in w.splitlines() if any(k in l for k in ("Exception", "MW", "csx", "Breen", "rror")))[:1500])
    mcp.tool("play_stop")
finally:
    mcp.close()
