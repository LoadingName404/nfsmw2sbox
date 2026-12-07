---
modelo: sonnet
esfuerzo: high
depende: [09]
toca: [tools/*.py (arreglos por auto), datos y prefab del segundo auto, BITACORA.md]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **high**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 10: segundo auto de MW completo

## Objetivo
Probar la base con un auto de MW distinto al BMW y arreglar lo que falle por auto. Es la prueba de que la base sirve
para más de un auto.

## Qué hacer
1. Elegir con el usuario el auto (nombres exactos con `python -I tools/vlt_extract.py ... --list-class pvehicle`).
   Conviene uno que se diferencie del BMW en algo que el código trata aparte: turbo, tracción delantera o 4×4, otro
   banco de sonido.
2. Datos con `tools/make_all.py <auto>` (tarea 05), prefab y `.sent` de la 09.
3. Arreglar lo que falle **en las herramientas o en la base**, no a mano en los datos: texturas que faltan, alias de
   nombres, turbo, tracción, sonido. Portar desde el decomp/Ghidra lo que el BMW no ejercitaba (marcar
   `APROXIMACIÓN:` lo que no se pueda).
4. En Play: los dos autos a la vez en la misma escena, cada uno con su manejo, sonido y efectos; sin errores.
5. Revisar el tamaño de lo que se agrega al addon y avisar al usuario. Con ese dato, decidir con el usuario si la base
   trae presets de **solo sonido** de más autos de MW (pendiente de la 03, sección "Sonido" de BITACORA).
6. Probar también un auto con `MWCarDefinition.SoundCar` = el segundo auto y `BaseCar` = el BMW (BMW que suena como el
   otro): es el camino que usará un auto propio para elegir sonido.

## Qué compara el usuario
El auto en s&box contra el mismo auto en MW: velocidad máxima, aceleración, sonido del motor y del turbo, aspecto.

## Estado
- [x] Auto elegido con el usuario: **911 Turbo** (turbo, tracción integral, banco `por_996`, sin nitro).
- [x] Datos y prefab: `make_all.py 911turbo` completo y sin errores; prefab/`.sent` de la 09.
- [x] Arreglos en herramientas/base anotados en BITACORA ("Segundo auto de MW: 911 Turbo"): `make_car_model.py` (capó y espejos como piezas aparte), `make_addon_data.py` (`Seat`/`Eye` corridos por auto, `--reseat`, nombre).
- [x] Dos autos a la vez en Play (BMW + 911, cada uno con su manejo, sonido y turbo; sin errores). Medidas de aceleración en BITACORA.
- [x] Paso 6: BMW con `SoundCar = "911turbo"` (y sin `Sound`/`SoundModules` propios) suena como el 911. Con los del prefab del BMW puestos, `SoundCar` no se usa.
- [x] Tamaño medido y avisado: ≈ 4 MB por auto nuevo; ≈ 1,3 MB un preset de solo sonido.
- [ ] **Decisión del usuario:** ¿la base trae presets de solo sonido de más autos de MW? (`make_all.py --solo-sonido` sigue sin implementar.)
- [ ] **Lo prueba el usuario en el juego:** velocidad máxima y aceleración, sonido del motor y del turbo y aspecto del 911 contra MW; alerón (¿de serie lleva?); personaje sentado (Seat/Eye).
