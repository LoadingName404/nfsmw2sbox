"""
WAV de prueba de los sonidos del auto (tarea 02) para comparar de oído con el juego.

Escribe en previews/sonido/:
  cambio_subida.wav / cambio_bajada.wav / freno_piso.wav   muestras 1/0/2 del banco de cambios del auto
  sweetener_soltar.wav / sweetener_enganchar.wav            SWTN muestras 0 y 1 (por encima de 7000 RPM de sonido)
  whine_reversa_{lenta,rapida}.wav                          CAR_WHINE con el pitch supuesto
  nitro_secuencia.wav                                       arranque + loop 2 s + cola (Nitrous_00)
  rodadura_{30,60,100}mph.wav                               loop de asfalto con el pitch de RoadNoiseSpeedToPitch
  viento_capa{0..4}.wav                                     los 5 loops de WIND_00
  chirrido_muestra{0..4}.wav                                los 5 loops de SKID_BIG_MB (3 s)
  caja_{acelerando,60kph,120kph,200kph}.wav                 silbido de la caja: módulo CAR_TRANNY emulado (aems_sim.py),
                                                            VOL 11746 y PITCH_OFFSET 4096 como en Play; "acelerando"
                                                            sube de 0 a 220 km/h en 8 s con cambios (Single_Shot)
  turbo_<banco>_{silbido,blowoff1,blowoff2,blowoff3}.wav    turbo de prueba (el M3 GTR no tiene turbo)
  motor_aems_{acel,desacel}.wav                             capa AEMS del motor sola (módulo Csis::CAR emulado, como el
                                                            addon): acelerando a fondo 1500->7784 rpm GINSU en 6,5 s
                                                            y soltando 7500->2000 en 2,7 s
  addon_motor_{acel,desacel,crucero}.wav                    motor del addon (.csx): bucles GINSU de make_engine_loops.py
                                                            fundidos como GinsuLoopBank (comparar con
                                                            previews/gin_tvr_cerbera_accel_raw.wav, la grabación sin tocar)
Además banco_<nombre>_NN.wav con cada muestra cruda para que se puedan oír todas.

Uso: python -I tools/sound_previews.py <auto> [turbosfx_de_prueba]
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import abk  # noqa: E402
import vlt_extract as v  # noqa: E402
import make_sound as ms  # noqa: E402

OUT = os.path.join(HERE, "..", "previews", "sonido")


def decode(bank):
    res = []
    for p in abk.patches(ms.find_sound(bank)):
        pcm = abk.decode_xa_v2(p["buf"], p["data"], p["samples"])
        res.append(dict(pcm=pcm, rate=p["rate"], loop=p["loop"]))
    return res


def resample(pcm, pitch, out_len=None):
    """Interpolación lineal (solo para escuchar)."""
    out = []
    pos = 0.0
    n = len(pcm)
    while pos < n - 1 and (out_len is None or len(out) < out_len):
        i = int(pos)
        f = pos - i
        out.append(int(pcm[i] * (1 - f) + pcm[i + 1] * f))
        pos += pitch
    return out


def looped(s, seconds):
    pcm = s["pcm"]
    ls, le = s["loop"]
    ls = 0 if ls is None else ls
    le = len(pcm) - 1 if le is None else le
    need = int(seconds * s["rate"])
    out = list(pcm[:le + 1])
    while len(out) < need:
        out += pcm[ls:le + 1]
    return out[:need]


def write(name, rate, pcm, gain=1.0):
    pcm = [max(-32768, min(32767, int(x * gain))) for x in pcm]
    abk.write_wav(os.path.join(OUT, name), rate, pcm)
    print("escrito", name, "%.2f s" % (len(pcm) / rate))


def mix(a, b):
    n = max(len(a), len(b))
    return [(a[i] if i < len(a) else 0) + (b[i] if i < len(b) else 0) for i in range(n)]


ADDON = os.path.join(HERE, "..", "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")


def addon_engine(car):
    """Simula GinsuLoopBank (MWCarSfx.csx): los dos bucles más cercanos, igual potencia, pitch = rpm / rpm del bucle."""
    import json
    import math
    path = os.path.join(ADDON, "mw_addon", "sound", "sound_%s.json" % car)
    if not os.path.exists(path):
        print("sin", path, "(correr tools/make_engine_loops.py)")
        return
    with open(path, encoding="utf-8") as f:
        ginsu = json.load(f)["Ginsu"]
    rate = 48000
    cache = {}

    def pcm(fn):
        if fn not in cache:
            cache[fn] = ms_read_wav(os.path.join(ADDON, fn))
        return cache[fn]

    def render(loops, rpm_at, seconds):
        n = int(seconds * rate)
        out = [0.0] * n
        pos = {}
        for j in range(n):
            rpm = rpm_at(j / rate)
            lo = 0
            for i, l in enumerate(loops):
                if l["Rpm"] <= rpm:
                    lo = i
            hi = min(lo + 1, len(loops) - 1)
            x = 0.0
            if rpm <= loops[0]["Rpm"]:
                lo = hi = 0
            elif hi != lo:
                x = min(max((rpm - loops[lo]["Rpm"]) / (loops[hi]["Rpm"] - loops[lo]["Rpm"]), 0.0), 1.0)
            play = min(rpm, loops[-1]["Rpm"])
            for i, w in ((lo, math.cos(x * math.pi / 2) if hi != lo else 1.0), (hi, math.sin(x * math.pi / 2) if hi != lo else 0.0)):
                if w <= 0.001:
                    pos.pop(i, None)
                    continue
                data = pcm(loops[i]["File"])
                p = pos.get(i, 0.0)
                k = int(p)
                f = p - k
                out[j] += w * (data[k % len(data)] * (1 - f) + data[(k + 1) % len(data)] * f)
                pos[i] = (p + play / loops[i]["Rpm"]) % len(data)
        return out

    acc, dec = ginsu["Accel"], ginsu.get("Decel")
    lo_a, hi_a = acc["MinRpm"], acc["MaxRpm"]
    write("addon_motor_acel.wav", rate, render(acc["Loops"], lambda t: lo_a + (hi_a - lo_a) * t / 6.5, 6.5), 0.8)
    write("addon_motor_crucero.wav", rate, render(acc["Loops"], lambda t: 4000 + 40 * math.sin(t * 3), 3.0), 0.8)
    if dec:
        lo_d, hi_d = dec["MinRpm"], dec["MaxRpm"]
        write("addon_motor_desacel.wav", rate, render(dec["Loops"], lambda t: hi_d - (hi_d - lo_d) * t / 2.7, 2.7), 0.8)


def render_module(name, samples, class_at, seconds):
    """Rinde un módulo AEMS emulado: cada 20 ms fija los datos de la clase y suma las voces de sus reproductores."""
    import aems_sim
    rate = 48000
    m = aems_sim.AemsModule(name)
    n = int(seconds * rate)
    out = [0.0] * n
    pos = {}
    step = int(rate * aems_sim.TIMER_PERIOD / 1000)
    for j0 in range(0, n, step):
        m.set_class(class_at(j0 / rate))
        m.tick()
        for addr, p in m.players.items():
            if p.playing < 0 or p.pitch <= 0:
                continue
            smp = samples[p.sample_file if getattr(p, "sample_file", None) is not None else p.playing]
            pcm, srate = smp["pcm"], smp["rate"]
            inc = p.pitch / 4096 * srate / rate
            x = pos.get(addr, 0.0)
            g = p.vol / 32767
            for j in range(j0, min(j0 + step, n)):
                k = int(x)
                f = x - k
                out[j] += g * (pcm[k % len(pcm)] * (1 - f) + pcm[(k + 1) % len(pcm)] * f)
                x = (x + inc) % len(pcm)
            pos[addr] = x
    return out


def motor_aems_previews(bank):
    """Capa AEMS sola, con las entradas de SetEngineParams a volumen pleno (VOL_ENG = 0)."""
    samples = decode(bank)

    def cls(rpm, trq):
        v = [0] * 26
        v[0], v[1], v[3], v[12], v[17], v[21] = 66, int(rpm), trq, 1, 150, 25000
        return v

    write("motor_aems_acel.wav", 48000, render_module(bank[:-4], samples, lambda t: cls(1500 + (7784 - 1500) * min(t / 6.5, 1), 1024), 6.5), 0.8)
    write("motor_aems_desacel.wav", 48000, render_module(bank[:-4], samples, lambda t: cls(7500 - 5500 * min(t / 2.7, 1), 0), 2.7), 0.8)


def caja_previews(samples):
    """Rinde CAR_TRANNY con el emulador: cada 20 ms (temporizador AEMS) toma pitch/volumen de sus reproductores."""
    import aems_sim
    rate = 48000

    def render(kph_at, shift_at, seconds):
        m = aems_sim.AemsModule("CAR_TRANNY")
        n = int(seconds * rate)
        out = [0.0] * n
        pos = {}
        step = int(rate * aems_sim.TIMER_PERIOD / 1000)
        for j0 in range(0, n, step):
            t = j0 / rate
            mag = min(max(int(kph_at(t) / 3.6 * 15), 0), 10000)
            m.set_class([60, mag, 11746, 0, 4096, 25000, 0, 0x7FFF, 1 if shift_at(t) else 0])
            m.tick()
            for addr, p in m.players.items():
                if p.playing < 0 or p.pitch <= 0:
                    continue
                s = samples[[0, 1][p.playing]]
                pcm, srate = s["pcm"], s["rate"]
                inc = p.pitch / 4096 * srate / rate
                x = pos.get(addr, 0.0)
                g = p.vol / 32767
                for j in range(j0, min(j0 + step, n)):
                    k = int(x)
                    f = x - k
                    out[j] += g * (pcm[k % len(pcm)] * (1 - f) + pcm[(k + 1) % len(pcm)] * f)
                    x = (x + inc) % len(pcm)
                pos[addr] = x
        return out

    for kph in (60, 120, 200):
        write("caja_%dkph.wav" % kph, rate, render(lambda t, v=kph: v, lambda t: False, 3.0))
    shifts = (1.6, 3.0, 4.8, 6.6)
    write("caja_acelerando.wav", rate, render(lambda t: min(t / 8.0, 1.0) * 220,
                                              lambda t: any(a <= t < a + 0.8 for a in shifts), 9.0))


def ms_read_wav(path):
    import struct
    with open(path, "rb") as f:
        b = f.read()
    p, data = 12, b""
    while p + 8 <= len(b):
        cid, size = b[p:p + 4], struct.unpack_from("<I", b, p + 4)[0]
        if cid == b"data":
            data = b[p + 8:p + 8 + size]
        p += 8 + size + (size & 1)
    return [v[0] for v in struct.iter_unpack("<h", data)]


def main():
    car = sys.argv[1] if len(sys.argv) > 1 else "bmwm3gtre46"
    test_turbo = sys.argv[2] if len(sys.argv) > 2 else "turbo_sml1_00"
    os.makedirs(OUT, exist_ok=True)
    addon_engine(car)
    snd = os.path.join(HERE, "..", "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets", "data", "sound", "engine_%s.json" % car)
    import json
    bank = json.load(open(snd, encoding="utf-8")).get("AemsEngineBank")
    if bank:
        motor_aems_previews(bank)
    names = v.Names()
    vault = v.Vault(os.path.join(ms.GAME, "GLOBAL", "attributes.bin"), names)
    pv = vault.resolved(v.hash32("pvehicle"), v.hash32(car))
    ea = vault.resolved(v.hash32("engineaudio"), v.hash32(pv["engineaudio"][0]["collection"]))
    cls, coll, _ = ms.pick_upgrade(pv["ShiftSND"], 4 - pv.get("transmission_upgrades", 0))
    sp = vault.resolved(cls, coll)
    aud = vault.resolved(v.hash32("audiosystem"), v.hash32("mostwanted"))

    # cambios (FX_SHIFTING_01: 0 = bajada, 1 = subida, 2 = freno)
    gear = decode(sp["BankName"])
    for i, s in enumerate(gear):
        write("banco_%s_%02d.wav" % (sp["BankName"][:-4].lower(), i), s["rate"], s["pcm"])
    up_vol, down_vol = sp["Up_Vol_Shift"] / 32767, sp["Down_Vol_Shift"] / 32767
    write("cambio_subida.wav", gear[1]["rate"], gear[1]["pcm"], up_vol)
    write("cambio_bajada.wav", gear[0]["rate"], gear[0]["pcm"], down_vol)
    write("freno_piso.wav", gear[2]["rate"], gear[2]["pcm"])

    sweet = ea.get("SweetBank") or []
    if sweet:
        sw = decode(sweet[0])
        for i, s in enumerate(sw):
            write("banco_%s_%02d.wav" % (sweet[0][:-4].lower(), i), s["rate"], s["pcm"])
        g = ea.get("Vol_ShiftSweets", 25000) / 32767
        write("sweetener_soltar.wav", sw[0]["rate"], sw[0]["pcm"], g)
        write("sweetener_enganchar.wav", sw[1]["rate"], sw[1]["pcm"], g)
    if len(sweet) > 1:
        wh = decode(sweet[1])[0]
        write("whine_reversa_lenta.wav", wh["rate"], resample(looped(wh, 3), 0.8))
        write("whine_reversa_rapida.wav", wh["rate"], resample(looped(wh, 3), 1.4))

    # chirrido: SKID_BIG_MB (AEMS_SkidBanks[0]); 3 = lateral y 0 = longitudinal en MWSkidSound
    for i, s in enumerate(decode(aud["AEMS_SkidBanks"][0])):
        write("chirrido_muestra%d.wav" % i, s["rate"], looped(s, 3))

    # silbido de la caja (CAR_TRANNY): el módulo emulado decide pitch y volumen de cada muestra
    tb_name = next((b for b in aud.get("AEMS_MiscBanks", []) if b.upper().startswith("CAR_TRANNY")), None)
    if tb_name:
        caja_previews(decode(tb_name))

    # nitro: arranque (1) + loop (0) + cola (2)
    nos = decode(aud["AEMS_NOSBanks"][0])
    for bank in aud["AEMS_NOSBanks"]:
        for i, s in enumerate(decode(bank)):
            write("banco_%s_%02d.wav" % (bank[:-4].lower(), i), s["rate"], s["pcm"])
    seq = mix(nos[1]["pcm"], looped(nos[0], 2.0)) + nos[2]["pcm"]
    write("nitro_secuencia.wav", nos[0]["rate"], seq, 0.8)

    # rodadura: loop de asfalto (Aud_Roadnoise_LOOP = 5), pitch = RoadNoiseSpeedToPitch / 4096
    rn = decode(aud["AEMS_RNBanks"])
    for i, s in enumerate(rn):
        write("banco_roadnoise_%02d.wav" % i, s["rate"], s["pcm"])
    for mph in (30, 60, 100):
        pitch = (1500 + 3000 * min(mph, 100) / 100) / 4096
        graph = [(0, 0), (60, 28000), (100, 32500), (150, 24500), (175, 18000)]
        vol = next(y0 + (y1 - y0) * (mph - x0) / (x1 - x0) for (x0, y0), (x1, y1) in zip(graph, graph[1:]) if x0 <= mph <= x1)
        write("rodadura_%dmph.wav" % mph, rn[5]["rate"], resample(looped(rn[5], 4), pitch), vol / 32767)

    for bank in aud["AEMS_WNBanks"]:
        for i, s in enumerate(decode(bank)):
            write("viento_capa%d.wav" % i, s["rate"], looped(s, 3))

    # turbo de prueba
    tp = vault.resolved(v.hash32("turbosfx"), v.hash32(test_turbo))
    tb = decode(tp["BankName"])
    base = "turbo_" + test_turbo
    write(base + "_silbido.wav", tb[0]["rate"], looped(tb[0], 3), tp["Vol_Spool"] / 32767)
    for i in (1, 2, 3):
        vol = tp["Vol_Blowoff1"] if i == 1 else tp["Vol_Blowoff2"]
        write("%s_blowoff%d.wav" % (base, i), tb[i]["rate"], tb[i]["pcm"], vol / 32767)
    for i, s in enumerate(tb):
        write("banco_%s_%02d.wav" % (tp["BankName"][:-4].lower(), i), s["rate"], s["pcm"])


if __name__ == "__main__":
    main()
