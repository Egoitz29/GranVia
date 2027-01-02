// La motosierra, sintetizada desde cero. Uso: node Tools/Sonido/motosierra.js
// El motor son tres bucles (ralentí, medio gas y a fondo) que el juego funde según las vueltas (ChainsawSound): cada uno es una ristra
// de explosiones, ninguna igual, que pasan por un escape de tonos fijos. Encima, la cadena y el mordisco. Aparte: los tirones
// de la cuerda, la calada y los cortes. Las explosiones por segundo de cada bucle (HZ) están también en ChainsawSound.
const path = require("path");
const { R, TAU, random, band, low, high, stereo, strike, street, save, ARSENAL } = require("./taller.js");
const out = (name, ch, loop) => save(path.join(ARSENAL, "Chainsaw", name + ".wav"), ch, loop ? 0.85 : 0.92, loop);
const vary = seed => { const r = random(seed); return (mid, by) => mid * (1 + by * (2 * r() - 1)); };
const HZ = { idle: 42, mid: 80, full: 142 };

/** Un filtro que ya viene girando: da una vuelta al bucle en vacío y devuelve la segunda, así el final casa con el principio. */
const around = (n, step) => { const o = new Float32Array(n); for (let pass = 0; pass < 2; pass++) for (let i = 0; i < n; i++) o[i] = step(i); return o; };

/** Las explosiones: [segundo, fuerza, lo que dura]. Las pone en <n> muestras (con <loop>, lo que se sale por el final entra por el principio). */
function exhaust(n, pulses, seed, loop) {
  const e = new Float32Array(n), air = new Float32Array(n), r = random(seed);
  for (const [at, force, width] of pulses) {
    const from = Math.round(at * R), len = Math.round(width * 7 * R);
    for (let k = 0; k < len; k++) {
      let i = from + k; if (i >= n) { if (!loop) break; i %= n; }
      const t = k / R / width, push = (1 - Math.exp(-t * 7)) * (Math.exp(-t * 1.5) - 0.42 * Math.exp(-t * 0.62)); // Abre la lumbrera, empuja y luego chupa.
      e[i] += force * push * 2; air[i] += force * Math.exp(-t * 1.9) * (2 * r() - 1);
    }
  }
  return { e, air };
}

/** El escape y el motor alrededor de esas explosiones. */
function engine(n, pulses, o) {
  const { e, air } = exhaust(n, pulses, o.seed, o.loop), run = o.loop ? around : (m, step) => Float32Array.from({ length: m }, (_, i) => step(i));
  const pipe = [[165, 1.6, 0.8], [385, 3, 1.5], [790, 3.5, 2.6], [1480, 3.5, 4], [2650, 3, 4.2]].map(([hz, q, g]) => ({ hz, q, g, f: band() }));
  const body = low(), hiss = band(), cut = low(), dc = high();
  const mono = run(n, i => {
    let y = body(e[i], 900) * 0.3;
    for (const p of pipe) y += p.f(e[i] + air[i] * o.air, p.hz, p.q) * p.g * (p.hz > 1000 ? o.rasp : 1);
    y += hiss(air[i], 4700, 0.7) * o.hiss * 2.2;
    return dc(Math.tanh(cut(y, o.top) * o.drive), 38);
  });
  // Ancho: lo que devuelve la carcasa, distinto a cada lado y muy pronto.
  const wide = [[0.0031, 0.0113], [0.0047, 0.0089]], ch = wide.map(([a, b]) => { const f = low(), A = Math.round(a * R), B = Math.round(b * R), at = i => i >= 0 ? mono[i] : o.loop ? mono[i + n] : 0;
    return run(n, i => mono[i] + f(at(i - A) * 0.3 - at(i - B) * 0.24, 2600)); });
  return ch;
}

/** Cuándo cae cada explosión en un bucle: <beats> en <seconds>, con el pulso y la fuerza de un dos tiempos. */
function beats(seconds, hz, o) {
  const count = Math.round(seconds * hz), r = random(o.seed + 1), list = []; let drift = 0;
  for (let i = 0; i < count; i++) {
    drift = drift * 0.8 + (2 * r() - 1) * o.jitter; // Va y viene: una llega tarde y la siguiente la sigue.
    const four = o.four * (i & 1 ? -1 : 1) * (0.5 + 0.5 * Math.sin(TAU * 3 * i / count)); // A ratos falla una de cada dos («cuatro tiempos»).
    let force = 1 - o.loose * r() + four; if (r() < o.miss) force *= 0.25;
    list.push([((i + drift + 1) % count) / hz, force, o.width * (0.88 + 0.24 * r())]);
  }
  return list;
}
function loop(name, seconds, hz, o) {
  const count = Math.round(seconds * hz), n = Math.round(count / hz * R), ch = engine(n, beats(seconds, hz, o), { ...o, loop: true });
  if (o.clatter) { // Al ralentí se oye el hierro: el embrague suelto y la cadena que tirita.
    const r = random(o.seed + 9), pad = stereo(n / R + 0.2);
    for (let i = 0; i < count; i++) if (r() < 0.8) { const at = (i + 0.3 + 0.25 * r()) / hz, g = o.clatter * (0.3 + 0.7 * r()), k = 0.94 + 0.12 * r(); strike(pad, at, [[2280 * k, 260, 1], [3650 * k, 330, 0.8], [5900 * k, 420, 0.5]], g, 0.6 * r() - 0.2); }
    ch.forEach((c, s) => { for (let i = 0; i < pad[s].length; i++) c[i % n] += pad[s][i]; });
  }
  return out(name, ch, true);
}

/** La cadena: eslabones que pasan (unos 210 por segundo), ninguno igual, rozando la espada y haciendo cantar el acero. */
function chain() {
  const hz = 210, seconds = 2, n = seconds * R, count = hz * seconds, r = random(61), hitL = new Float32Array(n), hitR = new Float32Array(n), env = new Float32Array(n);
  for (let i = 0; i < count; i++) { const from = Math.round((i + 0.22 * (r() - 0.5) + 1) / hz * R), g = (i % 3 ? 0.6 : 1) * (0.55 + 0.45 * r()), side = 0.35 * r();
    for (let k = 0; k < 420; k++) { const j = (from + k) % n, v = g * Math.exp(-k / 75); env[j] += v; const x = (2 * r() - 1) * v; hitL[j] += x * (1 - side); hitR[j] += x * (0.65 + side); } }
  const ch = [hitL, hitR].map((h, s) => { const rs = random(70 + s), steel = [[1390, 16], [2270, 18], [3120, 20], [4460, 20], [6230, 16]].map(([f, q]) => [f * (1 + 0.012 * s), q, band()]), a = band(), b = band(), c = high();
    const wind = new Float32Array(n).map(() => 2 * rs() - 1);
    return around(n, i => { let y = a(h[i], 3300, 0.8) * 1.3 + b(wind[i], 5200, 0.9) * (0.1 + 0.2 * env[i]); for (const [f, q, m] of steel) y += m(h[i], f, q) * 1.5; return Math.tanh(c(y, 700) * 1.4); }); });
  return out("ChainsawChain", ch, true);
}

/** Mordiendo: los dientes arrancan a tirones; ruido ronco y mojado, con crujidos sueltos. */
function bite() {
  const hz = 64, seconds = 2, n = seconds * R, count = hz * seconds, r = random(81), tear = new Float32Array(n), snap = new Float32Array(n);
  for (let i = 0; i < count; i++) { const from = Math.round((i + 0.5 * (r() - 0.5) + 1) / hz * R), g = 0.35 + 0.65 * r(), len = 300 + 420 * r();
    for (let k = 0; k < len * 4; k++) tear[(from + k) % n] += g * Math.min(1, k / 50) * Math.exp(-k / len);
    if (r() < 0.2) { const g2 = 0.5 + 0.5 * r(), at = from + Math.round(200 * r()); for (let k = 0; k < 260; k++) snap[(at + k) % n] += g2 * (2 * r() - 1) * Math.exp(-k / 38); } }
  const ch = [0, 1].map(s => { const rs = random(90 + s), noise = new Float32Array(n).map(() => 2 * rs() - 1), a = band(), b = band(), c = band(), d = band(), e = band();
    return around(n, i => { const x = noise[i] * tear[i], wet = 620 + 380 * tear[i]; return Math.tanh((a(x, 210, 1.2) * 2.1 + b(x, wet, 2.2) * 2 + c(x, 1650, 1.2) * 0.8 + d(snap[i], 1250, 2.5) * 2.2 + e(snap[i], 2900, 3) * 1.2) * 1.5); }); });
  return out("ChainsawBite", ch, true);
}

/** Un corte: la cadena entra (golpe sordo), desgarra a tirones, parte el hueso y salpica. */
function cut(k) {
  const v = vary(3100 + k * 29), ch = stereo(0.62), n = ch[0].length, r = random(110 + k), rate = v(78, 0.12), deep = v(74, 0.08), long = v(9.5, 0.15), thud = low();
  const s = [0, 1].map(i => ({ r: random(130 + k * 3 + i), a: band(), b: band(), c: band() })), low1 = v(330, 0.12), mid = v(980, 0.15);
  for (let i = 0; i < n; i++) {
    const t = i / R, tooth = Math.pow(1 - ((t * rate * (1 - 0.5 * t)) % 1), 2.2), pull = Math.min(1, t * 130) * Math.exp(-t * long), tear = pull * (0.25 + 0.95 * tooth);
    const hit = Math.sin(TAU * (deep * t + 1.4 * (1 - Math.exp(-t * 45)))) * Math.exp(-t * 19) * Math.min(1, t * 600) * 0.6 + thud(2 * r() - 1, 480) * Math.exp(-t * 34) * 2.6;
    s.forEach((c, side) => { const x = 2 * c.r() - 1; ch[side][i] = Math.tanh((hit + (c.a(x, low1, 1.3) * 3.4 + c.b(x, mid + 900 * pull * tooth, 1.6) * 3.4 + c.c(x, 3100, 1) * 1.6 * pull) * tear) * 1.5); });
  }
  for (let i = 0; i < 4; i++) { const g = 0.34 - 0.06 * i, hz = v(1150 + 260 * i, 0.15); strike(ch, 0.012 + 0.016 * i + 0.014 * r(), [[hz, 260, 1], [hz * 1.73, 330, 0.8], [hz * 2.9, 420, 0.4]], g, 0.5 * r() - 0.25); } // El hueso.
  for (let i = 0; i < 9; i++) { // Gotas y trozos: un soplo corto que baja de tono.
    const at = 0.14 + 0.36 * r(), from = Math.round(at * R), f = band(), hz = 700 + 1300 * r(), g = (0.5 + 0.5 * r()) * 0.55 * Math.exp(-(at - 0.14) * 4), pan = 0.3 + 0.4 * r();
    for (let j = 0; j < 1400 && from + j < n; j++) { const y = f(2 * r() - 1, hz * (1 - 0.35 * j / 1400), 4) * Math.exp(-j / 260) * Math.min(1, j / 40) * g; ch[0][from + j] += y * (1 - pan) * 2; ch[1][from + j] += y * pan * 2; } }
  const echo = street(ch, { time: 0.4, dark: 2400, size: 0.5, seed: k }); ch.forEach((c, s) => { for (let i = 0; i < n; i++) c[i] += echo[s][i] * 0.14; });
  return out("ChainsawCut" + k, ch);
}

/** Un tirón: la cuerda sale con su trinquete, el motor da unas vueltas sin encender y la cuerda vuelve sola. */
function pull(k) {
  const v = vary(4100 + k * 37), ch = stereo(0.72), n = ch[0].length, r = random(150 + k), puffs = []; let at = 0.03;
  for (let i = 0; i < 6; i++) { puffs.push([at, 0.9 - 0.1 * i, 0.0062]); at += v(i < 3 ? 0.046 : 0.046 + 0.018 * (i - 2), 0.06); }
  const chug = engine(n, puffs, { seed: 160 + k, air: 0.5, rasp: 0.35, hiss: 0.25, top: 1500, drive: 0.9 }), rope = band(), rope2 = band(), back = band();
  const end = v(0.24, 0.06);
  for (let i = 0; i < n; i++) { const t = i / R, p = Math.min(1, t / end), x = 2 * r() - 1, out_ = Math.sin(Math.PI * Math.pow(p, 0.7)), home = t > end + 0.05 ? Math.sin(Math.PI * Math.min(1, (t - end - 0.05) / 0.34)) : 0;
    const y = (rope(x, 900 + 1900 * out_, 1.3) * 0.75 + rope2(x, 4200, 1) * 0.3) * out_ + back(x, 2400 - 900 * Math.min(1, t / 0.7), 1.6) * home * 0.2;
    ch[0][i] = chug[0][i] * 0.95 + y; ch[1][i] = chug[1][i] * 0.95 + y * 0.9; }
  for (let t = 0.006, step = 0.021; t < end; t += step) { const p = t / end; step = 0.011 + 0.013 * Math.pow(Math.abs(p - 0.45) * 2, 2); const k2 = 0.95 + 0.1 * r(); strike(ch, t, [[1850 * k2, 260, 1], [3050 * k2, 300, 0.8], [4900 * k2, 400, 0.45]], 0.3 * (0.6 + 0.4 * r()), 0.15); }
  for (let t = end + 0.06; t < end + 0.36; t += 0.019) strike(ch, t, [[2300, 330, 1], [3900, 400, 0.6]], 0.06 * (0.6 + 0.4 * r()), 0.15);
  strike(ch, end + 0.38, [[640, 90, 1], [1420, 120, 0.7], [2600, 180, 0.35]], 0.28, 0.1); // La empuñadura hace tope.
  return out("ChainsawPull" + k, ch);
}

/** Se cala: se ahoga a trompicones, da dos toses, se para en seco y el metal caliente hace «tic». */
function stall() {
  const ch = stereo(2.1), n = ch[0].length, r = random(190), list = []; let t = 0, hz = 104;
  while (hz > 15) { const p = 1 - hz / 104; if (r() > 0.34 * p) list.push([t, (1 - 0.25 * p) * (0.6 + 0.5 * r()), 0.0026 + 0.0035 * p]); t += 1 / hz * (0.85 + 0.3 * r()); hz *= hz > 45 ? 0.962 : 0.86; }
  list.push([t + 0.09, 0.85, 0.0066], [t + 0.118, 0.45, 0.0066], [t + 0.33, 0.6, 0.0075]);
  const e = engine(n, list, { seed: 191, air: 0.5, rasp: 0.8, hiss: 0.5, top: 4200, drive: 1.15 }), steam = [band(), band()], stop = t + 0.37;
  ch.forEach((c, s) => { for (let i = 0; i < n; i++) { const q = i / R - stop; c[i] = e[s][i] + (q > 0 ? steam[s](2 * r() - 1, 4200 - 900 * q, 0.9) * Math.min(1, q * 9) * Math.exp(-q * 3.2) * 0.14 : 0); } });
  strike(ch, stop, [[176, 42, 1.2], [463, 60, 0.9], [1180, 90, 0.6], [2470, 130, 0.35]], 0.38);
  [0.3, 0.62, 0.79].forEach((d, i) => strike(ch, stop + d, [[3350 + 420 * i, 95, 1], [5480 + 500 * i, 140, 0.5]], 0.055 - 0.012 * i, 0.3 - 0.3 * i));
  const echo = street(ch, { time: 0.8, dark: 1900, size: 0.9, seed: 3 }); ch.forEach((c, s) => { for (let i = 0; i < n; i++) c[i] += echo[s][i] * 0.16; });
  return out("ChainsawStall", ch);
}

loop("ChainsawIdle", 3, HZ.idle, { seed: 11, jitter: 0.045, loose: 0.42, miss: 0.07, four: 0.12, width: 0.0046, air: 0.4, rasp: 0.75, hiss: 0.5, top: 5200, drive: 1.1, clatter: 0.075 });
loop("ChainsawMid", 2.5, HZ.mid, { seed: 21, jitter: 0.03, loose: 0.3, miss: 0.03, four: 0.22, width: 0.0028, air: 0.45, rasp: 1.1, hiss: 0.6, top: 6500, drive: 1.35, clatter: 0.03 });
loop("ChainsawFull", 2.5, HZ.full, { seed: 31, jitter: 0.022, loose: 0.24, miss: 0.012, four: 0.13, width: 0.0017, air: 0.5, rasp: 1.5, hiss: 0.7, top: 8000, drive: 1.7 });
chain(); bite(); stall();
for (let k = 1; k <= 4; k++) cut(k);
for (let k = 1; k <= 2; k++) pull(k);
console.log("Motosierra: hecho");
