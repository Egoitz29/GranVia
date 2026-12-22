param($Lang = 'es', $Out = $null)
# Idioma de los textos: es (Gran Vía, Signs_Color.png), en (Times Square, Signs_Color_EN.png) o fr (Campos Elíseos,
# Signs_Color_FR.png). Mismo dibujo y mismas celdas en los tres: solo cambian las palabras.
if (-not $Out) {
  $suffix = @{ es = ''; en = '_EN'; fr = '_FR' }[$Lang]
  $Out = "$PSScriptRoot\..\..\..\Assets\_Project\Art\City\Textures\Signs_Color$suffix.png"
}
# Atlas de rótulos 2048x2048 con la paleta de Docs/GuiaDeEstilo.md: placas de color plano, borde grueso, letra
# gorda con sombra de tinta y adornos simples. Nada de degradados fotográficos ni texturas.
#   Arriba (0..1023): 32 rótulos de 512x128 (4 columnas x 8 filas).
#   Fila 1024..1535: 8 carteles de 256x512.  Fila 1536..1791: 4 neones de 512x256 con fondo transparente (alfa = letra).
#   Fila 1792..2047: pantalla LED de la torre del reloj (1024x256, estirada a 2:1 en el panel).
# Toda la letra se dibuja como trazado (GraphicsPath): así lleva interletraje, contorno, sombra dura y dorado a dos
# tintas, y se escala para llenar su caja. Solo fuentes que trae Windows.
# Uso: powershell -NoProfile -File Tools/Blender/City/rotulos.ps1 [-Lang es|en|fr]   (escribe Art/City/Textures/Signs_Color*.png)
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 2048, 2048, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [Drawing.Graphics]::FromImage($b)
$g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
function Hex($x) { [Drawing.ColorTranslator]::FromHtml($x) }
function Brush($x) { if ($x -is [Drawing.Color]) { New-Object Drawing.SolidBrush $x } else { New-Object Drawing.SolidBrush (Hex $x) } }
function Shade($x, [double]$k, [int]$a = 255) {
  $q = if ($x -is [Drawing.Color]) { $x } else { Hex $x }
  [Drawing.Color]::FromArgb($a, [int][math]::Min(255, $q.R * $k), [int][math]::Min(255, $q.G * $k), [int][math]::Min(255, $q.B * $k))
}
function Pt($x, $y) { New-Object Drawing.PointF ([single]$x), ([single]$y) }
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
function Dark($x) { (Hex $x).GetBrightness() -lt 0.4 }

function Rounded($x, $y, $w, $h, $r) {
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure(); $p
}

function Diamond($cx, $cy, $r, $col) {
  $g.FillPolygon((Brush $col), [Drawing.PointF[]]@((Pt $cx ($cy - $r)), (Pt ($cx + $r) $cy), (Pt $cx ($cy + $r)), (Pt ($cx - $r) $cy)))
}

function PenOf($col, $w) { $p = New-Object Drawing.Pen (Shade $col 1), ([single]$w); $p.LineJoin = 'Round'; $p }

# Trazado de un texto a 100 px de eme. Con interletraje ($track, en emes) se compone letra a letra; sin él, de una
# vez (las cursivas enlazan mejor).
$gt = [Drawing.StringFormat]::GenericTypographic.Clone(); $gt.FormatFlags = $gt.FormatFlags -bor [Drawing.StringFormatFlags]::MeasureTrailingSpaces
function TextPath($t, $fam, $st, [double]$track) {
  $ff = New-Object Drawing.FontFamily $fam; $p = New-Object Drawing.Drawing2D.GraphicsPath
  if ($track -eq 0) { $p.AddString($t, $ff, [int]$st, 100, (Pt 0 0), $gt); return ,$p }
  $font = New-Object Drawing.Font $ff, 100, ([Drawing.FontStyle][int]$st), 'Pixel'; $x = 0.0
  foreach ($ch in $t.ToCharArray()) {
    $s = [string]$ch
    $p.AddString($s, $ff, [int]$st, 100, (Pt $x 0), $gt)
    $x += $g.MeasureString($s, $font, (Pt 0 0), $gt).Width + $track * 100
  }
  ,$p
}

# Escala el trazado para que quepa en w x h y lo centra en (cx, cy).
function Place($p, $cx, $cy, $w, $h) {
  $bb = $p.GetBounds(); $k = [math]::Min($w / $bb.Width, $h / $bb.Height)
  $m = New-Object Drawing.Drawing2D.Matrix
  $m.Translate($cx, $cy); $m.Scale($k, $k); $m.Translate(-($bb.X + $bb.Width / 2), -($bb.Y + $bb.Height / 2))
  $p.Transform($m); ,$p
}

function Moved($p, $dx, $dy) { $q = $p.Clone(); $m = New-Object Drawing.Drawing2D.Matrix; $m.Translate($dx, $dy); $q.Transform($m); ,$q }

# Pinta letra: sombra dura desplazada, contorno, relleno y, si $gild, la mitad de abajo un tono más oscuro (dorado
# a dos tintas, sin degradado). $fat engorda la letra con un trazo de su mismo color (para fuentes finas).
function Ink($p, $fill, $outline, $ow, $shadow, $off = 4, $gild = $false, $fat = 0) {
  if ($shadow) {
    $s = Moved $p ([math]::Round($off * 0.75)) $off
    if ($ow + $fat -gt 0) { $g.DrawPath((PenOf $shadow ($ow + $fat)), $s) }
    $g.FillPath((Brush $shadow), $s)
  }
  if ($outline -and $ow -gt 0) { $g.DrawPath((PenOf $outline ($ow + $fat)), $p) }
  if ($fat -gt 0) { $g.DrawPath((PenOf $fill $fat), $p) }
  $g.FillPath((Brush $fill), $p)
  if ($gild) {
    $bb = $p.GetBounds(); $cut = $bb.Y + $bb.Height * 0.55; $st = $g.Save()
    $g.SetClip((New-Object Drawing.RectangleF ($bb.X - 10), $cut, ($bb.Width + 20), $bb.Height))
    $g.FillPath((Brush (Shade $fill 0.72)), $p)
    if ($fat -gt 0) { $g.DrawPath((PenOf (Shade $fill 0.72) $fat), $p) }
    # Brillo: una línea clara justo en el corte, solo dentro de la letra.
    $g.SetClip($p); $g.FillRectangle((Brush (Shade $fill 1.3)), ($bb.X - 10), ($cut - 1.5), ($bb.Width + 20), 2.5)
    $g.Restore($st)
  }
}

# ---------------------------------------------------------------- Rótulos de tienda
# texto | fuente | estilo | interletraje | fondo | letra | borde | plantilla
# Una barra en el texto lo parte en dos líneas: el oficio en versalitas espaciadas arriba y el nombre grande abajo.
# Plantillas: placa (esmalte con tornillos), deco (art déco: bandas, chaflanes y abanicos, todo en mayúsculas),
# oro (letra dorada sobre fondo oscuro con filetes), cinta (banderola con colas plegadas), toldo (cursiva con rúbrica).
$L = @(
 'CAFÉ POSTRERO|Sitka Banner Semibold|0|0.08|madera_o|laton|laton|oro', 'Relojería/La Última Hora|Palatino Linotype|3|0|forja|laton|laton|oro', 'Librería/Epílogo|Sitka Banner Semibold|0|0.04|azul|cornisa|crema|placa', 'Floristería/Siempreviva|Segoe Script|1|0|crudo|verde|verde|toldo',
 'HOTEL REPOSO|Sitka Banner Semibold|0|0.1|tinta|laton|laton|oro', 'Sombrerería/Calavera|Palatino Linotype|3|0|ladrillo_o|crema|crema|cinta', 'Óptica/Luz al Final|Bahnschrift SemiBold Condensed|0|0.08|cornisa|pizarra|cristal|deco', 'Zapatería/Último Paso|Georgia|3|0|madera|cornisa|crema|placa',
 'CINE FINIS|Bahnschrift SemiBold Condensed|0|0.12|rojo|amarillo|amarillo|deco', 'BAR RÉQUIEM|Segoe UI Black|0|0.06|fundicion|rojo|rojo|deco', 'Ultramarinos/El Más Allá|Sitka Banner Semibold|0|0.02|verde|laton|laton|oro', 'Peluquería/Punto Final|Trebuchet MS|1|0.02|crudo|rojo|rojo|placa',
 'Viajes/Solo Ida|Segoe Script|1|0|cristal|azul|cornisa|toldo', 'Pastelería/Dulce Sueño|Gabriola|1|0|terracota|cornisa|crema|cinta', 'Antigüedades/Memento|Palatino Linotype|3|0|parda|laton|laton|oro', 'Teatro/ÚLTIMO ACTO|Sitka Banner Semibold|0|0.1|ladrillo_o|amarillo|laton|cinta',
 'Seguros/La Perpetua|Georgia|1|0.02|azul|cornisa|cornisa|placa', 'Sastrería/Buen Corte|Palatino Linotype|3|0|pizarra|crema|crema|cinta', 'Farmacia/San Blas|Bahnschrift SemiBold|0|0.1|cornisa|verde|verde|deco', 'Lencería/Suspiro|Segoe Script|1|0|crema|ladrillo_o|terracota|toldo',
 'Churros/MARTÍNEZ|Arial Black|0|0.04|amarillo|ladrillo_o|rojo|placa', 'Discos/Silencio|Segoe UI Black|0|0.02|fundicion|amarillo|amarillo|deco', 'Lotería/LA PARCA|Bahnschrift SemiBold Condensed|0|0.1|azul|amarillo|amarillo|deco', 'Juguetes/Eterna Infancia|Georgia|3|0|rojo|crudo|amarillo|cinta',
 'GALERÍAS PERPETUAS|Sitka Banner Semibold|0|0.05|tinta|crema|laton|oro', 'Pensión/Cinco Minutos|Georgia|1|0.02|crema|ladrillo_o|ladrillo|placa', 'Vinos y Velas|Segoe Script|1|0|ladrillo_o|crudo|laton|toldo', 'Mercería/Hilo Fino|Sitka Banner Semibold|0|0.04|forja_luz|cornisa|crema|placa',
 'Taberna/del Olvido|Palatino Linotype|3|0|madera_o|amarillo|laton|cinta', 'Telas/SUDARIO|Bahnschrift SemiBold Condensed|0|0.14|cornisa|fundicion|pizarra|deco', 'Perfumería/Flor Última|Gabriola|1|0|ocre|cornisa|cornisa|toldo', 'ESTANCO 13|Impact|0|0.08|ladrillo|amarillo|amarillo|deco')

# Los mismos rótulos en inglés (Nueva York) y en francés (París): el mismo chiste de la muerte en cada idioma.
$ShopWords = @{
  en = @('LAST CALL CAFÉ', 'Watchmaker/The Final Hour', 'Books/Epilogue', 'Florist/Everlasting',
    'HOTEL REPOSE', 'Hatter/The Skull', 'Optician/Light at the End', 'Shoes/The Last Step',
    'CINEMA FINIS', 'REQUIEM BAR', 'Deli/The Great Beyond', 'Barber/Full Stop',
    'Travel/One Way Only', 'Bakery/Sweet Dreams', 'Antiques/Memento', 'Theater/FINAL ACT',
    'Insurance/Perpetual Life', 'Tailor/Clean Cut', 'Pharmacy/Saint Blaise', 'Lingerie/Last Sigh',
    'Hot Dogs/MURPHY''S', 'Records/Silence', 'Lottery/THE REAPER', 'Toys/Forever Young',
    'PERPETUAL GALLERIES', 'Motel/Five Minutes', 'Wine & Candles', 'Notions/Thin Thread',
    'Tavern/of Oblivion', 'Fabrics/SHROUD', 'Perfumery/Last Bloom', 'SMOKE SHOP 13')
  fr = @('CAFÉ LE DERNIER', 'Horlogerie/La Dernière Heure', 'Librairie/Épilogue', 'Fleuriste/Immortelle',
    'HÔTEL DU REPOS', 'Chapellerie/Le Crâne', 'Opticien/Lumière au Bout', 'Chaussures/Dernier Pas',
    'CINÉMA FINIS', 'BAR REQUIEM', 'Épicerie/L''Au-Delà', 'Coiffeur/Point Final',
    'Voyages/Aller Simple', 'Pâtisserie/Doux Sommeil', 'Antiquités/Memento', 'Théâtre/DERNIER ACTE',
    'Assurances/La Perpétuelle', 'Tailleur/Belle Coupe', 'Pharmacie/Saint-Blaise', 'Lingerie/Soupir',
    'Crêpes/MARTIN', 'Disques/Silence', 'Loterie/LA FAUCHEUSE', 'Jouets/Enfance Éternelle',
    'GALERIES PERPÉTUELLES', 'Pension/Cinq Minutes', 'Vins et Bougies', 'Mercerie/Fil Fin',
    'Taverne/de l''Oubli', 'Tissus/LINCEUL', 'Parfumerie/Dernière Fleur', 'TABAC 13')
}
if ($Lang -ne 'es') {
  for ($i = 0; $i -lt 32; $i++) { $q = $L[$i].Split('|'); $q[0] = $ShopWords[$Lang][$i]; $L[$i] = $q -join '|' }
}

function Fan([double]$cx, [double]$cy, [double]$dir, $col) {
  # Abanico déco: cinco varillas que se abren hacia fuera del rótulo.
  foreach ($a in -50, -25, 0, 25, 50) {
    $r = [math]::PI * $a / 180
    $g.DrawLine((PenOf $col 3), $cx, $cy, ($cx + $dir * 34 * [math]::Cos($r)), ($cy + 34 * [math]::Sin($r)))
  }
  $g.FillEllipse((Brush $col), ($cx - 6), ($cy - 6), 12, 12)
}

for ($i = 0; $i -lt 32; $i++) {
  $p = $L[$i].Split('|'); $x = ($i % 4) * 512; $y = [math]::Floor($i / 4) * 128
  $text = $p[0]; $fam = $p[1]; $st = [int]$p[2]; $track = [double]$p[3]
  $bg = $Pal[$p[4]]; $fg = $Pal[$p[5]]; $edge = $Pal[$p[6]]; $tpl = $p[7]
  $dark = Dark $bg
  $box = 420; $cy = $y + 64 # Caja del nombre.

  switch ($tpl) {
    'placa' {
      $g.FillRectangle((Brush $Pal.tinta), $x, $y, 512, 128)
      $g.FillPath((Brush $edge), (Rounded ($x + 4) ($y + 4) 504 120 24))
      $g.FillPath((Brush $bg), (Rounded ($x + 12) ($y + 12) 488 104 17))
      $g.DrawPath((PenOf $edge 2), (Rounded ($x + 20) ($y + 20) 472 88 11))
      foreach ($sx in ($x + 34), ($x + 478)) { foreach ($sy in ($y + 34), ($y + 94)) {
        $g.FillEllipse((Brush $edge), ($sx - 6), ($sy - 6), 12, 12); $g.DrawLine((PenOf (Shade $edge 0.6) 2), ($sx - 4), ($sy - 4), ($sx + 4), ($sy + 4)) } }
      $box = 392
    }
    'deco' {
      $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
      $g.FillRectangle((Brush $edge), $x, $y, 512, 9); $g.FillRectangle((Brush $edge), $x, ($y + 119), 512, 9)
      $ch = [Drawing.PointF[]]@((Pt ($x + 30) ($y + 18)), (Pt ($x + 482) ($y + 18)), (Pt ($x + 496) ($y + 32)), (Pt ($x + 496) ($y + 96)),
        (Pt ($x + 482) ($y + 110)), (Pt ($x + 30) ($y + 110)), (Pt ($x + 16) ($y + 96)), (Pt ($x + 16) ($y + 32)))
      $g.DrawPolygon((PenOf $edge 3), $ch)
      Fan ($x + 30) ($y + 64) 1 $edge; Fan ($x + 482) ($y + 64) -1 $edge
      $text = $text.ToUpperInvariant(); $box = 360
    }
    'oro' {
      $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
      $g.DrawRectangle((PenOf $edge 4), ($x + 7), ($y + 7), 498, 114)
      $g.DrawRectangle((PenOf $edge 1.5), ($x + 15), ($y + 15), 482, 98)
      # Escuadras en las esquinas y un rombo a cada lado.
      foreach ($k in @(@(15, 15, 1, 1), @(497, 15, -1, 1), @(15, 113, 1, -1), @(497, 113, -1, -1))) {
        $ax = $x + $k[0]; $ay = $y + $k[1]
        $g.FillRectangle((Brush $edge), [math]::Min($ax, $ax + $k[2] * 22), [math]::Min($ay, $ay + $k[3] * 5), 22, 5)
        $g.FillRectangle((Brush $edge), [math]::Min($ax, $ax + $k[2] * 5), [math]::Min($ay, $ay + $k[3] * 22), 5, 22)
      }
      Diamond ($x + 36) ($y + 64) 7 $edge; Diamond ($x + 476) ($y + 64) 7 $edge
      $box = 392
    }
    'cinta' {
      $g.FillRectangle((Brush $Pal.parda), $x, $y, 512, 128)
      $tail = Shade $bg 0.75; $fold = Shade $bg 0.5
      # Colas con muesca, por detrás y algo más bajas; el pliegue, en triángulo oscuro.
      $g.FillPolygon((Brush $tail), [Drawing.PointF[]]@((Pt ($x + 6) ($y + 40)), (Pt ($x + 60) ($y + 40)), (Pt ($x + 60) ($y + 120)), (Pt ($x + 6) ($y + 120)), (Pt ($x + 28) ($y + 80))))
      $g.FillPolygon((Brush $tail), [Drawing.PointF[]]@((Pt ($x + 506) ($y + 40)), (Pt ($x + 452) ($y + 40)), (Pt ($x + 452) ($y + 120)), (Pt ($x + 506) ($y + 120)), (Pt ($x + 484) ($y + 80))))
      $g.FillPolygon((Brush $fold), [Drawing.PointF[]]@((Pt ($x + 44) ($y + 104)), (Pt ($x + 60) ($y + 104)), (Pt ($x + 60) ($y + 120))))
      $g.FillPolygon((Brush $fold), [Drawing.PointF[]]@((Pt ($x + 468) ($y + 104)), (Pt ($x + 452) ($y + 104)), (Pt ($x + 452) ($y + 120))))
      $g.FillRectangle((Brush $bg), ($x + 44), ($y + 8), 424, 96)
      $g.DrawLine((PenOf $edge 2), ($x + 52), ($y + 16), ($x + 460), ($y + 16)); $g.DrawLine((PenOf $edge 2), ($x + 52), ($y + 96), ($x + 460), ($y + 96))
      $box = 380; $cy = $y + 56
    }
    'toldo' {
      $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
      $g.DrawPath((PenOf $edge 6), (Rounded ($x + 8) ($y + 8) 496 112 40))
      $g.DrawPath((PenOf $edge 1.5), (Rounded ($x + 17) ($y + 17) 478 94 32))
      $box = 400
    }
  }

  $shadow = if ($dark) { $Pal.tinta } else { Shade $bg 0.72 }
  $gild = $tpl -eq 'oro'
  $fat = if ($fam -eq 'Gabriola') { 3 } else { 0 }
  $ow = if ($tpl -eq 'oro' -or $tpl -eq 'deco') { 3 } else { 0 }
  $outline = if ($ow -gt 0) { if ($dark) { $Pal.tinta } else { Shade $fg 0.55 } } else { $null }
  $parts = $text.Split('/')
  if ($parts.Length -eq 2) {
    # Oficio en versalitas espaciadas con un filete a cada lado; el nombre debajo, grande.
    $smallFam = if ($tpl -eq 'deco') { 'Bahnschrift SemiBold' } else { 'Sitka Small Semibold' }
    $top = Place (TextPath $parts[0].ToUpperInvariant() $smallFam 0 0.28) ($x + 256) ($cy - 31) 260 19
    $tb = $top.GetBounds()
    $g.FillPath((Brush $edge), $top)
    $g.FillRectangle((Brush $edge), ($x + 256 - $box / 2 + 16), ($tb.Y + $tb.Height / 2 - 1), ($tb.X - 14 - ($x + 256 - $box / 2 + 16)), 2.5)
    $g.FillRectangle((Brush $edge), ($tb.Right + 14), ($tb.Y + $tb.Height / 2 - 1), ($x + 256 + $box / 2 - 16 - $tb.Right - 14), 2.5)
    $h = if ($fam -match 'Script|Gabriola') { 56 } else { 44 }
    $main = Place (TextPath $parts[1] $fam $st $track) ($x + 256) ($cy + 14) ($box - 20) $h
  }
  else {
    $h = if ($fam -match 'Script|Gabriola') { 80 } else { 58 }
    $main = Place (TextPath $text $fam $st $track) ($x + 256) $cy $box $h
  }
  Ink $main $fg $outline $ow $shadow 4 $gild $fat
  if ($tpl -eq 'toldo') {
    # Rúbrica bajo la cursiva.
    $mb = $main.GetBounds(); $yy = [math]::Min($y + 110, $mb.Bottom + 4)
    $pn = PenOf $edge 3; $pn.StartCap = 'Round'; $pn.EndCap = 'Triangle'
    $g.DrawBezier($pn, (Pt ($mb.X + 20) ($yy - 2)), (Pt ($mb.X + $mb.Width * 0.4) ($yy + 6)), (Pt ($mb.X + $mb.Width * 0.7) ($yy - 8)), (Pt ($mb.Right - 6) ($yy)))
  }
}

# ---------------------------------------------------------------- Carteles: título | línea 1 | línea 2 | fondo | letra | acento
$Posters = @('HOY|el último día|de las rebajas|rojo|cornisa|amarillo', 'GRAN FUNCIÓN|«Nadie sale|con vida»|tinta|crema|rojo',
  'VERANO ETERNO|Benidorm|desde 49|azul|cornisa|amarillo', 'LOTERÍA|Le puede|tocar a usted|verde|crudo|amarillo',
  'CAFÉ POSTRERO|Para los que|llegan tarde|madera_o|crema|ocre', '¿HA PENSADO|en el|mañana?|crema|fundicion|rojo',
  'CALAVERAS|sombreros|de toda la vida|fundicion|crema|rojo', 'GRAN VÍA|una calle|con alma|ladrillo_o|cornisa|laton')
$PosterWords = @{
  en = @('TODAY|the last day|of the sale', 'GRAND SHOW|"Nobody gets|out alive"', 'ENDLESS SUMMER|Coney Island|since 1949',
    'LOTTERY|It could|be you', 'LAST CALL|For those who|come too late', 'HAVE YOU|thought about|tomorrow?',
    'SKULLS|hats for|a lifetime', 'TIMES SQUARE|the crossroads|of the world')
  fr = @('AUJOURD''HUI|le dernier jour|des soldes', 'GRAND SPECTACLE|«Personne n''en|sort vivant»', 'ÉTÉ ÉTERNEL|Deauville|depuis 1949',
    'LOTERIE|Ça peut|être vous', 'LE DERNIER|Pour ceux qui|arrivent tard', 'AVEZ-VOUS|pensé|à demain ?',
    'CRÂNES|chapeaux|pour la vie', 'CHAMPS-ÉLYSÉES|la plus belle|avenue')
}
if ($Lang -ne 'es') {
  for ($i = 0; $i -lt 8; $i++) {
    $q = $Posters[$i].Split('|'); $w = $PosterWords[$Lang][$i].Split('|')
    $Posters[$i] = (@($w[0], $w[1], $w[2]) + $q[3..5]) -join '|'
  }
}
for ($i = 0; $i -lt 8; $i++) {
  $p = $Posters[$i].Split('|'); $x = $i * 256; $y = 1024
  $bg = $Pal[$p[3]]; $fg = $Pal[$p[4]]; $ac = $Pal[$p[5]]; $dark = Dark $bg
  $g.FillRectangle((Brush $bg), $x, $y, 256, 512)
  # Rayos de sol en dos tonos del fondo detrás del emblema, solo en la mitad de arriba.
  $st = $g.Save(); $g.SetClip((New-Object Drawing.RectangleF ($x + 18), ($y + 18), 220, 222))
  $ray = Brush (Shade $bg $(if ($dark) { 1.35 } else { 0.9 }))
  for ($k = 0; $k -lt 24; $k += 2) { $g.FillPie($ray, ($x + 128 - 260), ($y + 134 - 260), 520, 520, ($k * 15), 15) }
  $g.Restore($st)
  # Un sol o luna gordo con una figura recortada encima, en dos tintas.
  $g.FillEllipse((Brush $bg), ($x + 40), ($y + 46), 176, 176)
  $g.FillEllipse((Brush $ac), ($x + 48), ($y + 54), 160, 160)
  $sk = Brush $bg
  switch ($i % 4) {
    0 { $g.FillPolygon($sk, [Drawing.PointF[]]@((Pt ($x + 128) ($y + 74)), (Pt ($x + 188) ($y + 204)), (Pt ($x + 68) ($y + 204)))) }
    1 { $g.FillEllipse($sk, ($x + 100), ($y + 40), 150, 150) }
    2 { $g.FillRectangle($sk, ($x + 40), ($y + 146), 180, 20); $g.FillRectangle($sk, ($x + 40), ($y + 182), 180, 14) }
    3 { $g.FillEllipse($sk, ($x + 86), ($y + 98), 32, 36); $g.FillEllipse($sk, ($x + 138), ($y + 98), 32, 36)
        $g.FillPolygon($sk, [Drawing.PointF[]]@((Pt ($x + 128) ($y + 142)), (Pt ($x + 140) ($y + 166)), (Pt ($x + 116) ($y + 166)))) }
  }
  # Marco doble.
  $g.DrawPath((PenOf $fg 6), (Rounded ($x + 10) ($y + 10) 236 492 16))
  $g.DrawPath((PenOf $fg 1.5), (Rounded ($x + 20) ($y + 20) 216 472 9))
  # Título en mayúsculas estrechas espaciadas con sombra dura; debajo, cursiva de imprenta.
  $shadow = if ($dark) { $Pal.tinta } else { Shade $bg 0.7 }
  $t = Place (TextPath $p[0] 'Bahnschrift SemiBold Condensed' 0 0.06) ($x + 128) ($y + 280) 204 56
  Ink $t $fg $null 0 $shadow 4
  $tb = $t.GetBounds()
  $g.FillRectangle((Brush $ac), ($x + 60), ($tb.Bottom + 10), 136, 4)
  $l1 = Place (TextPath $p[1] 'Sitka Small Semibold' 2 0) ($x + 128) ($y + 362) 196 30
  $l2 = Place (TextPath $p[2] 'Sitka Small Semibold' 2 0) ($x + 128) ($y + 402) 196 30
  $g.FillPath((Brush $fg), $l1); $g.FillPath((Brush $fg), $l2)
  $g.FillRectangle((Brush $ac), ($x + 40), ($y + 446), 176, 4); $g.FillRectangle((Brush $ac), ($x + 40), ($y + 454), 176, 2)
  Diamond ($x + 128) ($y + 474) 9 $ac; Diamond ($x + 100) ($y + 474) 4 $ac; Diamond ($x + 156) ($y + 474) 4 $ac
}

# ---------------------------------------------------------------- Neones de azotea, solo letras
# Fondo transparente: el alfa es la silueta y el shader recorta lo demás (las letras flotan sobre su estructura).
# texto | fuente | estilo | interletraje | color
$N = @('HOTEL REPOSO|Sitka Banner Semibold|0|0.12|neon_rosa', 'TÓNICA LETEO|Bahnschrift SemiBold Condensed|0|0.1|ventana',
  'CINE FINIS|Segoe UI Black|0|0.04|neon_cian', 'Almas Grandes|Segoe Script|1|0|neon_rosa')
$NeonWords = @{
  en = @('HOTEL REPOSE', 'LETHE TONIC', 'CINEMA FINIS', 'Big Souls')
  fr = @('HÔTEL DU REPOS', 'TONIC LÉTHÉ', 'CINÉMA FINIS', 'Grandes Âmes')
}
if ($Lang -ne 'es') {
  for ($i = 0; $i -lt 4; $i++) { $q = $N[$i].Split('|'); $q[0] = $NeonWords[$Lang][$i]; $N[$i] = $q -join '|' }
}
for ($i = 0; $i -lt 4; $i++) {
  $p = $N[$i].Split('|'); $x = $i * 512; $y = 1536; $col = Hex $Pal[$p[4]]
  # Transparente pero con el color del tubo: el filtrado no oscurece el borde de la letra.
  $g.CompositingMode = 'SourceCopy'; $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0, $col))), $x, $y, 512, 256); $g.CompositingMode = 'SourceOver'
  $h = if ($p[1] -match 'Script') { 170 } else { 120 }
  $path = Place (TextPath $p[0] $p[1] ([int]$p[2]) ([double]$p[3])) ($x + 256) ($y + 112) 452 $h
  # Tubo de color por fuera y relleno claro: de día se lee como letra pintada y de noche brilla.
  $g.DrawPath((PenOf $col 14), $path)
  $g.FillPath((Brush $Pal.cornisa), $path)
  # Subrayado con una estrella a cada punta.
  $g.FillRectangle((New-Object Drawing.SolidBrush $col), ($x + 92), ($y + 222), 328, 12)
  foreach ($sx in ($x + 70), ($x + 442)) {
    $star = New-Object 'System.Collections.Generic.List[Drawing.PointF]'
    for ($k = 0; $k -lt 10; $k++) { $r = if ($k % 2) { 8 } else { 20 }; $a = [math]::PI * ($k * 36 - 90) / 180; $star.Add((Pt ($sx + $r * [math]::Cos($a)) ($y + 228 + $r * [math]::Sin($a)))) }
    $g.FillPolygon((New-Object Drawing.SolidBrush $col), $star.ToArray())
  }
}

# ---------------------------------------------------------------- Pantalla de la torre (1792..2047, 1024 de ancho)
# El cartel de tónica de Callao: franjas verticales de colores vivos y la marca en amarillo, en diagonal.
# Se dibuja en un lienzo lógico de 512x256 estirado x2 en horizontal (el panel mide 2:1).
$y = 1792
$g.FillRectangle((Brush $Pal.tinta), 0, $y, 1024, 256)
$rnd = New-Object System.Random 1957
# Franjas anchas (múltiplos de 4 px, del tamaño de unos pocos diodos) sin amarillo, que es el de la marca, y
# sin repetir color seguido: así cada franja se distingue y la letra no se pierde.
$cols = @('#D8352F', '#EE7A22', '#3FA84E', '#1F80D0', '#36C2E8', '#F0548A', '#8C4CC8', '#1FA88E', '#E8D9B8')
$sx = 0; $prev = -1
while ($sx -lt 1024) {
  $sw = 12 + 4 * $rnd.Next(7)
  do { $k = $rnd.Next($cols.Length) } while ($k -eq $prev); $prev = $k
  $g.FillRectangle((Brush $cols[$k]), $sx, $y, $sw, 256)
  $sx += $sw
}
$state = $g.Save()
$g.SetClip((New-Object Drawing.Rectangle 0, $y, 1024, 256)) # La banda no se sale del panel.
$g.TranslateTransform(0, $y); $g.ScaleTransform(2, 1)
$g.TranslateTransform(256, 128); $g.RotateTransform(-10)
# Banda de tinta translúcida en diagonal, ribeteada de crema: aparta la marca de las franjas.
$g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(150, 23, 17, 18))), -400, -46, 800, 92)
$g.FillRectangle((Brush $Pal.cornisa), -400, -51, 800, 6); $g.FillRectangle((Brush $Pal.cornisa), -400, 45, 800, 6)
# La marca en cursiva negrita de cartel clásico, centrada y escalada a lo ancho de la banda.
$brand = @{ es = 'Schweppes'; en = 'Lethe Cola'; fr = 'Léthé Tonic' }[$Lang] # Fuera de Madrid, una marca inventada.
$path = Place (TextPath $brand 'Georgia' 3 0) 0 0 460 100
# Sombra de tinta, ribete crema y relleno engordado: trazos de más de un diodo para que se lea en la rejilla.
$shadow = Moved $path 3 4
$g.DrawPath((PenOf $Pal.tinta 6), $shadow); $g.FillPath((Brush $Pal.tinta), $shadow)
$g.DrawPath((PenOf $Pal.cornisa 5), $path)
$g.DrawPath((PenOf '#FFD62E' 1), $path)
$g.FillPath((Brush '#FFD62E'), $path)
$g.Restore($state)

$b.Save((Resolve-Path -LiteralPath (Split-Path $Out) | ForEach-Object { Join-Path $_ (Split-Path $Out -Leaf) }), [Drawing.Imaging.ImageFormat]::Png)
"Escrito $Out"
