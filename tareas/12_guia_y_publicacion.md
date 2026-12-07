---
modelo: sonnet
esfuerzo: medium
depende: [02, 10, 11]
toca: [guía para modders (inglés), tools/sbox/publish_workshop.cs, tools/sbox/publish_workshop_generic.cs]
---
> **ALTO:** esta tarea es para **Sonnet** con esfuerzo **medium**. Si tu modelo no es Sonnet, no la ejecutes: díselo
> al usuario y espera (regla en `tareas/README.md`).

# 12: guía para hacer tu auto y publicación de la base

## Objetivo
Que otra persona pueda hacer un auto con la base sin preguntar, y que la base y los autos se publiquen bien.

## Qué hacer
1. **Guía en inglés** "How to make your own NFS Most Wanted style car", a partir de la lista de pasos de la 11 y del
   formato de estadísticas de la 07. Dónde vive (dentro del paquete, en el Workshop, en un `.md`) según la 02.
2. **Publicador**: `tools/sbox/publish_workshop.cs` hoy publica un solo addon (el BMW, ítem 3843708092). Adaptarlo a
   lo que decidió la 02: la base sigue en el ítem 3843708092 con los autos de MW nuestros; un auto de tercero es otro
   ítem que marca la base como requerido (el motor tiene `Storage.Publisher.ChangeDependency`; probar en seco) y no
   sube nada de la base. La base suma el manifiesto común (`entity/mw_base_files.prefab`, de la 05) al de cada auto.
   La guía tiene que decir que quien hospeda necesita la base suscrita y activada (el juego no la instala solo).
   **Antes de correrlo, mirar `Publicar`**: el usuario lo deja en `true`; correrlo solo como prueba en seco
   (`Publicar = false`) salvo que el usuario pida publicar.
3. **Nombre del proyecto y del Workshop** (decidido en la 03 con el usuario): título del `.sbproj` "MW Vehicle Base";
   ítem 3843708092 "MW Vehicle Base - NFS Most Wanted handling" con miniatura de la base (con el BMW). El `.sent` del
   BMW sigue "BMW M3 GTR (NFS Most Wanted)". **No cambian** el `Ident` (`nfsmw___bmw_m3_gtr`), la carpeta del addon ni
   el ítem (el usuario lo confirmó: cambiarlos corta las actualizaciones). Recomendarle al usuario archivar el paquete
   viejo `azx.bmw_m3_gtr` de sbox.game: trae copias de `code/*.csx` con las mismas rutas que la base y, montado junto a
   ella, uno tapa al otro.
   Las pruebas en el juego real del pendiente 19 de BITACORA (lectura por ruta, componente creado en ejecución en red)
   necesitan la base publicada con el formato nuevo: si el usuario no las hizo ya, proponerle hacerlas con la primera
   publicación (o con un ítem de prueba oculto) antes de anunciar la base para autos de terceros.
4. **Textos del Workshop** (BBCode, español e inglés) para la base, con el BMW como auto incluido, y notas de parche
   del cambio de enfoque. Se le pasan al usuario en el chat; los publica él.

## Estado
- [ ] Guía
- [ ] Publicador adaptado (probado en seco)
- [ ] Textos del Workshop y notas de parche entregados
