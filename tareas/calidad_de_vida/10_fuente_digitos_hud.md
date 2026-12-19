---
modelo: sonnet
esfuerzo: medium
depende: []
toca: [Assets/code/MWHud.csx, Assets/fonts/ (nueva), tools/make_addon_data.py (si hay que listar la fuente para publicar)]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# Calidad de vida 10: fuente de dígitos LCD en el HUD

## Pedido (usuario, 2026-12-19)
Los números del HUD (velocidad y la marcha, junto a la N y la R) tienen que verse con una fuente de **dígitos
digitales** (estilo LCD de 7 segmentos), como en MW. Se pensó en sacarla del juego, pero **vale buscar una en internet**.

## Lo que se sabe
- `MWHud.csx` lo anota como `APROXIMACIÓN:`: la fuente del juego `TAC_NUMBERS.ffn` (formato de fuente de FEng) no está
  portada; los textos son `Label` con la fuente del motor en negrita y altura `DigitFontSize` (28). Los dígitos de
  velocidad ya van uno por celda (`ExpandCells`, `DigitAdvance` = 17) para que calcen con los "8" de fondo del `.fng`.
- **Elegir fuente de internet (recomendado):** una con licencia libre que permita incluirla en el addon y en el
  repositorio público, p. ej. **DSEG7** (licencia SIL OFL 1.1, de 7 segmentos, con variante "Classic" y el "8" de fondo
  que encaja con el HUD de MW). Guardar la licencia junto a la fuente (`Assets/fonts/OFL.txt`) y nombrarla en el
  README del repositorio. **Descargar algo es una acción a confirmar con el usuario** (nombre, origen, tamaño) antes de
  hacerlo.
- Sacarla del juego queda como alternativa (convertir `TAC_NUMBERS.ffn` a una tira de imágenes por dígito con una
  herramienta en `tools/`): sería dato del juego, **no se versiona** (`.gitignore`) y hay que leer el formato `.ffn`.

## Qué hacer
1. Proponer la fuente al usuario y, con su visto bueno, descargarla a `Assets/fonts/` con su licencia.
2. Ver cómo carga s&box una fuente propia en la UI por código (`font-family` en `Style.Set` con el nombre de la
   fuente; ¿hace falta que el `.ttf` esté en una carpeta concreta o listado en `MWAddonFiles` para que se publique?).
   Probar que también aparezca en Sandbox con el addon publicado (prueba en seco del publicador: que la fuente esté
   en la lista de archivos).
3. Aplicarla a `TAC_NUMBERS` (dígitos de velocidad) y a la marcha (`3rdPersonGear`: números, N y R); ajustar
   `DigitFontSize` / `DigitAdvance` para que calce con los "8" de fondo. Quitar la `APROXIMACIÓN:` de la fuente.
4. Capturas del HUD antes/después, en marchas N, R y 1-6 y a 0, 88 y 300 km/h.

## Estado
- [x] Anotado (2026-12-19)
- [ ] Fuente elegida y aprobada por el usuario (descarga)
- [ ] Cargada en la UI y publicada con el addon
- [ ] Capturas antes/después
- [ ] Probado por el usuario
