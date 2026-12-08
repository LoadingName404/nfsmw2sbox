"""
Geometría de choque de un auto (CollisionGeometry, tarea 14).

El juego la busca con CollisionGeometry::Lookup(UCrc32(pvehicle.MODEL)) (UCrc32 de un StringKey = hash32 de Attrib) en
el chunk 0x8003B900 de GLOBAL/GLOBALB.BUN (LoaderBounds @ 00687240): un hijo 0x3B901 por modelo, alineado a 16 bytes,
con BoundsHeader (nombre, cantidad, 2 relleno), los Bounds (0x30 bytes cada uno, Physics/Bounds.h) y las nubes de puntos
(PCloudHeader + PCloud{cantidad, relleno, puntos Vector4}).

Collection::AddTo (@ 00672050, raíz con hijos) → AddNode__CQ217CollisionGeometry10Collection... (@ 0066a890) por cada
hijo: los marcados Internal no se agregan; con PrimVsWorld/PrimVsObjects/PrimVsGround es una primitiva (caja o esfera,
RigidBody::AddCollisionPrimitive: VsWorld → 1, VsObjects → 2, VsGround → 4); con MeshVsGround y nube de puntos es una
malla para el suelo (RigidBody::AddCollisionMesh: los puntos tal cual, ejes del cuerpo). Si ningún hijo agrega nada se
agrega la raíz (no pasa en los autos de MW).

Ejes y unidades: los del cuerpo de MW (X derecha, Y arriba, Z adelante; metros) desde el origen del RigidBody. "Pivot"
de la raíz = dónde está ese origen en los ejes del modelo (Y = altura desde el piso del modelo, Z = adelante): sirve para
correr la geometría al origen del cuerpo en s&box (MWCarModel).

Uso: python -I tools/collision_geom.py <MODEL>   (p. ej. BMWM3GTRE46; imprime el JSON)
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from vlt_extract import hash32  # noqa: E402

GAME = os.path.join(HERE, "..", "nfsmw original compiled")
CHUNK = 0x8003B900
VEC_PREC = 1000.0      # COLLISION_GEOM_VECTOR_PRESSICION
QUAT_PREC = 32767.0    # COLLISION_GEOM_QUAT_PRECISION

# CollisionGeometry::BoundFlags
DISABLED, VS_WORLD, VS_OBJECTS, VS_GROUND, MESH_VS_GROUND, INTERNAL, BOX, SPHERE = 1, 2, 4, 8, 16, 32, 64, 128


def _collections():
    """{hash del nombre: (datos, desplazamiento del BoundsHeader)} de todas las colecciones de GLOBALB.BUN."""
    d = open(os.path.join(GAME, "GLOBAL", "GLOBALB.BUN"), "rb").read()
    out = {}
    o = 0
    while o + 8 <= len(d):
        cid, size = struct.unpack_from("<II", d, o)
        if cid == CHUNK:
            c, end = o + 8, o + 8 + size
            while c + 8 <= end:
                sid, ssz = struct.unpack_from("<II", d, c)
                hdr = (c + 8 + 0xF) & ~0xF
                name = struct.unpack_from("<I", d, hdr)[0]
                out[name] = hdr
                c += 8 + ssz
        o += 8 + size
    return d, out


def _bounds(d, hdr):
    num = struct.unpack_from("<i", d, hdr + 4)[0]
    res = []
    b = hdr + 16
    for _ in range(num):
        q = [x / QUAT_PREC for x in struct.unpack_from("<4h", d, b)]
        pos = [x / VEC_PREC for x in struct.unpack_from("<3h", d, b + 8)]
        flags = struct.unpack_from("<H", d, b + 14)[0]
        half = [x / VEC_PREC for x in struct.unpack_from("<3h", d, b + 16)]
        nchild, pcloud = struct.unpack_from("<Bb", d, b + 22)
        pivot = [x / VEC_PREC for x in struct.unpack_from("<3h", d, b + 24)]
        child = struct.unpack_from("<h", d, b + 30)[0]
        radius, surface, name = struct.unpack_from("<fII", d, b + 32)
        res.append(dict(q=q, pos=pos, flags=flags, half=half, nchild=nchild, pcloud=pcloud, pivot=pivot,
                        child=child, radius=radius, surface=surface, name=name))
        b += 0x30
    clouds = []
    n = struct.unpack_from("<i", d, b)[0]
    o = b + 16
    for _ in range(n):
        nv = struct.unpack_from("<i", d, o)[0]
        o += 16
        pts = []
        for _ in range(nv):
            pts.append(list(struct.unpack_from("<3f", d, o)))
            o += 16
        clouds.append(pts)
    return res, clouds


def _r(v):
    return [round(x, 4) for x in v]


def collision_geometry(model):
    """Geometría de choque del modelo (pvehicle.MODEL) en el formato de MWCollisionGeom, o None si no tiene."""
    d, cols = _collections()
    hdr = cols.get(hash32(model))
    if hdr is None:
        return None
    nodes, clouds = _bounds(d, hdr)
    root = nodes[0]
    prims, hull = [], []

    def add(node):
        f = node["flags"]
        added = False
        if f & (VS_WORLD | VS_OBJECTS | VS_GROUND) and f & (BOX | SPHERE):
            prims.append({
                "Shape": "box" if f & BOX else "sphere",
                "Pos": _r(node["pos"]),
                "Half": _r(node["half"]),
                "Radius": round(node["radius"], 4),
                "Quat": _r(node["q"]),
                "World": bool(f & VS_WORLD),
                "Objects": bool(f & VS_OBJECTS),
                "Ground": bool(f & VS_GROUND),
                "Disabled": bool(f & DISABLED),
            })
            added = True
        if f & MESH_VS_GROUND and 0 <= node["pcloud"] < len(clouds):
            hull.extend(_r(p) for p in clouds[node["pcloud"]])
            added = True
        return added

    any_child = False
    if root["nchild"] and root["child"] >= 0:
        for i in range(root["nchild"]):
            node = nodes[root["child"] + i]
            if node["flags"] & INTERNAL:
                continue
            any_child |= add(node)
    if not any_child:
        add(root)
    return {
        "Model": model,
        "Pivot": _r(root["pivot"]),
        "RootHalf": _r(root["half"]),
        "Prims": prims,
        "Hull": hull,
    }


if __name__ == "__main__":
    print(json.dumps(collision_geometry(sys.argv[1] if len(sys.argv) > 1 else "BMWM3GTRE46"), indent=1))
