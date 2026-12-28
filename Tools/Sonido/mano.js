// El toque de la mano: un jadeo corto, solo aire y sin voz, que se vacía en una exhalación y se apaga en una sala oscura, con dos grabaciones de Pixabay.
// Uso: node Tools/Sonido/mano.js <carpeta de las grabaciones> [carpeta donde dejar una muestra para escuchar]   (necesita ffmpeg)
const fs = require("fs"), path = require("path"), { execFileSync } = require("child_process");
const R = 44100, OUT = path.join(__dirname, "../../Assets/_Project/Resources/Arsenal/Touch");
const GASP = path.join(process.argv[2], "freesound_community-gasping-6285.mp3"), BREATH = path.join(process.argv[2], "u_hm3ohsiik6-breath-out-242642.mp3");
// Un trozo, acelerado a "length" segundos sin cambiarle la voz, y luego "pitch" veces más agudo. Con la misma fuerza todos.
function piece(file, from, to, length, pitch) {
  const tempo = (to - from) / (length * pitch);
  const raw = execFileSync("ffmpeg", ["-loglevel", "error", "-i", file, "-af",
    `aresample=${R},aformat=channel_layouts=mono,highpass=f=130,highpass=f=130,afftdn=nr=12:nf=-50,atrim=${from}:${to},asetpts=PTS-STARTPTS,atempo=${tempo.toFixed(4)},asetrate=${Math.round(R * pitch)},aresample=${R}`,
    "-f", "f32le", "-"], { maxBuffer: 1 << 26 });
  const x = Array.from({ length: raw.length >> 2 }, (_, i) => raw.readFloatLE(i * 4));
  const rms = Math.sqrt(x.reduce((a, v) => a + v * v, 0) / x.length);
  return x.map(v => v / rms);
}
// Susurro: el mismo gesto hecho solo con aire. Ruido nuevo con el color de la grabación (alisado, sin sus armónicos) y sin
// lo grave, donde está la voz: no queda ninguna cuerda vocal sonando.
function whisper(x, seed) {
  const N = 1024, H = N / 4, bins = N / 2, hz = R / N, out = new Array(x.length).fill(0);
  const noise = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
  const win = Array.from({ length: N }, (_, i) => 0.5 - 0.5 * Math.cos(2 * Math.PI * i / N));
  const cos = Array.from({ length: N }, (_, i) => Math.cos(2 * Math.PI * i / N)), sin = cos.map((_, i) => Math.sin(2 * Math.PI * i / N));
  for (let at = -N + H; at < x.length; at += H) {
    const power = new Float64Array(bins);
    for (let k = 1; k < bins; k++) { let a = 0, b = 0;
      for (let i = 0; i < N; i++) { const v = (x[at + i] || 0) * win[i], p = k * i % N; a += v * cos[p]; b += v * sin[p]; } power[k] = a * a + b * b; }
    const re = new Float64Array(bins), im = new Float64Array(bins);
    for (let k = 1; k < bins; k++) {
      const w = Math.round(450 / hz); let sum = 0, n = 0; // Más ancho que la separación entre armónicos.
      for (let j = Math.max(Math.ceil(650 / hz), k - w); j <= Math.min(bins - 1, k + w); j++) { sum += power[j]; n++; }
      const cut = 1 / (1 + Math.pow(750 / (k * hz), 6)), m = n ? Math.sqrt(sum / n) * cut : 0, turn = 2 * Math.PI * noise();
      re[k] = m * Math.cos(turn); im[k] = m * Math.sin(turn);
    }
    for (let i = 0; i < N; i++) { if (at + i < 0 || at + i >= x.length) continue; let v = 0;
      for (let k = 1; k < bins; k++) { const p = k * i % N; v += re[k] * cos[p] - im[k] * sin[p]; } out[at + i] += v * win[i]; }
  }
  const rms = Math.sqrt(out.reduce((a, v) => a + v * v, 0) / out.length);
  return out.map(v => v / rms);
}
// Una sala oscura: la cola es ruido que se apaga poco a poco y pierde antes los agudos. Acaba en silencio, sin corte.
function room(x, wet, seconds, seed) {
  const n = Math.round(seconds * R), ir = new Float32Array(n), dry = Float32Array.from(x); let low = 0, e = 0;
  for (let i = 0; i < n; i++) {
    const t = i / R, c = 1 - Math.exp(-2 * Math.PI * (700 + 2600 * Math.exp(-t * 6)) / R);
    seed = (seed * 1664525 + 1013904223) >>> 0; low += c * (seed / 2147483648 - 1 - low);
    ir[i] = low * Math.min(1, t / 0.012) * Math.exp(-t * 6.5) * Math.pow(1 - i / n, 1.5); e += ir[i] * ir[i];
  }
  const g = wet / Math.sqrt(e), out = new Float32Array(x.length + n);
  for (let i = 0; i < dry.length; i++) { const v = dry[i]; out[i] += v; for (let k = 0, w = v * g; k < n; k++) out[i + k] += w * ir[k]; }
  return Array.from(out);
}
function save(file, x) {
  const pcm = Buffer.alloc(x.length * 2); x.forEach((v, i) => pcm.writeInt16LE(Math.round(Math.max(-1, Math.min(1, v)) * 32767), i * 2));
  const h = Buffer.alloc(44); h.write("RIFF", 0); h.writeUInt32LE(36 + pcm.length, 4); h.write("WAVEfmt ", 8); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(R, 24); h.writeUInt32LE(R * 2, 28); h.writeUInt16LE(2, 32);
  h.writeUInt16LE(16, 34); h.write("data", 36); h.writeUInt32LE(pcm.length, 40);
  const data = Buffer.concat([h, pcm]);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  // Con el editor abierto, Unity bloquea el archivo mientras lo importa: se espera, y lo que no cambia no se toca.
  for (let tries = 0; ; tries++) {
    try { if (!fs.existsSync(file) || !fs.readFileSync(file).equals(data)) fs.writeFileSync(file, data); return; }
    catch (e) { if (tries >= 40) throw e; Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 250); }
  }
}
const gasps = [[0.43, 0.66], [1.49, 1.8], [2.64, 2.98], [3.68, 3.98], [4.86, 5.13]];
// [jadeo, su duración, su tono, dónde empieza la exhalación en la grabación, su duración, su tono, su fuerza]
const takes = [
  [0, 0.15, 1.00, 0.50, 0.26, 1.10, 0.85], [1, 0.17, 1.05, 1.10, 0.24, 1.25, 0.95], [2, 0.18, 0.94, 0.80, 0.28, 1.00, 0.80],
  [3, 0.16, 0.97, 1.50, 0.25, 1.18, 0.90], [4, 0.15, 1.04, 0.65, 0.23, 1.32, 1.00], [0, 0.17, 0.90, 1.30, 0.28, 0.95, 0.95],
  [1, 0.15, 0.95, 0.40, 0.25, 1.15, 0.80], [2, 0.16, 1.06, 1.70, 0.23, 1.28, 0.90], [3, 0.18, 0.90, 0.95, 0.27, 1.05, 1.00],
  [4, 0.17, 0.93, 1.20, 0.26, 1.12, 0.85]];
const clips = takes.map(([g, gl, gp, at, bl, bp, force], k) => {
  const a = whisper(piece(GASP, ...gasps[g], gl, gp), 700 + k), long = bl * 1.9, b = piece(BREATH, at, at + long * 1.3, long, bp);
  const join = Math.round(a.length * 0.62), out = new Array(join + b.length).fill(0);
  a.forEach((v, i) => { const t = i / R, left = (a.length - i) / R; out[i] += v * Math.min(1, t / 0.008) * Math.min(1, left / 0.05); });
  b.forEach((v, i) => { const p = i / b.length; out[join + i] += v * force * Math.min(1, i / R / 0.035) * Math.pow(1 - p, 2.2); });
  const soft = room(out.map(v => Math.tanh(v * 0.32)), 0.55, 0.8, 900 + k), peak = Math.max(...soft.map(Math.abs)), x = soft.map(v => v * 0.9 / peak);
  save(path.join(OUT, `HandTouch${k + 1}.wav`), x);
  const e = Math.sqrt(x.reduce((s, v) => s + v * v, 0) / x.length);
  console.log(`HandTouch${k + 1}: ${(x.length / R).toFixed(2)} s, ${(20 * Math.log10(e)).toFixed(1)} dB`);
  return x;
});
if (process.argv[3]) {
  const mix = new Array(Math.round(R * 15)).fill(0), add = (x, at) => x.forEach((v, i) => { mix[Math.round(at * R) + i] += v * 0.7; });
  clips.forEach((x, k) => add(x, 0.1 + k * 1.2));
  [3, 7, 0, 5, 8].forEach((k, i) => add(clips[k], 12.4 + i * 0.3));
  save(path.join(process.argv[3], "Toque de la mano - muestra.wav"), mix);
}
