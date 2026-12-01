"""Emulador de módulos AEMS de NFS:MW (código x86 de un .abk) para entender qué hace cada uno.

Decodifica el x86 del módulo (el compilador de AEMS solo genera mov/add entre campos de los nodos y llamadas a
primitivas; da lo mismo que el desensamblado de Ghidra de tools/ghidra/aems_module.py) y lo ejecuta, con las primitivas portadas de
nfsmw-main/src/Speed/Indep/Libs/snd/9/source/library/cmn/saems.c (updatetable, updatescale, updateramp, updateplayer...).
La memoria de la instancia es una copia de pdata, que empieza con el MODULEINSTANCE (0x18 bytes): el código recibe
pdata+0x18 (comprobado con los punteros de las tablas, que caen en los fixups de datos). Los punteros son offsets
dentro del .abk.

Período del temporizador AEMS (Snd::gVariableTimerPeriod): 20 ms en PC (SNDSYS_getopts lo deja en -1 y
FUN_0081ed47 lo convierte en 20; rango 10..100).

Uso como biblioteca: m = AemsModule("CAR_TRANNY"); m.set_class([car_class, magnitude, ...]); m.tick() → m.players
Uso suelto: python -I tools/aems_sim.py CAR_TRANNY   (barrido de prueba del silbido de la caja)
Exportar para el addon: python -I tools/aems_sim.py export CAR_TRANNY [más módulos]
  -> nfsmw_handling_addon/.../Assets/mw_addon/sound/aems_<módulo>.json (programa, memoria y nodos para MWAems.csx)
"""
import math
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
TIMER_PERIOD = 20.0  # ms


def ftoi(v):
    """SNDI_ftoiround."""
    return int(math.floor(v + 0.5))


def find_abk(name):
    for dirpath, _, files in os.walk(os.path.join(ROOT, "nfsmw original compiled", "SOUND")):
        for f in files:
            if f.upper() == name.upper() + ".ABK":
                return os.path.join(dirpath, f)
    raise SystemExit("no encontrado: " + name)


class Player:
    def __init__(self, addr):
        self.addr = addr
        self.playing = -1   # índice de muestra o -1
        self.prev = 0       # prevplaycontrol[0]
        self.pitch = 0x1000
        self.vol = 0x7FFF
        self.inputs = {}
        self.events = []


SNDAEMSFUNCS = [
    "UpdateClassDestructor", "UpdateClassData", "UpdateGlobalVariable", "updatecreate", "updatedestroy",
    "UpdateCallFunction", "updatecounter", "updaterandom", "updaterandomshuffle", "updaterandomweighted",
    "updaterangetrig", "updatedelaytrig", "updatestategen", "updatemerge", "updateenvelope", "updatetable",
    "updatedelayline", "updatemux", "updatedemux", "updatemin", "updatemax", "updatescale", "updateadd",
    "updatesubtract", "updatemultiply", "updatedivide", "updatemodulo", "updateplayer", "updateoscillator",
    "updateramp", "updateaddmax", "updatesubtractmin", "updatemultiplymax", "updatemin2", "updatemax2",
    "updatescale2", "updateadd2", "UpdateFunction", "UpdateControlClass", "UpdateSetGlobalVariable",
]
INSTANCE_BASE = 0x18  # el código recibe pdata + sizeof(MODULEINSTANCE)


def decode_module(b, pcode):
    """Decodifica el x86 del módulo (solo el subconjunto que genera el compilador de AEMS) a operaciones con
    direcciones absolutas dentro de la instancia: ("load"|"addm"|"subm"|"imulm"|"store"|"loadc", byte) (loadc carga ECX),
    ("min"|"max", 0) (EAX = mín/máx(EAX, ECX)) y ("call", primitiva, byte del nodo).
    Las llamadas tienen en el operando el índice de sndaemsfuncs (fixup de funciones; en PC es un int32)."""
    ops = []
    pc, esi = pcode, INSTANCE_BASE
    while True:
        o = b[pc]
        if o == 0x56 or o == 0x5E:  # push/pop esi
            pc += 1
        elif o == 0xC3:
            break
        elif b[pc:pc + 4] == bytes([0x8B, 0x74, 0x24, 0x08]):  # mov esi,[esp+8]
            esi = INSTANCE_BASE
            pc += 4
        elif o == 0xE8:
            ops.append(("call", SNDAEMSFUNCS[struct.unpack_from("<i", b, pc + 1)[0]], esi))
            pc += 5
        elif b[pc:pc + 2] == bytes([0x3B, 0xC1]) and b[pc + 2] in (0x7C, 0x7F) and b[pc + 3] == 2 \
                and b[pc + 4:pc + 6] == bytes([0x8B, 0xC1]):
            # cmp eax,ecx; jl/jg +2; mov eax,ecx  ->  mínimo / máximo en línea (min2/max2 del compilador)
            ops.append(("min" if b[pc + 2] == 0x7C else "max", 0))
            pc += 6
        elif o in (0x89, 0x8B, 0x03, 0x2B) or (o == 0x0F and b[pc + 1] == 0xAF):
            two = o == 0x0F
            modrm = b[pc + 2] if two else b[pc + 1]
            reg = (modrm >> 3) & 7
            if modrm & 7 != 6 or reg not in (0, 1) or (reg == 1 and o != 0x8B):
                raise SystemExit("modrm no soportado en 0x%x" % pc)
            mod = modrm >> 6
            q = pc + (3 if two else 2)
            if mod == 0:
                d, n = 0, 0
            elif mod == 1:
                d, n = struct.unpack_from("<b", b, q)[0], 1
            else:
                d, n = struct.unpack_from("<i", b, q)[0], 4
            if two:
                kind = "imulm"
            elif reg == 1:
                kind = "loadc"  # mov ecx,[esi+d]
            else:
                kind = {0x89: "store", 0x8B: "load", 0x03: "addm", 0x2B: "subm"}[o]
            ops.append((kind, esi + d))
            pc = q + n
        elif o == 0xC6 and b[pc + 1] in (0x46, 0x86):  # mov byte ptr [esi+d], imm8 (borra un disparador)
            if b[pc + 1] == 0x46:
                d, q = struct.unpack_from("<b", b, pc + 2)[0], pc + 3
            else:
                d, q = struct.unpack_from("<i", b, pc + 2)[0], pc + 6
            ops.append(("setbyte", esi + d, b[q]))
            pc = q + 1
        elif o == 0x83 and b[pc + 1] == 0xC6:
            esi += struct.unpack_from("<b", b, pc + 2)[0]
            pc += 3
        elif o == 0x81 and b[pc + 1] == 0xC6:
            esi += struct.unpack_from("<i", b, pc + 2)[0]
            pc += 6
        elif o == 0x83 and b[pc + 1] == 0xC4:  # add esp
            pc += 3
        else:
            raise SystemExit("instrucción no soportada 0x%02x en 0x%x" % (o, pc))
    return ops


def patch_files(bank):
    """Índice de parche del BNKl (lo que guarda SAMPLEENTRY) → índice de muestra de abk.patches (archivo _NN.wav).
    La tabla de parches está en BNKl+0x14 (entrada 0 vacía); cada entrada es relativa a su propia posición."""
    sfx = struct.unpack_from("<I", bank, 0x20)[0]
    n = struct.unpack_from("<H", bank, sfx + 6)[0]
    pts = []
    for k in range(n):
        o = sfx + 0x14 + 4 * k
        rel = struct.unpack_from("<I", bank, o)[0]
        pts.append(o + rel if rel else None)
    order = sorted(x for x in pts if x)
    return [order.index(x) if x else -1 for x in pts]


def module_list(bank):
    """Módulos del banco: (offset, nombre de la clase Csis). Cada Module (0x3C) va seguido de un int por reproductor y
    por controlador de clase (SNDAEMS_removemodulebank: pModule = &poffset[numPlayers + numClassControllers]). La clase
    sale de las referencias de interfaz (InterfaceFixupHeader): la que apunta al classHandle del módulo (+4)."""
    nm = struct.unpack_from("<H", bank, 0xA)[0]
    o = struct.unpack_from("<i", bank, 0x1C)[0]
    iface = struct.unpack_from("<i", bank, 0x38)[0]
    names = {}
    for i in range(struct.unpack_from("<i", bank, iface)[0]):
        h, ido = struct.unpack_from("<ii", bank, iface + 4 + 12 * i)
        names[h] = bank[ido + 4:bank.index(b"\0", ido + 4)].decode()
    mods = []
    for _ in range(nm):
        mods.append((o, names.get(o + 4, "")))
        o += 0x3C + 4 * (bank[o + 0x24] + bank[o + 0x27])
    return mods


class AemsModule:
    def __init__(self, name, module=0, cls=None):
        """module: índice del módulo en bancos con varios (ABKC+0x0A = cantidad; entradas de 0x44 bytes desde +0x1C).
        Ej.: FX_Misc_MB tiene FX_UVES (0), FX_Scrape (1), FX_Radar (2)."""
        self.name = name if module == 0 else "%s_%d" % (name, module)
        self.bank = open(find_abk(name), "rb").read()
        mods = module_list(self.bank)
        if cls is not None:
            module = next((i for i, m in enumerate(mods) if m[1] == cls), None)
            if module is None:
                raise SystemExit("%s no tiene la clase %s (tiene %s)" % (name, cls, [m[1] for m in mods]))
            self.name = cls
        modoff, self.cls = mods[module]
        self.destroy_off = struct.unpack_from("<i", self.bank, modoff + 0x34)[0]
        self.pcode, self.pdata, self.dsize = struct.unpack_from("<iii", self.bank, modoff + 0x28)
        self.mem = bytearray(self.bank[self.pdata:self.pdata + self.dsize]) + bytearray(64)
        self.ops = decode_module(self.bank, self.pcode)
        self.players = {}
        self.time = 0.0
        self.finished = False
        import random
        self.rng = random.Random(1)

    # memoria de la instancia
    def i32(self, a):
        return struct.unpack_from("<i", self.mem, a)[0]

    def u8(self, a):
        return self.mem[a]

    def s8(self, a):
        return struct.unpack_from("<b", self.mem, a)[0]

    def f32(self, a):
        return struct.unpack_from("<f", self.mem, a)[0]

    def w32(self, a, v):
        struct.pack_into("<i", self.mem, a, int(v) & 0xFFFFFFFF if v >= 0 else int(v))

    def wf(self, a, v):
        struct.pack_into("<f", self.mem, a, v)

    def w8(self, a, v):
        struct.pack_into("<b", self.mem, a, ((int(v) + 128) & 0xFF) - 128)  # (signed char) como en C

    # memoria del banco (tablas, grupos de muestras)
    def b32(self, a):
        return struct.unpack_from("<i", self.bank, a)[0]

    def class_base(self):
        """outputs.value[] del ClassDataState: nodo de UpdateClassData + 0x14 (tras el destructor, si lo hay)."""
        node = next((op[2] for op in self.ops if op[0] == "call" and op[1] == "UpdateClassData"), 0x18 + 0x14)
        return node + 0x14

    @property
    def destructor_addr(self):
        """ClassDestructorSettings.triggered (nodo de UpdateClassDestructor + 0x10); -1 si el módulo no tiene."""
        node = next((op[2] for op in self.ops if op[0] == "call" and op[1] == "UpdateClassDestructor"), None)
        return node + 0x10 if node is not None else -1

    def set_class(self, values):
        for i, v in enumerate(values):
            self.w32(self.class_base() + 4 * i, v)

    # ---------------- primitivas (saems.c)
    def p_table(self, s):
        inp = self.i32(s + 0xC)
        if inp != self.i32(s + 4):
            t = self.i32(s)
            self.w32(s + 4, inp)
            size = self.bank[t]
            n = struct.unpack_from("<H", self.bank, t + 2)[0]
            mn, mx = struct.unpack_from("<ii", self.bank, t + 4)
            res = struct.unpack_from("<f", self.bank, t + 0xC)[0]
            fmt = {2: "<h", 1: "<b"}.get(size, "<i")
            sz = {2: 2, 1: 1}.get(size, 4)
            ent = lambda k: struct.unpack_from(fmt, self.bank, t + 0x10 + k * sz)[0]  # noqa: E731
            ia = min(max(inp, mn), mx) - mn
            if res == 1.0:
                out = ent(ia)
            else:
                fi = ia * res
                ia = int(fi)
                fr = fi - ia
                ib = min(ia + 1, n - 1)
                ea, eb = ent(ia), ent(ib)
                out = ftoi(fr * (eb - ea) + ea)
            self.w32(s + 8, out)
        return self.i32(s + 8)

    def p_scale2(self, s):
        return ftoi(float(self.i32(s + 4)) * float(self.i32(s + 8)) * self.f32(s))

    def p_scale(self, s):
        n = self.u8(s)
        out = float(self.i32(s + 8))
        for i in range(1, n):
            out *= self.i32(s + 8 + 4 * i)
        return ftoi(out * self.f32(s + 4))

    def p_add(self, s):
        n = self.u8(s)
        return sum(self.i32(s + 4 + 4 * i) for i in range(n))

    def p_addmax(self, s):
        n = self.u8(s)
        out = sum(self.i32(s + 8 + 4 * i) for i in range(n))
        return min(out, self.i32(s + 4))

    def p_subtractmin(self, s):
        return max(self.i32(s + 4) - self.i32(s + 8), self.i32(s))

    def p_mux(self, s):
        c = self.i32(s + 4)
        if c <= 0 or c > self.u8(s):
            return 0
        return self.i32(s + 4 + 4 * c)

    def p_ramp(self, s):
        cur, delta, ptgt, pdur = self.f32(s), self.f32(s + 4), self.i32(s + 8), self.i32(s + 0xC)
        dur, scale, tgt = self.i32(s + 0x10), self.i32(s + 0x14), self.i32(s + 0x18)
        if tgt == cur:
            return tgt
        if tgt != ptgt or dur != pdur:
            self.w32(s + 8, tgt)
            self.w32(s + 0xC, dur)
            if dur <= 0:
                self.wf(s, float(tgt))
                return tgt
            delta = (tgt - cur) * TIMER_PERIOD / dur * 0.00024414063
            self.wf(s + 4, delta)
        cur += delta * scale
        if delta >= 0:
            cur = min(cur, tgt)
        else:
            cur = max(cur, tgt)
        self.wf(s, cur)
        return ftoi(cur)

    def p_rangetrig(self, s):
        inp = self.i32(s + 0x14)
        tg, tl, rg, rl = (self.i32(s + 4 * i) for i in range(4))
        if tg <= inp <= tl:
            if self.s8(s + 0x10) == 0:
                self.w8(s + 0x10, 1)
                self.w8(s + 0x11, 1)
                return 1
        elif rg <= inp <= rl:
            self.w8(s + 0x10, 0)
        self.w8(s + 0x11, 0)
        return 0

    def p_delaytrig(self, s):
        if self.i32(s + 8) != 0:
            self.wf(s, 0.0)
        cur = self.f32(s)
        if cur >= 0:
            if cur >= self.i32(s + 0xC):
                self.w8(s + 4, 1)
                self.wf(s, -1.0)
                return 1
            self.wf(s, cur + TIMER_PERIOD)
        self.w8(s + 4, 0)
        return 0

    def p_stategen(self, s):
        off = struct.unpack_from("<H", self.mem, s)[0]
        n = self.u8(s + 2)
        for i in range(n):
            if self.i32(s + off + 4 * i) != 0:
                self.w32(s + 4, self.i32(s + 8 + 4 * i))
                break
        return self.i32(s + 4)

    def p_envelope(self, s):
        off = struct.unpack_from("<H", self.mem, s)[0]
        ctl = self.i32(s + off)
        prev = self.s8(s + 2)
        curseg = self.u8(s + 3)
        nseg = self.u8(s + 0x10)
        rel = struct.unpack_from("<h", self.mem, s + 0x12)[0]

        def prog(seg):
            dur = self.f32(s + 0x18 + 8 * seg)
            tgt = self.f32(s + 0x1C + 8 * seg)
            self.wf(s + 4, dur)
            self.wf(s + 8, (tgt - self.f32(s + 0xC)) / dur * TIMER_PERIOD if dur else 0.0)

        if ctl == 1 and prev == 0:
            self.wf(s + 0xC, self.f32(s + 0x14))
            self.mem[s + 3] = 0
            prog(0)
        elif ctl == 3 and prev != 3 and curseg < rel:
            self.mem[s + 3] = rel
            prog(rel)
        elif ctl in (1, 3) and curseg < nseg:
            rem = self.f32(s + 4) - TIMER_PERIOD
            self.wf(s + 4, rem)
            if rem <= 0:
                self.wf(s + 0xC, self.f32(s + 0x1C + 8 * curseg))
                curseg += 1
                self.mem[s + 3] = curseg
                if curseg < nseg:
                    prog(curseg)
                else:
                    self.wf(s + 0xC, 0.0)
            else:
                self.wf(s + 0xC, self.f32(s + 0xC) + self.f32(s + 8))
        elif ctl != 2:
            self.wf(s + 0xC, 0.0)
        self.w8(s + 2, ctl)
        return ftoi(self.f32(s + 0xC))

    def p_oscillator(self, s):
        period, amp = self.i32(s + 8), self.i32(s + 0xC)
        if period <= 0:
            return 0
        pc = self.f32(s + 4)
        while pc >= 1.0:
            pc -= 1.0
        wf = self.u8(s)
        if wf == 0:
            out = 65536 * math.sin(2 * math.pi * ftoi(pc * 1024) / 1024) * amp / 65536.0  # iSNDsin: 1024 = una vuelta
        elif wf == 1:
            out = amp if pc >= 0.5 else 0.0
        elif wf == 2:
            out = pc * amp
        else:
            out = pc * 2 * amp if pc < 0.5 else (1 - pc) * 2 * amp
        self.wf(s + 4, pc + TIMER_PERIOD / period)
        return ftoi(out)

    def p_randomshuffle(self, s):
        """updaterandomshuffle: baraja sin repetir (RANDOMSHUFFLESETTINGS; el conjunto vive en la instancia)."""
        off = struct.unpack_from("<H", self.mem, s)[0]
        if self.i32(s + off) == 0:
            return self.i32(s + 0xC)
        size = self.u8(s + 2)
        avoid = self.s8(s + 3)
        idx, rng = struct.unpack_from("<HH", self.mem, s + 8)
        swap = self.rng.randrange(rng - idx - avoid) + idx
        if size == 1:
            a, b = s + 0x10 + swap, s + 0x10 + idx
            out = self.mem[a]
            self.mem[a] = self.mem[b]
            self.mem[b] = out
        else:
            a, b = s + 0x10 + 2 * swap, s + 0x10 + 2 * idx
            out = struct.unpack_from("<H", self.mem, a)[0]
            struct.pack_into("<H", self.mem, a, struct.unpack_from("<H", self.mem, b)[0])
            struct.pack_into("<H", self.mem, b, out)
        idx += 1
        out += self.i32(s + 4)
        if idx >= rng:
            idx, avoid = 0, 1
        else:
            avoid = 0
        struct.pack_into("<H", self.mem, s + 8, idx)
        self.w8(s + 3, avoid)
        self.w32(s + 0xC, out)
        return out

    def p_divide(self, s):
        """updatedivide: DIVIDESTATE = inputa, inputb (división entera de C, 0 si b = 0)."""
        a, b = self.i32(s), self.i32(s + 4)
        if b == 0:
            return 0
        q = abs(a) // abs(b)
        return q if (a >= 0) == (b >= 0) else -q

    def p_random(self, s):
        """updaterandom: RANDOMSETTINGS = minvalue, range, outputcurrent; triggered en +0xC.
        APROXIMACIÓN: iSNDrandom (generador de AEMS) reemplazado por el de Python."""
        if self.i32(s + 0xC) == 0:
            return self.i32(s + 8)
        rng = self.i32(s + 4)
        out = (self.rng.randrange(1 << 15) % rng if rng > 0 else 0) + self.i32(s)
        self.w32(s + 8, out)
        return out

    def p_max(self, s):
        """updatemax: MAXSETTINGS numinputs u8, input[] desde +4."""
        return max(self.i32(s + 4 + 4 * i) for i in range(max(self.u8(s), 1)))

    def p_counter(self, s):
        """updatecounter: COUNTERSETTINGS min, max, value, direction (s8 en +0xC); triggered +0x10, override +0x14."""
        mn, mx, ov = self.i32(s), self.i32(s + 4), self.i32(s + 0x14)
        if mn <= ov <= mx:
            return ov
        v = self.i32(s + 8)
        if self.i32(s + 0x10) > 0:
            v += self.s8(s + 0xC)
            if v > mx:
                v = mn
            elif v < mn:
                v = mx
            self.w32(s + 8, v)
        return v

    def p_delayline(self, s):
        """updatedelayline: DELAYLINESETTINGS inputoffset, maxslots, inputslot, outputslot (u16), prevdelaytime,
        delayline[] desde +0xC; entradas (inputvalue, delaytime) en +inputoffset."""
        off, maxs, ins, outs = struct.unpack_from("<HHHH", self.mem, s)
        inp, dt = self.i32(s + off), self.i32(s + off + 4)
        if dt != self.i32(s + 8):
            self.w32(s + 8, dt)
            if dt < 0:
                dt = 0
                self.w32(s + off + 4, 0)
            k = int(dt / TIMER_PERIOD + 0.5)
            if k >= maxs:
                k = maxs - 1
            ins = outs + k
        if ins >= maxs:
            ins -= maxs
        if outs >= maxs:
            outs = 0
        self.w32(s + 0xC + 4 * ins, inp)
        o = self.i32(s + 0xC + 4 * outs)
        struct.pack_into("<HH", self.mem, s + 4, (ins + 1) & 0xFFFF, (outs + 1) & 0xFFFF)
        return o

    def release(self):
        """~Csis::Clase -> Class::Release: dispara el destructor de clase del módulo (SNDAEMSI_ClassDestructor)."""
        self.w32(self.destructor_addr, 1)

    def p_merge(self, s):
        """updatemerge: 1 si alguna entrada disparó (MERGETRIGSETTINGS: numinputs u8, triggered[] desde +4)."""
        return 1 if any(self.i32(s + 4 + 4 * i) != 0 for i in range(self.u8(s))) else 0

    def p_player(self, s):
        p = self.players.setdefault(s, Player(s))
        ctl = min(max(self.i32(s + 0x18), 0), 2)
        n = self.u8(s + 0xE)
        for i in range(n):
            typ = self.u8(s + 0x1C + 12 * i)
            p.inputs[typ] = self.i32(s + 0x1C + 12 * i + 8)
        p.pitch = p.inputs.get(0, 0x1000)
        p.vol = p.inputs.get(2, 0x7FFF)
        if ctl != p.prev:
            if ctl == 0 and p.playing >= 0:
                p.events.append((self.time, "stop"))
                p.playing = -1
            elif ctl == 1 and p.playing < 0:
                sg = self.i32(s + 4)
                ne = self.b32(sg)
                sel = min(max(self.i32(s + 0x14), 0), ne - 1)
                entry_off = struct.unpack_from("<i", self.bank, sg + 4 + 12 * sel + 4)[0]
                p.playing = sel
                p.sample_file = patch_files(self.bank)[entry_off]  # muestra _NN.wav del banco
                p.events.append((self.time, f"play sel {sel} (offset 0x{entry_off:x})"))
            elif ctl == 2:
                p.events.append((self.time, "pause"))
            p.prev = ctl
        return 1 if (ctl == 1 and p.playing >= 0) else 0

    PRIMS = {"updatetable": "p_table", "updatescale2": "p_scale2", "updatescale": "p_scale", "updateadd": "p_add",
             "updateaddmax": "p_addmax", "updatesubtractmin": "p_subtractmin", "updatemux": "p_mux",
             "updateramp": "p_ramp", "updaterangetrig": "p_rangetrig", "updatedelaytrig": "p_delaytrig",
             "updatestategen": "p_stategen", "updateenvelope": "p_envelope", "updateoscillator": "p_oscillator",
             "updateplayer": "p_player", "updatemerge": "p_merge",
             "updaterandomshuffle": "p_randomshuffle", "updatedivide": "p_divide", "updaterandom": "p_random",
             "updatemax": "p_max", "updatecounter": "p_counter", "updatedelayline": "p_delayline"}

    def tick(self):
        eax = ecx = 0
        for op in self.ops:
            if op[0] == "load":
                eax = self.i32(op[1])
            elif op[0] == "addm":
                eax = (eax + self.i32(op[1]) + 2**31) % 2**32 - 2**31
            elif op[0] == "subm":
                eax = (eax - self.i32(op[1]) + 2**31) % 2**32 - 2**31
            elif op[0] == "imulm":
                eax = (eax * self.i32(op[1]) + 2**31) % 2**32 - 2**31
            elif op[0] == "loadc":
                ecx = self.i32(op[1])
            elif op[0] == "min":
                eax = min(eax, ecx)
            elif op[0] == "max":
                eax = max(eax, ecx)
            elif op[0] == "store":
                self.w32(op[1], eax)
            elif op[0] == "setbyte":
                self.mem[op[1]] = op[2]
            elif op[1] == "UpdateClassData":
                eax = self.i32(op[2] + 0x14)
            elif op[1] == "UpdateClassDestructor":
                eax = self.i32(op[2] + 0x10)
                self.w32(op[2] + 0x10, 0)
            elif op[1] == "updatedestroy":
                if self.i32(op[2] + 0xC) != 0:
                    self.finished = True
                    for p in self.players.values():
                        p.playing = -1
                eax = 0
            else:
                eax = getattr(self, self.PRIMS[op[1]])(op[2])
        self.time += TIMER_PERIOD

    # ---------------- exportación para el addon (.csx: AemsRuntime en MWAems.csx)
    def export(self):
        """Programa + memoria inicial + nodos con sus campos tipados (floats y bytes que .csx no puede sacar de la
        memoria cruda: no hay BitConverter)."""
        mem = bytes(self.mem[:len(self.mem) - len(self.mem) % 4])
        words = list(struct.unpack_from("<%di" % (len(mem) // 4), mem))
        files = patch_files(self.bank)
        nodes, prog = [], []

        def u8(x):
            return self.mem[x]

        def u16(x):
            return struct.unpack_from("<H", self.mem, x)[0]

        def s16(x):
            return struct.unpack_from("<h", self.mem, x)[0]

        f32, i32, s8 = self.f32, self.i32, self.s8
        for op in self.ops:
            # códigos: 0 load, 1 addm, 2 store, 3 call, 4 subm, 5 imulm, 6 loadc (ECX), 7 min, 8 max,
            # 9 setbyte [byte, valor]
            if op[0] == "setbyte":
                prog.append([9, op[1], op[2]])
                continue
            if op[0] in ("min", "max"):
                prog.append([7 if op[0] == "min" else 8, 0])
                continue
            if op[0] != "call":
                if op[1] % 4:
                    raise SystemExit("acceso desalineado 0x%x" % op[1])
                prog.append([{"load": 0, "addm": 1, "store": 2, "subm": 4, "imulm": 5, "loadc": 6}[op[0]], op[1] // 4])
                continue
            name, s = op[1], op[2]
            if name not in self.PRIMS and name not in ("UpdateClassData", "UpdateClassDestructor", "updatedestroy"):
                raise SystemExit("primitiva sin portar: " + name)
            t = name.replace("update", "").replace("Update", "").lower()
            n = {"Type": t, "Addr": s}
            if t == "table":
                tb = i32(s)
                size = self.bank[tb]
                cnt = struct.unpack_from("<H", self.bank, tb + 2)[0]
                fmt, sz = {2: ("<h", 2), 1: ("<b", 1)}.get(size, ("<i", 4))
                n.update(Min=struct.unpack_from("<i", self.bank, tb + 4)[0], Max=struct.unpack_from("<i", self.bank, tb + 8)[0],
                         F=struct.unpack_from("<f", self.bank, tb + 0xC)[0],
                         Ints=[struct.unpack_from(fmt, self.bank, tb + 0x10 + k * sz)[0] for k in range(cnt)])
            elif t == "scale2":
                n.update(F=f32(s))
            elif t == "scale":
                n.update(N=u8(s), F=f32(s + 4))
            elif t == "randomshuffle":
                n.update(Off=u16(s), N=u8(s + 2))
            elif t == "delayline":
                n.update(Off=u16(s), N=u16(s + 2))
            elif t == "counter":
                n.update(B=s8(s + 0xC))
            elif t in ("add", "mux", "merge", "max"):
                n.update(N=u8(s))
            elif t == "addmax":
                n.update(N=u8(s), I=i32(s + 4))
            elif t == "subtractmin":
                n.update(I=i32(s))
            elif t == "ramp":
                n.update(F=f32(s), F2=f32(s + 4))
            elif t == "rangetrig":
                n.update(Ints=[i32(s + 4 * k) for k in range(4)], B=s8(s + 0x10))
            elif t == "delaytrig":
                n.update(F=f32(s))
            elif t == "stategen":
                n.update(Off=u16(s), N=u8(s + 2))
            elif t == "envelope":
                nseg = u8(s + 0x10)
                n.update(Off=u16(s), B=s8(s + 2), B2=u8(s + 3), F=f32(s + 4), F2=f32(s + 8), F3=f32(s + 0xC), N=nseg,
                         I=s16(s + 0x12), F4=f32(s + 0x14),
                         Floats=[f32(s + 0x18 + 8 * k + j) for k in range(nseg) for j in (0, 4)])
            elif t == "oscillator":
                n.update(N=u8(s), F=f32(s + 4))
            elif t == "player":
                sg = i32(s + 4)
                ne = self.b32(sg)
                n.update(N=u8(s + 0xE), Ints=[u8(s + 0x1C + 12 * k) for k in range(u8(s + 0xE))],
                         Samples=[files[struct.unpack_from("<i", self.bank, sg + 8 + 12 * k)[0]] for k in range(ne)])
            nodes.append(n)
            prog.append([3, len(nodes) - 1])
        return {"Module": self.name, "Source": "tools/aems_sim.py", "TimerPeriodMs": TIMER_PERIOD,
                "Class": self.cls, "DestructorAddr": self.destructor_addr, "ClassBase": self.class_base() // 4, "Mem": words, "Program": prog, "Nodes": nodes}


def main():
    if len(sys.argv) > 1 and sys.argv[1] == "export":
        import json
        dst = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets", "mw_addon", "sound")
        for name in sys.argv[2:] or ["CAR_TRANNY"]:
            d = AemsModule(name).export()
            out = os.path.join(dst, "aems_%s.json" % name.lower())
            with open(out, "w", encoding="utf-8") as f:
                json.dump(d, f, separators=(",", ":"))
            print("escrito", out, len(d["Program"]), "operaciones,", len(d["Nodes"]), "nodos")
        return
    name = sys.argv[1] if len(sys.argv) > 1 else "CAR_TRANNY"
    car_class = int(sys.argv[2]) if len(sys.argv) > 2 else 66
    m = AemsModule(name)
    # CAR_TRANNY(car_class, magnitude, vOL, aZIMUTH, pITCH_OFFSET, LoPass, Wet, Dry, Single_Shot)
    def run(mag, shot, ms):
        for _ in range(int(ms / TIMER_PERIOD)):
            m.set_class([car_class, mag, 0x7FFF, 0, 0, 25000, 0, 0x7FFF, shot])
            m.tick()
    print("t(ms) mag shot | jugadores: (sel, pitch, vol)")
    script = [(0, 0, 500)] + [(mag, 0, 300) for mag in range(0, 1001, 50)] + [(1000, 1, 600), (1000, 0, 1500)]
    for mag, shot, ms in script:
        run(mag, shot, ms)
        ps = " ".join(f"[{hex(a)} sel {p.playing} p {p.pitch} v {p.vol}]" for a, p in sorted(m.players.items()))
        print(f"{m.time:7.0f} {mag:5d} {shot} | {ps}")
    for a, p in sorted(m.players.items()):
        print(hex(a), p.events[:12])


if __name__ == "__main__":
    main()
