---
modelo: opus
esfuerzo: high
depende: [01, 03]
toca: [herramienta nueva de vinilos, componente de pintura (03)]
---
> **ALTO:** esta tarea es para **Opus** con esfuerzo **high**. Si tu modelo no es Opus, no la ejecutes: díselo al
> usuario y espera (regla en `tareas/README.md`).

# Tuneo 07: vinilos y calcomanías (opcional)

Lee `tareas/tuneo/README.md` y lo que la 01 encontró sobre vinilos. **Hacerla solo si el usuario la pide** después
de las demás.

## Objetivo
Los vinilos de MW (y calcomanías, si aplica) elegibles con C, como en el juego.

## Qué hacer
1. Leer el formato de los vinilos (`VINYLS.BIN` u otro según la 01) y cómo el juego los proyecta sobre la carrocería
   (capas, colores por capa, máscara). Decomp/Ghidra.
2. Decidir con el usuario cuántos vinilos y dónde viven (son compartidos entre autos: ¿addon aparte?), midiendo el
   tamaño.
3. Componer el vinilo sobre la pintura (textura dinámica o material por capas, según lo que permita `.csx`: ver
   `MWHudMulti` para texturas dinámicas).
4. Red y guardado como la pintura (03).

## Estado
- [ ] Formato entendido
- [ ] Decisión de alcance con el usuario
- [ ] Vinilo aplicado y sincronizado
