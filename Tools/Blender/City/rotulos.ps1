param($Out = "$PSScriptRoot\..\..\..\Assets\_Project\Art\City\Textures\Signs_Color.png")
# Atlas de rótulos 2048x2048 con la paleta de Docs/GuiaDeEstilo.md: placas de color plano, borde grueso, letra
# gorda con sombra de tinta y adornos simples. Nada de degradados fotográficos ni texturas.
#   Arriba (0..1023): 32 rótulos de 512x128 (4 columnas x 8 filas).
#   Fila 1024..1535: 8 carteles de 256x512.  Fila 1536..1791: 4 neones de 512x256 sobre tinta.
# Uso: powershell -NoProfile -File Tools/Blender/City/rotulos.ps1   (escribe Art/City/Textures/Signs_Color.png)
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 2048, 2048, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [Drawing.Graphics]::FromImage($b)
$g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
function Hex($x) { [Drawing.ColorTranslator]::FromHtml($x) }
function Brush($x) { New-Object Drawing.SolidBrush (Hex $x) }
$g.Clear((Hex '#171112'))
$c = New-Object Drawing.StringFormat; $c.Alignment = 'Center'; $c.LineAlignment = 'Center'

# Paleta.
$Pal = @{
  tinta = '#171112'; parda = '#231A17'; cornisa = '#F3EAD8'; crema = '#EBD9BA'; arena = '#D9B98E'; ocre = '#CF9B5C'
  terracota = '#C9805F'; ladrillo = '#B0614A'; ladrillo_o = '#87473A'; pizarra = '#4F5866'; fundicion = '#34322F'
  forja = '#3E5248'; forja_luz = '#557063'; laton = '#C9A15A'; madera = '#A8754B'; madera_o = '#7A5236'
  rojo = '#C8453A'; verde = '#3F7A5A'; crudo = '#EFE3C8'; cristal = '#8FB8C9'; azul = '#2F5E9E'; amarillo = '#F0C04A'
  neon_rosa = '#FF5C8A'; neon_cian = '#5CE1FF'; ventana = '#FFD08A'; farola = '#FFB86B'
}

function Fit($t, $fam, $st, $w, $h, $max) {
  $s = $max
  do { $f = New-Object Drawing.Font $fam, $s, ([Drawing.FontStyle]$st), 'Pixel'; $z = $g.MeasureString($t, $f); $s -= 2 }
  while (($z.Width -gt $w -or $z.Height -gt $h) -and $s -gt 10)
  $f
}

function Rounded($x, $y, $w, $h, $r) {
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure(); $p
}

function Diamond($cx, $cy, $r, $col) {
  $pts = [Drawing.PointF[]]@((New-Object Drawing.PointF $cx, ($cy - $r)), (New-Object Drawing.PointF ($cx + $r), $cy),
                             (New-Object Drawing.PointF $cx, ($cy + $r)), (New-Object Drawing.PointF ($cx - $r), $cy))
  $g.FillPolygon((Brush $col), $pts)
}

# Texto gordo con sombra de tinta desplazada (se lee de lejos).
function Lettering($t, $f, $rect, $col, $shadow) {
  $sr = New-Object Drawing.RectangleF ($rect.X + 4), ($rect.Y + 5), $rect.Width, $rect.Height
  $g.DrawString($t, $f, (Brush $shadow), $sr, $c)
  $g.DrawString($t, $f, (Brush $col), $rect, $c)
}

# ---------------------------------------------------------------- Rótulos: texto | fuente | estilo | fondo | letra | borde
$L = @(
 'CAFÉ POSTRERO|Georgia|1|madera_o|crema|laton', 'Relojería La Última Hora|Palatino Linotype|3|forja|laton|laton', 'LIBRERÍA EPÍLOGO|Georgia|1|azul|cornisa|crema', 'Floristería Siempreviva|Segoe Script|1|crudo|verde|verde',
 'HOTEL REPOSO|Palatino Linotype|1|tinta|laton|laton', 'Sombrerería Calavera|Palatino Linotype|3|ladrillo_o|crema|crema', 'ÓPTICA LUZ AL FINAL|Bahnschrift SemiBold|0|cornisa|pizarra|cristal', 'Zapatería Último Paso|Georgia|1|madera|cornisa|crema',
 'CINE FINIS|Impact|0|rojo|amarillo|amarillo', 'BAR RÉQUIEM|Arial Black|0|fundicion|rojo|rojo', 'Ultramarinos El Más Allá|Georgia|1|verde|crudo|laton', 'Peluquería Punto Final|Trebuchet MS|1|crudo|rojo|rojo',
 'Viajes Solo Ida|Trebuchet MS|3|cristal|azul|cornisa', 'PASTELERÍA DULCE SUEÑO|Georgia|1|terracota|cornisa|crema', 'Antigüedades Memento|Palatino Linotype|3|parda|laton|laton', 'TEATRO ÚLTIMO ACTO|Palatino Linotype|1|ladrillo_o|amarillo|laton',
 'Seguros La Perpetua|Georgia|1|azul|cornisa|cornisa', 'Sastrería Buen Corte|Palatino Linotype|1|pizarra|crema|crema', 'FARMACIA SAN BLAS|Bahnschrift SemiBold|0|cornisa|verde|verde', 'Lencería Suspiro|Segoe Script|1|crema|ladrillo_o|terracota',
 'CHURROS MARTÍNEZ|Arial Black|0|amarillo|ladrillo_o|rojo', 'Discos Silencio|Trebuchet MS|1|fundicion|amarillo|amarillo', 'LOTERÍA LA PARCA|Arial Black|0|azul|amarillo|amarillo', 'Juguetes Eterna Infancia|Georgia|3|rojo|crudo|amarillo',
 'GALERÍAS PERPETUAS|Palatino Linotype|1|tinta|crema|laton', 'Pensión Cinco Minutos|Georgia|1|crema|ladrillo_o|ladrillo', 'Vinos y Velas|Segoe Script|1|ladrillo_o|crudo|laton', 'MERCERÍA HILO FINO|Georgia|1|forja_luz|cornisa|crema',
 'Taberna del Olvido|Palatino Linotype|3|madera_o|amarillo|laton', 'TELAS SUDARIO|Bahnschrift SemiBold|0|cornisa|fundicion|pizarra', 'Perfumería Flor Última|Palatino Linotype|3|ocre|cornisa|cornisa', 'ESTANCO 13|Impact|0|ladrillo|amarillo|amarillo')
for ($i = 0; $i -lt 32; $i++) {
  $p = $L[$i].Split('|'); $x = ($i % 4) * 512; $y = [math]::Floor($i / 4) * 128
  $bg = $Pal[$p[3]]; $fg = $Pal[$p[4]]; $edge = $Pal[$p[5]]
  $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
  # Borde grueso redondeado y una línea fina por dentro.
  $g.DrawPath((New-Object Drawing.Pen (Hex $edge), ([single]7)), (Rounded ($x + 10) ($y + 10) 492 108 18))
  $g.DrawPath((New-Object Drawing.Pen (Hex $edge), ([single]2)), (Rounded ($x + 20) ($y + 20) 472 88 11))
  Diamond ($x + 38) ($y + 64) 9 $edge; Diamond ($x + 474) ($y + 64) 9 $edge
  $shadow = if ((Hex $bg).GetBrightness() -lt 0.4) { $Pal.tinta } else { $null }
  $f = Fit $p[0] $p[1] $p[2] 400 80 64
  $r = New-Object Drawing.RectangleF ($x + 6), ($y + 4), 500, 124
  if ($shadow) { Lettering $p[0] $f $r $fg $shadow }
  else { $g.DrawString($p[0], $f, (New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(70, (Hex $Pal.tinta)))), (New-Object Drawing.RectangleF ($x + 9), ($y + 8), 500, 124), $c); $g.DrawString($p[0], $f, (Brush $fg), $r, $c) }
}

# ---------------------------------------------------------------- Carteles: título | línea 1 | línea 2 | fondo | letra | acento
$Posters = @('HOY|el último día|de las rebajas|rojo|cornisa|amarillo', 'GRAN FUNCIÓN|«Nadie sale|con vida»|tinta|crema|rojo',
  'VERANO ETERNO|Benidorm|desde 49|azul|cornisa|amarillo', 'LOTERÍA|Le puede|tocar a usted|verde|crudo|amarillo',
  'CAFÉ POSTRERO|Para los que|llegan tarde|madera_o|crema|ocre', '¿HA PENSADO|en el|mañana?|crema|fundicion|rojo',
  'CALAVERAS|sombreros|de toda la vida|fundicion|crema|rojo', 'GRAN VÍA|una calle|con alma|ladrillo_o|cornisa|laton')
for ($i = 0; $i -lt 8; $i++) {
  $p = $Posters[$i].Split('|'); $x = $i * 256; $y = 1024
  $bg = $Pal[$p[3]]; $fg = $Pal[$p[4]]; $ac = $Pal[$p[5]]
  $g.FillRectangle((Brush $bg), $x, $y, 256, 512)
  # Un sol o luna gordo con una figura recortada encima, en dos tintas.
  $g.FillEllipse((Brush $ac), ($x + 48), ($y + 54), 160, 160)
  $sk = Brush $bg
  switch ($i % 4) {
    0 { $g.FillPolygon($sk, [Drawing.PointF[]]@((New-Object Drawing.PointF ($x + 128), ($y + 74)), (New-Object Drawing.PointF ($x + 188), ($y + 204)), (New-Object Drawing.PointF ($x + 68), ($y + 204)))) }
    1 { $g.FillEllipse($sk, ($x + 100), ($y + 40), 150, 150) }
    2 { $g.FillRectangle($sk, ($x + 40), ($y + 146), 180, 20); $g.FillRectangle($sk, ($x + 40), ($y + 182), 180, 14) }
    3 { $g.FillEllipse($sk, ($x + 86), ($y + 98), 32, 36); $g.FillEllipse($sk, ($x + 138), ($y + 98), 32, 36)
        $g.FillPolygon($sk, [Drawing.PointF[]]@((New-Object Drawing.PointF ($x + 128), ($y + 142)), (New-Object Drawing.PointF ($x + 140), ($y + 166)), (New-Object Drawing.PointF ($x + 116), ($y + 166)))) }
  }
  $g.DrawPath((New-Object Drawing.Pen (Hex $fg), ([single]6)), (Rounded ($x + 12) ($y + 12) 232 488 16))
  $f = Fit $p[0] 'Impact' 0 224 74 60
  $title = New-Object Drawing.RectangleF $x, ($y + 244), 256, 76
  if ((Hex $bg).GetBrightness() -lt 0.4) { Lettering $p[0] $f $title $fg $Pal.tinta } else { $g.DrawString($p[0], $f, (Brush $fg), $title, $c) }
  $f = Fit $p[1] 'Georgia' 3 216 50 38; $g.DrawString($p[1], $f, (Brush $fg), (New-Object Drawing.RectangleF $x, ($y + 326), 256, 50), $c)
  $f = Fit $p[2] 'Georgia' 3 216 50 38; $g.DrawString($p[2], $f, (Brush $fg), (New-Object Drawing.RectangleF $x, ($y + 372), 256, 50), $c)
  $g.FillRectangle((Brush $ac), ($x + 44), ($y + 446), 168, 10)
  Diamond ($x + 128) ($y + 472) 10 $ac
}

# ---------------------------------------------------------------- Neones de azotea sobre tinta
$N = @('HOTEL REPOSO|Palatino Linotype|neon_rosa', 'TÓNICA LETEO|Segoe Script|ventana', 'CINE FINIS|Impact|neon_cian', 'Almas Grandes|Segoe Script|neon_rosa')
for ($i = 0; $i -lt 4; $i++) {
  $p = $N[$i].Split('|'); $x = $i * 512; $y = 1536
  $g.FillRectangle((Brush $Pal.tinta), $x, $y, 512, 256)
  $f = Fit $p[0] $p[1] 1 460 150 110; $r = New-Object Drawing.RectangleF $x, ($y + 16), 512, 200; $col = Hex $Pal[$p[2]]
  $path = New-Object Drawing.Drawing2D.GraphicsPath; $path.AddString($p[0], $f.FontFamily, 1, $f.Size, $r, $c)
  # Halo en tres escalones limpios (no un difuminado) y el tubo claro encima.
  foreach ($w in 26, 16, 9) { $pn = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(55, $col)), ([single]$w); $pn.LineJoin = 'Round'; $g.DrawPath($pn, $path) }
  $tube = New-Object Drawing.Pen $col, ([single]6); $tube.LineJoin = 'Round'; $g.DrawPath($tube, $path)
  $g.FillPath((Brush $Pal.cornisa), $path)
  $g.FillRectangle((New-Object Drawing.SolidBrush $col), ($x + 70), ($y + 224), 372, 8)
}

$b.Save((Resolve-Path -LiteralPath (Split-Path $Out) | ForEach-Object { Join-Path $_ (Split-Path $Out -Leaf) }), [Drawing.Imaging.ImageFormat]::Png)
"Escrito $Out"
