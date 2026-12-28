"""Monta el TikTok «POV: eres la Muerte» (1080x1920, 30 fps) con las tomas de Marketing/Steam. Requiere pillow, numpy y ffmpeg.
Uso: python3 Marketing/TikTok/montar_pov.py"""
import math, subprocess, tempfile, wave
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

RAIZ = Path(__file__).resolve().parents[2]
TOMAS = RAIZ / "Marketing/Steam/tomas"
FUENTE = str(RAIZ / "Assets/_Project/Resources/Fonts/Grenze-Bold.ttf")
SALIDA = Path(__file__).with_name("pov_eres_la_muerte.mp4")
W, H, FPS = 1080, 1920, 30

# duración, toma, (centro x, centro y, ancho del recorte) al empezar y al acabar, texto, ¿golpe?
PLANOS = [
    (2.0, "toma_c", (3330, 1200, 760), (2950, 1180, 700), "POV:\neres la Muerte", False),
    (2.0, "toma_b", (620, 1080, 1000), (560, 1060, 880), "y hoy te toca\nGran Vía", False),
    (1.2, "toma_b", (2000, 1330, 900), (2000, 1330, 820), "Uno.", True),
    (1.2, "toma_a", (2790, 1330, 900), (2790, 1330, 820), "Dos.", True),
    (2.2, "toma_especial", (1230, 900, 620), (1230, 1080, 1160), "Te quedan\n49.998.", False),
    (2.4, "toma_dia_politico", (3200, 800, 700), (3200, 900, 1000), "Cinco minutos\ndespués…", True),
    (2.5, None, None, None, "¿Quién es\nel siguiente?", True),
]
TOTAL = sum(p[0] for p in PLANOS)

def rotulo(texto, y, cuerpo=150):
    capa = Image.new("RGBA", (W, H))
    ImageDraw.Draw(capa).multiline_text((W / 2, y), texto, font=ImageFont.truetype(FUENTE, cuerpo), anchor="mm",
        align="center", spacing=8, fill=(255, 246, 222), stroke_width=12, stroke_fill=(24, 18, 32))
    return capa

def recorte(img, a, b, k, t, golpe):
    cx, cy, w = (p + (q - p) * k for p, q in zip(a, b))
    if golpe: w *= 1 - .10 * math.exp(-9 * t)
    s = 30 * math.exp(-10 * t) if golpe else 0
    cx += 5 * math.sin(t * 2.3) + s * math.sin(t * 75); cy += 7 * math.sin(t * 3.7) + s * math.cos(t * 62)
    h = w * H / W
    x = min(max(cx - w / 2, 0), img.width - w); y = min(max(cy - h / 2, 0), img.height - h)
    return img.resize((W, H), Image.LANCZOS, box=(x, y, x + w, y + h))

def sin_sangre(img):
    """La sangre pasa a tinta, para no arriesgarse con la moderación de TikTok."""
    a = np.array(img); r, g, b = (a[..., i].astype(int) for i in range(3))
    a[(r > 70) & (r > 2.6 * g) & (r > 2.6 * b)] = (52, 42, 66)
    return Image.fromarray(a)

def sonido(ruta):
    sr = 44100; n = int(TOTAL * sr); s = np.zeros(n); rng = np.random.default_rng(1)
    def pon(t, o):
        i = int(t * sr); o = o[:n - i]; s[i:i + len(o)] += o
    def eje(d): return np.arange(int(d * sr)) / sr
    def bombo(f): t = eje(.4); return f * np.sin(2 * np.pi * (48 * t + 5 * (1 - np.exp(-28 * t)))) * np.exp(-10 * t)
    def campana():
        t = eje(3); return sum(a * np.sin(2 * np.pi * 196 * m * t) * np.exp(-d * t)
                               for m, a, d in ((.5, .3, 1.2), (1, .3, 1.6), (1.19, .2, 2), (1.5, .14, 2.6), (2, .2, 3), (2.74, .1, 5)))
    def barrido():
        t = eje(.3); r = np.convolve(rng.normal(size=len(t)), np.ones(12) / 12, "same"); return .8 * r * (t / .3) ** 2
    cortes = np.cumsum([0] + [p[0] for p in PLANOS])
    silencio = cortes[5]
    t = 0.
    while t < silencio - .3:                       # latido, que se corta cuando ya no queda nadie
        pon(t, bombo(.55)); pon(t + .2, bombo(.35)); t += .8
    pon(0, campana() * .7)
    for c, p in zip(cortes, PLANOS):
        if c > 0: pon(c - .3, barrido())
        if p[5]: pon(c, bombo(1.)); pon(c, campana())
    t = eje(TOTAL); s += .035 * np.sin(2 * np.pi * 55 * t) + .025 * np.sin(2 * np.pi * 82.6 * t)
    s *= np.minimum(1, (TOTAL - t) / .5)
    s = np.tanh(s); s *= .85 / np.abs(s).max()
    with wave.open(str(ruta), "wb") as f:
        f.setnchannels(1); f.setsampwidth(2); f.setframerate(sr); f.writeframes((s * 32767).astype("<i2").tobytes())

def main():
    fotos = {p[1]: Image.open(TOMAS / f"{p[1]}.png").convert("RGB") for p in PLANOS if p[1]}
    fotos["toma_dia_politico"] = sin_sangre(fotos["toma_dia_politico"])
    logo = Image.open(RAIZ / "Marketing/Steam/library_logo.png").convert("RGBA")
    logo = logo.crop(logo.getbbox()); logo = logo.resize((900, round(900 * logo.height / logo.width)), Image.LANCZOS)
    with tempfile.TemporaryDirectory() as tmp:
        wav = Path(tmp) / "a.wav"; sonido(wav)
        ff = subprocess.Popen(["ffmpeg", "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}",
            "-r", str(FPS), "-i", "-", "-i", str(wav), "-c:v", "libx264", "-crf", "20", "-preset", "medium", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", str(SALIDA)], stdin=subprocess.PIPE)
        for dur, toma, a, b, texto, golpe in PLANOS:
            capa = rotulo(texto, (470 if len(texto) > 5 else 330) if toma else 1290, 150 if len(texto) > 5 else 260)
            for i in range(round(dur * FPS)):
                t = i / FPS; k = t / dur; k = k * k * (3 - 2 * k)
                if toma: im = recorte(fotos[toma], a, b, k, t, golpe)
                else:
                    im = Image.new("RGB", (W, H), (20, 16, 26)); z = 1 + .12 * math.exp(-9 * t)
                    l = logo.resize((round(logo.width * z), round(logo.height * z)), Image.BILINEAR)
                    im.paste(l, ((W - l.width) // 2, 720 - l.height // 2), l)
                if toma or t > .6: im.paste(capa, (0, 0), capa)
                if golpe and t < .14: im = Image.blend(im, Image.new("RGB", (W, H), (190, 150, 240)), .75 * (1 - t / .14))
                ff.stdin.write(im.tobytes())
        ff.stdin.close()
        if ff.wait(): raise SystemExit("ffmpeg ha fallado")
main()
