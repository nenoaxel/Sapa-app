# Draws the Dynamic Island app icon (black pill on an orange-to-pink gradient)
# and writes a multi-size .ico (PNG-compressed entries).
param([string]$OutIco, [string]$OutPreview)

Add-Type -AssemblyName System.Drawing

function New-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    $p
}

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    # app tile: rounded square with the wallpaper-style gradient
    $tile = New-RoundRect 0 0 $s $s ([single]($s * 0.22))
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Point(0, 0)), (New-Object System.Drawing.Point($s, $s)),
        [System.Drawing.Color]::FromArgb(255, 255, 159, 67), [System.Drawing.Color]::FromArgb(255, 236, 72, 153))
    $g.FillPath($grad, $tile)

    # the island: a black pill near the top, like the real one
    $pw = $s * 0.70; $ph = [math]::Max(3, $s * 0.21)
    $px = ($s - $pw) / 2; $py = $s * 0.20
    $pill = New-RoundRect $px $py $pw $ph ([single]($ph / 2))
    $g.FillPath([System.Drawing.Brushes]::Black, $pill)

    if ($s -ge 32) {
        # equalizer bars inside the pill, and a soft "screen" area below it
        $bw = [math]::Max(1.5, $s * 0.028); $gap = $bw * 0.9
        $heights = 0.45, 0.85, 0.6, 1.0, 0.55
        $bx = $px + $pw - $ph * 0.55 - ($heights.Count * ($bw + $gap))
        $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
        foreach ($hgt in $heights) {
            $bh = $ph * 0.55 * $hgt
            $g.FillRectangle($white, [single]$bx, [single]($py + ($ph - $bh) / 2), [single]$bw, [single]$bh)
            $bx += $bw + $gap
        }
        $dot = $ph * 0.42
        $g.FillEllipse($white, [single]($px + $ph * 0.38), [single]($py + ($ph - $dot) / 2), [single]$dot, [single]$dot)

        $card = New-RoundRect ([single]($s * 0.15)) ([single]($s * 0.52)) ([single]($s * 0.70)) ([single]($s * 0.28)) ([single]($s * 0.07))
        $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 255, 255, 255))), $card)
    }
    $g.Dispose()
    $bmp
}

# Classic ICO image: BITMAPINFOHEADER (height doubled), bottom-up BGRA pixels, empty AND mask
function ConvertTo-IcoDib($bmp) {
    $s = $bmp.Width
    $rect = New-Object System.Drawing.Rectangle(0, 0, $s, $s)
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $px = New-Object byte[] ($s * $s * 4)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)
    $bmp.UnlockBits($data)
    $maskRow = [int][math]::Ceiling($s / 32.0) * 4
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([uint32]40); $w.Write([int32]$s); $w.Write([int32]($s * 2)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]0); $w.Write([uint32]($px.Length + $maskRow * $s)); $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    for ($row = $s - 1; $row -ge 0; $row--) { $w.Write($px, $row * $s * 4, $s * 4) }
    $w.Write((New-Object byte[] ($maskRow * $s)))
    $w.Flush()
    , $ms.ToArray()
}

$sizes = 256, 64, 48, 32, 24, 16
$pngs = foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    if ($s -eq 256) {
        # 256 px is stored as PNG (standard since Vista); smaller sizes as classic bitmaps
        $ms = New-Object System.IO.MemoryStream
        $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        if ($OutPreview) { $b.Save($OutPreview, [System.Drawing.Imaging.ImageFormat]::Png) }
        $bytes = $ms.ToArray()
    } else {
        $bytes = ConvertTo-IcoDib $b
    }
    $b.Dispose()
    , $bytes
}

# ICO: header, one 16-byte directory entry per size, then the image data
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256))   # 256 is stored as 0
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Flush()
[System.IO.File]::WriteAllBytes($OutIco, $out.ToArray())
