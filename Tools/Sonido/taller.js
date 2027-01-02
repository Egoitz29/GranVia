// Lo común de los guiones de sonido del lanzagranadas y la motosierra: ruido, filtros, golpes de metal, la calle y el .wav.
const fs = require("fs"), path = require("path"), crypto = require("crypto");
const R = 44100, TAU = 2 * Math.PI;
/** Azar repetible de 0 a 1 (mulberry32). */
const random = s => () => { s = (s + 0x6D2B79F5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
/** Paso banda (SVF), ganancia 1 en el centro. */
const band = () => { let a = 0, b = 0; return (x, hz, q) => {
  const g = Math.tan(Math.PI * Math.min(hz, 18000) / R), k = 1 / q, a1 = 1 / (1 + g * (g + k)), v3 = x - b;
  const v1 = a1 * a + g * a1 * v3, v2 = b + g * a1 * a + g * g * a1 * v3; a = 2 * v1 - a; b = 2 * v2 - b; return v1 * k; }; };
/** Paso bajo de dos polos. */
const low = () => { let s = 0, r = 0; return (x, hz) => { const c = 1 - Math.exp(-TAU * hz / R); s += c * (x - s); r += c * (s - r); return r; }; };
const high = () => { const f = low(); return (x, hz) => x - f(x, hz); };
const stereo = seconds => [new Float32Array(Math.round(seconds * R)), new Float32Array(Math.round(seconds * R))];

/** Un golpe en algo duro: modos [tono, caída, fuerza] que suenan a la vez desde <at>, hacia un lado (<pan>, -1 a 1). */
function strike(out, at, modes, gain, pan = 0) {
  const from = Math.round(at * R), l = Math.cos((pan + 1) * Math.PI / 4) * 1.414, r = Math.sin((pan + 1) * Math.PI / 4) * 1.414;
  for (const [hz, decay, g] of modes) {
    const w = TAU * hz / R, d = Math.exp(-decay / R); let e = gain * g;
    for (let i = Math.max(from, 0), k = 0; i < out[0].length && e > 1e-5; i++, k++, e *= d) { const v = e * Math.sin(w * k) * Math.min(1, k / 12); out[0][i] += v * l; out[1][i] += v * r; }
  }
}

/** La calle: ocho retardos que se realimentan (fachadas a los dos lados), cada vez más apagados. Devuelve solo el eco. */
function street(dry, { time = 1.6, dark = 2200, size = 1, seed = 1 }) {
  const n = dry[0].length, out = [new Float32Array(n), new Float32Array(n)], rnd = random(seed);
  const lens = [23.1, 31.7, 41.3, 47.9, 59.3, 67.1, 79.7, 93.7].map(ms => Math.round(ms * size * (0.97 + 0.06 * rnd()) * R / 1000));
  const lines = lens.map(l => new Float32Array(l)), damp = lens.map(low), gain = lens.map(l => Math.pow(10, -3 * l / R / time));
  for (let i = 0; i < n; i++) {
    const taps = lines.map((b, k) => damp[k](b[i % lens[k]], dark) * gain[k]);
    const sum = taps.reduce((s, v) => s + v, 0) / 4; // Matriz de Householder: reparte sin perder energía.
    lines.forEach((b, k) => { b[i % lens[k]] = taps[k] - sum + (k & 1 ? dry[1][i] : dry[0][i]); });
    out[0][i] = (taps[0] - taps[2] + taps[4] - taps[6]) * 0.5; out[1][i] = (taps[1] - taps[3] + taps[5] - taps[7]) * 0.5;
  }
  return out;
}

/** Escribe el .wav con la cima en <level>; <loop>: es un bucle (ni fundido al final, ni compresión que le haga costura). */
function save(file, ch, level = 0.92, loop = false) {
  const n = ch[0].length, pcm = Buffer.alloc(n * 4); let peak = 1e-6;
  if (!loop) { const f = Math.min(n, Math.round(0.03 * R)); for (const c of ch) for (let i = 0; i < f; i++) c[n - 1 - i] *= i / f; }
  for (const c of ch) for (const v of c) peak = Math.max(peak, Math.abs(v));
  ch.forEach((c, k) => { for (let i = 0; i < n; i++) { c[i] *= level / peak; pcm.writeInt16LE(Math.round(c[i] * 32767), i * 4 + k * 2); } });
  const h = Buffer.alloc(44); h.write("RIFF", 0); h.writeUInt32LE(36 + pcm.length, 4); h.write("WAVEfmt ", 8); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(2, 22); h.writeUInt32LE(R, 24); h.writeUInt32LE(R * 4, 28); h.writeUInt16LE(4, 32);
  h.writeUInt16LE(16, 34); h.write("data", 36); h.writeUInt32LE(pcm.length, 40);
  fs.writeFileSync(file, Buffer.concat([h, pcm]));
  if (file.includes("Resources") && !fs.existsSync(file + ".meta")) fs.writeFileSync(file + ".meta", meta(loop));
  return ch;
}
const meta = loop => `fileFormatVersion: 2
guid: ${crypto.randomBytes(16).toString("hex")}
AudioImporter:
  externalObjects: {}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: ${loop ? 0 : 1}
    quality: 1
    conversionMode: 0
    preloadAudioData: 0
  platformSettingOverrides: {}
  forceToMono: 0
  normalize: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData: 
  assetBundleName: 
  assetBundleVariant: 
`;
module.exports = { R, TAU, random, band, low, high, stereo, strike, street, save, ARSENAL: path.join(__dirname, "../../Assets/_Project/Resources/Arsenal") };
