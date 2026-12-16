param(
    [Parameter(Mandatory = $true)][string]$Prompt,
    [string]$Aspect = '',
    [int]$Megapixels = 8,
    [string]$Server = 'http://localhost:8188'
)

$ErrorActionPreference = 'Stop'
$comfy = $Server
if ($Megapixels -le 0) { throw "-Megapixels must be positive (got $Megapixels)" }

# Load workflow and randomize the noise seed
$wf = Get-Content -Raw (Join-Path $PSScriptRoot 'minimax text to image.json') | ConvertFrom-Json
# PE OFF always: the workflow's switch node 23:22 ships with a hardcoded switch=true,
# which would route the prompt through TextGenerateV2 (PE). Force the raw-prompt path.
$wf.'23:22'.inputs.switch = $false
# Megapixels via -Megapixels (default 8; workflow ships at 16MP). LESSONS.md: iterate at
# 4 on low-VRAM GPUs, roll the hero at 8.
# Note: ResolutionSelector rounds UP to multiples of 32 - verify with .\check_size.ps1.
$wf.'14'.inputs.megapixels = $Megapixels
$wf.'23:24'.inputs.value = $Prompt
if ($Aspect) {
    # ResolutionSelector's aspect_ratio is a COMBO that requires full labels,
    # e.g. "9:16 (Portrait Widescreen)". Map the short names to those values;
    # pass through anything already in full-label form.
    $aspectMap = @{
        '1:1'  = '1:1 (Square)'
        '2:3'  = '2:3 (Portrait Photo)'
        '3:2'  = '3:2 (Photo)'
        '3:4'  = '3:4 (Portrait Standard)'
        '4:3'  = '4:3 (Standard)'
        '9:16' = '9:16 (Portrait Widescreen)'
        '16:9' = '16:9 (Widescreen)'
        '21:9' = '21:9 (Ultrawide)'
    }
    if (-not $aspectMap.ContainsKey($Aspect) -and $Aspect -notmatch ' \(') {
        throw "Unsupported -Aspect '$Aspect'. Use one of: 1:1, 2:3, 3:2, 3:4, 4:3, 9:16, 16:9, 21:9 (5:4 and 4:5 are NOT supported by ResolutionSelector)."
    }
    if ($aspectMap.ContainsKey($Aspect)) { $Aspect = $aspectMap[$Aspect] }
    $wf.'14'.inputs.aspect_ratio = $Aspect
}
$seed = Get-Random -Minimum 1 -Maximum 999999999999
$wf.'23:7'.inputs.seed = $seed
Write-Output "Using seed: $seed"

# Queue the prompt via curl.exe with a byte-exact UTF-8 body (same pattern as the edit
# script - Invoke-RestMethod's -Body string can mangle non-ASCII on PS 5.1).
$body = @{ prompt = $wf; client_id = "opencode-$([guid]::NewGuid())" } | ConvertTo-Json -Depth 100
$bodyFile = Join-Path $PSScriptRoot "comfy_body_$seed.json"
[System.IO.File]::WriteAllText($bodyFile, $body, (New-Object System.Text.UTF8Encoding($false)))
$raw = curl.exe -s -X POST -H 'Content-Type: application/json' --data-binary "@$bodyFile" "$comfy/prompt"
Remove-Item $bodyFile -ErrorAction SilentlyContinue
try { $resp = $raw | ConvertFrom-Json } catch { throw "Queue failed (unparseable response): $raw" }
if (-not $resp.prompt_id) { throw "Queue failed: $raw" }
$id = $resp.prompt_id
Write-Output "Queued. prompt_id: $id"

# Poll history until the prompt completes
$deadline = (Get-Date).AddMinutes(30)
$result = $null
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 5
    try {
        $h = Invoke-RestMethod -Uri "$comfy/history/$id" -TimeoutSec 10
        if ($h.PSObject.Properties.Name -contains $id) { $result = $h.$id; break }
    } catch {
        Write-Output "Poll error (retrying): $($_.Exception.Message)"
    }
    Write-Output "Still running..."
}
if (-not $result) { throw "Timed out waiting for prompt $id" }

if ($result.status.status_str -eq 'error' -or -not $result.status.completed) {
    Write-Output "WORKFLOW ERROR:"
    $result.status.messages | ConvertTo-Json -Depth 10
    exit 1
}

# Find the output image from the SaveImage node (id 9)
$img = $null
foreach ($nodeId in $result.outputs.PSObject.Properties.Name) {
    $node = $result.outputs.$nodeId
    if ($node.images) { $img = $node.images[0]; break }
}
if (-not $img) { throw "No image found in outputs" }

$out = Join-Path $PSScriptRoot "generated_$seed.png"
$url = "$comfy/view?filename=$([uri]::EscapeDataString($img.filename))&subfolder=$([uri]::EscapeDataString($img.subfolder))&type=$($img.type)"
Invoke-WebRequest -Uri $url -OutFile $out -TimeoutSec 60
$size = (Get-Item $out).Length
Write-Output "Saved: $out ($size bytes)"
