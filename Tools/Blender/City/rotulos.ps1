param($Out)
# Atlas 2048x2048. Arriba (0..1023): 32 rotulos de 512x128 (4 col x 8 fil). Abajo: 8 carteles de 256x512 (fila 1) y 4 neones de 512x256 + 4 toldos (fila 2).
Add-Type -AssemblyName System.Drawing
$b=New-Object Drawing.Bitmap 2048,2048,([Drawing.Imaging.PixelFormat]::Format32bppArgb); $g=[Drawing.Graphics]::FromImage($b)
$g.SmoothingMode='AntiAlias'; $g.TextRenderingHint='AntiAliasGridFit'; $g.Clear([Drawing.Color]::FromArgb(255,30,30,32))
$c=New-Object Drawing.StringFormat; $c.Alignment='Center'; $c.LineAlignment='Center'
function Fit($t,$fam,$st,$w,$h,$max){ $s=$max; do{ $f=New-Object Drawing.Font $fam,$s,([Drawing.FontStyle]$st),'Pixel'; $z=$g.MeasureString($t,$f); $s-=2 }while(($z.Width -gt $w -or $z.Height -gt $h) -and $s -gt 10); $f }
function Hex($x){ [Drawing.ColorTranslator]::FromHtml($x) }
$L=@(
'CAFÉ POSTRERO|Georgia|3|#3b1f14|#f0d9a8','Relojería La Última Hora|Palatino Linotype|1|#10241c|#e8c66a','LIBRERÍA EPÍLOGO|Georgia|1|#1d2b45|#efe6cf','Floristería Siempreviva|Segoe Script|1|#e9e2cf|#4a6b2c',
'HOTEL REPOSO|Palatino Linotype|1|#0f0f12|#f2d48a','Sombrerería Calavera|Palatino Linotype|3|#5a1216|#f3e3c0','ÓPTICA LUZ AL FINAL|Trebuchet MS|1|#e8eef0|#1c4f6b','Zapatería Último Paso|Georgia|1|#6b4a24|#fbeccb',
'CINE FINIS|Impact|0|#a3141a|#ffe9b0','BAR RÉQUIEM|Rockwell|1|#14161a|#e2574c','Ultramarinos El Más Allá|Georgia|1|#1f4a3a|#f4e7bf','Peluquería Punto Final|Trebuchet MS|1|#f0e8de|#8a2430',
'Viajes Solo Ida|Trebuchet MS|3|#1d6a8c|#ffffff','PASTELERÍA DULCE SUEÑO|Georgia|1|#f3c9c4|#6b2236','Antigüedades Memento|Palatino Linotype|3|#3a2c1c|#d9b26a','TEATRO ÚLTIMO ACTO|Palatino Linotype|1|#4a0d14|#f5cf7a',
'Seguros La Perpetua|Georgia|1|#1b2f55|#f0f0f0','Sastrería Buen Corte|Palatino Linotype|1|#20242c|#d8d2c2','FARMACIA SAN BLAS|Trebuchet MS|1|#f4f7f2|#1a7a3c','Lencería Suspiro|Segoe Script|1|#e6cfd6|#7a2348',
'CHURROS MARTÍNEZ|Rockwell|1|#e9b23c|#4a1a10','Discos Silencio|Trebuchet MS|1|#26262c|#f0b23c','LOTERÍA LA PARCA|Rockwell|1|#14305a|#ffd24a','Juguetes Eterna Infancia|Georgia|3|#c8482c|#fff0c8',
'GALERÍAS PERPETUAS|Palatino Linotype|1|#202020|#e8d8b0','Pensión Cinco Minutos|Georgia|1|#e8dcc0|#5a2a1a','Vinos y Velas|Segoe Script|1|#3c1020|#f2d9b0','MERCERÍA HILO FINO|Georgia|1|#cfd8d2|#2c4a44',
'Taberna del Olvido|Palatino Linotype|3|#4a2a12|#f2c878','TELAS SUDARIO|Trebuchet MS|1|#efece4|#3a3a40','Perfumería Flor Última|Palatino Linotype|3|#ded0e4|#4a2a5e','ESTANCO 13|Impact|0|#7a1a1a|#ffd98a')
for($i=0;$i -lt 32;$i++){ $p=$L[$i].Split('|'); $x=($i%4)*512;$y=[math]::Floor($i/4)*128; $r=New-Object Drawing.RectangleF $x,$y,512,128
 $g.FillRectangle((New-Object Drawing.SolidBrush (Hex $p[3])),$r); $pen=New-Object Drawing.Pen ((Hex $p[4]),[single]3); $g.DrawRectangle($pen,$x+9,$y+9,493,109)
 $f=Fit $p[0] $p[1] $p[2] 460 92 62; $g.DrawString($p[0],$f,(New-Object Drawing.SolidBrush (Hex $p[4])),(New-Object Drawing.RectangleF $x,($y+3),512,124),$c) }
$Posters=@('HOY|el último día|de las rebajas|#b3201f|#fff1cf|#f4c34a','GRAN FUNCIÓN|«Nadie sale|con vida»|#1a1430|#f2e3b0|#c9466a','VERANO ETERNO|Benidorm|desde 49|#1f7fa6|#fff7dc|#ffcf4a','LOTERÍA|Le puede|tocar a usted|#0e4a34|#ffe9a8|#ffd24a','CAFÉ POSTRERO|Para los que|llegan tarde|#4a2412|#f7dfb4|#e08a3c','¿HA PENSADO|en el|mañana?|#e8e2d2|#262a3a|#b3402e','CALAVERAS|sombreros|de toda la vida|#23262e|#efe2c4|#a31f2c','GRAN VÍA|una calle|con alma|#7a1f2e|#f9e6c0|#e8b64a')
for($i=0;$i -lt 8;$i++){ $p=$Posters[$i].Split('|'); $x=$i*256;$y=1024; $g.FillRectangle((New-Object Drawing.SolidBrush (Hex $p[3])),$x,$y,256,512)
 $ac=New-Object Drawing.SolidBrush (Hex $p[5]); $fg=New-Object Drawing.SolidBrush (Hex $p[4])
 $g.FillEllipse($ac,($x+48),($y+60),160,160)
 $sk=New-Object Drawing.SolidBrush (Hex $p[3]); 
 switch($i%4){ 0{$g.FillPolygon($sk,[Drawing.PointF[]]@((New-Object Drawing.PointF ($x+128),($y+80)),(New-Object Drawing.PointF ($x+180),($y+200)),(New-Object Drawing.PointF ($x+76),($y+200))))} 1{$g.FillEllipse($sk,($x+98),($y+50),150,150)} 2{$g.FillRectangle($sk,($x+40),($y+150),180,16);$g.FillRectangle($sk,($x+40),($y+182),180,10)} 3{$g.FillEllipse($sk,($x+88),($y+100),28,32);$g.FillEllipse($sk,($x+140),($y+100),28,32);$g.FillPolygon($sk,[Drawing.PointF[]]@((New-Object Drawing.PointF ($x+128),($y+142)),(New-Object Drawing.PointF ($x+138),($y+162)),(New-Object Drawing.PointF ($x+118),($y+162))))} }
 $f=Fit $p[0] 'Impact' 0 232 70 54; $g.DrawString($p[0],$f,$fg,(New-Object Drawing.RectangleF $x,($y+250),256,70),$c)
 $f=Fit $p[1] 'Georgia' 2 220 50 36; $g.DrawString($p[1],$f,$fg,(New-Object Drawing.RectangleF $x,($y+330),256,50),$c); $f=Fit $p[2] 'Georgia' 2 220 50 36; $g.DrawString($p[2],$f,$fg,(New-Object Drawing.RectangleF $x,($y+376),256,50),$c)
 $g.FillRectangle($ac,($x+40),($y+450),176,6) }
# Neones de azotea sobre negro
$N=@('HOTEL REPOSO|Palatino Linotype|#ff4a3a','TÓNICA LETEO|Segoe Script|#ffd05a','CINE FINIS|Impact|#58c8ff','Almas Grandes|Segoe Script|#ff7ad0')
for($i=0;$i -lt 4;$i++){ $p=$N[$i].Split('|'); $x=$i*512;$y=1536; $g.FillRectangle([Drawing.Brushes]::Black,$x,$y,512,256); $f=Fit $p[0] $p[1] 1 470 150 110; $r=New-Object Drawing.RectangleF $x,($y+20),512,200; $col=Hex $p[2]
 foreach($w in 22,14,8){ $lj=1; $path=New-Object Drawing.Drawing2D.GraphicsPath; $path.AddString($p[0],$f.FontFamily,1,$f.Size,$r,$c); $pn=New-Object Drawing.Pen (([Drawing.Color]::FromArgb(45,$col)),[single]$w); $pn.LineJoin="Round"; $g.DrawPath($pn,$path) }
 $g.DrawPath((New-Object Drawing.Pen ($col,[single]5)),$path); $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255,255,245,225))),$path); $g.FillRectangle((New-Object Drawing.SolidBrush $col),($x+60),($y+226),392,6) }
$b.Save($Out)
