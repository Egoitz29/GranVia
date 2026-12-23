# El peatón

Un único señor de traje azul, corbata roja y bombín, repetido 20.000 veces: **todos son iguales**, solo cambia la estatura.

Se hace con tres guiones de Blender (probado con 5.3 y el complemento MPFB 2.0.18):

```
blender -b --python 1_personaje.py -- CARPETA
blender -b --python 2_textura.py   -- CARPETA
blender -b --python 3_exportar.py  -- CARPETA C:/GranVia
```

`CARPETA/data/` contiene los paquetes de MakeHuman descomprimidos (clothes, skins, eyes, eyebrows...). No están en el repositorio.

1. **Personaje**: cuerpo, traje, zapatos, pose en T y bombín (modelado en el propio guion).
2. **Textura**: colores del traje (constantes `SUIT`, `TIE`... al principio), pelo, sombras y un solo atlas de 2048.
3. **Exportar**: niveles `Cerca`, `Medio` y `Lejos`, el cuerpo del muerto (`Muerto`, sin sombrero) y el `Sombrero` suelto; pasa el
   andar y las tres muertes de `Art/Characters` a su esqueleto y escribe los FBX en `Art/Characters/Peaton`.

Este peatón ya no sale en el juego y no tiene menú en Unity. Sus FBX se conservan porque los scripts de `PeatonVario` sacan de ellos el
esqueleto y las animaciones. Los FBX originales de Mixamo que lee el paso 3 (`Walking.fbx` y las tres muertes) se borraron: están en el historial de git.

## Origen

Comunidad de MakeHuman, licencia CC0: `toigo_male_suit_3` (MRT), `shoes02`, `eyebrow001`, `low-poly` (ojos) y
`middleage_caucasian_male` (piel). El bombín, el pelo y los colores son nuestros. Las animaciones son las de Mixamo que ya tenía el proyecto.
