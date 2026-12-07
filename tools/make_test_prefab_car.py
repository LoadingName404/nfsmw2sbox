"""
(Tarea 06, prueba) Prefab de un auto con modelo de s&box (MWCarDefinition.ModelType = Prefab) para probar el formato
en el editor: copia del prefab del BMW (GUID nuevos, sin recursos propios: todo sale de BaseCar = bmwm3gtre46) con
Body = vehicles/buggy/buggy_rigged.vmdl (el buggy de Facepunch, montado con Sandbox; sus ruedas, que vienen en la
malla, se esconden achicando sus huesos),
ruedas sueltas models/construction/wheels/off_road_30/40, marcadores de luces y escape y un BRAKELIGHT_ON (caja roja).

  python -I tools/make_test_prefab_car.py [corrimiento x,y,z en pulgadas]

Sin corrimiento la raíz queda en el suelo, como el buggy original, y MWCarModel avisa cuánto correr los hijos para
centrar la caja; con el vector del aviso (-3.0092,0,-37.0843 con estas ruedas) queda centrado. Escribe
Assets/test/mwtest_prefab_buggy.prefab (no lo publica nada: MWAddonFiles no lo lista).
"""
import json, sys, uuid, re, os
ASSETS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'nfsmw_handling_addon', 'nfsmw___bmw_m3_gtr', 'Assets')
src = os.path.join(ASSETS, 'entity', 'nfsmw_bmw_m3_gtr.prefab')
dst = os.path.join(ASSETS, 'test', 'mwtest_prefab_buggy.prefab')
shift = [float(x) for x in sys.argv[1].split(',')] if len(sys.argv) > 1 else [0, 0, 0]
text = open(src, encoding='utf-8').read()
# GUID nuevos en todo el prefab (referencias incluidas)
for g in set(re.findall(r'[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}', text)):
    text = text.replace(g, str(uuid.uuid4()))
p = json.loads(text)
r = p['RootObject']
r['Name'] = 'MW Test Buggy (prefab)'
comps = []
for c in r['Components']:
    if c['__type'] == 'MWAddonFiles':
        continue
    if c['__type'] == 'MWCarDefinition':
        for k in ['Handling', 'MwModel', 'MwMesh', 'CarFx', 'TireFx', 'CollisionFx', 'BodyMotion', 'Camera', 'Sound', 'SoundModules']:
            c.pop(k, None)
        c['CarId'] = 'mwtest_buggy'
        c['DisplayName'] = 'MW Test Buggy'
        c['BaseCar'] = 'bmwm3gtre46'
        c['ModelType'] = 'Prefab'
    comps.append(c)
r['Components'] = comps

def V(v): return ','.join(repr(round(x, 4)) for x in v)
def add(v, s=shift): return [v[0] + s[0], v[1] + s[1], v[2] + s[2]]
def go(name, pos, rot='0,0,0,1', comps=(), children=()):
    return {'__guid': str(uuid.uuid4()), '__version': 2, 'Flags': 0, 'Name': name, 'Position': V(pos), 'Rotation': rot,
            'Scale': '1,1,1', 'Tags': '', 'Enabled': True, 'NetworkMode': 2, 'NetworkFlags': 0, 'NetworkOrphaned': 0,
            'NetworkTransmit': True, 'OwnerTransfer': 1, 'Components': list(comps), 'Children': list(children)}
def mr(model, tint='1,1,1,1'):
    return {'__type': 'Sandbox.ModelRenderer', '__guid': str(uuid.uuid4()), '__enabled': True, 'Flags': 0,
            'Model': model, 'RenderType': 'On', 'Tint': tint}
BACK = '0,0,1,0'  # 180° de yaw: +X hacia atrás
markers = [
    go('LEFT_HEADLIGHT', [84, 26.7, 37.6]), go('RIGHT_HEADLIGHT', [84, -26.6, 37.6]),
    go('LEFT_BRAKELIGHT', [-90, 30, 40], BACK), go('RIGHT_BRAKELIGHT', [-90, -30, 40], BACK),
    go('LEFT_REVERSE', [-90, 22, 40], BACK), go('RIGHT_REVERSE', [-90, -22, 40], BACK),
    # escape del buggy de Facepunch: atrás, a la derecha y alto; +X hacia atrás y un poco arriba
    go('EXHAUST', [-89, -19, 48.6], '0,-0.2588,0.9659,0'),
]
brake_on = go('BRAKELIGHT_ON', [-91, 0, 40], comps=[mr('models/dev/box.vmdl', '1,0,0,1')])
brake_on['Scale'] = '0.05,0.8,0.1'
# El buggy trae sus ruedas en la malla (huesos wheel_*): se achican a 0,01 con huesos procedurales (flags Bone 4 +
# ProceduralBone 1024, pose de reposo del modelo) para que solo se vean las ruedas Wheel_* que mueve la base.
smr = {'__type': 'Sandbox.SkinnedModelRenderer', '__guid': str(uuid.uuid4()), '__enabled': True, 'Flags': 0,
       'Model': 'vehicles/buggy/buggy_rigged.vmdl', 'RenderType': 'On', 'Tint': '1,1,1,1', 'CreateBoneObjects': True}
bones = []
for n, pos, rot in [('wheel_fl', [80.9197, 32.902, 15.1762], '0,0,0.70711,0.70711'), ('wheel_fr', [80.9197, -32.7258, 15.1761], '0,0,-0.70711,0.70711'),
                    ('wheel_rl', [-50.8667, 33.019, 20.8187], '0,0,0.70711,0.70711'), ('wheel_rr', [-50.8667, -33.065, 20.8187], '0,0,-0.70711,0.70711')]:
    b = go(n, pos, rot); b['Flags'] = 4 | 1024; b['Scale'] = '0.01,0.01,0.01'; bones.append(b)
root_bone = go('root', [0, 0, 0], children=bones); root_bone['Flags'] = 4
body = go('Body', add([0, 0, 0]), comps=[smr], children=[root_bone] + markers + [brake_on])
wf, wr = 'models/construction/wheels/off_road_30.vmdl', 'models/construction/wheels/off_road_40.vmdl'
wheels = [go('Wheel_FL', add([80.9, 41.8, 15.2]), comps=[mr(wf)]), go('Wheel_FR', add([80.9, -41.8, 15.2]), comps=[mr(wf)]),
          go('Wheel_RL', add([-50.9, 42.0, 20.6]), comps=[mr(wr)]), go('Wheel_RR', add([-50.9, -42.0, 20.6]), comps=[mr(wr)])]
# asiento y ojos del buggy de Facepunch (driver_seat 0,0,-2.36 + sit / eye)
for ch in r['Children']:
    if ch['Name'] == 'Seat': ch['Position'] = V(add([4.5, 14.1, 9.44]))
    if ch['Name'] == 'Eye': ch['Position'] = V(add([-10, 13.7, 48.86]))
r['Children'] = [body] + wheels + r['Children']
os.makedirs(os.path.dirname(dst), exist_ok=True)
open(dst, 'w', encoding='utf-8').write(json.dumps(p, indent=2))
print('ok', dst, shift)
