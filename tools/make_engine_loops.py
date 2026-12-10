"""Sonido del addon de Sandbox (tarea 02 en .csx): bucles GINSU + muestras de los CARSFX a 48 kHz + JSON de datos.

En los scripts .csx no existe SoundStream (no se puede sintetizar audio), así que el sintetizador GINSU del port
(Ginsu.cs) no se puede usar tal cual. GINSU (ginsusynth.cpp) reproduce la grabación a velocidad nativa (pitch 1) en
la posición de la RPM pedida y, con la RPM quieta, salta hacia atrás ciclos completos cada ~11 ms (cruce de 0,5 ms):
en régimen estable suena un bucle de muy pocos ciclos tomado de la grabación en esa RPM.
APROXIMACIÓN: se precalculan esos bucles (ciclos completos desde la posición de la RPM, >= MIN_LOOP_SECONDS, con el
mismo cruce de 0,5 ms en la unión) cada STEP (geométrico) de RPM, para la grabación de aceleración y la de
desaceleración. El addon (MWEngineSound.csx) funde los dos más cercanos y corrige con SoundHandle.Pitch la pequeña
diferencia de RPM (<= STEP/2), en vez de recorrer la grabación muestra a muestra.

Las demás muestras de engine_<auto>.json (cambios, sweeteners, whine, caja, nitro, viento, rodadura, chirrido) se
remuestrean a 48 kHz (sinc con ventana Blackman, como MWResampler.cs: s&box remuestreando desde 22-32 kHz sonaba
áspero) y su .meta dice si hace bucle (todas las muestras con bucle de AEMS lo tienen sobre la muestra entera).

Salida (Assets del addon):
  mw_addon/engine/<engineaudio>/{accel,decel}_<rpm>.wav   bucles GINSU (una carpeta por grabación: dos autos con
                                                   motores distintos no se pisan; los del mismo motor la comparten)
  mw_addon/sound/<tipo>/<nombre>.wav               muestras de los CARSFX
  mw_addon/sound/sound_<auto>.json                 engine_<auto>.json con las rutas nuevas + "Ginsu" (bucles)
  mw_addon/sound/aems_modules_<auto>.json         módulos AEMS de cada sonido (tools/aems_sim.py)
  mw_addon/sound/mixmap.json                       mezclador: palabras de mixmap_mapoutput.json (tools/mixmap.py),
                                                   g_REVERBFXMODULES (reverbfx.json) y bASinTable (basin_table.json)

Uso: python -I tools/make_engine_loops.py [auto]   (por defecto bmwm3gtre46; correr antes tools/make_sound.py)
"""
import glob
import json
import math
import os
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC_ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")  # los datos viven en el addon (2026-12-03)
DST_ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")
ENGINE_ROOT = os.path.join(DST_ASSETS, "mw_addon", "engine")
DST_ENGINE = ENGINE_ROOT   # main() lo cambia a engine/<engineaudio>/
DST_SOUND = os.path.join(DST_ASSETS, "mw_addon", "sound")

XA_FILTER = [[0.0, 0.9375, 1.796875, 1.53125], [0.0, 0.0, -0.8125, -0.859375]]
OUT_RATE = 48000
MIN_LOOP_SECONDS = 0.045   # ~11 ms sin saltar + al menos un ciclo, como GINSU en régimen estable
STEP = 1.03                # separación de los bucles: la corrección de pitch queda en <= ±1,5 %
OVERLAP_DURATION = 0.0005  # ginsusynth.cpp


def load_gin(path):
    with open(path, "rb") as f:
        b = f.read()
    if b[:5] != b"Gnsu2":
        raise SystemExit("no es un archivo GINSU v2")
    minf, maxf = struct.unpack_from("<ff", b, 8)
    seg, cyc, nsamp, rate = struct.unpack_from("<iiii", b, 16)
    o = 32
    freq_pos = list(struct.unpack_from(f"<{seg + 1}i", b, o)); o += 4 * (seg + 1)
    cycle_pos = list(struct.unpack_from(f"<{cyc + 1}i", b, o)); o += 4 * (cyc + 1)
    return dict(b=b, minf=minf, maxf=maxf, seg=seg, cyc=cyc, nsamp=nsamp, rate=rate,
                freq_pos=freq_pos, cycle_pos=cycle_pos, off=o)


def decode_all(g):
    """EA-XA de 19 bytes / 32 muestras (GinsuData.DecodeBlock)."""
    b, off, n = g["b"], g["off"], g["nsamp"]
    out = []
    for blk in range((n + 31) // 32):
        src = off + blk * 19
        if src + 19 > len(b):
            out.extend([0.0] * 32)
            continue
        s = [0.0] * 32
        s[0] = (b[src] & 0xF0) + struct.unpack_from("b", b, src + 1)[0] * 256
        s[1] = (b[src + 2] & 0xF0) + struct.unpack_from("b", b, src + 3)[0] * 256
        filt = b[src] & 0xF
        f0, f1 = XA_FILTER[0][filt & 3], XA_FILTER[1][filt & 3]
        shift = b[src + 2] & 0xF
        o = 2
        for i in range(15):
            byte = b[src + 4 + i]
            for nib in (byte >> 4, byte & 0xF):
                v = nib if nib < 8 else nib - 16
                s[o] = v * float(1 << (12 - shift)) + f0 * s[o - 1] + f1 * s[o - 2]
                o += 1
        out.extend(s)
    return out[:n]


def freq_to_sample(g, f):
    """GinsuData::FrequencyToSample."""
    seg = g["seg"]
    if f <= g["minf"]:
        return g["freq_pos"][0]
    if f >= g["maxf"]:
        return g["freq_pos"][seg]
    x = seg * (f - g["minf"]) / (g["maxf"] - g["minf"])
    i = int(math.floor(x))
    a = x - i
    return int(round(g["freq_pos"][i] + a * (g["freq_pos"][i + 1] - g["freq_pos"][i])))


def sample_to_freq(g, pos):
    """Inversa de FrequencyToSample (la grabación de desaceleración va de RPM altas a bajas)."""
    fp, seg = g["freq_pos"], g["seg"]
    for i in range(seg):
        a, b = fp[i], fp[i + 1]
        if min(a, b) <= pos <= max(a, b) and a != b:
            x = i + (pos - a) / (b - a)
            return g["minf"] + x / seg * (g["maxf"] - g["minf"])
    return g["minf"] if abs(pos - fp[0]) < abs(pos - fp[seg]) else g["maxf"]


def resample(x, src_rate, dst_rate, wrap, half_taps=8):
    """Sinc con ventana Blackman (como MWResampler.cs). wrap: la señal es un bucle."""
    ratio = src_rate / dst_rate
    n_out = int(round(len(x) / ratio))
    n = len(x)
    out = []
    for j in range(n_out):
        t = j * ratio
        i0 = int(math.floor(t))
        acc = 0.0
        wsum = 0.0
        for k in range(i0 - half_taps + 1, i0 + half_taps + 1):
            if wrap:
                v = x[k % n]
            elif 0 <= k < n:
                v = x[k]
            else:
                v = 0.0
            d = t - k
            sinc = 1.0 if abs(d) < 1e-9 else math.sin(math.pi * d) / (math.pi * d)
            u = (d + half_taps) / (2 * half_taps)
            w = 0.42 - 0.5 * math.cos(2 * math.pi * u) + 0.08 * math.cos(4 * math.pi * u) if 0 <= u <= 1 else 0.0
            c = sinc * w
            acc += c * v
            wsum += c
        out.append(acc / wsum if wsum else 0.0)
    return out


def write_meta(path, loop):
    """Opciones de compilación de s&box (SoundFileCompileSettings): bucle y sin compresión."""
    meta_path = path + ".meta"
    meta = {}
    if os.path.exists(meta_path):
        try:
            with open(meta_path, encoding="utf-8") as f:
                meta = json.load(f)
        except ValueError:
            meta = {}
    meta.update({"loop": bool(loop), "start": 0.0, "end": 0.0, "compress": False})
    with open(meta_path, "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)


def write_wav(path, pcm, rate, loop):
    data = b"".join(struct.pack("<h", max(-32768, min(32767, int(round(v))))) for v in pcm)
    n = len(pcm)
    chunks = b"fmt " + struct.pack("<IHHIIHH", 16, 1, 1, rate, rate * 2, 2, 16)
    chunks += b"data" + struct.pack("<I", len(data)) + data
    if loop:
        smpl = struct.pack("<9I", 0, 0, int(1e9 / rate), 60, 0, 0, 0, 1, 0)
        smpl += struct.pack("<6I", 0, 0, 0, n - 1, 0, 0)
        chunks += b"smpl" + struct.pack("<I", len(smpl)) + smpl
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 4 + len(chunks)) + b"WAVE" + chunks)
    write_meta(path, loop)


def read_wav(path):
    with open(path, "rb") as f:
        b = f.read()
    p, rate, ch, data = 12, 0, 1, b""
    while p + 8 <= len(b):
        cid, size = b[p:p + 4], struct.unpack_from("<I", b, p + 4)[0]
        if cid == b"fmt ":
            _, ch, rate, _, _, _ = struct.unpack_from("<HHIIHH", b, p + 8)
        elif cid == b"data":
            data = b[p + 8:p + 8 + size]
        p += 8 + size + (size & 1)
    pcm = [v[0] for v in struct.iter_unpack("<h", data)][::ch]
    return pcm, rate


def clean(folder, pattern, keep_meta=True):
    """Borra salidas anteriores de esta herramienta (WAV y compilados del editor). Los .meta se conservan: llevan el
    GUID del asset y write_meta los actualiza (si no, cada corrida cambiaría el GUID de todos los sonidos)."""
    for p in glob.glob(os.path.join(folder, pattern)):
        if keep_meta and p.endswith(".meta"):
            continue
        os.remove(p)


def ginsu_loops(src, prefix):
    g = load_gin(src)
    pcm = decode_all(g)
    cp = g["cycle_pos"]
    ov = int(round(g["rate"] * OVERLAP_DURATION))
    print(f"{os.path.basename(src)}: {g['minf']:.0f}..{g['maxf']:.0f} rpm, {g['nsamp'] / g['rate']:.2f} s, {g['cyc']} ciclos")
    rpms = []
    r = g["minf"]
    while r < g["maxf"]:
        rpms.append(r)
        r *= STEP
    rpms.append(g["maxf"])
    loops = []
    used = set()
    for rpm in rpms:
        pos = freq_to_sample(g, rpm)
        # ciclo que contiene la posición (GinsuData::SampleToCycle)
        k = max(0, min(next((i for i in range(len(cp)) if cp[i] > pos), len(cp) - 1) - 1, len(cp) - 2))
        end = k + 1
        while end < len(cp) - 1 and (cp[end] - cp[k]) / g["rate"] < MIN_LOOP_SECONDS:
            end += 1
        if (k, end) in used:
            continue
        used.add((k, end))
        a, b = cp[k], cp[end]
        seg = list(pcm[a:b])
        if len(seg) < 64:
            continue
        # cruce de 0,5 ms en la unión: el final se funde con lo que precede al inicio del bucle (salto de GINSU)
        if a >= ov:
            for i in range(ov):
                t = i / ov
                seg[len(seg) - ov + i] = seg[len(seg) - ov + i] * (1 - t) + pcm[a - ov + i] * t
        loop_rpm = sample_to_freq(g, (a + b) / 2)
        out = resample(seg, g["rate"], OUT_RATE, wrap=True)
        fn = f"{prefix}_{int(round(loop_rpm)):04d}.wav"
        write_wav(os.path.join(DST_ENGINE, fn), out, OUT_RATE, True)
        loops.append({"Rpm": round(loop_rpm, 1), "File": f"mw_addon/engine/{os.path.basename(DST_ENGINE)}/{fn}"})
    loops.sort(key=lambda l: l["Rpm"])
    print(f"  {len(loops)} bucles {prefix}: {loops[0]['Rpm']:.0f}..{loops[-1]['Rpm']:.0f} rpm")
    return {"Source": os.path.basename(src), "MinRpm": g["minf"], "MaxRpm": g["maxf"], "Loops": loops}


def convert_sample(info, sub, loop=None):
    """Copia una muestra de engine_<auto>.json a 48 kHz; devuelve la ruta nueva (relativa a Assets)."""
    rel = info["File"] if isinstance(info, dict) else info
    if loop is None:
        loop = isinstance(info, dict) and info.get("LoopStart", -1) >= 0
    pcm, rate = read_wav(os.path.join(SRC_ASSETS, rel))
    if isinstance(info, dict) and loop:
        # AEMS: todas las muestras con bucle lo tienen sobre la muestra entera (LoopStart 0, LoopEnd = última)
        ls, le = info["LoopStart"], info["LoopEnd"]
        if ls != 0 or le != len(pcm) - 1:
            print(f"  ¡ojo! {rel}: bucle {ls}..{le} de {len(pcm)} muestras; se usa la muestra entera")
    out = resample(pcm, rate, OUT_RATE, wrap=loop) if rate != OUT_RATE else pcm
    name = os.path.basename(rel)
    write_wav(os.path.join(DST_SOUND, sub, name), out, OUT_RATE, loop)
    return f"mw_addon/sound/{sub}/{name}"


def main():
    car = sys.argv[1] if len(sys.argv) > 1 else "bmwm3gtre46"
    with open(os.path.join(SRC_ASSETS, "data", "sound", f"engine_{car}.json"), encoding="utf-8") as f:
        d = json.load(f)

    global DST_ENGINE
    DST_ENGINE = os.path.join(ENGINE_ROOT, d["EngineAudio"])
    os.makedirs(DST_ENGINE, exist_ok=True)
    clean(DST_ENGINE, "*")
    for pat in ("*.wav", "*.meta", "*.vsnd_c"):   # formato anterior: bucles sueltos en engine/
        clean(ENGINE_ROOT, pat, keep_meta=False)
    ginsu = {"Accel": ginsu_loops(os.path.join(SRC_ASSETS, d["GinsuAccel"]), "accel")}
    if d.get("GinsuDecel"):
        ginsu["Decel"] = ginsu_loops(os.path.join(SRC_ASSETS, d["GinsuDecel"]), "decel")
    d["Ginsu"] = ginsu

    # La biblioteca mw_addon/sound/<tipo>/ es compartida por todos los autos (los nombres llevan el banco): no se
    # borra al convertir un auto, solo se reescriben sus muestras.

    def conv_list(lst, sub, used=None):
        """used: índices que suenan en el addon (el resto queda con File vacío, para no publicar lo que no se usa)."""
        res = []
        for i, s in enumerate(lst or []):
            new = dict(s)
            new["File"] = convert_sample(s, sub) if used is None or i in used else ""
            new["Rate"] = OUT_RATE
            res.append(new)
        return res

    if d.get("Shift"):
        d["Shift"]["Bank"] = conv_list(d["Shift"].get("Bank"), "shifting")
    # bancos completos: cada módulo AEMS elige la muestra (tools/aems_sim.py)
    d["Sweeteners"] = conv_list(d.get("Sweeteners"), "sweeteners")
    d["Whine"] = conv_list(d.get("Whine"), "sweeteners")
    # CAR_TRANNY: el módulo mezcla las dos muestras según la velocidad (tools/aems_sim.py)
    d["Tranny"] = conv_list(d.get("Tranny"), "tranny")
    # capa AEMS del motor (todas las muestras: el módulo Csis::CAR elige cuál suena)
    d["AemsEngine"] = conv_list(d.get("AemsEngine"), "engine_aems")
    d["RoadNoise"] = conv_list(d.get("RoadNoise"), "roadnoise")
    # CARSFX_Nitrous::SetupLoadData carga un solo banco (de serie Nitrous_00: FX_NITROUS y FX_PURGE)
    d["Nitrous"] = [conv_list(b, "nos") if i == 0 else [] for i, b in enumerate(d.get("Nitrous") or [])]
    d["Wind"] = [conv_list(b, "wind") for b in d.get("Wind") or []]
    if d.get("Turbo") and d["Turbo"].get("Bank"):
        d["Turbo"]["Bank"] = conv_list(d["Turbo"]["Bank"], "turbo")
    # tarea 18: un turbo por nivel de inducción (índice = nivel); los vacíos quedan {}
    for tl in d.get("TurboLevels") or []:
        if tl and tl.get("Bank"):
            tl["Bank"] = conv_list(tl["Bank"], "turbo")
    # SKID_BIG_MB: las 5 muestras son bucles completos (MWSkidSound.Looped)
    d["Skids"] = [convert_sample(s, "skids", loop=True) for s in d.get("Skids") or []]

    # mezclador dinámico (mapa de circuito / libre, como MWMixer)
    snd = os.path.join(SRC_ASSETS, "data", "sound")
    if not os.path.exists(os.path.join(snd, "mixmap_mapoutput.json")):
        print("  sin mixmap_mapoutput.json en el origen (tools/mixmap.py): se deja mw_addon/sound/mixmap.json como está")
        snd = None
    if snd:
        write_mixmap(snd)
    write_modules_and_data(d, car)


def write_mixmap(snd):
    with open(os.path.join(snd, "mixmap_mapoutput.json"), encoding="utf-8") as f:
        mm = json.load(f)
    with open(os.path.join(snd, "reverbfx.json"), encoding="utf-8") as f:
        rv = json.load(f)
    with open(os.path.join(snd, "basin_table.json"), encoding="utf-8") as f:
        bs = json.load(f)
    mix = {"Source": mm.get("Source", "mixmap_mapoutput.json"), "Words": mm["Words"],
           "Reverb": [{k: m[k] for k in ("GinsuWet", "GinsuDry", "AemsWet", "AemsDry")} for m in rv["Modules"]],
           "BASinTable": bs["Table"]}
    with open(os.path.join(DST_SOUND, "mixmap.json"), "w", encoding="utf-8") as f:
        json.dump(mix, f, separators=(",", ":"))


def write_modules_and_data(d, car):
    # módulos AEMS (código x86 de los .abk) para MWAems.csx, todos en un JSON: papel -> (banco, clase Csis)
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # python -I no agrega la carpeta del script
    import aems_sim
    banks = d.get("Banks") or {}
    roles = [("Engine", "Engine", "CAR"), ("Tranny", "Tranny", "CAR_TRANNY"), ("Shift", "Shift", "FX_SHIFTING_01"),
             ("Sweet", "Sweet", "CAR_SWTN"), ("Whine", "Whine", "CAR_WHINE"), ("Nitrous", "Nitrous", "FX_NITROUS"),
             ("Purge", "Nitrous", "FX_PURGE"), ("Wind", "Wind", "FX_WIND"), ("RoadNoise", "RoadNoise", "FX_ROADNOISE"),
             ("Skid", "Skid", "FX_SKID")]
    modules = {}
    for role, bank_key, cls in roles:
        bank = banks.get(bank_key)
        if not bank:
            continue
        md = aems_sim.AemsModule(os.path.splitext(bank)[0], cls=cls).export()
        modules[role] = md
        print(f"  módulo {role}: {bank} {cls}, {len(md['Program'])} operaciones, {len(md['Nodes'])} nodos")
    for old in ("aems_car_tranny.json", f"aems_engine_{car}.json"):  # formato anterior (un archivo por módulo)
        if os.path.exists(os.path.join(DST_SOUND, old)):
            os.remove(os.path.join(DST_SOUND, old))
    with open(os.path.join(DST_SOUND, f"aems_modules_{car}.json"), "w", encoding="utf-8") as f:
        json.dump({"Modules": modules}, f, separators=(",", ":"))

    out = os.path.join(DST_SOUND, f"sound_{car}.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump(d, f, indent=1)
    n = len(glob.glob(os.path.join(DST_SOUND, "*", "*.wav")))
    print(f"{n} muestras de CARSFX en mw_addon/sound/; datos: {os.path.relpath(out, ROOT)}")


if __name__ == "__main__":
    main()
