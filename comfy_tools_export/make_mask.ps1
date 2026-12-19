param(
    [Parameter(Mandatory = $true)][string]$Out,
    [int]$Width = 1024,
    [int]$Height = 1024,
    [ValidateSet('ellipse', 'rect', 'polygon')][string]$Shape = 'ellipse',
    [int]$X = -1,          # shape center x (-1 = image center)
    [int]$Y = -1,          # shape center y (-1 = image center)
    [int]$RX = -1,         # ellipse radius x / rect half-width (-1 = Width/2)
    [int]$RY = -1,         # ellipse radius y / rect half-height (-1 = Height/2)
    [string]$Points = '',  # polygon vertices "x1,y1;x2,y2;..." (>= 3 points)
    [string]$Polygons = '', # union of polygons "x,y|...;...|x,y|...": swap masks must
                            # cover old object + new object + margin, else old remnants
                            # survive outside the mask (observed: hinge fragments)
    [int]$Grow = 0,        # dilate the white region ~N px so the feather band lands outside the anomaly
    [string]$Over = '',    # source image: also write a red-tint placement preview of the mask
    [string]$Preview = ''  # preview path (default: "<Out stem>.preview.png")
)
# Generate a binary mask PNG: white = edit region, black = preserved.
# Feed to generate_image_edit.ps1 -Mask. Coordinates are in the OUTPUT canvas pixels.
# -Over writes a placement preview (mask tinted red over the source) so placement is
# checked before spending a generation; -Grow dilates so the edit's feather band falls
# outside the damaged zone instead of across it.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if ($Width -le 0 -or $Height -le 0) { throw "-Width/-Height must be positive (got ${Width}x${Height})" }
if ($Grow -lt 0) { throw "-Grow must be >= 0 (got $Grow)" }
if ($RX -eq 0 -or $RY -eq 0) { throw "-RX/-RY must be positive, or -1 for half-canvas" }
if ($Points -and $Polygons) { throw "Use -Points or -Polygons, not both (ambiguous which shapes to draw)" }
$outDir = Split-Path $Out -Parent
if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Force $outDir | Out-Null }

if ($X -lt 0) { $X = [int]($Width / 2) }
if ($Y -lt 0) { $Y = [int]($Height / 2) }
if ($RX -lt 0) { $RX = [int]($Width / 2) }
if ($RY -lt 0) { $RY = [int]($Height / 2) }

$poly = @()
if ($Shape -eq 'polygon') {
    if (-not $Points) { throw "-Shape polygon requires -Points 'x1,y1;x2,y2;...'" }
    foreach ($p in ($Points -split ';' | Where-Object { $_.Trim() })) {
        $xy = $p.Trim() -split ','
        if ($xy.Count -ne 2) { throw "bad vertex '$p' in -Points (want 'x,y')" }
        $poly += [int]$xy[0].Trim()
        $poly += [int]$xy[1].Trim()
    }
    if ($poly.Count -lt 6) { throw "-Shape polygon needs at least 3 vertices" }
}
# NOTE: do NOT name this $polygons - PowerShell is case-insensitive, so it is the
# SAME variable as the [string]$Polygons param, and the param's string type
# constraint coerces every assignment (the @() init wiped -Polygons to '' before
# the check, and ''.Count -gt 0 pushed single-polygon runs into the union branch).
$unionPolys = @()
if ($Polygons) {
    foreach ($pg in ($Polygons -split '\|' | Where-Object { $_.Trim() })) {
        $verts = @()
        foreach ($p in ($pg -split ';' | Where-Object { $_.Trim() })) {
            $xy = $p.Trim() -split ','
            if ($xy.Count -ne 2) { throw "bad vertex '$p' in -Polygons (want 'x,y')" }
            $verts += [int]$xy[0].Trim()
            $verts += [int]$xy[1].Trim()
        }
        if ($verts.Count -lt 6) { throw "-Polygons needs >= 3 vertices per polygon" }
        $unionPolys += ,$verts
    }
}

function Set-Shape($g, $color, [int]$grow) {
    $brush = New-Object System.Drawing.SolidBrush($color)
    $path = $null
    if ($unionPolys.Count -gt 0) {
        # Union mode: fill + grow-stroke each polygon; overlapping fills union naturally.
        foreach ($verts in $unionPolys) {
            $pts = @()
            for ($i = 0; $i -lt $verts.Count; $i += 2) {
                $pts += New-Object System.Drawing.Point($verts[$i], $verts[$i + 1])
            }
            $upath = New-Object System.Drawing.Drawing2D.GraphicsPath
            $upath.AddPolygon($pts)
            $g.FillPath($brush, $upath)
            if ($grow -gt 0) {
                $upen = New-Object System.Drawing.Pen($color, (2 * $grow + 1))
                $upen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
                $upen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
                $upen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
                $g.DrawPath($upen, $upath)
                $upen.Dispose()
            }
            $upath.Dispose()
        }
        $brush.Dispose()
        return
    }
    if ($Shape -eq 'ellipse') {
        $g.FillEllipse($brush, ($script:X - $script:RX), ($script:Y - $script:RY), (2 * $script:RX), (2 * $script:RY))
    } elseif ($Shape -eq 'rect') {
        $g.FillRectangle($brush, ($script:X - $script:RX), ($script:Y - $script:RY), (2 * $script:RX), (2 * $script:RY))
    } else {
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $pts = @()
        for ($i = 0; $i -lt $poly.Count; $i += 2) {
            $pts += New-Object System.Drawing.Point($poly[$i], $poly[$i + 1])
        }
        $path.AddPolygon($pts)
        $g.FillPath($brush, $path)
    }
    if ($grow -gt 0) {
        # Round-cap/join stroke of width 2*grow+1 straddles the boundary: union with the
        # fill approximates a Minkowski dilation by ~grow px.
        $pen = New-Object System.Drawing.Pen($color, (2 * $grow + 1))
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        if ($path) { $g.DrawPath($pen, $path) }
        elseif ($Shape -eq 'ellipse') { $g.DrawEllipse($pen, ($script:X - $script:RX), ($script:Y - $script:RY), (2 * $script:RX), (2 * $script:RY)) }
        else { $g.DrawRectangle($pen, ($script:X - $script:RX), ($script:Y - $script:RY), (2 * $script:RX), (2 * $script:RY)) }
        $pen.Dispose()
    }
    if ($path) { $path.Dispose() }
    $brush.Dispose()
}

$bmp = New-Object System.Drawing.Bitmap($Width, $Height)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::Black)
Set-Shape $g ([System.Drawing.Color]::White) $Grow
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
$shapeLabel = if ($unionPolys.Count -gt 0) { "polygons x$($unionPolys.Count)" } else { $Shape }
$msg = ("saved {0} ({1}x{2}, {3}" -f $Out, $Width, $Height, $shapeLabel)
if ($Grow -gt 0) { $msg += ", grow $Grow" }
$msg += ")"
Write-Output $msg

if ($Over) {
    $src = New-Object System.Drawing.Bitmap($Over)
    if ($src.Width -ne $Width -or $src.Height -ne $Height) {
        $dims = "{0}x{1}" -f $src.Width, $src.Height
        $src.Dispose()
        throw "-Over source ($dims) does not match mask canvas (${Width}x${Height})"
    }
    $ov = New-Object System.Drawing.Bitmap($Width, $Height)
    $go = [System.Drawing.Graphics]::FromImage($ov)
    $go.DrawImage($src, 0, 0, $src.Width, $src.Height)
    Set-Shape $go ([System.Drawing.Color]::FromArgb(120, 255, 40, 40)) $Grow
    $go.Dispose()
    $src.Dispose()
    if (-not $Preview) { $Preview = ($Out -replace '\.png$', '') + '.preview.png' }
    $ov.Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png)
    $ov.Dispose()
    Write-Output ("preview {0} (red = edit region over {1})" -f $Preview, (Split-Path $Over -Leaf))
}