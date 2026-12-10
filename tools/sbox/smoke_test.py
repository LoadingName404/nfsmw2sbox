"""Prueba de humo tras una update de s&box (2026-12-08): abre un editor PROPIO de la base con sbox-cli (no usar con
otro editor abierto en la base), entra en Play, corre test_spawn_drive.cs (aparece el BMW, 8 s quieto, 40 s manejando)
y muestra los avisos de la consola. Si el editor se cae, el motivo está en el Visor de eventos de Windows
(Aplicación, origen ".NET Runtime"). Uso: python -I tools/sbox/smoke_test.py   (log en tools/logs/smoke_test.log)
Con --fps corre además test_fps_events.cs (tarea 16: tiempo de cada cuadro con nitro y choques repetidos, ~1 min)."""
import sys, json, time, os
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import publish_cars as pc

ROOT = os.path.dirname(os.path.dirname(HERE))
PROJ = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr")
TEST = os.path.join(HERE, "test_spawn_drive.cs")
TEST_FPS = os.path.join(HERE, "test_fps_events.cs")
FPS = "--fps" in sys.argv
os.makedirs(os.path.join(ROOT, "tools", "logs"), exist_ok=True)
log = open(os.path.join(ROOT, "tools", "logs", "smoke_test.log"), "w", encoding="utf-8")
def out(s):
    print(s, flush=True); log.write(s + "\n"); log.flush()

mcp = pc.Mcp(["--project", PROJ], log)
try:
    st = pc.wait_compiled(mcp, log)
    out("status: " + json.dumps({k: st.get(k) for k in ("EngineVersion", "LastCompileSucceeded", "LastCompileErrors", "IsPlaying")}))
    out("warns antes: " + mcp.tool("read_console", {"minimumLevel": "Warn"})[-1500:])
    out(mcp.tool("play_start"))
    for i in range(120):
        time.sleep(3)
        r = mcp.tool("run_csharp", {"code": "return Game.IsPlaying && Game.ActiveScene != null && Game.ActiveScene.GetAllObjects(true).Any( g => g.Components.GetAll().Any( c => c.GetType().Name == \"PlayerController\" ) );"})
        if "True" in r or "true" in r:
            break
    out("jugador listo")
    out("test: " + mcp.tool("run_csharp", {"path": TEST}))
    if FPS:
        out("fps: " + mcp.tool("run_csharp", {"path": TEST_FPS}))
    w = mcp.tool("read_console", {"minimumLevel": "Warn"})
    out("warns filtrados: " + chr(10).join(l for l in w.splitlines() if any(k in l for k in ("Exception", "MW", "csx", "Breen", "nstruction", "rror")))[:6000])
    out(mcp.tool("play_stop"))
except Exception as e:
    out("ERROR: " + repr(e))
finally:
    mcp.close()
