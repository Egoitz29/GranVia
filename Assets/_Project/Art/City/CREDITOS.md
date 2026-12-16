# Arte de la calle: de dónde sale

**Todo es propio**, hecho desde cero con scripts sobre `Tools/Blender/estilo.py` (Docs/GuiaDeEstilo.md). No queda
ningún asset descargado ni escaneado: el color sale del atlas de la paleta (`Art/Estilo/Paleta.png`) o lo pintan
los shaders de la ciudad.

- `Tools/Blender/City/props.py` (tarea B4): banco, bolardo, papelera, farola, jardinera, caja de servicios,
  sombrilla, terraza y carrito del café.
- `Tools/Blender/City/landmarks.py` (tarea B5): quiosco de prensa, marquesina del autobús, boca de metro, fuente
  de la plaza, monumento ecuestre y los tres árboles (ArbolA, ArbolB, ArbolC). Son piezas inventadas: evocan
  Madrid sin copiar ningún monumento, quiosco ni marca reales.
- Edificios, suelo y cielo (tarea B6): procedurales (`BuildingGenerator`, `CityMesh`, shaders `Facade`,
  `StreetGround` y `CitySky`), sin texturas. Las texturas escaneadas de Poly Haven que usaban antes se borraron
  en la pasada final (C9).
- Rótulos (`Tools/Blender/City/rotulos.ps1` → `Textures/Signs_Color.png`): comercios inventados.

Se rehace con los scripts de `Tools/Blender/City` y el menú **Gran Vía > Preparar el arte de la calle**.
