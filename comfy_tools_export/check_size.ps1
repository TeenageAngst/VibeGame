param([string]$Path)
Add-Type -AssemblyName System.Drawing
$b = [System.Drawing.Bitmap]::FromFile($Path)
$mp = [math]::Round($b.Width * $b.Height / 1e6, 2)
Write-Output ("{0}x{1} = {2} MP" -f $b.Width, $b.Height, $mp)
$b.Dispose()
