// Silbidos de la guadaña y del cuchillo, sintetizados desde cero (ruido por filtros que barren). Uso: node Tools/Sonido/guadana.js
// Escribe en Assets/_Project/Resources/Arsenal/Scythe. Los tajos van en estéreo: la hoja cruza de derecha a izquierda.
const fs = require("fs"), path = require("path");
const R = 44100, OUT = path.join(__dirname, "../../Assets/_Project/Resources/Arsenal/Scythe");
const rng = s => () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 2147483648 - 1; };
// Paso banda (SVF), ganancia 1 en el centro.
const band = () => { let a = 0, b = 0; return (x, hz, q) => {
  const g = Math.tan(Math.PI * Math.min(hz, 18000) / R), k = 1 / q, a1 = 1 / (1 + g * (g + k)), v3 = x - b;
  const v1 = a1 * a + g * a1 * v3, v2 = b + g * a1 * a + g * g * a1 * v3; a = 2 * v1 - a; b = 2 * v2 - b; return v1 * k; }; };

function whoosh(name, o) {
  if (name.includes("Knife") !== (process.argv[2] === "Knife")) return; // Los del cuchillo, solo si se piden: llevan mezclado encima el roce de la grabación.
  const n = Math.round(o.seconds * R), noise = rng(o.seed), pan = o.pan || 0, L = new Float32Array(n), Q = new Float32Array(n);
  const core = band(), core2 = band(), air = band(), body = band(), edges = o.edges.map(() => band());
  // La hoja canta: muchos modos inarmónicos y dobles, muy juntos, que baten entre sí. Un «shing», no una nota.
  const draw = rng(o.seed * 7 + 5), modes = [];
  [1, 1.13, 1.27, 1.39, 1.57, 1.79, 1.93, 2.17, 2.41, 2.74, 3.11, 3.47].forEach((ratio, k) => { for (const twin of [-1, 1]) modes.push({
    w: 2 * Math.PI * o.blade * ratio * (1 + 0.035 * draw() + twin * 0.0022), p: Math.PI * draw(), g: (0.75 + 0.25 * draw()) * (k ? 1 : 0.6), d: o.ring * (1 + 0.03 * k) }); });
  const strike = o.peak * 0.55, shimmer = band();
  let peak = 0;
  for (let i = 0; i < n; i++) {
    const t = i / R, x = noise();
    const env = t < o.peak ? Math.pow(t / o.peak, o.rise) : Math.exp(-Math.pow((t - o.peak) * o.fall, 1.25));
    const hz = (t < o.peak ? 1 : 0.8) * (o.low + (o.top - o.low) * Math.pow(env, 0.75)); // Se aleja: vuelve más grave de lo que vino.
    let v = core2(core(x, hz, 1.5), hz * 1.15, 1.1) * 3.2 * env;
    v += air(x, hz * 2.7, 0.8) * o.air * env * env;
    v += body(x, o.body, 1.2) * o.weight * Math.pow(env, 1.4);
    // El filo: resonancias metálicas inarmónicas movidas por el propio aire; brillan sin dar una nota.
    o.edges.forEach((h, k) => { v += edges[k](x, h, 14) * o.edge * Math.pow(env, 2.2); });
    if (t > strike) {
      const s = t - strike, grow = 1 - Math.exp(-s * 70);
      let m = 0; for (const k of modes) m += k.g * Math.sin(k.w * s + k.p) * Math.exp(-s * k.d);
      v += (m * 0.1 * (0.75 + 0.25 * noise()) + shimmer(noise(), o.blade * 2.4, 5) * 2 * Math.exp(-s * o.ring * 1.4)) * grow * o.metal;
    }
    v *= 1 + 0.12 * Math.sin(2 * Math.PI * 21 * t + o.seed);
    v = Math.tanh(v * 1.5) * Math.min(1, (n - i) / (R * 0.03));
    const side = pan * Math.cos(Math.PI * Math.min(1, t / (o.peak * 2))); // 1 derecha → -1 izquierda.
    const a = (side + 1) * Math.PI / 4;
    L[i] = v * Math.cos(a); Q[i] = v * Math.sin(a);
    peak = Math.max(peak, Math.abs(L[i]), Math.abs(Q[i]));
  }
  const ch = pan ? 2 : 1, pcm = Buffer.alloc(n * 2 * ch), gain = 0.92 / peak;
  let best = 0, at = 0, e = 0;
  for (let i = 0; i < n; i++) {
    if (ch === 2) { pcm.writeInt16LE(Math.round(L[i] * gain * 32767), i * 4); pcm.writeInt16LE(Math.round(Q[i] * gain * 32767), i * 4 + 2); }
    else pcm.writeInt16LE(Math.round(L[i] * gain * 32767), i * 2);
    e = e * 0.999 + (L[i] ** 2 + Q[i] ** 2) * 0.001; if (e > best) { best = e; at = i / R; }
  }
  const h = Buffer.alloc(44); h.write("RIFF", 0); h.writeUInt32LE(36 + pcm.length, 4); h.write("WAVEfmt ", 8); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(ch, 22); h.writeUInt32LE(R, 24); h.writeUInt32LE(R * 2 * ch, 28); h.writeUInt16LE(2 * ch, 32);
  h.writeUInt16LE(16, 34); h.write("data", 36); h.writeUInt32LE(pcm.length, 40);
  fs.writeFileSync(path.join(OUT, name + ".wav"), Buffer.concat([h, pcm]));
  console.log(name, "cima", at.toFixed(3), "s");
}

const edges = [3170, 4730, 6890];
const vary = (seed, k) => { const x = rng(seed); for (let i = 0; i < 4 + k; i++) x(); return (mid, by) => mid * (1 + by * x()); };

// Tajo: rápido, afilado y con peso. La cima, a unos 0,11 s (WeaponSounds.SlashPeak).
for (let k = 1; k <= 6; k++) { const v = vary(900 + k * 37, k);
  whoosh("ScytheSlash" + k, { seconds: v(0.62, 0.12), peak: v(0.11, 0.07), rise: v(2.4, 0.2), fall: v(8.5, 0.22), low: v(240, 0.2), top: v(2100, 0.28), air: v(0.9, 0.35),
    body: v(165, 0.15), weight: v(2.4, 0.3), edge: 1.1, edges: edges.map(h => v(h, 0.1)), blade: v(2350, 0.17), ring: v(9, 0.3), metal: v(0.62, 0.3), pan: v(0.55, 0.3), seed: 100 + k }); }
// Fallo: el aire que deja la hoja al no encontrar a nadie; más largo y ligero, con la hoja aún cantando.
for (let k = 1; k <= 4; k++) { const v = vary(1700 + k * 41, k);
  whoosh("ScytheMiss" + k, { seconds: v(0.75, 0.12), peak: v(0.05, 0.2), rise: 1.2, fall: v(5, 0.2), low: v(320, 0.2), top: v(1500, 0.25), air: v(1.3, 0.25),
    body: v(190, 0.15), weight: 0.8, edge: 1.5, edges: edges.map(h => v(h, 0.1)), blade: v(2700, 0.15), ring: v(6.5, 0.25), metal: v(0.6, 0.25), pan: 0, seed: 130 + k }); }
// Giro: una vuelta de la hoja; redondo y grave con un roce de metal, para que repetido haga «vum, vum».
for (let k = 1; k <= 7; k++) { const v = vary(2600 + k * 43, k);
  whoosh("ScytheSpin" + k, { seconds: v(0.38, 0.08), peak: v(0.12, 0.1), rise: v(1.8, 0.2), fall: v(9.5, 0.15), low: v(170, 0.2), top: v(1080, 0.25), air: v(0.5, 0.35),
    body: v(120, 0.15), weight: v(3, 0.2), edge: 0.6, edges: edges.map(h => v(h, 0.1)), blade: v(2150, 0.12), ring: v(13, 0.25), metal: v(0.42, 0.3), pan: 0, seed: 150 + k }); }
// Cuchillo al aire: como la puñalada, sin carne; corto, seco y con la hoja pequeña cantando un instante.
for (let k = 1; k <= 4; k++) { const v = vary(3500 + k * 47, k);
  whoosh("../Knife/KnifeMiss" + k, { seconds: v(0.27, 0.1), peak: v(0.04, 0.12), rise: 1.5, fall: v(15, 0.15), low: v(380, 0.15), top: v(2300, 0.2), air: v(0.8, 0.3),
    body: v(210, 0.12), weight: v(1.8, 0.2), edge: 0.7, edges: edges.map(h => v(h, 0.1)), blade: v(3600, 0.12), ring: v(17, 0.2), metal: v(0.4, 0.3), pan: 0, seed: 180 + k }); }
