// El coro de la metralleta: las siete armas suenan como una sola más grande. Cada disparo del coro sale del de la metralleta
// (SmgShot.wav): seis copias más graves y sin agudos, repartidas a los lados y casi a la vez, con un golpe hondo debajo y un aliento
// que se escapa detrás. Se toca con cada disparo tuyo (WeaponSounds.ChoirShot), nunca por su cuenta.
// Uso: node Tools/Sonido/coro.js [carpeta donde dejar una muestra para escuchar, antes y ahora]
const fs = require("fs"), path = require("path");
const R = 44100, SMG = path.join(__dirname, "../../Assets/_Project/Resources/Arsenal/Smg");
const rng = s => () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 2147483648 - 1; };
const band = () => { let a = 0, b = 0; return (x, hz, q) => {
  const g = Math.tan(Math.PI * hz / R), k = 1 / q, a1 = 1 / (1 + g * (g + k)), v3 = x - b;
  const v1 = a1 * a + g * a1 * v3, v2 = b + g * a1 * a + g * g * a1 * v3; a = 2 * v1 - a; b = 2 * v2 - b; return v1 * k; }; };
const low = () => { let s = 0, r = 0; return (x, hz) => { const c = 1 - Math.exp(-2 * Math.PI * hz / R); s += c * (x - s); r += c * (s - r); return r; }; };

function read(file) {
  const d = fs.readFileSync(file); let p = 12;
  while (d.toString("latin1", p, p + 4) !== "data") p += 8 + d.readUInt32LE(p + 4) + (d.readUInt32LE(p + 4) & 1);
  return Float32Array.from({ length: Math.min(d.readUInt32LE(p + 4), d.length - p - 8) >> 1 }, (_, i) => d.readInt16LE(p + 8 + i * 2) / 32768);
}
function save(file, channels, level) {
  const n = channels[0].length, pcm = Buffer.alloc(n * 4); let peak = 0;
  for (const c of channels) for (const v of c) peak = Math.max(peak, Math.abs(v));
  const gain = level ? level / peak : 1;
  channels.forEach((c, k) => c.forEach((v, i) => { c[i] = v * gain; pcm.writeInt16LE(Math.round(Math.max(-1, Math.min(1, c[i])) * 32767), i * 4 + k * 2); }));
  const h = Buffer.alloc(44); h.write("RIFF", 0); h.writeUInt32LE(36 + pcm.length, 4); h.write("WAVEfmt ", 8); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(2, 22); h.writeUInt32LE(R, 24); h.writeUInt32LE(R * 4, 28); h.writeUInt16LE(4, 32);
  h.writeUInt16LE(16, 34); h.write("data", 36); h.writeUInt32LE(pcm.length, 40);
  fs.writeFileSync(file, Buffer.concat([h, pcm]));
  return channels;
}

const shot = read(path.join(SMG, "SmgShot.wav"));
const at = i => { const k = Math.floor(i); return k + 1 < shot.length ? shot[k] + (shot[k + 1] - shot[k]) * (i - k) : 0; };

function choir(seed) {
  const r = rng(900 + seed * 71), n = Math.round(0.36 * R), out = [new Float32Array(n), new Float32Array(n)];
  for (let i = 0; i < 6; i++) r();
  for (let k = 0; k < 6; k++) { // Seis armas: todas dentro de 14 ms, para que se oiga un golpe ancho y no una ristra.
    const pitch = 0.6 + 0.045 * k + 0.015 * r(), delay = (0.0024 * k + 0.0008 * (1 + r())) * R, pan = (k % 2 ? 1 : -1) * (0.35 + 0.12 * (k >> 1));
    const f = low(), left = Math.sqrt((1 - pan) / 2), right = Math.sqrt((1 + pan) / 2);
    for (let i = 0; i < n; i++) { const v = i < delay ? 0 : f(at((i - delay) * pitch), 1500) * Math.exp(-i / R * 9); out[0][i] += v * left; out[1][i] += v * right; }
  }
  let peak = 0; for (const c of out) for (const v of c) peak = Math.max(peak, Math.abs(v));
  const deep = 58 + 2 * r(), air = [rng(40 + seed), rng(80 + seed)], b = [0, 1, 2, 3].map(band);
  for (let i = 0; i < n; i++) {
    const t = i / R, thump = Math.sin(2 * Math.PI * (deep * t + 1.5 * (1 - Math.exp(-t * 40)))) * Math.exp(-t * 17) * Math.min(1, t * 500) * 0.75;
    const breath = Math.min(1, t / 0.05) ** 2 * Math.exp(-Math.max(0, t - 0.05) * 13) * 0.5, end = Math.min(1, (n - i) / (R * 0.05));
    out.forEach((c, k) => { const x = air[k](); c[i] = Math.tanh((c[i] / peak + thump + (b[k](x, 620, 3) + 0.6 * b[k + 2](x, 1080, 4)) * breath) * 1.3) * end; });
  }
  return out;
}
const shots = [1, 2, 3, 4].map(k => save(path.join(SMG, `ChoirShot${k}.wav`), choir(k), 0.9));

// Cuatro segundos de ráfaga con el coro entero, con los volúmenes del juego: cómo sonaba antes, tu arma sola y cómo suena ahora.
const VOLUME = 0.42, r = rng(5); let last = 0;
const burst = (seconds, mode) => {
  const m = [new Float32Array(seconds * R), new Float32Array(seconds * R)];
  const add = (l, rr, time, g, pitch) => { const s = Math.round(time * R); for (let i = 0; i * pitch < l.length - 1 && s + i < m[0].length; i++) { const p = i * pitch, k = p | 0, f = p - k;
    m[0][s + i] += (l[k] * (1 - f) + l[k + 1] * f) * g; m[1][s + i] += (rr[k] * (1 - f) + rr[k + 1] * f) * g; } };
  for (let t = 0; t < seconds; t += 0.085) { add(shot, shot, t, 0.36 * (0.99 + 0.07 * r()), 1 + 0.06 * r());
    if (mode === "ahora") { last = (last + 1 + Math.floor((r() + 1) * 1.5)) % 4; add(shots[last][0], shots[last][1], t, VOLUME, 1 + 0.02 * r()); } }
  if (mode === "antes") for (let v = 0; v < 6; v++) for (let t = 0.05 * v; t < seconds; t += (1 + 0.2 * r()) / 3) add(shot, shot, t, 0.36 * (0.99 + 0.07 * r()), 1 + 0.06 * r());
  return m;
};
for (const mode of ["antes", "sola", "ahora"]) {
  const m = burst(4, mode), x = m[0].subarray(R, 3 * R); let e = 0, peak = 0, over = 0;
  for (const v of x) { e += v * v; peak = Math.max(peak, Math.abs(v)); over += Math.abs(v) > 0.8; }
  const f = low(); let g = 0; for (const v of x) { const y = f(v, 180); g += y * y; }
  // Ritmo: cuánto se repite la fuerza del sonido a cada disparo tuyo (1 = clavado).
  const w = 441, env = []; for (let i = 0; i + w < x.length; i += w / 9) { let s = 0; for (let j = 0; j < w; j++) s += x[i + j] ** 2; env.push(Math.sqrt(s / w)); }
  const mean = env.reduce((a, b) => a + b) / env.length, lag = Math.round(0.085 * R / (w / 9)); let c = 0, z = 0; env.forEach((v, i) => { z += (v - mean) ** 2; if (i + lag < env.length) c += (v - mean) * (env[i + lag] - mean); });
  console.log(mode.padEnd(6), "RMS", (10 * Math.log10(e / x.length)).toFixed(1), "dB · pico", peak.toFixed(2), "· sobre el limitador", (100 * over / x.length).toFixed(2), "% · graves", (10 * Math.log10(g / x.length)).toFixed(1), "dB · ritmo", (c / z).toFixed(2));
  if (process.argv[2]) save(path.join(process.argv[2], `Coro - ${mode}.wav`), m, 0);
}
