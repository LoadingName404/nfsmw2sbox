---
modelo: opus
esfuerzo: high
depende: []
toca: [BITACORA.md]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# 02: cómo se reparte la base entre paquetes de s&box

## Objetivo
Decidir, con pruebas y no suposiciones, cómo se distribuye la base: un addon "base" con el código y el BMW, y cada
auto nuevo como addon aparte que **usa** el código de la base (como simfphys), o algo distinto si s&box no lo permite.
Es la decisión de la que cuelga todo lo demás.

## Preguntas a responder
1. ¿Un addon de Sandbox puede depender de otro addon (no del juego)? Mirar `.sbproj` (`PackageReferences`,
   `ParentPackage`), `Project.Config`, cómo el menú de Sandbox monta un `.sent` de otro paquete y si arrastra sus
   dependencias. Código del motor: `sbox-public` (si hace falta leerlo, buscar en GitHub; no clonar sin preguntar) y
   la carpeta instalada del juego.
2. Si dos paquetes publican los mismos `.csx` (mismas clases), ¿qué pasa al aparecer los dos autos en una partida?
   ¿Chocan, gana uno, se duplican tipos? Esto decide si "copiar los componentes a tu addon" es viable.
3. ¿Cómo lo resolvió Junior? `C:/Users/Junior/...` no está en esta PC, pero su addon publicado sí:
   `C:\Program Files (x86)\Steam\steamapps\workshop\content\590830\3848484778\` (solo leer, no copiar código).
4. Los datos por ruta (`MWData.Text`, `ScriptResource`, `MWAddonFiles`): ¿un auto de otro paquete puede leer
   archivos de la base, y la base archivos del auto?
5. Versionado: si la base se actualiza, ¿se rompen los autos de otros? ¿Cómo se avisa?

## Cómo probar
- En el editor se puede simular con dos proyectos locales, pero lo que cuenta es el juego real. Si hace falta subir
  un paquete de prueba, **pedírselo al usuario** (oculto, a la organización), nunca publicar.
- Anotar en `00_COMUN.md` lo nuevo que se descubra de Breen o del empaquetado.

## Resultado
Una sección **"Base de vehículos: distribución"** en `BITACORA.md` con: la opción elegida (y las descartadas con su
motivo), qué va en el paquete base, qué va en el paquete de cada auto, y los riesgos. Si la respuesta cambia lo que
dicen las tareas 03–12, actualizarlas (solo su texto).

## Estado
- [x] Preguntas 1–5 respondidas con evidencia del motor (2026-12-06, BITACORA "Base de vehículos: distribución"),
  salvo la mitad de la 2 (rutas distintas con la misma clase): sin probar, bloqueado por permisos en el editor.
- [x] Decisión escrita en BITACORA: addon base con código + autos de MW; autos de terceros en addons aparte sin código
  de la base. Tareas 03, 05 y 12 ajustadas; `00_COMUN.md` con las notas de empaquetado.
- [ ] Prueba con dos `.csx` que declaran la misma clase (con permiso del usuario).
- [x] Addon de prueba armado: `nfsmw_handling_addon/mwtest_rx8/` (`tools/make_test_rx8_addon.py`), manejo del RX-8 con
  modelo y sonido del BMW leídos de la base.
- [x] Prueba en el juego real con `mwtest_rx8` (2026-12-06): sin la base aparece el aviso sobre el auto; con la base,
  el BMW con las estadísticas del RX-8.
- [ ] Falta: un segundo jugador entrando y los dos autos a la vez.
