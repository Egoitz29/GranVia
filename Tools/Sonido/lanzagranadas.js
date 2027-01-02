// El lanzagranadas, sintetizado desde cero. Uso: node Tools/Sonido/lanzagranadas.js
// Disparo: el «tonk» de un tubo hueco, con su golpe de gas y el tambor que encaja después. Explosión: la onda, el fuego que se
// va cerrando, el suelo y los cascotes que caen; de lejos, solo el trueno. Recarga: latón y acero, cada pieza con su golpe.
const path = require("path");
const { R, TAU, random, band, low, high, stereo, strike, street, save, ARSENAL } = require("./taller.js");
const out = (name, ch) => save(path.join(ARSENAL, "Launcher", name + ".wav"), ch);
const vary = seed => { const r = random(seed); return (mid, by) => mid * (1 + by * (2 * r() - 1)); };
const mix = (a, b, g) => a.forEach((c, k) => { for (let i = 0; i < c.length; i++) c[i] += b[k][i] * g; });
const each = (ch, f) => ch.forEach((c, k) => { for (let i = 0; i < c.length; i++) c[i] = f(c[i], i / R, k); });

function shot(k) {
  const v = vary(500 + k * 31), r = random(40 + k), ch = stereo(1.25), n = ch[0].length;
  const tube = v(186, 0.04), deep = v(64, 0.05), modes = [[1, 7, 1], [2.93, 10, 1.15], [4.81, 11, 0.85], [6.7, 11, 0.45]].map(([ratio, q, g]) => ({ hz: tube * ratio, q, g, f: band() }));
  const pop = low(), gas = band(), gasHigh = band(), tail = [band(), band()], a = 0.0017;
  for (let i = 0; i < n; i++) {
    const t = i / R - 0.004, x = 2 * r() - 1;
    if (t < 0) continue;
    const wave = (1 - t / a) * Math.exp(-t / a); // La onda que sale por la boca.
    const kick = wave * 1.6 + x * Math.exp(-t * 70) * 0.9;
    let y = pop(wave * 1.5 + x * Math.exp(-t * 260) * 1.1, 5200);
    const open = 1 + 0.22 * Math.exp(-t * 38); // Al salir la granada, el tubo se queda vacío y el tono cae.
    for (const m of modes) y += m.f(kick, m.hz * open, m.q) * m.g * 6.5;
    y += Math.sin(TAU * (deep * t + 2.1 * (1 - Math.exp(-t * 30)))) * Math.exp(-t * 12) * Math.min(1, t * 700) * 0.55;
    y += (gas(x, 260 + 900 * Math.exp(-t * 16), 1.1) * 2.6 + gasHigh(x, 2600, 0.8) * 1.1 * Math.exp(-t * 10)) * Math.min(1, t * 160) * Math.exp(-t * 15);
    y = Math.tanh(y * 1.9);
    ch[0][i] += y; ch[1][i] += y;
  }
  // El humo que se escapa de la boca, a los dos lados, sin llegar a taparlo.
  ch.forEach((c, s) => { const rs = random(900 + k * 2 + s); for (let i = 0; i < n; i++) { const t = i / R; c[i] += tail[s](2 * rs() - 1, 700 + 500 * Math.exp(-t * 6), 0.9) * Math.min(1, t / 0.03) * Math.exp(-t * 9) * 0.22; } });
  // El percutor, un instante antes, y el tambor al encajar en la recámara siguiente (gira en 0,16 s).
  strike(ch, 0, [[2150, 300, 1], [3470, 380, 0.7], [5230, 420, 0.5]], 0.16, 0.2);
  const lock = v(0.158, 0.03);
  strike(ch, lock, [[v(1240, 0.04), 75, 1], [v(2090, 0.04), 95, 0.8], [v(3380, 0.04), 120, 0.55], [310, 60, 0.9]], 0.13, 0.25);
  strike(ch, lock + 0.013, [[v(1730, 0.05), 110, 1], [v(4210, 0.05), 150, 0.5]], 0.07, 0.3);
  const echo = street(ch, { time: 0.95, dark: 1900, size: 0.95, seed: k });
  mix(ch, echo, 0.3);
  return out("LauncherShot" + k, ch);
}

function blast(k, far) {
  const v = vary(1500 + k * 53 + (far ? 7 : 0)), r = random(70 + k + (far ? 50 : 0)), ch = stereo(far ? 2.6 : 3), n = ch[0].length;
  const a = v(far ? 0.009 : 0.0042, 0.1), deep = v(46, 0.06), hit = [], s = [0, 1].map(i => ({ r: random(300 + k * 9 + i), fire: low(), cut: low(), punch: band(), grit: high(), surge: low(), dark: low() }));
  for (let i = 0, at = 0.025; i < 7; i++) { hit.push([at, v(0.5, 0.5) * Math.exp(-at * 4)]); at += v(0.045, 0.6); } // El fuego sale a borbotones, no de una vez.
  const front = low(), shared = low();
  for (let i = 0; i < n; i++) {
    const t = i / R, x = 2 * r() - 1, wave = (1 - t / a) * Math.exp(-t / a) * 2.4;
    const common = front(wave + x * Math.exp(-t * 190) * 1.5, far ? 420 : 7000);
    const sub = Math.sin(TAU * (deep * t + 1.9 * (1 - Math.exp(-t * 14)))) * Math.exp(-t * (far ? 3.4 : 4.4)) * Math.min(1, t * (far ? 60 : 300)) * (far ? 0.5 : 0.6);
    const rumble = shared(x, 120) * Math.exp(-t * 2.6) * Math.min(1, t * 25) * (far ? 2.5 : 2.2);
    let boil = Math.exp(-t * 6.5); for (const [at, g] of hit) if (t > at) boil += g * Math.exp(-(t - at) * 26);
    s.forEach((c, side) => {
      const y = 2 * c.r() - 1, surge = 1 + 3.2 * c.surge(2 * c.r() - 1, 16) * 3;
      let f = c.fire(0.55 * x + 0.75 * y, far ? 420 + 700 * Math.exp(-t * 5) : 240 + 5200 * Math.exp(-t * 7.5)) * boil * Math.max(0.25, surge) * (far ? 7 : 4.6);
      f += c.punch(x, 145, 1.3) * Math.exp(-t * 11) * 3.6;
      if (!far) f += c.grit(y, 3200) * (Math.exp(-t * 28) * 0.9 + Math.min(1, t * 8) * Math.exp(-t * 4.6) * 0.16);
      ch[side][i] = Math.tanh((common * 1.6 + sub + rumble + f) * (far ? 1.1 : 1.5));
    });
  }
  const echo = street(ch, { time: far ? 2.3 : 1.7, dark: far ? 950 : 2000, size: 1.15, seed: 20 + k });
  mix(ch, echo, far ? 0.6 : 0.36);
  if (!far) { // Cascotes: muchos y menudos al principio, sueltos al final, repartidos por la calle.
    for (let i = 0; i < 58; i++) {
      const at = 0.16 + 1.9 * Math.pow(r(), 1.7), big = r() < 0.16, hz = big ? 380 + 500 * r() : 1300 + 3600 * r() * r(), g = (big ? 0.085 : 0.042) * (0.35 + 0.65 * r()) * Math.exp(-(at - 0.16) * 0.9), pan = 1.7 * r() - 0.85;
      strike(ch, at, [[hz, big ? 75 : 190, 1], [hz * 1.62, big ? 110 : 260, 0.6], [hz * 2.71, 330, 0.35]], g, pan);
      if (r() < 0.45) strike(ch, at + 0.03 + 0.05 * r(), [[hz * 1.12, 220, 1], [hz * 1.9, 300, 0.5]], g * 0.5, pan); // Y rebota.
    }
  }
  each(ch, x => Math.tanh(x * 1.15));
  return out((far ? "LauncherFar" : "LauncherBlast") + k, ch);
}

/** Ruido por una banda, con su forma en el tiempo: roces y siseos. */
function scrape(ch, seed, at, seconds, from, to, q, gain, shape = p => Math.sin(Math.PI * p)) {
  const r = random(seed), f = band(), s = Math.round(at * R), n = Math.round(seconds * R); let rough = 0;
  for (let i = 0; i < n && s + i < ch[0].length; i++) { const p = i / n; if (i % 90 === 0) rough = 0.55 + 0.45 * r();
    const y = f(2 * r() - 1, from + (to - from) * p, q) * shape(p) * rough * gain; ch[0][s + i] += y; ch[1][s + i] += y; }
}
const finish = (name, ch, drive, room) => { each(ch, x => Math.tanh(x * drive)); const e = street(ch, { time: 0.28, dark: 3600, size: 0.33, seed: 5 }); mix(ch, e, room); return out(name, ch); };

function shellIn(k) { // La vaina de latón entra rozando y hace tope en el fondo de la recámara, que es un tubo.
  const v = vary(2300 + k * 17), ch = stereo(0.34), seat = 0.034;
  scrape(ch, 60 + k, 0, 0.042, v(1900, 0.1), v(3300, 0.1), 1.6, 0.75, p => p * p);
  strike(ch, seat, [[v(228, 0.05), 42, 1.1], [v(655, 0.05), 48, 0.9], [v(1130, 0.05), 62, 0.45]], 0.5); // Hueco.
  strike(ch, seat, [[v(1870, 0.05), 46, 0.8], [v(2930, 0.05), 58, 0.6], [v(4480, 0.05), 80, 0.4], [v(6150, 0.05), 110, 0.25]], 0.24, 0.15); // Latón.
  strike(ch, seat + v(0.019, 0.2), [[v(2400, 0.06), 190, 1], [v(3900, 0.06), 230, 0.7]], 0.2, -0.1); // La uña que la sujeta.
  return finish("LauncherShellIn" + k, ch, 1.5, 0.22);
}
function drum(k) { // Una recámara que pasa: la bola cae en su muesca.
  const v = vary(2700 + k * 23), ch = stereo(0.13);
  strike(ch, 0, [[v(1480, 0.07), 150, 1], [v(2560, 0.07), 170, 0.85], [v(4020, 0.07), 220, 0.5]], 0.42, 0.1);
  strike(ch, v(0.007, 0.25), [[v(420, 0.06), 95, 1.2], [v(1020, 0.06), 130, 0.7], [v(3100, 0.06), 260, 0.5]], 0.5);
  return finish("LauncherDrum" + k, ch, 1.4, 0.18);
}
function open() { // Salta el pestillo y el tambor se abre sobre su brazo hasta hacer tope.
  const ch = stereo(0.42);
  strike(ch, 0, [[1620, 120, 1], [2780, 150, 0.9], [4630, 200, 0.5]], 0.45, 0.2);
  scrape(ch, 81, 0.012, 0.12, 900, 2100, 2.2, 0.5);
  strike(ch, 0.118, [[196, 38, 1.2], [517, 44, 0.9], [890, 55, 0.6], [1930, 70, 0.4], [3240, 95, 0.25]], 0.6, -0.1);
  strike(ch, 0.152, [[905, 90, 1], [2210, 120, 0.5]], 0.16, -0.15);
  return finish("LauncherOpen", ch, 1.5, 0.25);
}
function close() { // Medio kilo de acero que encaja de golpe, y el pestillo detrás.
  const ch = stereo(0.5);
  scrape(ch, 91, 0, 0.03, 1500, 900, 1.8, 0.5, p => p);
  strike(ch, 0.022, [[142, 30, 1.5], [371, 36, 1.2], [742, 46, 0.9], [1290, 55, 0.6], [2380, 70, 0.4], [3710, 90, 0.25]], 0.7);
  strike(ch, 0.046, [[1750, 130, 1], [2960, 150, 0.8], [5080, 210, 0.45]], 0.42, 0.2);
  return finish("LauncherClose", ch, 1.7, 0.28);
}
for (let k = 1; k <= 4; k++) { shot(k); blast(k, false); }
for (let k = 1; k <= 3; k++) { blast(k, true); shellIn(k); drum(k); }
open(); close();
console.log("Lanzagranadas: hecho");
