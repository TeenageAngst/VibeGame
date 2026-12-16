param([string]$Path)
# Downscale an image in place if it exceeds 8MP total pixels.
# Keeps the aspect ratio, snaps dimensions down to multiples of 32 (ComfyUI-friendly).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$bmp = [System.Drawing.Bitmap]::FromFile($Path)
$w = $bmp.Width; $h = $bmp.Height
$area = [long]$w * $h
if ($area -le 8000000) {
    Write-Output ("Already <= 8MP: {0}x{1}" -f $w, $h)
    $bmp.Dispose()
    return
}

$scale = [math]::Sqrt(8000000.0 / $area) * 0.999
$newW = [int][math]::Floor(($w * $scale) / 32) * 32
$newH = [int][math]::Floor(($h * $scale) / 32) * 32

$dst = New-Object System.Drawing.Bitmap($newW, $newH)
$g = [System.Drawing.Graphics]::FromImage($dst)
$g.InterpolationMode = 'HighQualityBicubic'
$g.SmoothingMode = 'HighQuality'
$g.PixelOffsetMode = 'Half'
$g.DrawImage($bmp, 0, 0, $newW, $newH)
$g.Dispose()

# Save to a temp file first: the source bitmap still holds a lock on $Path.
$tmp = "$Path.tmp.png"
$dst.Save($tmp, [System.Drawing.Imaging.ImageFormat]::Png)
$dst.Dispose()
$bmp.Dispose()
Move-Item -Force $tmp $Path
Write-Output ("Resized: {0}x{1} -> {2}x{3} ({4} MP)" -f $w, $h, $newW, $newH, [math]::Round($newW * $newH / 1e6, 2))
