# VARIATION pass roll 2: re-roll of the 10 flawed types (same captions as roll 1).
$ErrorActionPreference = 'Continue'
$root = $PSScriptRoot

$prefix = 'Flat square ground texture filling the entire frame edge to edge, flat even overhead lighting, perfectly uniform brightness across the entire surface, no vignette, no radial darkening, no darkened corners, top-down view, no objects, no buildings, no repeated motifs, no grid pattern. '

$fantasyStyle = 'Enchanted pastoral high-fantasy ground texture, painterly hand-painted texture detail, mossy olive-brown earth, gentle dusk ambience, soft magical accents. '
$scifiStyle = 'Industrial sci-fi ground texture, brushed steel with subtle teal patina, hard-surface industrial design, functional emissive accents small and sparse, no metal edge frames or cross layouts. '

$fantasyNeg = ' Negative: sci-fi, metal panels, neon, industrial, gritty decay, horror, text, watermark.'
$scifiNeg = ' Negative: wood, thatch, stone ornaments, magic, runes, lanterns, painterly softness, text, watermark.'

$items = @(
  @{ Type = 'grass'; Family = 'fantasy';
     Caption = $prefix + $fantasyStyle + 'Enchanted pasture grass with soft mossy patches, no more than twelve tiny pale wildflower blooms total scattered as sparse irregular singletons and small pairs, no flower carpet, clover mixed in' + $fantasyNeg },
  @{ Type = 'gravel-path'; Family = 'fantasy';
     Caption = $prefix + $fantasyStyle + 'Worn enchanted footpath of packed earth with irregular smooth stones of varied sizes and shapes scattered in a natural random pattern, not cobblestone pavement, stones not laid in rows, no more than five small pale petals total' + $fantasyNeg },
  @{ Type = 'forest-floor'; Family = 'fantasy';
     Caption = $prefix + $fantasyStyle + 'Forest ground covered in deep moss with scattered fallen leaves, fern fronds and twigs, no more than six tiny faintly glowing blue rune flecks total, each a different simple angular shape' + $fantasyNeg },
  @{ Type = 'mine-stone'; Family = 'fantasy';
     Caption = $prefix + $fantasyStyle + 'Cracked stone floor of large irregular natural rock slabs with wandering natural crack lines, not brick pavement, loose pebbles and dust along the cracks, only a few thin faint teal glowing vein lines total' + $fantasyNeg },
  @{ Type = 'farm-dirt'; Family = 'fantasy';
     Caption = $prefix + $fantasyStyle + 'Enchanted farm yard earth, mossy olive-brown soil with soft moss patches, no more than twelve tiny pale wildflower blooms and no more than six faint blue rune specks total, scattered irregularly' + $fantasyNeg },
  @{ Type = 'tilled-rows'; Family = 'scifi';
     Caption = $prefix + $scifiStyle + 'Industrial hydroponic floor: fine small uniform square metal plates in a tight regular grid forming shallow planting trough rows running diagonally from bottom-left to top-right, dark soil in the troughs, no more than three small amber LEDs total' + $scifiNeg },
  @{ Type = 'grass'; Family = 'scifi';
     Caption = $prefix + $scifiStyle + 'Synthetic turf flooring: fine uniform short green fiber turf covering the entire surface, seams flat hairline and non-emissive, a few scuff marks, no raised channels' + $scifiNeg },
  @{ Type = 'forest-floor'; Family = 'scifi';
     Caption = $prefix + $scifiStyle + 'Bio-dome floor: mossy green grown-ground with scattered dry leaves and twigs (~15 leaves, ~5 twigs, irregular scatter) over faint hairline hex seams, no glow' + $scifiNeg },
  @{ Type = 'mine-stone'; Family = 'scifi';
     Caption = $prefix + $scifiStyle + 'Excavation deck: cracked concrete and exposed ore-bearing rock with dust dominating the surface, raw mineral rock seams breaking through, sparse small recessed floor plates placed irregularly, exactly one small amber status light inset' + $scifiNeg },
  @{ Type = 'farm-dirt'; Family = 'scifi';
     Caption = $prefix + $scifiStyle + 'Industrial farm facility floor of fine small uniform square metal plates in a tight regular grid, brushed steel with subtle teal patina and thin seam lines, a few gravel grains and boot scuff marks breaking regularity, no large panels, no central seam, no glow strips' + $scifiNeg }
)

$results = @()
for ($i = 0; $i -lt $items.Count; $i += 3) {
  $batch = $items[$i..([Math]::Min($i + 2, $items.Count - 1))]
  $jobs = @()
  foreach ($t in $batch) {
    $jobs += ,@(Start-Job -ScriptBlock {
      param($root, $cap)
      & (Join-Path $root 'generate_image.ps1') -Prompt $cap -Aspect '1:1' -Megapixels 4
    } -ArgumentList $root, $t.Caption -Name "$($t.Type)-$($t.Family)-r2")
  }
  foreach ($pair in $jobs) {
    $job = $pair[0]
    $t = $items | Where-Object { "$($_.Type)-$($_.Family)-r2" -eq $job.Name } | Select-Object -First 1
    $out = Receive-Job -Job $job -Wait -ErrorAction SilentlyContinue
    Remove-Job -Job $job -Force -ErrorAction SilentlyContinue
    $text = ($out | Out-String)
    $seed = if ($text -match 'Using seed: (\d+)') { $Matches[1] } else { '' }
    $saved = if ($text -match 'Saved: (\S+\.png)') { $Matches[1] } else { '' }
    $ok = [bool]$saved -and (Test-Path $saved)
    Write-Output "[$($t.Type)/$($t.Family)] seed=$seed saved=$saved ok=$ok"
    if (-not $ok) { Write-Output "LOG:`n$text" }
    $results += [pscustomobject]@{
      type = $t.Type; family = $t.Family; seed = $seed
      output = $saved; ok = $ok; log = $text
    }
  }
}

$manifest = Join-Path $root 'v2_ground_manifest_r2.json'
$results | ConvertTo-Json -Depth 4 | Set-Content -Path $manifest -Encoding UTF8
Write-Output "MANIFEST: $manifest"