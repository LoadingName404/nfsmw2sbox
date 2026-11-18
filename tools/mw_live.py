"""
Lee en vivo el mezclador dinámico del NFS:MW original (speed.exe 1.3) mientras se juega, para comparar con el port.

Solo LEE memoria (ReadProcessMemory): no escribe nada en el juego ni en su carpeta. Requiere el speed.exe 1.3 sin
modificar (mismo MD5 que "nfsmw original compiled/speed.exe"); las direcciones salen de
nfsmw-main/config/SPEED_EXE_1_3/symbols.json y los offsets de las estructuras se leyeron del código de PC:
  EAXSound::m_pStateMgr[13]            0x911F60 (símbolo)
  CSTATEMGR_Base: lista de estados     +0x10 (GetStateObj), CSTATE_Base::m_pNextState +0x04, instancia +0x10
  CSTATE_Base: cabeza SFXCTL +0x20, cabeza SFXOBJ +0x24 (GetSFXObject / GetSFXCTLObject)
  SndBase: m_pNextSFX +0x04, m_pOutPutBlock +0x0C (entradas del mezclador), m_pInputBlock +0x10 (salidas),
           objectID +0x20 (número = (id >> 4) & 0x7F)   (EAXSound::Get/SetSFX*Callback)
  CARSFX_WindNoise::m_nVelocityWeightedVolume +0x100 (UpdateCSISParams)
  g_pEAXSound 0x911FA8 -> m_pNFSMixMaster +0x84 (llamada a ProcessMixMap en EAXSound::Update) -> m_pMainMixMap +0x28,
  m_bMapReady +0x34 (NFSMixMaster::ProcessMixMap). NFSMixMap con la misma disposición que el decomp (verificado en
  NFSMixMap::ProcessMixMap de PC): m_StateRefCount +0x04, m_pMixMap +0x54, procesos +0x13C/+0x140/+0x14C/+0x160/+0x16C,
  cantidades +0x17C/+0x180/+0x18C/+0x184/+0x188. Estado de cámara SndCamera::m_CurCamState[0] 0x9142B4.

Uso (con el juego corriendo y manejando):
  python -I tools/mw_live.py                     muestra una tabla cada 0,5 s
  python -I tools/mw_live.py --log salida.jsonl  además guarda cada lectura (una línea JSON) para comparar
  python -I tools/mw_live.py --once              una sola lectura
  --wait 25 --duration 90                        espera 25 s (el juego se pausa minimizado) y graba 90 s
  --wait-game                                    espera a que se abra el juego y haya un auto manejando
"""
import ctypes
import ctypes.wintypes as wt
import json
import sys
import time

SPEED_EXE = "speed.exe"
M_PSTATEMGR = 0x911F60
G_PEAXSOUND = 0x911FA8
CUR_CAM_STATE = 0x9142B4
eMM_MAIN = 0
eMM_PLAYERCAR = 2

PLAYER_SFXOBJ = {0: "AEMSEngine", 1: "SingleGinsu", 2: "DualGinsu", 3: "Shift", 4: "Turbo", 5: "Nitrous",
                 6: "SparkChatter", 7: "Skids", 8: "RoadNoise", 9: "WindNoise", 0xB: "Rain", 0xC: "WindWeather",
                 0xD: "BottomOut", 0x10: "Reverb", 0x12: "PreColWoosh", 0x13: "TruckFX"}
PLAYER_SFXCTL = {0: "Physics", 1: "Wheel", 2: "Shifting", 3: "AccelTrans", 4: "Engine", 5: "HybridMotor",
                 6: "Tunnel", 7: "3DCarPos", 8: "3DRearPos", 9: "3DObjPos", 0xB: "3DRightWheel", 0xC: "3DLeftWheel",
                 0xD: "3DLeftWind", 0xE: "3DRightWind"}

k32 = ctypes.WinDLL("kernel32", use_last_error=True)
PROCESS_VM_READ = 0x0010
PROCESS_QUERY_INFORMATION = 0x0400
TH32CS_SNAPPROCESS = 0x2


class PROCESSENTRY32W(ctypes.Structure):
    _fields_ = [("dwSize", wt.DWORD), ("cntUsage", wt.DWORD), ("th32ProcessID", wt.DWORD),
                ("th32DefaultHeapID", ctypes.c_size_t), ("th32ModuleID", wt.DWORD), ("cntThreads", wt.DWORD),
                ("th32ParentProcessID", wt.DWORD), ("pcPriClassBase", ctypes.c_long), ("dwFlags", wt.DWORD),
                ("szExeFile", ctypes.c_wchar * 260)]


k32.CreateToolhelp32Snapshot.restype = wt.HANDLE
k32.OpenProcess.restype = wt.HANDLE
k32.ReadProcessMemory.argtypes = [wt.HANDLE, wt.LPCVOID, wt.LPVOID, ctypes.c_size_t, ctypes.POINTER(ctypes.c_size_t)]


def find_pid(name):
    snap = k32.CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0)
    e = PROCESSENTRY32W()
    e.dwSize = ctypes.sizeof(e)
    ok = k32.Process32FirstW(snap, ctypes.byref(e))
    pid = None
    while ok:
        if e.szExeFile.lower() == name.lower():
            pid = e.th32ProcessID
            break
        ok = k32.Process32NextW(snap, ctypes.byref(e))
    k32.CloseHandle(snap)
    return pid


class Proc:
    def __init__(self, pid):
        self.h = k32.OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, False, pid)
        if not self.h:
            raise OSError("OpenProcess falló (%d)" % ctypes.get_last_error())

    def read(self, addr, n):
        buf = ctypes.create_string_buffer(n)
        got = ctypes.c_size_t()
        if not k32.ReadProcessMemory(self.h, ctypes.c_void_p(addr), buf, n, ctypes.byref(got)) or got.value != n:
            raise OSError("lectura fallida en 0x%08X" % addr)
        return buf.raw

    def u32(self, addr):
        return int.from_bytes(self.read(addr, 4), "little")

    def ints(self, addr, n=16):
        b = self.read(addr, 4 * n)
        return [int.from_bytes(b[4 * i:4 * i + 4], "little", signed=True) for i in range(n)]


def halves(block):
    """Salidas del mezclador: 30 medias palabras (SndBase::GetDMixOutput), [15] = conectado."""
    out = []
    for i in range(30):
        v = (block[i >> 1] >> ((i & 1) * 16)) & 0xFFFF
        out.append(v - 0x10000 if v & 0x8000 else v)
    return out


def walk(p, head, limit=64):
    o, n = head, 0
    while o and n < limit:
        yield o
        o = p.u32(o + 4)
        n += 1


def mixer(p):
    """Valores internos de NFSMixMap. Cada elemento se identifica por el offset de sus parámetros dentro del .mxb
    (el mismo número que S.Params / S.MapParams del port)."""
    eax = p.u32(G_PEAXSOUND)
    master = p.u32(eax + 0x84) if eax else 0
    if not master or not p.read(master + 0x34, 1)[0]:
        return None
    mm = p.u32(master + 0x28)
    base = p.u32(mm + 0x54)
    r = {"refcount": p.ints(mm + 0x04, 13), "cam": p.ints(CUR_CAM_STATE, 1)[0]}
    # controles: proc {S,U}; S {params, MIXCTLOBJID, nOffset, nRatio}; U {pCurve, ppScale, CmpdBOut}; curva {id, pin, dB, Q15}
    n, arr = p.u32(mm + 0x17C), p.u32(mm + 0x13C)
    lst = []
    for i in range(n):
        sp, up = p.u32(arr + 8 * i), p.u32(arr + 8 * i + 4)
        cur = p.u32(up)
        lst.append([p.u32(sp) - base, p.ints(up + 8, 1)[0], p.ints(cur + 12, 1)[0] if cur else None])
    r["mixctl"] = lst  # [offset, CmpdBOut, Q15 de la curva]
    n, arr = p.u32(mm + 0x18C), p.u32(mm + 0x140)
    lst = []
    for i in range(n):
        sp, up = p.u32(arr + 8 * i), p.u32(arr + 8 * i + 4)
        u = p.ints(up, 8)
        trig = p.u32(up + 0x10)
        lst.append([p.u32(sp) - base, u[6], u[7], p.ints(trig, 1)[0] if trig else None])
    r["evt"] = lst  # [offset, output, qoutput, valor del disparador]
    n, arr = p.u32(mm + 0x184), p.u32(mm + 0x160)
    r["sub"] = [[p.u32(p.u32(arr + 8 * i)) - base, p.ints(p.u32(arr + 8 * i + 4) + 4, 1)[0]] for i in range(n)]
    n, arr = p.u32(mm + 0x188), p.u32(mm + 0x16C)
    r["master"] = [[p.u32(p.u32(arr + 8 * i)) - base, p.ints(p.u32(arr + 8 * i + 4) + 8, 1)[0]] for i in range(n)]
    n, arr = p.u32(mm + 0x180), p.u32(mm + 0x14C)
    r["3d"] = [[p.u32(p.u32(arr + 8 * i)) - base] + p.ints(p.u32(arr + 8 * i + 4) + 8, 4) for i in range(n)]
    return r


def state_ctl_inputs(p, nstate):
    mgr = p.u32(M_PSTATEMGR + 4 * nstate)
    res = {}
    if not mgr:
        return res
    for st in walk(p, p.u32(mgr + 0x10)):
        if p.u32(st + 0x10) != 0:
            continue
        for o in walk(p, p.u32(st + 0x20)):
            num = (p.u32(o + 0x20) >> 4) & 0x7F
            outb = p.u32(o + 0x0C)
            if outb:
                res[num] = p.ints(outb)
        break
    return res


def snapshot(p):
    mgr = p.u32(M_PSTATEMGR + 4 * eMM_PLAYERCAR)
    if not mgr:
        return None
    state = None
    for st in walk(p, p.u32(mgr + 0x10)):
        if p.u32(st + 0x10) == 0:  # instancia 0 = jugador 1
            state = st
            break
    if state is None:
        return None
    snap = {"t": time.time(), "sfxobj": {}, "sfxctl": {}}
    for key, head, names in (("sfxobj", 0x24, PLAYER_SFXOBJ), ("sfxctl", 0x20, PLAYER_SFXCTL)):
        for o in walk(p, p.u32(state + head)):
            num = (p.u32(o + 0x20) >> 4) & 0x7F
            outb, inb = p.u32(o + 0x0C), p.u32(o + 0x10)
            e = {"name": names.get(num, "?%d" % num)}
            if outb:
                e["in"] = p.ints(outb)
            if inb:
                blk = p.ints(inb)
                e["connected"] = blk[15] & 1
                e["out"] = halves(blk)
            if key == "sfxobj" and num == 9:
                e["VelocityWeightedVolume"] = p.ints(o + 0x100, 1)[0]
                # EAXCar::m_fSphereRadius (+0xA0 en PC; nadie lo escribe, se lee tal cual) y radio actual (+0xFC)
                car = p.u32(o + 0x18)
                if car:
                    import struct as _st
                    e["SphereRadius"] = _st.unpack("<f", p.read(car + 0xA0, 4))[0]
                e["WindRadius"] = __import__("struct").unpack("<f", p.read(o + 0xFC, 4))[0]
            snap[key][num] = e
    phys = snap["sfxctl"].get(0, {}).get("in")
    snap["mph"] = round(phys[3] / 234.05, 1) if phys else None  # entrada 3 = mph * 234,05 (hasta 140 mph)
    snap["main_ctl"] = state_ctl_inputs(p, eMM_MAIN)
    snap["mixer"] = mixer(p)
    return snap


def show(s):
    for num, v in sorted(s.get("main_ctl", {}).items()):
        print("MAIN CTL %d entradas %s" % (num, v))
    print("\n=== %s  mph=%s" % (time.strftime("%H:%M:%S"), s["mph"]))
    for num, e in sorted(s["sfxobj"].items()):
        out = e.get("out")
        used = " ".join("%d:%d" % (i, v) for i, v in enumerate(out) if v) if out else "-"
        print("OBJ %2d %-12s conectado=%s  salidas %s" % (num, e["name"], e.get("connected"), used))
        if e.get("in") and any(e["in"][:15]):
            print("       entradas %s" % e["in"][:15])
        if "VelocityWeightedVolume" in e:
            print("       m_nVelocityWeightedVolume=%d" % e["VelocityWeightedVolume"])
    for num, e in sorted(s["sfxctl"].items()):
        if e.get("in"):
            print("CTL %2d %-12s entradas %s" % (num, e["name"], e["in"]))


def main():
    args = sys.argv[1:]
    log = open(args[args.index("--log") + 1], "a", encoding="utf-8") if "--log" in args else None
    pid = find_pid(SPEED_EXE)
    if pid is None and "--wait-game" in args:
        print("Esperando a que se abra speed.exe...", flush=True)
        while pid is None:
            time.sleep(2)
            pid = find_pid(SPEED_EXE)
    if pid is None:
        print("No encuentro speed.exe corriendo.")
        sys.exit(1)
    p = Proc(pid)
    if "--wait-game" in args:  # espera a que haya un auto del jugador manejando
        print("Esperando a que estés manejando...", flush=True)
        while True:
            try:
                s = snapshot(p)
                if s and s.get("mixer"):
                    break
            except OSError:
                pass
            time.sleep(1)
    if p.u32(0x898BC4) == 0:  # vtable de NFSMixMaster: comprueba que el exe es el 1.3 esperado
        print("Aviso: el exe no parece ser el 1.3 de symbols.json")
    print("speed.exe pid %d. Ctrl+C para salir." % pid)
    if "--wait" in args:
        secs = float(args[args.index("--wait") + 1])
        print("Esperando %.0f s para que vuelvas al juego..." % secs)
        time.sleep(secs)
    t_end = time.time() + float(args[args.index("--duration") + 1]) if "--duration" in args else None
    while True:
        try:
            s = snapshot(p)
        except OSError as ex:
            s = None
            print("(%s)" % ex)
        if s is None:
            print("(todavía no hay auto del jugador: entrá a manejar)")
        else:
            show(s)
            if log:
                log.write(json.dumps(s) + "\n")
                log.flush()
        if "--once" in args or (t_end and time.time() > t_end):
            break
        time.sleep(0.5)


if __name__ == "__main__":
    main()
