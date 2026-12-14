# Gran Vía: eres la Muerte — hoja de ruta

Juego incremental en primera persona: eres la Muerte y recorres una Gran Vía llena de gente.
Cada persona que siegas te da **almas**; con ellas mejoras tus poderes hasta que la muerte
se propaga sola por la multitud. Cuanto más avanzas, más se apaga la ciudad: menos luz,
menos ruido, menos gente. El juego termina cuando no queda nadie.

Tono: estilizado, sin sangre ni violencia gráfica. La gente cae, se apaga y se desvanece.

Cada tarea es pequeña y se puede probar en Play antes de pasar a la siguiente.

---

## Fase 0 — Base jugable

- [x] **T1. Vivos y muertos en la simulación.** Componente de estado por peatón. Un muerto se
  detiene, cae o se apaga, se desvanece y desaparece; ya no reaparece en otra ruta. Contador
  de vivos / total. *Prueba:* una tecla de depuración mata a 100 al azar y el contador baja.
- [x] **T2. Jugador en primera persona.** Caminar por la calle siguiendo el relieve (WASD + ratón),
  con la cámara libre actual disponible como modo de depuración.
- [ ] **T3. Segar.** Clic izquierdo: mueren los peatones dentro de un radio donde apuntas.
  Recarga entre golpes y un efecto visual sencillo. *Prueba:* se abre un hueco en la multitud.

## Fase 1 — Bucle incremental

- [ ] **T4. Almas y HUD.** Cada muerte da almas. Interfaz con almas, vivos y % de ciudad apagada.
- [ ] **T5. Datos de mejoras.** ScriptableObject con cada mejora: coste, crecimiento del coste,
  efecto por nivel y requisitos. Estado de progreso separado de los datos.
- [ ] **T6. Árbol de mejoras (Tab).** Primeras mejoras: radio de siega, recarga, almas por muerte,
  golpe crítico, mantener pulsado para segar.

## Fase 2 — La muerte se propaga (el corazón del juego)

- [ ] **T7. Marca de la muerte (contagio).** Quien muere puede marcar a los que tiene cerca
  (usa la rejilla de vecinos que ya existe). Los marcados se vuelven grises, siguen andando
  un tiempo y caen, contagiando a su vez.
- [ ] **T8. Mejoras del contagio.** Probabilidad, radio, tiempo hasta caer, contagios en cadena.
- [ ] **T9. Aura al caminar.** La gente muere sola a tu paso (mejorable en radio y ritmo).
- [ ] **T10. Poder lanzable.** Algo que envías a otra zona y siega por su cuenta durante unos
  segundos (por definir: sombras, cuervos, campanadas…). Recarga, duración, radio.

## Fase 3 — La ciudad se apaga

- [ ] **T11. Atmósfera ligada a los vivos.** Sol, cielo, niebla, saturación y sonido de la calle
  se apagan según el % de población que queda.
- [ ] **T12. Reacción de la gente (opcional).** Pánico o huida cerca de la Muerte o de los caídos.
- [ ] **T13. Final.** Al no quedar nadie: secuencia final y resumen de la partida.

## Fase 4 — Pulido

- [ ] **T14.** Guardar y cargar la partida.
- [ ] **T15.** Audio: ciudad viva, campanadas, silencio final.
- [ ] **T16.** Balance de la economía (curvas de coste y ritmo de la partida).
- [ ] **T17.** Primeros minutos guiados (que el comienzo no sea lento).
- [ ] **T18.** Narrativa ambiental propia: objetos y notas repartidos por la calle.
