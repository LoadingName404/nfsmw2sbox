"""Convierte un auto de MW completo con un comando (tarea 05): corre toda la cadena de herramientas en orden y para en
el primer error con un mensaje claro.

Uso:
  python -I tools/make_all.py --list            autos de jugador (colecciones pvehicle sin policías, tráfico ni helicóptero)
  python -I tools/make_all.py <auto>            toda la cadena para ese auto (p. ej. bmwm3gtre46); deja el prefab y el
                                                manifiesto de la base al día
  python -I tools/make_all.py <auto> --solo-sonido   (NO IMPLEMENTADO: el usuario aún no decidió si la base trae
                                                presets de solo sonido; ver tareas/05_herramientas_por_auto.md)

Escribe todo en el addon (Assets). Cada auto nuevo agrega modelo, texturas, sonido (WAV) y datos: ver el tamaño con
`du`/Propiedades antes de convertir muchos (BITACORA, "Tamaño de un auto").
"""
import os
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
ATTR = os.path.join(ROOT, "nfsmw original compiled", "GLOBAL", "attributes.bin")
TOOLS = os.path.join(ROOT, "tools")

# colecciones pvehicle que no son autos de jugador (clases padre, policías, tráfico, camiones, pruebas)
NOT_PLAYER_PREFIX = ("cop", "cs_", "traf", "semi", "trailer")
NOT_PLAYER = {"cars", "racers", "street", "default", "choppers", "tractors", "traffic", "truck", "van", "speedtest",
              "challenge_traffic", "mustang_demo", "wrx_demo", "m3gtre46careerstart", "cops",
              # auto sin terminar del juego ("Mazdaspeed RX-8 - BUG"): su chassis apunta a una colección vacía, sin
              # datos de física que portar (2026-12-06)
              "rx8speedt"}


def run(label, script, *args, cwd=ROOT):
    cmd = [sys.executable, "-I", os.path.join(TOOLS, script), *args]
    print(f"\n=== {label}: {script} {' '.join(os.path.relpath(a, ROOT) if os.path.isabs(a) else a for a in args)}", flush=True)
    r = subprocess.run(cmd, cwd=cwd)
    if r.returncode != 0:
        raise SystemExit(f"\nERROR en el paso «{label}» ({script}, código {r.returncode}). La cadena se detuvo ahí; "
                         f"corrige eso y vuelve a correr make_all.py.")


def player_cars():
    r = subprocess.run([sys.executable, "-I", os.path.join(TOOLS, "vlt_extract.py"), ATTR, "--list-class", "pvehicle"],
                       cwd=ROOT, capture_output=True, text=True)
    if r.returncode != 0:
        raise SystemExit("vlt_extract --list-class falló:\n" + r.stderr)
    names = [n.strip() for n in r.stdout.splitlines() if n.strip()]
    return [n for n in names if n not in NOT_PLAYER and not n.startswith(NOT_PLAYER_PREFIX)]


def main():
    args = sys.argv[1:]
    if not args or args[0] in ("-h", "--help"):
        print(__doc__)
        return
    if args[0] == "--list":
        cars = player_cars()
        print("\n".join(cars))
        print(f"\n{len(cars)} autos (filtro por nombre: sin cop*, cs_*, traf*, semi*, trailer* ni clases padre)", file=sys.stderr)
        return
    car = args[0]
    if "--solo-sonido" in args:
        raise SystemExit("--solo-sonido no está implementado: lo decide el usuario (tareas 10/12).")
    if car not in player_cars():
        raise SystemExit(f"«{car}» no está en `make_all.py --list` (colecciones pvehicle de jugador).")

    data = os.path.join("data", f"{car}.json")
    run("atributos del auto", "vlt_extract.py", ATTR, "--car", car, "--out", data)
    run("física (CarSpec)", "make_carspec.py", data, os.path.join(ASSETS, "data", "cars", f"{car}.json"))
    run("modelo y texturas", "make_car_model.py", ASSETS, car)
    run("efectos", "make_fx.py", ASSETS, car)
    run("sonido (datos)", "make_sound.py", ASSETS, car)
    run("mezclador", "mixmap.py", ASSETS)
    run("marcas de neumático", "make_skid_tex.py", ASSETS)
    run("cámara", "make_camera.py", ASSETS, car)
    run("movimiento de carrocería", "make_body_motion.py", ASSETS, car)
    run("HUD", "make_hud.py", ASSETS)
    run("calcomanías (comunes)", "make_decals.py", "--common")
    run("malla (índice + PNG, tarea 15)", "make_mwm_json.py", car)
    run("sonido de choques", "make_collision_sound.py", car)
    run("sonido del addon (GINSU, AEMS)", "make_engine_loops.py", car)
    run("color de serie", "carparts.py", car)
    run("vinilos", "make_vinyls.py", car)
    run("empaquetar y prefab", "make_addon_data.py", car)
    print(f"\nListo: {car}. Revisa `git status` y el tamaño de Assets/mw/cars/{car}, mw_addon/engine y mw_addon/sound.")


if __name__ == "__main__":
    main()
