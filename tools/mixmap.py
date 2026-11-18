"""
Exporta los mapas del mezclador dinámico de NFS:MW (SOUND/MIXMAPS) a JSON para s&box.

El juego carga SOUND\\MixMaps\\<mapa>.mxb entero en memoria (NFSMixMaster::LoadMixMapFile) y NFSMixMap lo recorre
como un arreglo de int32 con desplazamientos en bytes (InitMixMap, PreProcessMixMap, NFSMixMapState::Create*,
Initialize*Channels). Por eso el JSON guarda las palabras tal cual ("Words") y el port en C# (MWMixMap.cs) camina
el mismo arreglo. Además se agrega un volcado legible ("States") con los nombres de la herramienta de EA.

Formato (NFSMixerDefines.hpp, desplazamientos en bytes):
  stMixMapHeader      {MixMapID, NumStates, StateTableOffset, DynamicMapOffset}; tabla de NumStates offsets (-1 = no hay)
  stMixMapStateHdr    {StateIndex, OffsetMixCtlData, Offset3DMixCtlData, OffsetSubMixData, OffsetMasterMixData,
                       OffsetPresetData, OffsetEventCtlData, Reserved}  (offsets relativos a este encabezado)
  MixCtl   : stMixCtlHdr{NumMixCtls,...} + por control {nINPUTID, nUScaleCntSwing, scale ids[(swing>>16)&0x1F]}
  3D       : st3DMixCtlHdr{Num3DMixCtls,...} + por control {nINPUTID, st3DStateParams[(nINPUTID>>24)&0xF] (6 int)}
  Eventos  : stMixEventHdr{NumEvents,...} + por evento {nEVTCTLID, nUScaleCntSwing, nTriggerID, nParam_00..02, scales}
  SubMix   : stMixChHdr{NumMixChannels,...} + por canal {MIXCHID, UpperLowerSwing, entradas[(MIXCHID>>16)&0xFF]}
  Master   : stMixChHdr + por canal {MIXCHID, MixData, SFXOBJID, entradas[(MIXCHID>>16)&0xFF]}
  Presets  : por canal maestro {cabecera (tipo<<24 | n), n palabras (índice de salida<<26 | 3D<<21 | volumen int16)}

El .dyn es el mismo mapa con un nombre de 32 bytes detrás de cada estructura (lo usaba la herramienta de EA). En la copia
del juego está dañado: tiene un 0x0D insertado antes de cada 0x0A (se copió en modo texto, CRLF); se quitan antes de leerlo.
Sus nombres solo se usan para el volcado legible; si un registro no coincide con el .mxb, el nombre queda vacío.

También exporta g_REVERBFXMODULES de speed.exe (reverbfx.json), que usa SFXCTL_Tunnel para los volúmenes seco/húmedo.

Uso: python -I tools/mixmap.py <assets_sbox>
Salida: <assets_sbox>/data/sound/mixmap_<mapa>.json (mapoutput = circuito/libre, mapoutputdrg = drag,
        mapoutput2cr / mapoutput2dr = pantalla dividida).
"""
import json
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MIXMAPS = os.path.join(HERE, "..", "nfsmw original compiled", "SOUND", "MIXMAPS")
# szMixMapFiles (NFSMixMap.cpp), índice = eRACETYPE
MAPS = ["MAPOUTPUT", "MAPOUTPUTDRG", "MAPOUTPUT2CR", "MAPOUTPUT2DR"]

STATE_NAMES = ["eMM_MAIN", "eMM_MUSIC", "eMM_PLAYERCAR", "eMM_AIRACECAR", "eMM_COPCAR", "eMM_TRAFFIC", "eMM_ENVIRONMENT",
               "eMM_COLLISION", "eMM_DRIVEBY", "eMM_PLANE", "eMM_TRAIN", "eMM_HELICOPTER", "eMM_TRUCK"]
# DEFINE_CREATABLE(0x20xx0, ...) del decomp: objetos y controladores del auto del jugador (grupo 2)
PLAYER_SFXOBJ = {0: "CARSFX_AEMSEngine", 1: "CARSFX_SingleGinsuEng", 2: "CARSFX_DualGinsuEng", 3: "CARSFX_Shift",
                 4: "CARSFX_Turbo", 5: "CARSFX_Nitrous", 6: "CARSFX_SparkChatter", 7: "CARSFX_Skids",
                 8: "CARSFX_RoadNoise", 9: "CARSFX_WindNoise", 0xB: "CARSFX_Rain", 0xC: "CARSFX_WindWeather",
                 0xD: "CARSFX_BottomOut", 0x10: "SFXObj_Reverb", 0x12: "CARSFX_PreColWoosh", 0x13: "SFXObj_TruckFX"}
PLAYER_SFXCTL = {0: "SFXCTL_Physics", 1: "SFXCTL_Wheel", 2: "SFXCTL_Shifting", 3: "SFXCTL_AccelTrans",
                 4: "SFXCTL_Engine", 5: "SFXCTL_HybridMotor", 6: "SFXCTL_Tunnel", 7: "SFXCTL_3DCarPos",
                 8: "SFXCTL_3DRearPos", 9: "SFXCTL_3DObjPos", 0xB: "SFXCTL_3DRightWheelPos",
                 0xC: "SFXCTL_3DLeftWheelPos", 0xD: "SFXCTL_3DLeftWindPos", 0xE: "SFXCTL_3DRightWindPos"}
MAIN_SFXCTL = {0: "SFXCTL_MasterVol", 1: "SFXCTL_GameState"}
CURVES = ["DWN_EQPWR", "UP_EQPWR", "DWN_EQPWR_SQ", "UP_EQPWR_SQ", "DWN_ONE_MIN_EQPWR", "UP_ONE_MIN_EQPWR",
          "DWN_ONE_MIN_EQPWR_SQ", "UP_ONE_MIN_EQPWR_SQ", "DWN_LINEAR", "UP_LINEAR"]
ENVELOPES = ["AR", "ASR", "ATR", "LFO"]
PRESET_TYPES = ["VOL", "PITCH", "FREQ", "AZIM", "DEPTH"]


def hx(x):
    return "0x%08X" % (x & 0xFFFFFFFF)


def s16(x):
    x &= 0xFFFF
    return x - 0x10000 if x & 0x8000 else x


def describe_id(i):
    """Texto legible de un ID del mezclador (NFSMixMap::GetObjectPtr)."""
    t = i & 0xE0000000
    st = (i >> 16) & 0xFF
    sn = STATE_NAMES[st] if st < len(STATE_NAMES) else "state%d" % st
    if t in (0x40000000, 0x60000000):
        num = (i >> 4) & 0x7F
        if t == 0x40000000:
            obj = PLAYER_SFXOBJ.get(num) if st == 2 else None
            kind = "SFXOBJ"
        else:
            obj = PLAYER_SFXCTL.get(num) if st == 2 else MAIN_SFXCTL.get(num) if st == 0 else None
            kind = "SFXCTL"
        return "%s %s #%d%s [%d]" % (sn, kind, num, " " + obj if obj else "", i & 0xF)
    if t == 0x20000000:
        return "%s %s %d" % (sn, "SubCh" if i & 0x10000000 else "MasterCh", i & 0xFF)
    if t == 0:
        return "%s MixCtl %d" % (sn, i & 0xFF)
    if t == 0x80000000:
        return "%s 3DMixCtl %d" % (sn, i & 0xFF)
    if t == 0xA0000000:
        return "%s EvtMixCtl %d" % (sn, i & 0xFF)
    return hx(i)


class Dyn:
    """Lector del .dyn (mismas estructuras + nombre de 32 bytes)."""

    def __init__(self, data):
        self.d = data

    def w(self, o):
        return struct.unpack_from("<i", self.d, o)[0]

    def name(self, o):
        raw = self.d[o:o + 32].split(b"\0", 1)[0]
        return raw.decode("latin-1").strip()


def parse(name):
    mxb = open(os.path.join(MIXMAPS, name + ".mxb"), "rb").read()
    dyn_path = os.path.join(MIXMAPS, name + ".dyn")
    dyn = Dyn(open(dyn_path, "rb").read().replace(b"\r\n", b"\n")) if os.path.exists(dyn_path) else None
    words = list(struct.unpack("<%di" % (len(mxb) // 4), mxb[:len(mxb) // 4 * 4]))
    W = lambda o: words[o // 4]  # noqa: E731

    mapid, nstates, sto, _ = words[0:4]
    dyn_table = 0x30  # .dyn: encabezado (16) + nombre (32)
    title = dyn.name(0x10) if dyn else ""
    mismatches = []

    states = []
    for n in range(nstates):
        S = W(sto + 4 * n)
        if S == -1:
            continue
        hdr = [W(S + 4 * i) for i in range(8)]
        DS = dyn.w(dyn_table + 4 * n) if dyn else -1
        dh = [dyn.w(DS + 4 * i) for i in range(8)] if DS != -1 else None
        st = {"Index": n, "Name": dyn.name(DS + 32) if dh else STATE_NAMES[n], "StateIndexWord": hx(hdr[0])}

        def dsec(k):
            return DS + dh[k] if dh and dh[k] != -1 else None

        # --- controles de mezcla
        if hdr[1] != -1:
            o = S + hdr[1]
            cnt = W(o)
            p = o + 16
            q = dsec(1)
            q = q + 48 if q is not None else None
            lst = []
            for k in range(cnt):
                a, b = W(p), W(p + 4)
                ns = (b >> 16) & 0x1F
                scales = [W(p + 8 + 4 * j) for j in range(ns)]
                nm = ""
                if q is not None:
                    if dyn.w(q) == a and dyn.w(q + 4) == b:
                        nm = dyn.name(q + 12)
                        q += 44 + 4 * ns
                    else:
                        mismatches.append("%s MixCtl %d" % (name, k))
                        q = None
                sw = b & 0xFFFF
                lst.append({"I": k, "Name": nm, "Input": hx(a), "InputDesc": describe_id(a),
                            "Curve": CURVES[(a >> 24) & 0xF] if ((a >> 24) & 0xF) < 10 else (a >> 24) & 0xF,
                            "Swing": s16(sw) if sw & 0x8000 else sw, "SwingIsOffset": not (sw & 0x8000),
                            "Scales": [describe_id(x) for x in scales]})
                p += 8 + 4 * ns
            st["MixCtls"] = lst

        # --- controles 3D
        if hdr[2] != -1:
            o = S + hdr[2]
            cnt = W(o) & 0xFF
            p = o + 16
            q = dsec(2)
            dyn_names = []
            if q is not None:  # nombres en orden: el primer texto después de cada registro
                region = dyn.d[q + 48:DS + min(x for x in dh[1:7] if x != -1 and DS + x > q) if any(
                    x != -1 and DS + x > q for x in dh[1:7]) else len(dyn.d)]
                dyn_names = [m.group(0).decode() for m in re.finditer(rb"[A-Za-z][ -~]{2,30}(?=\0)", region)]
            lst = []
            for k in range(cnt):
                a = W(p)
                nsx = (a >> 24) & 0xF
                cams = []
                for s in range(nsx):
                    r = [W(p + 4 + 24 * s + 4 * j) for j in range(6)]
                    cams.append({"Cam": (r[0] >> 24) & 0xF, "DistType": (r[0] >> 12) & 0xF, "AzimType": (r[0] >> 8) & 0xF,
                                 "Curves": [(r[1] >> sh) & 0xF for sh in (28, 16, 24, 20)],
                                 "DopplerSpeed": r[1] & 0xFFFF,
                                 "MinMaxQ0..3": [[x & 0x7FFF, (x >> 16) & 0x7FFF] for x in r[2:6]]})
                lst.append({"I": k, "Name": dyn_names[k] if k < len(dyn_names) else "", "Input": hx(a),
                            "PositionCtl": describe_id((a & 0x1FFFFFFF) | 0x60000000), "CamStates": cams})
                p += 4 + 24 * nsx
            st["3DMixCtls"] = lst

        # --- eventos (envolventes)
        if hdr[6] != -1:
            o = S + hdr[6]
            cnt = W(o)
            p = o + 16
            q = dsec(6)
            q = q + 48 if q is not None else None
            lst = []
            for k in range(cnt):
                r = [W(p + 4 * j) for j in range(6)]
                ns = (r[1] >> 16) & 0xF
                scales = [W(p + 24 + 4 * j) for j in range(ns)]
                nm = ""
                if q is not None:
                    if dyn.w(q) == r[0] and dyn.w(q + 8) == r[2]:
                        nm = dyn.name(q + 24)
                        q += 56 + 4 * ns
                    else:
                        mismatches.append("%s Evt %d" % (name, k))
                        q = None
                ms = lambda x: round((x & 0xFFF) * 16.66667, 1)  # noqa: E731
                lst.append({"I": k, "Name": nm, "Type": ENVELOPES[(r[0] >> 24) & 0xF], "Swing": s16(r[1]),
                            "Trigger": describe_id(r[2]),
                            "Stage0": {"ms": ms(r[3]), "Curve": CURVES[(r[3] >> 12) & 0xF]},
                            "Stage1ms": ms(r[4]),
                            "Stage2": {"ms": ms(r[5]), "Curve": CURVES[(r[5] >> 12) & 0xF]},
                            "Scales": [describe_id(x) for x in scales]})
                p += 24 + 4 * ns
            st["EvtMixCtls"] = lst

        # --- canales (sub y maestros)
        for key, k_off, extra in (("SubChannels", 3, 2), ("MasterChannels", 4, 3)):
            if hdr[k_off] == -1:
                continue
            o = S + hdr[k_off]
            cnt = W(o)
            p = o + 16
            pp = S + hdr[5]
            q = dsec(k_off)
            q = q + 48 if q is not None else None
            lst = []
            for k in range(cnt):
                head = [W(p + 4 * j) for j in range(extra)]
                ni = (head[0] >> 16) & 0xFF
                ins = [W(p + 4 * extra + 4 * j) for j in range(ni)]
                nm, in_names = "", []
                if q is not None:
                    if dyn.w(q) == head[0] and dyn.w(q + 4) == head[1]:
                        nm = dyn.name(q + 12)
                        q += 44
                        for j in range(ni):
                            if dyn.w(q) != ins[j]:
                                mismatches.append("%s %s %d in %d" % (name, key, k, j))
                                break
                            in_names.append(dyn.name(q + 12))
                            q += 44
                    else:
                        mismatches.append("%s %s %d" % (name, key, k))
                        q = None
                ch = {"I": k, "Name": nm, "Id": hx(head[0]),
                      "Inputs": [describe_id(x) + (" (%s)" % in_names[j] if j < len(in_names) and in_names[j] else "")
                                 for j, x in enumerate(ins)]}
                if key == "SubChannels":
                    ch["Upper"] = (head[1] >> 16) & 0x7FFF
                    ch["Lower"] = s16(head[1])
                else:
                    ch["MixData"] = s16(head[1])
                    ch["SfxObj"] = describe_id(head[2])
                    pid = W(pp)
                    npre = pid & 0x1F
                    pres = []
                    for j in range(npre):
                        x = W(pp + 4 + 4 * j)
                        if x < 0:
                            pres.append({"Out": (x >> 26) & 0x1F, "3D": (x >> 21) & 0x1F, "Azimuth": True})
                        else:
                            pres.append({"Out": x >> 26, "3D": (x >> 21) & 0x1F, "Vol": s16(x)})
                    t = (pid >> 24) & 0xF
                    ch["PresetType"] = PRESET_TYPES[t] if t < len(PRESET_TYPES) else t
                    ch["Presets"] = pres
                    pp += 4 + 4 * npre
                lst.append(ch)
                p += 4 * extra + 4 * ni
            st[key] = lst
        states.append(st)

    return {
        "Source": "SOUND/MIXMAPS/%s.mxb" % name,
        "Title": title,
        "MixMapID": mapid,
        "Note": "Words = el .mxb como int32 (lo que lee MWMixMap.cs). States = volcado legible (nombres del .dyn).",
        "Words": words,
        "States": states,
    }, mismatches


REVERB_NAMES = ["CARSHOW_SML", "CARSHOW_BASS", "CARSHOW_BASS_2", "GARAGE", "GARAGE_SML", "SIMPLE_TUNNEL",
                "SIMPLE_TUNNEL_SML", "HILLS_CLOSE", "HILLS", "CITYOPEN", "CITYDENSE", "ALLEY"]


def export_reverb(out_dir):
    """g_REVERBFXMODULES[12] (stREVERB_PARAMS: GinsuWet, GinsuDry, AemsWet, AemsDry, FadeOut, FadeIn; centésimas de dB
    y ms) y ReverbZoneCrossMap, leídos de speed.exe (SFXCTL_Tunnel::UpdateReflectionParams / UpdateCityVerb)."""
    sys.path.insert(0, HERE)
    import read_pc_consts as rpc
    exe = os.path.join(HERE, "..", "nfsmw original compiled", "speed.exe")
    data, secs = rpc.load_pe(exe)
    syms = {e["name"]: int(e["addr"], 16) for e in json.load(open(os.path.join(
        HERE, "..", "nfsmw-main", "config", "SPEED_EXE_1_3", "symbols.json")))["names"]}
    va = syms["?g_REVERBFXMODULES@@3PAUstREVERB_PARAMS@@A"]
    off = rpc.va_to_off(secs, va)
    mods = []
    for i in range(12):
        v = struct.unpack_from("<6i", data, off + 24 * i)
        mods.append(dict(zip(["Name", "GinsuWet", "GinsuDry", "AemsWet", "AemsDry", "FadeOut", "FadeIn"],
                             [REVERB_NAMES[i]] + list(v))))
    off = rpc.va_to_off(secs, syms["?ReverbZoneCrossMap@@3PAW4eREVERBFX@@A"])
    cross = list(struct.unpack_from("<12i", data, off))
    path = os.path.join(out_dir, "reverbfx.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"Source": "speed.exe g_REVERBFXMODULES @ 0x%X" % va, "Modules": mods, "ReverbZoneCrossMap": cross},
                  f, indent=1)
    print("reverb: %d tipos -> %s" % (len(mods), os.path.relpath(path)))

    # bASinTable[209] (bWare bMath: {bAngle Angle; float Slope}, 8 bytes): la usa bASin en SFXCTL_3DObjPos::SetCameraAngle
    va = syms["?bASinTable@@3PAUASinTableEntry@@A"]
    off = rpc.va_to_off(secs, va)
    tab = [[struct.unpack_from("<H", data, off + 8 * i)[0], struct.unpack_from("<f", data, off + 8 * i + 4)[0]]
           for i in range(209)]
    path = os.path.join(out_dir, "basin_table.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"Source": "speed.exe bASinTable @ 0x%X ([Angle, Slope])" % va, "Table": tab}, f)
    print("bASinTable: %d entradas -> %s" % (len(tab), os.path.relpath(path)))


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    out_dir = os.path.join(sys.argv[1], "data", "sound")
    os.makedirs(out_dir, exist_ok=True)
    export_reverb(out_dir)
    for name in MAPS:
        data, bad = parse(name)
        path = os.path.join(out_dir, "mixmap_%s.json" % name.lower())
        with open(path, "w", encoding="utf-8") as f:
            # Words en una sola línea, el resto indentado
            words = data.pop("Words")
            text = json.dumps(data, indent=1, ensure_ascii=False)
            text = text[:-2] + ',\n "Words": ' + json.dumps(words, separators=(",", ":")) + "\n}"
            f.write(text)
        n = sum(len(s.get(k, [])) for s in data["States"] for k in ("MixCtls", "3DMixCtls", "EvtMixCtls", "SubChannels",
                                                                    "MasterChannels"))
        print("%s: %d palabras, %d estados, %d elementos -> %s%s" % (
            name, len(words), len(data["States"]), n, os.path.relpath(path),
            "" if not bad else "  (nombres sin coincidencia: %s)" % ", ".join(bad[:5])))


if __name__ == "__main__":
    main()
