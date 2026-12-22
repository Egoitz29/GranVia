param($Out = "$PSScriptRoot\..\..\..\Assets\_Project\Art\City\Textures\Signs_Color_EN.png")
# Atlas de rótulos de Times Square (Signs_Color_EN.png). Mismas celdas que rotulos.ps1, dibujo propio de Nueva York:
# en Times Square casi todo lo que se lee son pantallas, así que cada celda es un anuncio que aguanta verse a 20 m de
# alto: colores planos y saturados, letra gruesa de palo seco, bombillas de marquesina, neón sobre ladrillo, carteles
# de musical. Mismo humor que la Gran Vía (la muerte anda suelta), en inglés.
#   Arriba (0..1023): 32 anuncios de 512x128 (4 columnas x 8 filas). Las pantallas los ponen en grande.
#   Fila 1024..1535: 8 carteles de 256x512. El 3 y el 6 llevan calavera: son los que salen al morir la ciudad.
#   Fila 1536..1791: 4 neones de 512x256 con fondo transparente (alfa = letra).
#   Fila 1792..2047, x 0..1023: la pantalla ancha (lienzo lógico de 512x256 estirado x2; se desplaza en bucle, así
#   que sus bordes empalman).  x 1024..2047: la cinta de titulares, 4 renglones de 64 px que son una sola tira de
#   4096 px (letra blanca sobre negro; el shader la colorea y la hace correr en las cintas de noticias).
# Fuentes: Bebas Neue, Montserrat y Cinzel si están instaladas; si no, Impact, Arial Black y Palatino.
# Uso: powershell -NoProfile -File Tools/Blender/City/rotulos_nueva_york.ps1
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 2048, 2048, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [Drawing.Graphics]::FromImage($b)
$g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'

$Installed = @{}; (New-Object Drawing.Text.InstalledFontCollection).Families | ForEach-Object { $Installed[$_.Name] = $true }
function FontOr($name, $fallback) { if ($Installed.ContainsKey($name)) { $name } else { $fallback } }
$Bebas = FontOr 'Bebas Neue' 'Impact'
$Black = FontOr 'Montserrat Black' 'Arial Black'
$Heavy = FontOr 'Montserrat ExtraBold' 'Arial Black'
$Roman = FontOr 'Cinzel' 'Palatino Linotype'
$Gothic = 'Franklin Gothic Medium'
$Script = 'Segoe Script'

# Paleta de Times Square: los mismos tonos de tinta y crema que la Gran Vía, con los colores de pantalla subidos.
$Pal = @{
  ink = '#120E14'; night = '#1B1622'; brick = '#3A1E1C'; white = '#FFF8EC'; cream = '#F4E6C8'; bulb = '#FFE08A'
  red = '#E5262F'; dred = '#86121A'; yellow = '#FFC91A'; cab = '#F7B800'; cyan = '#2CD5F5'; pink = '#FF3E8A'
  green = '#1FAF5A'; dgreen = '#0B4A2A'; blue = '#1F5FD6'; dblue = '#0B2457'; sky = '#5EB4F0'; purple = '#7A3CF0'
  dpurple = '#2A1150'; orange = '#FF7A1A'; gold = '#E8B84A'; chrome = '#D9DCE3'; steel = '#8C93A0'
}
function Hex($x) { if ($x -is [Drawing.Color]) { return $x }; if ($Pal.ContainsKey($x)) { $x = $Pal[$x] }; [Drawing.ColorTranslator]::FromHtml($x) }
function Brush($x) { New-Object Drawing.SolidBrush (Hex $x) }
function Alpha($x, [int]$a) { $q = Hex $x; [Drawing.Color]::FromArgb($a, $q.R, $q.G, $q.B) }
function Shade($x, [double]$k) {
  $q = Hex $x
  [Drawing.Color]::FromArgb(255, [int][math]::Min(255, $q.R * $k), [int][math]::Min(255, $q.G * $k), [int][math]::Min(255, $q.B * $k))
}
function Pt($x, $y) { New-Object Drawing.PointF ([single]$x), ([single]$y) }
function PenOf($col, $w) { $p = New-Object Drawing.Pen (Hex $col), ([single]$w); $p.LineJoin = 'Round'; $p.StartCap = 'Round'; $p.EndCap = 'Round'; $p }
function Rounded($x, $y, $w, $h, $r) {
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure(); ,$p
}
function Poly($col, $pts) { $g.FillPolygon((Brush $col), [Drawing.PointF[]]$pts) }
function Diamond($cx, $cy, $r, $col) { Poly $col @((Pt $cx ($cy - $r)), (Pt ($cx + $r) $cy), (Pt $cx ($cy + $r)), (Pt ($cx - $r) $cy)) }
function Star($cx, $cy, $r, $col) {
  $s = New-Object 'System.Collections.Generic.List[Drawing.PointF]'
  for ($k = 0; $k -lt 10; $k++) { $rr = if ($k % 2) { $r * 0.42 } else { $r }; $a = [math]::PI * ($k * 36 - 90) / 180; $s.Add((Pt ($cx + $rr * [math]::Cos($a)) ($cy + $rr * [math]::Sin($a)))) }
  $g.FillPolygon((Brush $col), $s.ToArray())
}

$gt = [Drawing.StringFormat]::GenericTypographic.Clone(); $gt.FormatFlags = $gt.FormatFlags -bor [Drawing.StringFormatFlags]::MeasureTrailingSpaces
function TextPath($t, $fam, [int]$st = 0, [double]$track = 0) {
  $ff = New-Object Drawing.FontFamily $fam; $p = New-Object Drawing.Drawing2D.GraphicsPath; $p.FillMode = 'Winding' # Montserrat solapa contornos: sin esto quedan huecos dentro de la letra.
  if ($track -eq 0) { $p.AddString($t, $ff, $st, 100, (Pt 0 0), $gt); return ,$p }
  $font = New-Object Drawing.Font $ff, 100, ([Drawing.FontStyle]$st), 'Pixel'; $x = 0.0
  foreach ($ch in $t.ToCharArray()) {
    $s = [string]$ch
    $p.AddString($s, $ff, $st, 100, (Pt $x 0), $gt)
    $x += $g.MeasureString($s, $font, (Pt 0 0), $gt).Width + $track * 100
  }
  ,$p
}
function Place($p, $cx, $cy, $w, $h) {
  $bb = $p.GetBounds(); $k = [math]::Min($w / $bb.Width, $h / $bb.Height)
  $m = New-Object Drawing.Drawing2D.Matrix
  $m.Translate($cx, $cy); $m.Scale($k, $k); $m.Translate(-($bb.X + $bb.Width / 2), -($bb.Y + $bb.Height / 2))
  $p.Transform($m); ,$p
}
function Moved($p, $dx, $dy) { $q = $p.Clone(); $m = New-Object Drawing.Drawing2D.Matrix; $m.Translate($dx, $dy); $q.Transform($m); ,$q }
# Texto colocado en una caja: (texto, fuente, cx, cy, ancho, alto, estilo, interletraje).
function T($t, $fam, $cx, $cy, $w, $h, $st = 0, $track = 0) { Place (TextPath $t $fam $st $track) $cx $cy $w $h }

# Letra de cartel: sombra dura desplazada, contorno grueso y relleno.
function Ink($p, $fill, $outline = $null, $ow = 0, $shadow = $null, $off = 4) {
  if ($shadow) {
    $s = Moved $p ([math]::Round($off * 0.8)) $off
    if ($ow -gt 0) { $g.DrawPath((PenOf $shadow $ow), $s) }
    $g.FillPath((Brush $shadow), $s)
  }
  if ($outline -and $ow -gt 0) { $g.DrawPath((PenOf $outline $ow), $p) }
  $g.FillPath((Brush $fill), $p)
}
# Neón: halo en tres pasadas translúcidas, el tubo de color y el alma casi blanca.
function Neon($p, $col, $tube = 6) {
  foreach ($w in @(@(($tube * 4.5), 26), @(($tube * 3), 46), @(($tube * 1.9), 90))) { $g.DrawPath((PenOf (Alpha $col $w[1]) $w[0]), $p) }
  $g.DrawPath((PenOf $col $tube), $p)
  $q = Hex $col
  $core = [Drawing.Color]::FromArgb(255, [int](($q.R + 255 * 2) / 3), [int](($q.G + 255 * 2) / 3), [int](($q.B + 255 * 2) / 3))
  $g.DrawPath((PenOf $core ([math]::Max(1.5, $tube * 0.38))), $p)
}
# Bombillas de marquesina a lo largo de un rectángulo; una de cada tres, más apagada.
function Bulbs($x0, $y0, $x1, $y1, $step, $r) {
  $pts = New-Object 'System.Collections.Generic.List[object]'
  for ($x = $x0; $x -le $x1 + 0.1; $x += $step) { $pts.Add(@($x, $y0)); $pts.Add(@($x, $y1)) }
  for ($y = $y0 + $step; $y -lt $y1 - 0.1; $y += $step) { $pts.Add(@($x0, $y)); $pts.Add(@($x1, $y)) }
  $i = 0
  foreach ($q in $pts) {
    $lit = ($i++ % 3) -ne 0
    $g.FillEllipse((Brush (Alpha 'bulb' $(if ($lit) { 70 } else { 25 }))), ($q[0] - $r * 1.9), ($q[1] - $r * 1.9), ($r * 3.8), ($r * 3.8))
    $g.FillEllipse((Brush $(if ($lit) { '#FFF3C4' } else { '#B8924A' })), ($q[0] - $r), ($q[1] - $r), ($r * 2), ($r * 2))
  }
}
# Calavera de cartel: cráneo, mandíbula, cuencas, nariz y dientes.
function Skull($cx, $cy, $r, $col, $hole, $eyes = $null) {
  $g.FillEllipse((Brush $col), ($cx - $r), ($cy - $r), (2 * $r), (1.75 * $r))
  $g.FillPath((Brush $col), (Rounded ($cx - 0.58 * $r) ($cy + 0.35 * $r) (1.16 * $r) (0.78 * $r) (0.22 * $r)))
  $eye = if ($eyes) { $eyes } else { $hole }
  $g.FillEllipse((Brush $hole), ($cx - 0.66 * $r), ($cy - 0.18 * $r), (0.5 * $r), (0.52 * $r))
  $g.FillEllipse((Brush $hole), ($cx + 0.16 * $r), ($cy - 0.18 * $r), (0.5 * $r), (0.52 * $r))
  if ($eyes) {
    $g.FillEllipse((Brush $eye), ($cx - 0.5 * $r), ($cy - 0.02 * $r), (0.18 * $r), (0.18 * $r))
    $g.FillEllipse((Brush $eye), ($cx + 0.32 * $r), ($cy - 0.02 * $r), (0.18 * $r), (0.18 * $r))
  }
  Poly $hole @((Pt $cx ($cy + 0.36 * $r)), (Pt ($cx - 0.12 * $r) ($cy + 0.56 * $r)), (Pt ($cx + 0.12 * $r) ($cy + 0.56 * $r)))
  for ($k = -1; $k -le 1; $k++) { $g.FillRectangle((Brush $hole), ($cx + $k * 0.22 * $r - 0.035 * $r), ($cy + 0.74 * $r), (0.07 * $r), (0.3 * $r)) }
}
function Bricks($x, $y, $w, $h, $base) {
  $g.FillRectangle((Brush $base), $x, $y, $w, $h)
  $mortar = PenOf (Shade $base 0.55) 2
  for ($row = 0; $row * 22 -lt $h; $row++) {
    $yy = $y + $row * 22; $g.DrawLine($mortar, $x, $yy, ($x + $w), $yy)
    for ($xx = $x + ($row % 2) * 24; $xx -lt $x + $w; $xx += 48) { $g.DrawLine($mortar, $xx, $yy, $xx, [math]::Min($y + $h, $yy + 22)) }
  }
}

$g.Clear((Hex 'ink'))

# ---------------------------------------------------------------- Anuncios de 512x128
# plantilla | texto | subtexto | colores (según plantilla)
$Ads = @(
  'marquee|THE FINAL CURTAIN|NOW PLAYING|dred', 'diner|Dead End Diner|OPEN 24 HOURS|red', 'bold|LETHE COLA|FORGET EVERYTHING|dpurple|cyan', 'bodega|GRIM''S DELI|DELI * GROCERY * OPEN 24/7|green',
  'broadway|REQUIEM|A NEW MUSICAL|gold', 'tix|LAST MINUTE TIX|HALF PRICE TODAY|red', 'tv|NEWS 13|FORECAST: GRIM|blue', 'neon|Hotel Eternity|NO CHECKOUT|pink',
  'bold|ONE WAY AIR|FLY NOW * NEVER COME BACK|blue|yellow', 'marquee|REAPER THE MUSICAL|TONIGHT 8PM|night', 'bodega|LAST SLICE PIZZA|$1 SLICE * HOT * FRESH|red', 'neon|Cocktails|LAST CALL|cyan',
  'iny|I NY|TIMES SQUARE|white', 'broadway|THE AFTERLIFE|BEST MUSICAL|cream', 'bold|SOLE SURVIVOR|RUN FOR YOUR LIFE|orange|ink', 'tv|CHANNEL 6 FT|BREAKING NEWS|red',
  'neon|PAWN * GOLD|WE BUY SOULS|yellow', 'marquee|THE LAST ENCORE|ONE NIGHT ONLY|dpurple', 'bodega|24 HR PHARMACY|PRESCRIPTIONS * SNACKS|blue', 'bold|MORI|THE SCENT OF ETERNITY|pink|white',
  'diner|Eternal Bagels|FRESH SINCE 1904|cab', 'tix|SIGHTSEEING|HOP ON * NEVER HOP OFF|yellow', 'bold|GRIM BANK|SAVE IT FOR LATER|dgreen|yellow', 'broadway|CABARET MACABRE|NIGHTLY|red',
  'neon|Tattoo|FOREVER INK|purple', 'bold|EVERYTHING MUST GO|CLOSING SALE|yellow|red', 'tv|SKULL TV|LIVE FROM TIMES SQ|purple', 'bodega|LUCKY 13 SMOKE SHOP|LOTTO * CIGARS * ATM|dred',
  'marquee|NO EXIT|HELD OVER|dblue', 'neon|Karaoke|SING YOUR LAST|green', 'bold|TIMES SQUARE|CROSSROADS OF THE WORLD|red|white', 'bodega|ETERNAL ELECTRONICS|CAMERAS * PHONES * WATCHES|ink')

function Sub($t, $cx, $cy, $w, $h, $col, $track = 0.12) {
  $p = T ($t -replace '\*', [char]0x2022) $Bebas $cx $cy $w $h 0 $track
  $g.FillPath((Brush $col), $p)
}

for ($i = 0; $i -lt 32; $i++) {
  $q = $Ads[$i].Split('|'); $tpl = $q[0]; $main = $q[1]; $sub = $q[2]
  $x = ($i % 4) * 512; $y = [math]::Floor($i / 4) * 128; $cx = $x + 256
  $st = $g.Save(); $g.SetClip((New-Object Drawing.RectangleF $x, $y, 512, 128))
  switch ($tpl) {
    'marquee' {
      # Marquesina de teatro: caja de color con dos hileras de bombillas y el cartel blanco de letras sueltas.
      $bg = $q[3]
      $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
      $g.FillRectangle((Brush (Shade $bg 0.6)), $x, ($y + 118), 512, 10)
      Bulbs ($x + 12) ($y + 11) ($x + 500) ($y + 115) 20 4.2
      $g.FillPath((Brush (Shade $bg 0.55)), (Rounded ($x + 25) ($y + 26) 462 78 6))
      $g.FillPath((Brush 'white'), (Rounded ($x + 29) ($y + 29) 454 70 4))
      # Raíles de las letras.
      foreach ($ry in 50, 77) { $g.FillRectangle((Brush '#D8CDB8'), ($x + 33), ($y + $ry), 446, 2) }
      Sub $sub $cx ($y + 40) 200 11 'red' 0.3
      $p = T $main $Bebas $cx ($y + 72) 420 40 0 0.04
      Ink $p 'ink' $null 0 '#D8CDB8' 2
    }
    'diner' {
      # Cafetería de los cincuenta: bandas de cromo, cursiva roja con ribete blanco y una placa debajo.
      $bg = $q[3]
      $bands = @('#F2F3F6', '#C9CCD4', '#E6E8EE', '#AEB2BC', '#DADDE4', '#9EA3AE')
      for ($k = 0; $k -lt 6; $k++) { $g.FillRectangle((Brush $bands[$k]), $x, ($y + $k * 21.4), 512, 22) }
      $g.FillRectangle((Brush $bg), $x, ($y + 98), 512, 30)
      $g.FillRectangle((Brush 'ink'), $x, ($y + 96), 512, 3)
      Sub $sub $cx ($y + 113) 220 15 'white' 0.25
      Star ($x + 120) ($y + 113) 7 'white'; Star ($x + 392) ($y + 113) 7 'white'
      $p = T $main $Script $cx ($y + 50) 440 74 1
      $s = Moved $p 4 5; $g.DrawPath((PenOf 'ink' 12), $s); $g.FillPath((Brush 'ink'), $s)
      $g.DrawPath((PenOf 'white' 12), $p); $g.DrawPath((PenOf $bg 5), $p); $g.FillPath((Brush $bg), $p)
    }
    'bold' {
      # Anuncio de pantalla: fondo plano, letra gruesa blanca con sombra dura y franjas en diagonal a la derecha.
      $bg = $q[3]; $ac = $q[4]
      $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
      for ($k = 0; $k -lt 4; $k++) {
        $sx = $x + 410 + $k * 26
        Poly $(if ($k % 2) { Shade $bg 0.72 } else { $ac }) @((Pt $sx ($y + 128)), (Pt ($sx + 14) ($y + 128)), (Pt ($sx + 54) $y), (Pt ($sx + 40) $y))
      }
      $textCol = if ((Hex $bg).GetBrightness() -gt 0.55) { 'ink' } else { 'white' }
      $p = T $main $Black ($x + 212) ($y + 52) 370 56
      Ink $p $textCol $null 0 (Shade $bg 0.5) 5
      $g.FillRectangle((Brush $ac), ($x + 30), ($y + 90), 6, 22)
      $sp = T ($sub -replace '\*', [char]0x2022) $Bebas 0 0 1000 18 0 0.14
      $bb = $sp.GetBounds()
      $g.FillPath((Brush $ac), (Moved $sp ($x + 44 - $bb.X) ($y + 101)))
    }
    'bodega' {
      # Fachada de colmado: banda de color con letra grande y la lista de lo que venden en franja amarilla.
      $bg = $q[3]
      $g.FillRectangle((Brush $bg), $x, $y, 512, 88)
      $g.FillRectangle((Brush 'white'), $x, ($y + 88), 512, 4)
      $g.FillRectangle((Brush 'yellow'), $x, ($y + 92), 512, 36)
      $g.DrawRectangle((PenOf 'white' 3), ($x + 8), ($y + 8), 496, 72)
      $p = T $main $Gothic $cx ($y + 45) 440 46
      Ink $p 'white' 'ink' 6 (Shade $bg 0.45) 4
      Sub $sub $cx ($y + 110) 440 20 $(if ($bg -eq 'yellow') { 'ink' } else { Shade $bg 0.9 }) 0.16
    }
    'broadway' {
      # Cartel de musical: negro, filetes dorados, estrellas y el título romano en dos tonos de oro.
      $ac = $q[3]
      $g.FillRectangle((Brush 'ink'), $x, $y, 512, 128)
      $g.DrawRectangle((PenOf 'gold' 3), ($x + 8), ($y + 8), 496, 112)
      $g.DrawRectangle((PenOf 'gold' 1), ($x + 15), ($y + 15), 482, 98)
      foreach ($sx in ($x + 38), ($x + 474)) { Star $sx ($y + 64) 13 'gold' }
      $p = T $main $Roman $cx ($y + 58) 380 50 1 0.06
      $s = Moved $p 3 3; $g.FillPath((Brush '#000000'), $s)
      $g.FillPath((Brush 'gold'), $p)
      $bb = $p.GetBounds(); $cut = $bb.Y + $bb.Height * 0.55
      $st2 = $g.Save(); $g.SetClip($p); $g.IntersectClip((New-Object Drawing.RectangleF $x, $cut, 512, 128))
      $g.FillRectangle((Brush '#B9862F'), $x, $cut, 512, 128); $g.FillRectangle((Brush '#FFE6A3'), $x, ($cut - 1), 512, 2.5)
      $g.Restore($st2)
      Sub $sub $cx ($y + 100) 220 13 $ac 0.4
    }
    'tix' {
      # Taquilla: rojo vivo, recuadro blanco, flechas y la letra condensada enorme.
      $bg = $q[3]
      $g.FillRectangle((Brush $bg), $x, $y, 512, 128)
      $g.DrawPath((PenOf 'white' 4), (Rounded ($x + 10) ($y + 10) 492 108 12))
      $fg = if ($bg -eq 'yellow') { 'ink' } else { 'white' }
      foreach ($k in 0, 1) {
        $ax = $x + 30 + $k * 20
        Poly $fg @((Pt $ax ($y + 44)), (Pt ($ax + 12) ($y + 44)), (Pt ($ax + 28) ($y + 64)), (Pt ($ax + 12) ($y + 84)), (Pt $ax ($y + 84)), (Pt ($ax + 16) ($y + 64)))
        $bx = $x + 482 - $k * 20
        Poly $fg @((Pt $bx ($y + 44)), (Pt ($bx - 12) ($y + 44)), (Pt ($bx - 28) ($y + 64)), (Pt ($bx - 12) ($y + 84)), (Pt $bx ($y + 84)), (Pt ($bx - 16) ($y + 64)))
      }
      $p = T $main $Bebas $cx ($y + 54) 340 62 0 0.03
      Ink $p $fg $null 0 (Shade $bg 0.6) 4
      $g.FillPath((Brush $fg), (Rounded ($cx - 120) ($y + 92) 240 20 10))
      Sub $sub $cx ($y + 102) 210 12 $bg 0.2
    }
    'tv' {
      # Cadena de noticias: logotipo en caja, el nombre, la etiqueta de directo y la cinta de abajo.
      $bg = $q[3]
      $g.FillRectangle((Brush 'night'), $x, $y, 512, 128)
      $g.FillRectangle((Brush $bg), $x, $y, 512, 88)
      $g.FillRectangle((Brush (Shade $bg 0.7)), $x, ($y + 74), 512, 14)
      $g.FillPath((Brush 'white'), (Rounded ($x + 18) ($y + 14) 82 60 8))
      Skull ($x + 59) ($y + 40) 22 $bg 'white'
      $p = T $main $Black ($x + 248) ($y + 44) 270 46
      Ink $p 'white' $null 0 (Shade $bg 0.5) 3
      $g.FillRectangle((Brush 'red'), ($x + 404), ($y + 26), 88, 36)
      $g.FillEllipse((Brush 'white'), ($x + 414), ($y + 38), 12, 12)
      $lp = T 'LIVE' $Black ($x + 462) ($y + 44) 50 22; $g.FillPath((Brush 'white'), $lp)
      $g.FillRectangle((Brush 'yellow'), $x, ($y + 92), 120, 36)
      $bp = T 'BREAKING' $Bebas ($x + 60) ($y + 110) 96 20 0 0.08; $g.FillPath((Brush 'ink'), $bp)
      Sub $sub ($x + 316) ($y + 110) 360 18 'white' 0.1
    }
    'neon' {
      # Neón sobre ladrillo oscuro: el nombre en tubo de color y una línea más fina debajo.
      $bg = $q[3]
      Bricks $x $y 512 128 'brick'
      $g.FillRectangle((Brush (Alpha 'ink' 120)), $x, $y, 512, 128)
      $isScript = $main -cmatch '[a-z]'
      $p = if ($isScript) { T $main $Script $cx ($y + 50) 420 70 1 } else { T ($main -replace '\*', [char]0x2022) $Bebas $cx ($y + 50) 420 60 0 0.06 }
      Neon $p $bg 5
      $sp = T ($sub -replace '\*', [char]0x2022) $Bebas $cx ($y + 106) 260 17 0 0.2
      Neon $sp $(if ($bg -eq 'pink') { 'cyan' } elseif ($bg -eq 'cyan') { 'pink' } else { 'white' }) 2
    }
    'iny' {
      # El de las camisetas, con calavera en lugar de corazón.
      $g.FillRectangle((Brush 'white'), $x, $y, 512, 128)
      $pi = T 'I' $Black ($x + 150) ($y + 54) 40 70
      $g.FillPath((Brush 'ink'), $pi)
      Skull ($x + 226) ($y + 52) 34 'red' 'white'
      $pn = T 'NY' $Black ($x + 334) ($y + 54) 120 70
      $g.FillPath((Brush 'ink'), $pn)
      Sub $sub $cx ($y + 112) 160 13 'red' 0.5
    }
  }
  $g.Restore($st)
}

# ---------------------------------------------------------------- Carteles de 256x512
function PosterFrame($x, $y) { $g.DrawRectangle((PenOf (Alpha 'ink' 160) 4), ($x + 2), ($y + 2), 252, 508) }
for ($i = 0; $i -lt 8; $i++) {
  $x = $i * 256; $y = 1024; $cx = $x + 128
  $st = $g.Save(); $g.SetClip((New-Object Drawing.RectangleF $x, $y, 256, 512))
  switch ($i) {
    0 {
      # THE FINAL CURTAIN: telón rojo, cenefa, foco y la Muerte sola en el escenario.
      $g.FillRectangle((Brush '#1A0B0E'), $x, $y, 256, 512)
      Poly (Alpha '#FFF1C2' 70) @((Pt ($cx - 18) ($y + 40)), (Pt ($cx + 18) ($y + 40)), (Pt ($cx + 74) ($y + 352)), (Pt ($cx - 74) ($y + 352)))
      $g.FillEllipse((Brush (Alpha '#FFF1C2' 110)), ($cx - 78), ($y + 336), 156, 32)
      # La Muerte: capucha y túnica negras, guadaña.
      Poly 'ink' @((Pt $cx ($y + 238)), (Pt ($cx + 26) ($y + 268)), (Pt ($cx + 34) ($y + 352)), (Pt ($cx - 34) ($y + 352)), (Pt ($cx - 26) ($y + 268)))
      $g.FillEllipse((Brush 'ink'), ($cx - 17), ($y + 232), 34, 40)
      $g.FillEllipse((Brush '#F4E6C8'), ($cx - 8), ($y + 246), 16, 18)
      $g.DrawLine((PenOf '#6B4A2A' 4), ($cx + 40), ($y + 230), ($cx + 40), ($y + 352))
      $g.DrawBezier((PenOf '#D9DCE3' 5), ($cx + 40), ($y + 232), ($cx + 20), ($y + 214), ($cx - 10), ($y + 218), ($cx - 26), ($y + 234))
      for ($k = 0; $k -lt 6; $k++) {
        $col = if ($k % 2) { '#9C1520' } else { '#C9232E' }
        $g.FillRectangle((Brush $col), ($x + $k * 14), $y, 14, 370); $g.FillRectangle((Brush $col), ($x + 242 - $k * 14), $y, 14, 370)
      }
      for ($k = 0; $k -lt 9; $k++) { $g.FillEllipse((Brush '#B01C27'), ($x - 14 + $k * 32), ($y + 18), 40, 34) }
      $g.FillRectangle((Brush '#B01C27'), $x, $y, 256, 34); $g.FillRectangle((Brush 'gold'), $x, ($y + 36), 256, 4)
      $g.FillRectangle((Brush '#1A0B0E'), $x, ($y + 370), 256, 142)
      $p = T 'THE FINAL' $Roman $cx ($y + 392) 150 20 1 0.2; $g.FillPath((Brush 'gold'), $p)
      $p = T 'CURTAIN' $Roman $cx ($y + 428) 220 42 1 0.04; $g.FillPath((Brush 'gold'), $p)
      $g.FillRectangle((Brush 'gold'), ($x + 40), ($y + 458), 176, 2)
      Sub 'NOW PLAYING * BROADWAY' $cx ($y + 476) 180 13 'white' 0.2
      Star ($cx - 30) ($y + 497) 6 'gold'; Star $cx ($y + 497) 6 'gold'; Star ($cx + 30) ($y + 497) 6 'gold'
    }
    1 {
      # LETHE COLA: botella con etiqueta, burbujas y la ola cian.
      $g.FillRectangle((Brush 'dpurple'), $x, $y, 256, 512)
      $w = New-Object Drawing.Drawing2D.GraphicsPath
      $w.AddBezier((Pt $x ($y + 300)), (Pt ($x + 80) ($y + 240)), (Pt ($x + 170) ($y + 380)), (Pt ($x + 256) ($y + 310)))
      $w.AddLine((Pt ($x + 256) ($y + 310)), (Pt ($x + 256) ($y + 360))); $w.AddBezier((Pt ($x + 256) ($y + 360)), (Pt ($x + 170) ($y + 430)), (Pt ($x + 80) ($y + 290)), (Pt $x ($y + 350))); $w.CloseFigure()
      $g.FillPath((Brush 'cyan'), $w)
      $rnd = New-Object System.Random 7
      for ($k = 0; $k -lt 26; $k++) { $r = 3 + $rnd.Next(9); $g.DrawEllipse((PenOf (Alpha 'cyan' 160) 2), ($x + 14 + $rnd.Next(228)), ($y + 110 + $rnd.Next(330)), $r, $r) }
      $bot = New-Object Drawing.Drawing2D.GraphicsPath
      $bot.AddLines([Drawing.PointF[]]@((Pt ($cx - 11) ($y + 132)), (Pt ($cx + 11) ($y + 132)), (Pt ($cx + 13) ($y + 190)), (Pt ($cx + 38) ($y + 236)), (Pt ($cx + 36) ($y + 420)), (Pt ($cx - 36) ($y + 420)), (Pt ($cx - 38) ($y + 236)), (Pt ($cx - 13) ($y + 190))))
      $bot.CloseFigure()
      $g.FillPath((Brush '#160A22'), $bot); $g.DrawPath((PenOf 'cyan' 3), $bot)
      $g.FillRectangle((Brush 'pink'), ($cx - 13), ($y + 122), 26, 14)
      $g.FillRectangle((Brush (Alpha 'white' 150)), ($cx - 26), ($y + 246), 6, 160)
      $g.FillRectangle((Brush 'pink'), ($cx - 37), ($y + 286), 74, 54)
      $lp = T 'LETHE' $Black $cx ($y + 313) 62 22; $g.FillPath((Brush 'white'), $lp)
      $p = T 'LETHE' $Black $cx ($y + 50) 210 52; Ink $p 'white' $null 0 'pink' 4
      $p = T 'COLA' $Black $cx ($y + 96) 120 30 0 0.2; $g.FillPath((Brush 'cyan'), $p)
      $p = T 'forget everything.' $Script $cx ($y + 462) 220 40 1; Ink $p 'white' $null 0 '#160A22' 3
    }
    2 {
      # MORI, perfume: rosa, círculo claro, frasco con tapón dorado.
      $g.FillRectangle((Brush 'pink'), $x, $y, 256, 512)
      $g.FillEllipse((Brush '#FF7FAF'), ($cx - 110), ($y + 150), 220, 220)
      $g.FillEllipse((Brush '#FFB3CD'), ($cx - 70), ($y + 190), 140, 140)
      $g.FillPath((Brush (Alpha 'white' 220)), (Rounded ($cx - 46) ($y + 236) 92 124 18))
      $g.FillPath((Brush '#FFD3E2'), (Rounded ($cx - 36) ($y + 260) 72 90 12))
      $g.FillRectangle((Brush 'gold'), ($cx - 14), ($y + 214), 28, 24); $g.FillRectangle((Brush '#B9862F'), ($cx - 14), ($y + 228), 28, 10)
      $lp = T 'MORI' $Roman $cx ($y + 305) 52 16 1; $g.FillPath((Brush '#A3164A'), $lp)
      $p = T 'MORI' $Roman $cx ($y + 80) 200 64 1 0.1; Ink $p 'white' $null 0 '#B8195A' 3
      $p = T 'the scent of eternity' $Roman $cx ($y + 132) 200 16 0 0.04; $g.FillPath((Brush 'white'), $p)
      $g.FillRectangle((Brush 'white'), ($x + 60), ($y + 420), 136, 2)
      Sub 'NEW FRAGRANCE' $cx ($y + 448) 170 20 'white' 0.3
    }
    3 {
      # REAPER (con calavera): sale cuando la ciudad muere.
      $g.FillRectangle((Brush 'ink'), $x, $y, 256, 512)
      for ($k = 0; $k -lt 24; $k += 2) { $g.FillPie((Brush '#2A1A12'), ($cx - 300), ($y + 210 - 300), 600, 600, ($k * 15), 15) }
      Skull $cx ($y + 205) 88 'cream' 'ink' 'red'
      Sub '* * * * *  TO DIE FOR' $cx ($y + 40) 200 16 'gold' 0.2
      $p = T 'REAPER' $Roman $cx ($y + 392) 220 54 1 0.06
      $g.FillPath((Brush '#000000'), (Moved $p 3 3)); $g.FillPath((Brush 'gold'), $p)
      Sub 'THE MUSICAL' $cx ($y + 438) 150 18 'white' 0.4
      $g.FillRectangle((Brush 'gold'), ($x + 30), ($y + 470), 196, 2)
      Sub 'BROADWAY * NIGHTLY' $cx ($y + 488) 150 12 'gold' 0.3
    }
    4 {
      # SOLE SURVIVOR, zapatillas: naranja, rayas de velocidad y la zapatilla.
      $g.FillRectangle((Brush 'orange'), $x, $y, 256, 512)
      for ($k = 0; $k -lt 7; $k++) { $g.FillRectangle((Brush (Alpha 'white' 120)), ($x + 10), ($y + 220 + $k * 16), (60 + ($k * 37) % 70), 6) }
      $shoe = [Drawing.PointF[]]@((Pt ($x + 62) ($y + 300)), (Pt ($x + 96) ($y + 230)), (Pt ($x + 132) ($y + 226)), (Pt ($x + 150) ($y + 262)), (Pt ($x + 222) ($y + 280)), (Pt ($x + 236) ($y + 304)), (Pt ($x + 236) ($y + 316)), (Pt ($x + 62) ($y + 316)))
      $g.FillPolygon((Brush 'white'), $shoe)
      $g.FillRectangle((Brush 'ink'), ($x + 58), ($y + 314), 182, 16)
      foreach ($k in 0, 1, 2) { $g.DrawLine((PenOf 'ink' 6), ($x + 120 + $k * 22), ($y + 296), ($x + 140 + $k * 22), ($y + 262)) }
      $p = T 'SOLE' $Black $cx ($y + 70) 200 64; Ink $p 'ink' $null 0 '#B44F0A' 4
      $p = T 'SURVIVOR' $Black $cx ($y + 136) 210 40; Ink $p 'white' $null 0 '#B44F0A' 4
      $g.FillRectangle((Brush 'ink'), $x, ($y + 420), 256, 60)
      Sub 'RUN FOR YOUR LIFE' $cx ($y + 450) 200 24 'orange' 0.12
    }
    5 {
      # I (calavera) NY.
      $g.FillRectangle((Brush 'white'), $x, $y, 256, 512)
      $p = T 'I' $Black ($x + 70) ($y + 150) 54 120; $g.FillPath((Brush 'ink'), $p)
      Skull ($x + 168) ($y + 148) 58 'red' 'white'
      $p = T 'NY' $Black $cx ($y + 300) 200 120; $g.FillPath((Brush 'ink'), $p)
      $g.FillRectangle((Brush 'red'), ($x + 40), ($y + 392), 176, 4)
      Sub 'TIMES SQUARE' $cx ($y + 426) 170 26 'ink' 0.25
      Sub 'SOUVENIRS * 2ND FLOOR' $cx ($y + 462) 160 14 'red' 0.2
    }
    6 {
      # THE END, película de miedo (con calavera): sale cuando la ciudad muere.
      $g.FillRectangle((Brush '#0B241A'), $x, $y, 256, 512)
      $g.FillEllipse((Brush '#D9E89A'), ($cx - 100), ($y + 70), 200, 200)
      $g.FillEllipse((Brush '#C2D67F'), ($cx - 40), ($y + 110), 30, 24); $g.FillEllipse((Brush '#C2D67F'), ($cx + 40), ($y + 190), 22, 18)
      Skull $cx ($y + 225) 72 'cream' '#0B241A'
      # Lápidas y hierba.
      foreach ($k in @(@(40, 34), @(206, 28))) { $g.FillPath((Brush '#2F4A3A'), (Rounded ($x + $k[0] - 18) ($y + 330 - $k[1]) 36 ($k[1] + 40) 14)) }
      $g.FillRectangle((Brush '#081A12'), $x, ($y + 350), 256, 162)
      $p = T 'THE END' $Bebas $cx ($y + 400) 220 72 0 0.04; Ink $p 'cream' $null 0 '#000000' 4
      $g.FillRectangle((Brush 'red'), ($x + 50), ($y + 446), 156, 3)
      Sub 'IN THEATERS FRIDAY THE 13TH' $cx ($y + 470) 210 15 '#D9E89A' 0.1
    }
    7 {
      # ONE WAY AIR: cielo, avión que sube con su estela y la ciudad abajo.
      $g.FillRectangle((Brush 'sky'), $x, $y, 256, 512)
      $g.FillEllipse((Brush '#FFE7A0'), ($x + 160), ($y + 140), 70, 70)
      $g.DrawBezier((PenOf (Alpha 'white' 200) 7), ($x + 10), ($y + 360), ($x + 60), ($y + 330), ($x + 110), ($y + 290), ($x + 150), ($y + 230))
      $plane = [Drawing.PointF[]]@((Pt ($x + 196) ($y + 172)), (Pt ($x + 186) ($y + 196)), (Pt ($x + 210) ($y + 214)), (Pt ($x + 200) ($y + 220)), (Pt ($x + 176) ($y + 210)), (Pt ($x + 160) ($y + 236)), (Pt ($x + 168) ($y + 250)), (Pt ($x + 158) ($y + 254)), (Pt ($x + 146) ($y + 240)), (Pt ($x + 132) ($y + 236)), (Pt ($x + 136) ($y + 226)), (Pt ($x + 152) ($y + 226)), (Pt ($x + 168) ($y + 198)), (Pt ($x + 148) ($y + 176)), (Pt ($x + 156) ($y + 170)), (Pt ($x + 182) ($y + 184)))
      $g.FillPolygon((Brush 'white'), $plane)
      $rnd = New-Object System.Random 3; $sx = $x
      while ($sx -lt $x + 256) { $w = 16 + $rnd.Next(22); $h = 40 + $rnd.Next(90); $g.FillRectangle((Brush 'dblue'), $sx, ($y + 420 - $h), $w, ($h + 100)); $sx += $w + 2 }
      $g.FillRectangle((Brush 'dblue'), $x, ($y + 420), 256, 92)
      $p = T 'ONE WAY' $Black $cx ($y + 56) 210 46; Ink $p 'white' $null 0 'dblue' 4
      $p = T 'AIR' $Black $cx ($y + 108) 110 40 0 0.3; $g.FillPath((Brush 'yellow'), $p)
      Sub 'FLY NOW.' $cx ($y + 448) 120 20 'white' 0.2
      Sub 'NEVER COME BACK.' $cx ($y + 478) 180 18 'yellow' 0.2
    }
  }
  $g.Restore($st)
}

# ---------------------------------------------------------------- Neones de 512x256 (transparentes)
$N = @('HOTEL|pink', 'OPEN 24 HRS|red', 'BAR|cyan', 'Pizza|yellow')
for ($i = 0; $i -lt 4; $i++) {
  $q = $N[$i].Split('|'); $x = $i * 512; $y = 1536; $col = Hex $q[1]
  $g.CompositingMode = 'SourceCopy'; $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0, $col))), $x, $y, 512, 256); $g.CompositingMode = 'SourceOver'
  $path = if ($q[0] -cmatch '[a-z]') { T $q[0] $Script ($x + 256) ($y + 150) 440 150 1 } else { T $q[0] $Bebas ($x + 256) ($y + 150) 452 130 0 0.06 }
  $g.DrawPath((PenOf $col 14), $path)
  $g.FillPath((Brush 'white'), $path)
  $g.FillRectangle((New-Object Drawing.SolidBrush $col), ($x + 92), ($y + 230), 328, 10)
}

# ---------------------------------------------------------------- Pantalla ancha (x 0..1023, y 1792..2047)
# Lienzo lógico de 512x256 estirado x2. Corre en bucle: la ola da un número entero de vueltas y los bordes son fondo.
$y = 1792
$g.FillRectangle((Brush 'dpurple'), 0, $y, 1024, 256)
$st = $g.Save()
$g.SetClip((New-Object Drawing.Rectangle 0, $y, 1024, 256))
$g.TranslateTransform(0, $y); $g.ScaleTransform(2, 1)
for ($k = 0; $k -lt 16; $k++) { $g.FillRectangle((Brush (Alpha 'purple' $(if ($k % 2) { 70 } else { 30 }))), ($k * 32), 0, 32, 256) }
$wave = New-Object 'System.Collections.Generic.List[Drawing.PointF]'
for ($k = 0; $k -le 64; $k++) { $u = $k * 8; $wave.Add((Pt $u (178 + 18 * [math]::Sin($u / 512 * 4 * [math]::PI)))) }
for ($k = 64; $k -ge 0; $k--) { $u = $k * 8; $wave.Add((Pt $u (204 + 18 * [math]::Sin($u / 512 * 4 * [math]::PI + 0.6)))) }
$g.FillPolygon((Brush 'cyan'), $wave.ToArray())
foreach ($bx in 70, 442) {
  $g.FillPath((Brush '#160A22'), (Rounded ($bx - 22) 70 44 120 10)); $g.FillRectangle((Brush '#160A22'), ($bx - 8), 40, 16, 36)
  $g.FillRectangle((Brush 'pink'), ($bx - 9), 34, 18, 10); $g.FillRectangle((Brush 'pink'), ($bx - 22), 110, 44, 34)
  $g.FillRectangle((Brush (Alpha 'white' 140)), ($bx - 15), 80, 4, 100)
}
$p = T 'LETHE COLA' $Black 256 104 300 74; Ink $p 'white' $null 0 'pink' 5
$p = T 'FORGET EVERYTHING' $Bebas 256 160 220 26 0 0.3; $g.FillPath((Brush 'cyan'), $p)
$g.Restore($st)

# ---------------------------------------------------------------- Cinta de titulares (x 1024..2047, y 1792..2047)
# Una tira de 4096x64 partida en cuatro renglones de 1024. Letra blanca sobre negro; el shader la tiñe.
$News = @('BREAKING: DOW FALLS 13 POINTS', 'FORECAST: GRIM', '"THE FINAL CURTAIN" EXTENDED FOREVER', 'HOME TEAM 0, REAPER 9',
  'SUBWAY NOW RUNS ONE WAY ONLY', 'MAYOR: "NOBODY GETS OUT ALIVE"')
$strip = New-Object Drawing.Bitmap 4096, 64, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
$sg = [Drawing.Graphics]::FromImage($strip); $sg.SmoothingMode = 'AntiAlias'; $sg.Clear([Drawing.Color]::Black)
$paths = @(); $total = 0.0; $gap = 70.0
foreach ($n in $News) { $p = TextPath $n $Bebas 0 0.03; $bb = $p.GetBounds(); $paths += ,$p; $total += $bb.Width + $gap }
$cap = $paths[0].GetBounds().Height
$k = 44.0 / $cap; $kx = 4096.0 / ($total * $k) # Escala vertical fija; la horizontal ajusta la tira exacta.
$xx = $gap / 2 * $k * $kx
foreach ($p in $paths) {
  $bb = $p.GetBounds(); $m = New-Object Drawing.Drawing2D.Matrix
  $m.Translate($xx, 32); $m.Scale(($k * $kx), $k); $m.Translate(-$bb.X, -($bb.Y + $bb.Height / 2))
  $p.Transform($m); $sg.FillPath([Drawing.Brushes]::White, $p)
  $xx += ($bb.Width + $gap) * $k * $kx
  $dx = $xx - $gap / 2 * $k * $kx; $r = 9
  $sg.FillPolygon([Drawing.Brushes]::White, [Drawing.PointF[]]@((Pt $dx (32 - $r)), (Pt ($dx + $r) 32), (Pt $dx (32 + $r)), (Pt ($dx - $r) 32)))
}
for ($k = 0; $k -lt 4; $k++) {
  $g.DrawImage($strip, (New-Object Drawing.Rectangle 1024, (1792 + $k * 64), 1024, 64), (New-Object Drawing.Rectangle ($k * 1024), 0, 1024, 64), 'Pixel')
}

$b.Save((Resolve-Path -LiteralPath (Split-Path $Out) | ForEach-Object { Join-Path $_ (Split-Path $Out -Leaf) }), [Drawing.Imaging.ImageFormat]::Png)
"Escrito $Out"
