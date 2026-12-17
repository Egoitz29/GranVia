# Rehacer el arte del juego: tareas para chats independientes

Cada bloque de abajo es un prompt para pegar tal cual en un chat nuevo. Están pensados para que cada chat lea
solo lo que necesita y no recorra todo el proyecto.

## Orden

```
A0  Guía de estilo + base técnica     ← primero, sola. Todo lo demás depende de ella.
      │
      ├── B1  Peatón: modelo y rig  ──► B2  Peatón: animaciones y horneado
      ├── B3  Mano de la Muerte + armas (y sus animaciones)
      ├── B4  Mobiliario pequeño  ──► B5  Piezas grandes y árboles
      ├── B6  Edificios, suelo y cielo
      ├── B7  Efectos (sangre, sombra, aura, pájaros, armas)
      └── B8  HUD y textos en pantalla
      │
C9  Luz, postproceso y pasada final de cohesión   ← al final, con todo fusionado.
```

- Las B se pueden lanzar a la vez **salvo** B2 (espera a B1) y B5 (espera a B4).
- **Unity no abre dos veces la misma carpeta.** Si lanzas varias B a la vez, cada chat debe ir en su propio
  worktree (sesión nueva con worktree en la app) y abrir su propio Unity sobre él, o bien hacer en paralelo solo la
  parte de Blender y comprobar en Unity por turnos.
- Cada chat trabaja en una rama `arte/<código>` creada desde `feature/crowd-simulation` y hace commit al acabar.
  Fusiona en este orden: A0 → B1 → B2 → B3 → B4 → B5 → B6 → B7 → B8 → C9.

---

## A0 · Guía de estilo y base técnica

```
Proyecto Unity 6 (URP) en C:\UnityProjects\GranVia: «Gran Vía: eres la Muerte», un incremental en primera
persona. Lee Docs/HojaDeRuta.md (solo la cabecera y T6c) para entender el juego.

Vamos a rehacer desde cero todo el arte 3D en otros chats. Tu tarea es dejarles la base común para que todo
encaje. No rehagas modelos.

1. Referencias. Abre en el navegador integrado estas páginas de Steam y mira sus capturas y tráileres:
   - https://store.steampowered.com/app/5138990/Unharvest/
   - https://store.steampowered.com/app/3244220/A_Game_About_Digging_A_Hole/
   - https://store.steampowered.com/app/5427110/Lost_Bitcoin/
   - https://store.steampowered.com/app/4369130/Chop_Chop_Inc/
   Saca lo que comparten: low poly estilizado y limpio, formas gruesas y legibles, biseles marcados, color plano o
   casi plano con degradados suaves, siluetas claras y poco ruido de textura. No copies ningún asset, nombre ni
   diseño concreto.
2. Lo que ya tiene el estilo que queremos (mira el código, y captúralo con el sistema de capturas descrito en
   T6c, DevCapture): el árbol de habilidades (Assets/_Project/Scripts/Gameplay/Upgrades/Tree/*: hueso, tinta,
   pergamino, oro, brasa) y la tinta negra que sueltan los muertos y absorbe la mano
   (Assets/_Project/Scripts/Gameplay/SoulCollectFx.cs). El juego no tiene que ser oscuro, pero sí llevar ese toque
   de tinta, hueso y ocultismo encima de una ciudad cálida y estilizada.
3. Escribe Docs/GuiaDeEstilo.md, corta y concreta:
   - paleta en hex: ciudad de día, ciudad apagándose, la Muerte (hueso, tinta, oro, brasa), gente;
   - proporciones (personajes chatos y cabezones o no, grosor de patas y barandillas…), presupuesto de triángulos
     por tipo de objeto y por LOD, tamaño de bisel, si se suavizan normales;
   - cómo se colorea: atlas de paleta (una textura pequeña de colores) en vez de texturas pintadas, sí o no;
     rugosidad y metalicidad;
   - contorno/tinta: si se usa, cómo (borde en shader, casco invertido o postproceso) y en qué objetos;
   - reglas de exportación: escala, ejes, nombres, LOD0/1/2, carpeta destino.
4. Base técnica compartida:
   - Tools/Blender/estilo.py: módulo que importen los demás scripts de Blender con la paleta, el material
     estándar, biselado, normales, generación de LOD y exportación FBX con los ajustes de la guía.
   - El shader común de la ciudad (Assets/_Project/Shaders/City/CityCore.hlsl y CityPasses.hlsl; las fuentes
     están en Tools/Shaders/City y se generan con Tools/Shaders/mkshaders.sh) ajustado a la guía: sombreado
     escalonado suave o lo que decidas, y el contorno si lo hay. Que el resto de shaders de la ciudad lo usen.
   - Un primer ajuste de luz y postproceso (CityAtmosphere.cs y el Volume Profile) para que los demás chats vean
     sus modelos con la luz final. El pulido de luz llega al final (C9), aquí solo lo básico.
   - Un modelo de muestra (un bolardo, por ejemplo) hecho con estilo.py y colocado en escena, como prueba.
5. Captura antes y después con DevCapture y guárdalas en Docs/Estilo/.
Commit en la rama arte/a0.
```

---

## B1 · Peatón: modelo y rig

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee primero Docs/GuiaDeEstilo.md y Tools/Blender/estilo.py:
mandan sobre cualquier decisión de estilo. Lee Tools/Blender/Peaton/README.md para saber cómo se hace hoy el
peatón (MakeHuman + Mixamo). Queremos tirarlo entero y hacerlo de cero.

Tarea: un peatón nuevo modelado por script en Blender (sin MakeHuman), con el estilo de la guía.
- Sigue siendo un único personaje repetido 20.000 veces (traje, corbata, bombín), así que tiene que leerse bien
  de lejos y desde arriba; la silueta manda.
- LOD Cerca, Medio y Lejos dentro del presupuesto de la guía, el cuerpo del muerto (sin sombrero) y el sombrero
  suelto, igual que ahora.
- Esqueleto propio y limpio, compatible con lo que esperan CrowdVatBaker.cs y CrowdRagdollBuilder.cs
  (Assets/_Project/Scripts/Editor/Animation). Si cambias nombres de huesos, actualiza esos scripts.
- Borra los scripts y FBX antiguos de Tools/Blender/Peaton y Art/Characters/Peaton, y también
  Art/Characters/{Dying,Falling Back Death,Remy,Two Handed Sword Death,Walking}.fbx si ya nada los usa.
- Deja una pose de prueba y una animación de andar provisional para que el horneado funcione; las animaciones
  buenas las hace B2.
- Actualiza el README del peatón. Comprueba en Play con DevCapture (de cerca y en vista aérea).
Commit en la rama arte/b1.
```

## B2 · Peatón: animaciones y horneado

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md y Tools/Blender/Peaton/README.md. El
peatón y su esqueleto ya están hechos (tarea B1). Ahora tocan sus animaciones, hechas por script en Blender y sin
Mixamo:
- andar, en ciclo perfecto, con algo de personalidad (balanceo, bombín que acompaña); dos o tres variantes de
  ritmo si caben en el horneado;
- tres muertes estilizadas (encogerse y caer, desplomarse hacia atrás, de rodillas), cortas y legibles;
- lo que más ayude a la escena (un reposo, un respingo al ver morir a alguien), si el sistema lo admite.
Hornea las VAT con el flujo actual (Tools > Gran Vía > Preparar el peatón; CrowdVatBaker, CrowdVatAutoBake),
rehaz el ragdoll y borra los assets horneados antiguos de Art/Baked que ya no se usen. Comprueba en Play con
DevCapture que no hay pies que patinan, saltos al repetir el ciclo ni mallas rotas en los tres LOD.
Commit en la rama arte/b2.
```

## B3 · Mano de la Muerte y armas

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md y Tools/Blender/estilo.py.
Rehaz desde cero la mano de la Muerte en primera persona y las armas, con sus animaciones:
- Tools/Blender/create_death_arm.py → Assets/_Project/Resources/DeathArm/DeathArm.fbx (lo usa DeathArmView.cs);
- Tools/Blender/create_arsenal.py → Assets/_Project/Resources/Arsenal/Arsenal.fbx (WeaponView.cs, WeaponSurface.cs,
  WeaponSurface.shader). Lee la cabecera de los dos scripts para ver piezas, nombres y ejes que espera el código.
Es lo que el jugador ve todo el rato: hueso estilizado, manga de tela oscura con caída, tinta. Debe sentirse de la
misma familia que el árbol de habilidades.
- Animaciones de la mano (reposo con respiración, andar, tocar con el dedo con su evento de muerte) más vivas y
  con anticipación y rebote. Retoques de animación por código de las armas en WeaponView.cs si hace falta.
- Mantén nombres de nodos y eventos o actualiza el código que los usa. Borra DeathArm.blend y los restos viejos.
Comprueba en Play con DevCapture cada arma en reposo, andando y atacando. Commit en la rama arte/b3.
```

## B4 · Mobiliario urbano pequeño

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md y Tools/Blender/estilo.py.
Hoy la calle mezcla modelos escaneados de Poly Haven con piezas propias (Tools/Blender/City/models.py,
Assets/_Project/Art/City, Assets/_Project/Resources/StreetKit.asset, menú «Gran Vía > Preparar el arte de la
calle» en StreetArtPreparer.cs). Lo escaneado no casa con el estilo: se tira todo y se hace de cero.
Tu parte: banco, bolardo, papelera, farola, jardinera, caja de servicios, sombrilla, terraza (mesa y sillas) y
carrito del café.
- Crea Tools/Blender/City/props.py (sobre estilo.py) que genere y exporte cada pieza con sus LOD. Deja la
  estructura lista para que otro chat añada después las piezas grandes en su propio script.
- Sustituye los FBX, materiales y prefabs de esas piezas en Art/City y actualiza StreetKit.asset. Borra lo que
  quede sin uso (incluido descargar_polyhaven.py y tex.py si ya no hacen falta) y actualiza Art/City/CREDITOS.md.
- Respeta tamaños y huellas de colisión que usa StreetDresser.cs para que la gente siga rodeándolas.
Comprueba con DevCapture a pie de calle y desde arriba. Commit en la rama arte/b4.
```

## B5 · Piezas grandes y árboles

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md, Tools/Blender/estilo.py y
Tools/Blender/City/props.py (lo dejó la tarea B4; síguelo como patrón).
Rehaz desde cero: quiosco, marquesina de autobús, boca de metro, fuente de la plaza, monumento ecuestre y los tres
árboles (TreeA/B/C y su shader de follaje Assets/_Project/Shaders/City/Foliage.shader, con el viento).
- Crea Tools/Blender/City/landmarks.py. Son las piezas que dan identidad a la Gran Vía: que se reconozcan como
  madrileñas sin copiar ningún monumento real.
- Copas de árbol en volúmenes estilizados y legibles, no tarjetas de hojas ruidosas.
- Sustituye FBX, materiales y prefabs en Art/City, actualiza StreetKit.asset, borra models.py y lo que ya no se
  use, y actualiza CREDITOS.md. Respeta las huellas de StreetDresser.cs.
Comprueba con DevCapture. Commit en la rama arte/b5.
```

## B6 · Edificios, suelo y cielo

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md.
Los edificios y la calle son procedurales: Assets/_Project/Scripts/Environment/{BuildingGenerator,CityBlocks,
CityMesh,StreetGeometryBuilder}.cs, shaders Facade, StreetGround y CitySky en Assets/_Project/Shaders/City (fuentes
en Tools/Shaders/City, se generan con mkshaders.sh) y rótulos con Tools/Blender/City/rotulos.ps1.
Rehaz su aspecto desde cero con el estilo de la guía:
- fachadas con volumen (cornisas, balcones, miradores, cúpulas y remates de esquina al estilo Gran Vía, simplificados
  y gruesos), ventanas legibles que se encienden y se apagan con la ciudad;
- suelo, aceras, bordillos y rampas con color plano y juntas limpias, sin texturas escaneadas;
- cielo con degradado pintado que acompañe el paso del día a la medianoche (CityState / % de ciudad apagada).
No toques WalkableSurfaceBaker ni el perfil de alturas: la gente tiene que seguir caminando igual.
Comprueba con DevCapture de día, a media partida y casi al final. Commit en la rama arte/b6.
```

## B7 · Efectos

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md.
La referencia de estilo es SoulCollectFx.cs (tinta negra que sale del muerto y vuela a la mano): no lo cambies salvo
para que encaje con lo demás. Rehaz el resto para que sea de la misma familia:
- manchas de sangre (BloodStains.cs, Resources/Blood/BloodStain.shader),
- la Sombra lanzable (ShadowPower.cs) y el aura (DeathAura.cs),
- efectos de las armas y la granada (WeaponEffects.cs, Resources/Arsenal/WeaponFx.shader, GrenadeProjectile.cs),
- pájaros y hojas (CityLife.cs, Shaders/City/Bird.shader, material LeafParticle).
Formas de tinta, humo pintado, pocas partículas pero bien animadas. Comprueba con DevCapture (comandos kill, etc.).
Commit en la rama arte/b7.
```

## B8 · HUD y textos en pantalla

```
Proyecto Unity en C:\UnityProjects\GranVia. Lee Docs/GuiaDeEstilo.md.
El árbol de habilidades (Assets/_Project/Scripts/Gameplay/Upgrades/Tree/*) es la referencia de calidad y estilo de
la interfaz: atlas dibujado por código, GL en un solo lote, hueso, tinta, pergamino y oro. Lleva el resto de la
interfaz a ese nivel reutilizando su atlas y su forma de dibujar: GameHud.cs, ArsenalHud.cs, la tarjeta de encargos
de DeathList.cs, TitleCard.cs, GameEnding.cs y las fuentes de GameFonts.cs. No cambies la lógica del juego.
Comprueba con DevCapture. Commit en la rama arte/b8.
```

---

## C9 · Luz, postproceso y pasada final

```
Proyecto Unity en C:\UnityProjects\GranVia. Ya están fusionadas todas las tareas de arte (ver Docs/TareasArte.md).
Lee Docs/GuiaDeEstilo.md.
1. Luz y postproceso definitivos: CityAtmosphere.cs, CityLights.cs, el Volume Profile, niebla y sombras, y la
   transición de la ciudad viva y soleada a la medianoche apagada.
2. Pasada de cohesión: recorre la partida con DevCapture (inicio, 25 %, 50 %, 90 %, árbol abierto, cada arma) y
   arregla lo que no case: colores fuera de paleta, objetos más detallados o más pobres que su entorno, escalas,
   contornos que falten, LOD que salten.
3. Rendimiento: con 20.000 peatones tiene que ir igual o mejor que antes.
4. Borra assets huérfanos (materiales, texturas y FBX que ya nada usa) y actualiza el README.
Deja capturas finales en Docs/Estilo/final/. Commit en la rama arte/c9.
```
