"""Sonido de choques para el addon (tarea 05): golpes (stitches) y roce (módulo AEMS FX_Scrape).

Golpes (Sound::CollisionEvent::InitAsImpact + SFXObj_Collision + cStichWrapper/cSampleWarpper):
  - audioimpact (attributes.bin): STITCH_LEVEL_0..3 (ids STICH_COLLISION_TYPE), Volumes (4 × u16), DESCRIPTION
    (flags SD_* de SoundCollision.hpp).
  - Stitches: chunk BCHUNK_SND_STICHBUNDLE (0x8003B500) de GLOBAL/InGameB.bun; cada BCHUNK_SND_STICHDATA (0x3B502) es un
    SND_Stich (20 bytes) seguido de un chunk con sus SND_SampleRef (16 bytes c/u; STICH_Loader.cpp). GetStich(tipo, id)
    = el id-ésimo stitch de ese tipo en el orden del archivo.
  - Cada muestra suena con el módulo AEMS_StichCollision (SOUND/IG_GLOBAL/Stich_Collision_MB.abk). Emulado con
    tools/aems_sim.py: retrasa `offset` ms (delaytrig) y toca la muestra `iD` del banco con el pitch (0x1000 = 1) y el
    volumen de la clase; el addon hace eso mismo sin correr el módulo.
Roce (InitAsScrape): audioscrape.CSIS_EFFECT = SND_WORLDScrape → Csis::FX_Scrape, módulo 1 de
  SOUND/IG_GLOBAL/FX_Misc_MB.abk (FX_UVES, FX_Scrape, FX_Radar). Se exporta para MWAems.csx (aems_fx_scrape.json).

Salida (Assets del addon):
  mw_addon/sound/collision/stich_<NNN>.wav     muestras usadas de Stich_Collision_MB (48 kHz)
  mw_addon/sound/collision/scrape_<NN>.wav     muestras de FX_Misc_MB que usa FX_Scrape (48 kHz, bucle)
  mw_addon/sound/collision_sound.json          audioimpact/audioscrape usados por collisionfx_<auto>.json + stitches
  mw_addon/sound/aems_fx_scrape.json           módulo FX_Scrape (programa, memoria y nodos)

Uso: python -I tools/make_collision_sound.py [auto]   (después de tools/make_fx.py)
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import abk  # noqa: E402
import aems_sim  # noqa: E402
import make_engine_loops as mel  # noqa: E402
import vlt_extract as v  # noqa: E402

ROOT = os.path.dirname(HERE)
GAME = os.path.join(ROOT, "nfsmw original compiled")
SRC_ASSETS = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets")  # los datos viven en el addon (2026-12-03)
DST_SOUND = os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets", "mw_addon", "sound")
DST_COL = os.path.join(DST_SOUND, "collision")

BCHUNK_SND_STICHBUNDLE = 0x8003B500
BCHUNK_SND_STICHDATA = 0x3B502
STICH_TYPE_COLLISION = 0

# GetCollisionDescription (SoundCollision.cpp)
DESC_BITS = {"SMOKABLE": 1 << 1, "WALL": 1 << 2, "TWO_CAR": 1 << 3, "CAR": 1 << 4, "ROLLOVER": 1 << 5,
             "BOTTOMOUT": 1 << 6, "FRONT": 1 << 7, "SIDE": 1 << 8, "EVENT": 1 << 10}


def read_stitches():
    """Todos los SND_Stich de InGameB.bun, en orden, con sus SND_SampleRef."""
    b = open(os.path.join(GAME, "GLOBAL", "InGameB.bun"), "rb").read()
    off = b.find(struct.pack("<I", BCHUNK_SND_STICHBUNDLE))
    if off < 0:
        raise SystemExit("no se encontró BCHUNK_SND_STICHBUNDLE en InGameB.bun")
    size = struct.unpack_from("<I", b, off + 4)[0]
    p, end = off + 8, off + 8 + size
    out = []
    while p < end:
        cid, s = struct.unpack_from("<II", b, p)
        if cid != BCHUNK_SND_STICHDATA:
            break
        name, vol, idx, typ, nref, rpitch, rvol = struct.unpack_from("<IHHbBhH", b, p + 8)
        p += 8 + s
        cid2, s2 = struct.unpack_from("<II", b, p)
        refs = []
        for k in range(nref):
            si, st, sv, sp, so, saz, srv, srp, pri, roll = struct.unpack_from("<BbHHHHHhBB", b, p + 8 + 16 * k)
            refs.append({"Sample": si, "Volume": sv, "Pitch": sp, "Offset": so, "Az": saz, "RndVol": srv,
                         "RndPitch": srp, "Priority": pri})
        p += 8 + s2
        out.append({"NameHash": name, "Volume": vol, "Index": idx, "Type": typ, "RndPitch": rpitch, "RndVol": rvol,
                    "Samples": refs})
    return out


def convert(pt, dst, loop):
    pcm = abk.decode_xa_v2(pt["buf"], pt["data"], pt["samples"])
    out = mel.resample([float(x) for x in pcm], pt["rate"], mel.OUT_RATE, wrap=loop)
    mel.write_wav(dst, out, mel.OUT_RATE, loop)


def main():
    car = sys.argv[1] if len(sys.argv) > 1 else "bmwm3gtre46"
    with open(os.path.join(SRC_ASSETS, "data", "fx", "collisionfx_%s.json" % car), encoding="utf-8") as f:
        fx = json.load(f)

    names = v.Names()
    vault = v.Vault(os.path.join(GAME, "GLOBAL", "attributes.bin"), names)
    impacts, scrapes = {}, {}
    for e in fx["Effects"].values():
        for ref in (e.get("Audio") or {}).values():
            cls, col = ref["Class"], ref["Collection"]
            r = vault.resolved(v.hash32(cls), v.hash32(col))
            desc = 0
            for d in r.get("DESCRIPTION") or []:
                desc |= DESC_BITS.get(d, 0)
            if cls == "audioimpact":
                vols = list(struct.unpack("<4H", bytes.fromhex(r["Volumes"]["hex"]))) if "Volumes" in r else [0x7FFF] * 4
                levels = [[struct.unpack("<i", bytes.fromhex(x["hex"]))[0] for x in r.get("STITCH_LEVEL_%d" % k) or []]
                          for k in range(4)]
                impacts[col] = {"Description": desc, "Volumes": vols, "Levels": levels}
            elif cls == "audioscrape":
                scrapes[col] = {"Description": desc, "Csis": r.get("CSIS_EFFECT") or ""}

    # stitches de colisión usados
    all_st = [s for s in read_stitches() if s["Type"] == STICH_TYPE_COLLISION]
    used_ids = sorted({i for imp in impacts.values() for lv in imp["Levels"] for i in lv})
    bank = abk.patches(os.path.join(GAME, "SOUND", "IG_GLOBAL", "Stich_Collision_MB.abk"))
    stich_mod = aems_sim.AemsModule("Stich_Collision_MB").export()
    player = [n for n in stich_mod["Nodes"] if n["Type"] == "player"][0]
    sel_to_file = player["Samples"]  # índice de muestra (clase iD) → archivo del banco

    os.makedirs(DST_COL, exist_ok=True)
    mel.clean(DST_COL, "*")
    stitches, files = {}, {}
    for i in used_ids:
        st = all_st[i]
        for ref in st["Samples"]:
            fi = sel_to_file[min(max(ref["Sample"], 0), len(sel_to_file) - 1)]
            if fi not in files:
                files[fi] = "mw_addon/sound/collision/stich_%03d.wav" % fi
                convert(bank[fi], os.path.join(DST_COL, "stich_%03d.wav" % fi), False)
            ref["File"] = files[fi]
        stitches[str(i)] = {k: st[k] for k in ("Volume", "RndPitch", "RndVol", "Samples")}

    # FX_Scrape
    scrape = aems_sim.AemsModule("FX_Misc_MB", 1)
    mod = scrape.export()
    mod["Module"] = "FX_Scrape"
    sbank = abk.patches(os.path.join(GAME, "SOUND", "IG_GLOBAL", "FX_Misc_MB.abk"))
    used = sorted({fi for n in mod["Nodes"] if n["Type"] == "player" for fi in n["Samples"]})
    scrape_bank = [None] * len(sbank)
    for fi in used:
        pt = sbank[fi]
        loop = pt["loop"][0] is not None
        dst = "mw_addon/sound/collision/scrape_%02d.wav" % fi
        convert(pt, os.path.join(ROOT, "nfsmw_handling_addon", "nfsmw___bmw_m3_gtr", "Assets", dst), loop)
        scrape_bank[fi] = {"File": dst, "Rate": mel.OUT_RATE, "LoopStart": 0 if loop else -1, "LoopEnd": -1}
    with open(os.path.join(DST_SOUND, "aems_fx_scrape.json"), "w", encoding="utf-8") as f:
        json.dump(mod, f, separators=(",", ":"))

    out = {"Source": "tools/make_collision_sound.py", "Impacts": impacts, "Scrapes": scrapes, "Stitches": stitches,
           "ScrapeBank": scrape_bank}
    dst = os.path.join(DST_SOUND, "collision_sound.json")
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print("golpes:", list(impacts), "| roces:", scrapes, "| stitches", len(stitches), "| muestras", len(files),
          "| roce usa", used)


if __name__ == "__main__":
    main()
