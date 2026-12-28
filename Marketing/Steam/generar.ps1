# Saca todas las imágenes con el logo a partir de capsulas.html (con Chrome sin ventana).
#   .\generar.ps1 -Sello letra          la calavera hace de «o»; escribe las cápsulas y las del juego
#   .\generar.ps1 -Sello icono          calavera a la izquierda de «Souls»; ídem
#   .\generar.ps1 -Sello icono -Prueba  lo mismo, pero solo en pruebas\sello-icono, sin tocar las buenas
param([ValidateSet('letra', 'icono')][string]$Sello = 'letra', [switch]$Prueba)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$chrome = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
$project = (Resolve-Path "$PSScriptRoot\..\..").Path
$page = 'file:///' + ("$PSScriptRoot\capsulas.html" -replace '\\', '/')
$out = $PSScriptRoot
if ($Prueba) { $out = "$PSScriptRoot\pruebas\sello-$Sello"; New-Item -ItemType Directory -Force $out | Out-Null }
$temp = Join-Path $env:TEMP ('sello-' + [guid]::NewGuid())
New-Item -ItemType Directory $temp | Out-Null

function Export-Capsule([string]$name, [int]$width, [int]$height, [string]$file) {
    if (Test-Path $file) { Remove-Item $file }
    $options = '--headless=new', '--disable-gpu', '--hide-scrollbars', '--allow-file-access-from-files', '--default-background-color=00000000',
        '--force-device-scale-factor=1', "--user-data-dir=`"$temp\chrome`"", '--virtual-time-budget=6000', "--window-size=$width,$height",
        "--screenshot=`"$file`"", "`"$page`?c=$name&sello=$Sello`""
    Start-Process $chrome $options -Wait -WindowStyle Hidden
    if (-not (Test-Path $file)) { throw "Chrome no ha sacado $name" }
}

try {
    Export-Capsule header 920 430 "$out\capsula_header.png"
    Export-Capsule small 462 174 "$out\capsula_small.png"
    Export-Capsule main 1232 706 "$out\capsula_main.png"
    Export-Capsule vertical 748 896 "$out\capsula_vertical.png"
    Export-Capsule library_capsule 600 900 "$out\library_capsule.png"
    Export-Capsule library_header 920 430 "$out\library_header.png"
    Export-Capsule library_logo 1280 720 "$out\library_logo.png"
    Export-Capsule shortcut_icon 512 512 "$out\shortcut_icon.png"

    # El icono de la app va en JPG.
    Export-Capsule app_icon 184 184 "$temp\app_icon.png"
    $image = [Drawing.Image]::FromFile("$temp\app_icon.png")
    $jpg = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $quality = New-Object Drawing.Imaging.EncoderParameters 1
    $quality.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 95L
    $image.Save("$out\app_icon.jpg", $jpg, $quality)
    $image.Dispose()

    # El del menú del juego va con el color ya multiplicado por el alfa, como lo pide el shader TreeQuad.
    Export-Capsule sello 1200 560 "$temp\sello.png"
    $source = New-Object Drawing.Bitmap "$temp\sello.png"
    $area = New-Object Drawing.Rectangle 0, 0, $source.Width, $source.Height
    $data = $source.LockBits($area, 'ReadOnly', 'Format32bppPArgb')
    $bytes = New-Object byte[] ($data.Stride * $data.Height)
    [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
    $source.UnlockBits($data)
    $result = New-Object Drawing.Bitmap $source.Width, $source.Height, 'Format32bppArgb'
    $data = $result.LockBits($area, 'WriteOnly', 'Format32bppArgb')
    [Runtime.InteropServices.Marshal]::Copy($bytes, 0, $data.Scan0, $bytes.Length)
    $result.UnlockBits($data)
    $target = if ($Prueba) { "$out\Sello.png" } else { "$project\Assets\_Project\Resources\Menu\Sello.png" }
    $result.Save($target, [Drawing.Imaging.ImageFormat]::Png)
    $source.Dispose(); $result.Dispose()

    if (-not $Prueba) { Copy-Item "$out\shortcut_icon.png" "$project\Assets\_Project\Art\Icono\IconoJuego.png" }
}
finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}
