# Integración del arte (rama `arte/integracion`)

Rama creada desde `arte-a0-hecho` y fusionadas, en este orden, las etiquetas `arte-b1-hecho` … `arte-b8-hecho`
(sin push). Todas parten de A0 (11ca43a); B2 contiene a B1 y B5 contiene a B4.

| paso | resultado |
|---|---|
| B1 | avance rápido (fast-forward) |
| B2 | avance rápido (contiene B1) |
| B3 | fusión automática sin conflictos (la orden `escena` de `EditorTaskBridge` era idéntica a la de B1) |
| B4 | 1 conflicto: `DevCapture.cs` |
| B5 | fusión automática sin conflictos (contiene B4) |
| B6 | fusión automática sin conflictos |
| B7 | 1 conflicto: `DevCapture.cs` |
| B8 | 1 conflicto: `EditorTaskBridge.cs` |

## Conflictos y cómo se resolvieron

1. **B4 · `Assets/_Project/Scripts/Gameplay/DevCapture.cs`, comentario de cabecera.** HEAD (B2) añadía la
   línea de las órdenes `pasos`/`asustar`; B4, la forma `muestrario DX DY DZ GIRO CABECEO`. Se quedan las dos
   líneas. El código de ambas órdenes se fusionó solo y se comprobó a mano (el caso `muestrario` acepta las dos
   formas: `[DISTANCIA]` de A0 y la de cinco números de B4).
2. **B7 · `DevCapture.cs`, tras el caso `tajo`.** B3 añadía `andar` y `tocar`; B7, `efecto`
   (sombra | aura | lento | pajaro | donde). Se quedan los tres casos, cada uno con su `break`.
3. **B8 · `Assets/_Project/Scripts/Editor/EditorTaskBridge.cs`, caso `escena`.** B1/B3 y B8 añadieron la misma
   orden con un comentario distinto. Se queda la de B8 (el cuerpo es idéntico).

## Archivos de riesgo revisados aunque se fusionaron solos

- `StreetArtPreparer.cs` (B4, B5, B6, B7): el resultado es el de B5 más lo de B6 (suelo y fachada sin
  texturas escaneadas, solo `_Signs`) y lo de B7 (aves y hojas con el shader Bird y color de vértice).
  Coherente.
- `StreetKit.asset`: solo lo tocan B4 y B5 (B5 contiene B4) → se queda el de B5.
- `GranViaCrowd.unity`: solo lo tocan B4 y B5, con el mismo cambio (el muestrario) → el de B5.
- `CityAtmosphere.cs`: solo lo toca B8 (el `OnGUI` del hito). La luz es la de A0, sin cambios en ninguna B.
- `Tools/Shaders/mkshaders.sh`: solo B5 (Foliage opaco y Cull Back).
- `Docs/GuiaDeEstilo.md`: solo B8 (sección 13).
