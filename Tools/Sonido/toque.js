// El toque de la Muerte y la magia del báculo, sintetizados desde cero: aire y carne, sin notas ni zumbidos.
// Uso: node Tools/Sonido/toque.js [carpeta donde dejar una muestra para escuchar]
const fs = require("fs"), path = require("path");
const R = 44100, RES = path.join(__dirname, "../../Assets/_Project/Resources/Arsenal");
const rng = s => () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 2147483648 - 1; };
// Paso banda (SVF), ganancia 1 en el centro.
const band = () => { let a = 0, b = 0; return (x, hz, q) => {
  const g = Math.tan(Math.PI * Math.min(hz, 18000) / R), k = 1 / q, a1 = 1 / (1 + g * (g + k)), v3 = x - b;
  const v1 = a1 * a + g * a1 * v3, v2 = b + g * a1 * a + g * g * a1 * v3; a = 2 * v1 - a; b = 2 * v2 - b; return v1 * k; }; };
const bump = (t, peak, rise, fall) => t < peak ? Math.pow(Math.max(t, 0) / peak, rise) : Math.exp(-(t - peak) * fall);

// Cola difusa y oscura: cuatro ecos realimentados que se mezclan entre sí, con los agudos apagándose.
function room(x, wet, feedback, hz) {
  const d = [1187, 1511, 1867, 2243].map(n => new Float32Array(n)), low = [0, 0, 0, 0], c = 1 - Math.exp(-2 * Math.PI * hz / R);
  return x.map((v, i) => {
    const o = d.map((line, k) => low[k] += c * (line[i % line.length] - low[k])), sum = (o[0] + o[1] + o[2] + o[3]) / 2;
    d.forEach((line, k) => { line[i % line.length] = v + feedback * (o[k] - sum); });
    return v + wet * (o[0] - o[1] + o[2] - o[3]);
  });
}

function save(file, samples, level) {
  const n = samples.length, pcm = Buffer.alloc(n * 2); let peak = 0;
  const x = samples.map((v, i) => v * Math.min(1, i / 40) * Math.min(1, (n - i) / (R * 0.06)));
  for (const v of x) peak = Math.max(peak, Math.abs(v));
  x.forEach((v, i) => pcm.writeInt16LE(Math.round(v * level / peak * 32767), i * 2));
  const h = Buffer.alloc(44); h.write("RIFF", 0); h.writeUInt32LE(36 + pcm.length, 4); h.write("WAVEfmt ", 8); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(R, 24); h.writeUInt32LE(R * 2, 28); h.writeUInt16LE(2, 32);
  h.writeUInt16LE(16, 34); h.write("data", 36); h.writeUInt32LE(pcm.length, 40);
  fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, Buffer.concat([h, pcm]));
  return x.map(v => v * level / peak);
}
const make = (seconds, f) => { const x = new Float32Array(Math.round(seconds * R)); for (let i = 0; i < x.length; i++) x[i] = f(i / R); return x; };
const vary = seed => { const x = rng(seed); for (let i = 0; i < 6; i++) x(); return (mid, by) => mid * (1 + by * x()); };

// El toque: un golpe mullido (sin tono) y el aliento que se escapa del cuerpo, cada vez más grave.
function touch(k) {
  const v = vary(4100 + k * 53), n = rng(210 + k), breath = rng(310 + k), b = [0, 1, 2, 3, 4, 5].map(band);
  const deep = v(105, 0.12), flesh = v(330, 0.15), cloth = v(1500, 0.15), open = v(1, 0.1), late = v(0.055, 0.15), fall = v(11, 0.15);
  return room(make(0.6, t => {
    const x = n(), a = breath(), out = bump(t - 0.012, late, 1.3, fall), down = open * (0.72 + 0.5 * Math.exp(-t * 9));
    const hit = b[0](x, deep, 1.1) * 7 * Math.exp(-t * 30) + b[1](x, flesh, 0.8) * 2.6 * Math.exp(-t * 48) + b[2](x, cloth, 0.7) * 0.5 * Math.exp(-t * 95);
    const air = (b[3](a, 560 * down, 3) * 1.5 + b[4](a, 1150 * down, 3.5) * 1.0 + b[5](a, 2500 * down, 2) * 0.32) * out;
    return Math.tanh(hit * 0.8 + air * 1.5);
  }), 0.3, 0.72, 1900);
}

// El rayo: el aire se encoge hacia el cristal, sale de golpe y deja un rastro oscuro.
function cast(k) {
  const v = vary(5200 + k * 59), n = rng(410 + k), m = rng(510 + k), b = [0, 1, 2, 3, 4].map(band);
  const top = v(1900, 0.12), deep = v(88, 0.1), flutter = v(27, 0.15);
  return room(make(0.95, t => {
    const x = n(), y = m(), go = bump(t, 0.028, 1.5, 9), hz = 260 + top * Math.exp(-t * 11);
    const rush = b[1](b[0](x, hz, 1.6), hz * 1.2, 1.2) * 4 * go, veil = b[2](y, hz * 2.3, 1.4) * 0.45 * go * go;
    const push = b[3](x, deep, 1.0) * 8 * bump(t, 0.012, 1, 14);
    const trail = b[4](y, 420 + 260 * Math.exp(-t * 5), 2.5) * 0.9 * bump(t, 0.12, 1.5, 5.5) * (0.7 + 0.3 * Math.sin(2 * Math.PI * flutter * t));
    return Math.tanh(rush + veil + push * 0.8 + trail);
  }), 0.4, 0.8, 1700);
}

// El salto: un latigazo de aire que llega y se hunde en el siguiente.
function hop(k) {
  const v = vary(6300 + k * 61), n = rng(610 + k), b = [0, 1, 2].map(band), low = v(420, 0.12), top = v(1500, 0.15), deep = v(135, 0.12);
  return room(make(0.38, t => {
    const x = n(), hz = low + top * bump(t, 0.03, 1.2, 26);
    return Math.tanh(b[1](b[0](x, hz, 1.8), hz * 1.15, 1.2) * 4 * bump(t, 0.03, 1.6, 24) + b[2](x, deep, 1.1) * 5 * bump(t - 0.022, 0.008, 1, 32));
  }), 0.28, 0.65, 1800);
}

const set = (name, count, f, level) => Array.from({ length: count }, (_, i) => save(path.join(RES, name + (i + 1) + ".wav"), f(i + 1), level));
const touches = set("Touch/SoulTouch", 5, touch, 0.9), casts = set("Plague/PlagueCast", 3, cast, 0.9), hops = set("Plague/PlagueHop", 5, hop, 0.9);

if (process.argv[2]) {
  // Como en la partida, con sus volúmenes: cuatro toques de la mano y dos cadenas del báculo.
  const mix = new Float32Array(R * 7), add = (x, at, g) => x.forEach((v, i) => { const p = Math.round(at * R) + i; if (p < mix.length) mix[p] += v * g; });
  [0, 0.7, 1.4, 2.1].forEach((at, i) => add(touches[i], at + 0.1, 0.38));
  [3.1, 5].forEach((at, c) => { add(casts[c], at, 0.45); add(touches[c], at, 0.38);
    for (let i = 1; i < 9; i++) { add(hops[(i + c) % 5], at + i * 0.11, 0.26); add(touches[(i + c) % 5], at + i * 0.11, 0.3); } });
  save(path.join(process.argv[2], "Toque y magia - muestra.wav"), mix, 0.8);
}
