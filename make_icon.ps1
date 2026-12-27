Add-Type -AssemblyName System.Drawing

function New-RelayBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $bg = [System.Drawing.ColorTranslator]::FromHtml("#0e0e11")
    $border = [System.Drawing.ColorTranslator]::FromHtml("#30303a")
    $accent = [System.Drawing.ColorTranslator]::FromHtml("#f3a6c8")
    $ink = [System.Drawing.ColorTranslator]::FromHtml("#e4e4e7")

    $pad = [Math]::Max(1, [int]($size * 0.06))
    $w = $size - $pad * 2
    $r = [Math]::Max(2, [int]($size * 0.22))

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, $r, $r, 180, 90)
    $path.AddArc($pad + $w - $r, $pad, $r, $r, 270, 90)
    $path.AddArc($pad + $w - $r, $pad + $w - $r, $r, $r, 0, 90)
    $path.AddArc($pad, $pad + $w - $r, $r, $r, 90, 90)
    $path.CloseFigure()

    $bgBrush = New-Object System.Drawing.SolidBrush($bg)
    $g.FillPath($bgBrush, $path)

    $penW = [Math]::Max(1, [float]($size * 0.05))
    $borderPen = New-Object System.Drawing.Pen($border, $penW)
    $g.DrawPath($borderPen, $path)

    $stroke = [Math]::Max(1.5, [float]($size * 0.11))
    $accentPen = New-Object System.Drawing.Pen($accent, $stroke)
    $accentPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $accentPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $inkPen = New-Object System.Drawing.Pen($ink, $stroke)
    $inkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $inkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $y1 = [float]($size * 0.37)
    $y2 = [float]($size * 0.63)
    $xL = [float]($size * 0.26)
    $xR = [float]($size * 0.74)
    $arr = [float]($size * 0.13)

    $g.DrawLine($accentPen, $xL, $y1, $xR, $y1)
    $g.DrawLine($accentPen, $xR - $arr, $y1 - $arr, $xR, $y1)
    $g.DrawLine($accentPen, $xR - $arr, $y1 + $arr, $xR, $y1)

    $g.DrawLine($inkPen, $xR, $y2, $xL, $y2)
    $g.DrawLine($inkPen, $xL + $arr, $y2 - $arr, $xL, $y2)
    $g.DrawLine($inkPen, $xL + $arr, $y2 + $arr, $xL, $y2)

    $g.Dispose()
    return $bmp
}

$sizes = @(16, 32, 48, 256)
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)

$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$pngStreams = @()
foreach ($s in $sizes) {
    $bmp = New-RelayBitmap $s
    $pms = New-Object System.IO.MemoryStream
    $bmp.Save($pms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngStreams += ,$pms.ToArray()
}

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $pngStreams[$i]
    $b = if ($s -eq 256) { [byte]0 } else { [byte]$s }
    $bw.Write($b)
    $bw.Write($b)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}

foreach ($data in $pngStreams) {
    $bw.Write($data)
}

[System.IO.File]::WriteAllBytes("Relay.ico", $ms.ToArray())
$bw.Dispose()
$ms.Dispose()
