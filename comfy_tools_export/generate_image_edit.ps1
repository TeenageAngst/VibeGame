param(
    [string]$Prompt = '',
    [string]$Source = '',
    [string]$Source2 = '',
    [string]$Mask = '',
    [int]$Feather = 0,
    [int]$Megapixels = 8,
    [int]$Width = 0,
    [int]$Height = 0,
    [string]$Server = 'http://localhost:8188',
    [switch]$DryRun,
    [switch]$DifferentialDiffusion,
    [float]$DDStrength = 1.0
)

$ErrorActionPreference = 'Stop'
$comfy = $Server

# Load edit workflow.
# Single reference: LoadImage 45 -> Resize 56 -> Resize 48 -> conditioning 32.
# Prompt: node 43; PE switch node 61 pinned OFF below so the raw prompt is used.
$wf = Get-Content -Raw (Join-Path $PSScriptRoot 'minimax image edit.json') | ConvertFrom-Json
if (-not $Prompt) { throw "Missing -Prompt" }
if (-not $Source) { throw "Missing -Source" }
if (-not (Test-Path $Source)) { throw "Source image not found: $Source" }
if ($Source2 -and -not (Test-Path $Source2)) { throw "Source2 image not found: $Source2" }
if ($Mask -and -not (Test-Path $Mask)) { throw "Mask image not found: $Mask" }
if ($Megapixels -le 0) { throw "-Megapixels must be positive (got $Megapixels)" }
# Validate mask-related options BEFORE uploading anything, so a bad combination
# fails fast instead of after three uploads.
if ($Feather -lt 0 -or $Feather -gt 31) { throw "-Feather must be 0-31 (ImageBlur blur_radius range), got $Feather" }
if ($Feather -gt 0 -and -not $Mask) { throw "-Feather requires -Mask (it blurs the composite mask)" }
if ($DifferentialDiffusion -and -not $Mask) { throw "-DifferentialDiffusion requires -Mask (DD reads the mask from the latent noise mask)" }
if ($DDStrength -lt 0 -or $DDStrength -gt 1) { throw "-DDStrength must be 0-1, got $DDStrength" }

# ComfyUI upload responses carry {name, subfolder, type}; LoadImage needs
# "subfolder/name" when a subfolder is present, bare name otherwise.
function Get-UploadedName($up) {
    if ($up.subfolder) { return "$($up.subfolder)/$($up.name)" }
    return $up.name
}

# Canvas override: both or neither (default follows image_1's dimensions)
if (($Width -gt 0) -ne ($Height -gt 0)) { throw "Use -Width and -Height together" }
# The override resizes the latent canvas (node 32), but the mask 'match size' target and
# the composite destination stay tied to node 48's source-derived canvas - the combo would
# mismatch sizes deep inside ComfyUI. Refuse it up front instead.
if ($Mask -and $Width -gt 0) { throw "-Mask is incompatible with -Width/-Height (mask and composite stay at the source-derived canvas). Omit the override, or resize the source beforehand." }

# Cap reference (and output) resolution - 8MP default for speed
$wf.'56'.inputs.'resize_type.megapixels' = $Megapixels

# Upload the source to ComfyUI input/ (curl.exe for PS 5.1 multipart).
# Note: overwrite=true - concurrent runs with identically-named inputs can clobber each
# other's uploaded file server-side; avoid parallel runs sharing input basenames.
$up = curl.exe -s -X POST -F "image=@$Source" -F "overwrite=true" -F "subfolder=" -F "type=input" "$comfy/upload/image" | ConvertFrom-Json
if (-not $up.name) { throw "Upload failed: $($up | ConvertTo-Json -Compress)" }
$wf.'45'.inputs.image = Get-UploadedName $up

# Rebuild conditioning slots: point image_1 at Resize node 48 (NOT raw LoadImage 45)
# so the node-56 megapixel cap applies.
# With -Source2, inject LoadImage node 46 at runtime (kept out of the workflow file so
# single-source runs never validate a missing placeholder) and link image_2 -> 46.
$n32 = @{}
foreach ($p in $wf.'32'.inputs.PSObject.Properties) { if ($p.Name -notlike 'images.image_*') { $n32[$p.Name] = $p.Value } }
$n32['images.image_1'] = @('48', 0)
if ($Source2) {
    $up2 = curl.exe -s -X POST -F "image=@$Source2" -F "overwrite=true" -F "subfolder=" -F "type=input" "$comfy/upload/image" | ConvertFrom-Json
    if (-not $up2.name) { throw "Upload2 failed: $($up2 | ConvertTo-Json -Compress)" }
    $wf | Add-Member -MemberType NoteProperty -Name '46' -Value ([pscustomobject]@{
        class_type = 'LoadImage'
        inputs     = [pscustomobject]@{ image = Get-UploadedName $up2 }
    })
    # Cap reference 2 at the same megapixel budget as reference 1 (node 56);
    # feeding it raw let an oversized Source2 blow the VRAM budget node 56 guards.
    $wf | Add-Member -MemberType NoteProperty -Name '47' -Value ([pscustomobject]@{
        class_type = 'ResizeImageMaskNode'
        inputs     = [pscustomobject]@{
            input                    = @('46', 0)
            resize_type              = 'scale total pixels'
            'resize_type.megapixels' = $Megapixels
            scale_method             = 'area'
        }
    })
    $n32['images.image_2'] = @('47', 0)
    Write-Output ("Source2: {0} (uploaded as {1})" -f $Source2, $up2.name)
}
$wf.'32'.inputs = [pscustomobject]$n32

# Optional mask: inject LoadImage 63 -> ResizeImageMaskNode 64 (exact canvas size from node 48)
# -> SetLatentNoiseMask 65, and re-point KSampler 38's latent_image at the masked latent.
# White = edit region, black = preserved. Kept out of the workflow file (like the Source2
# LoadImage) so mask-less runs never validate a placeholder.
if ($Mask) {
    $upm = curl.exe -s -X POST -F "image=@$Mask" -F "overwrite=true" -F "subfolder=" -F "type=input" "$comfy/upload/image" | ConvertFrom-Json
    if (-not $upm.name) { throw "Mask upload failed: $($upm | ConvertTo-Json -Compress)" }
    $wf | Add-Member -MemberType NoteProperty -Name '63' -Value ([pscustomobject]@{
        class_type = 'LoadImage'
        inputs     = [pscustomobject]@{ image = Get-UploadedName $upm }
    })
    # Sub-inputs of ResizeImageMaskNode's dynamic combo use the dotted 'resize_type.' prefix
    # (same convention as the workflow's own 'resize_type.megapixels' on node 56).
    # 'match size' ties the mask to node 48's canvas exactly, no dimension math needed.
    $wf | Add-Member -MemberType NoteProperty -Name '64' -Value ([pscustomobject]@{
        class_type = 'ResizeImageMaskNode'
        inputs     = [pscustomobject]@{
            input                = @('63', 0)
            resize_type          = 'match size'
            'resize_type.match'  = @('48', 0)
            'resize_type.crop'   = 'disabled'
            scale_method         = 'area'
        }
    })
    # ResizeImageMaskNode emits IMAGE (RGB), not MASK; feeding RGB into mask inputs made
    # SetLatentNoiseMask misbehave (flat-gray preserve regions) and made
    # ImageCompositeMasked allocate a 2880^3 tensor. Convert to a real MASK once, here.
    $wf | Add-Member -MemberType NoteProperty -Name '67' -Value ([pscustomobject]@{
        class_type = 'ImageToMask'
        inputs     = [pscustomobject]@{ image = @('64', 0); channel = 'red' }
    })
    $wf | Add-Member -MemberType NoteProperty -Name '65' -Value ([pscustomobject]@{
        class_type = 'SetLatentNoiseMask'
        inputs     = [pscustomobject]@{ samples = @('32', 1); mask = @('67', 0) }
    })
    $wf.'38'.inputs.latent_image = @('65', 0)
    # Optional feather: blur the mask so the composite blends over a soft band instead of
    # a hard seam. The noise mask (65) keeps the hard edge to steer the model; only the
    # composite gets the blurred version.
    $compositeMask = '67'
    if ($Feather -gt 0) {
        # Node 67 emits a MASK but ImageBlur takes an IMAGE: feeding the mask
        # straight in fails graph validation. Convert MASK -> IMAGE -> blur ->
        # MASK (red channel, same convention as node 67).
        $wf | Add-Member -MemberType NoteProperty -Name '68' -Value ([pscustomobject]@{
            class_type = 'MaskToImage'
            inputs     = [pscustomobject]@{ mask = @('67', 0) }
        })
        $wf | Add-Member -MemberType NoteProperty -Name '69' -Value ([pscustomobject]@{
            class_type = 'ImageBlur'
            inputs     = [pscustomobject]@{ image = @('68', 0); blur_radius = $Feather; sigma = 1.0 }
        })
        $wf | Add-Member -MemberType NoteProperty -Name '70' -Value ([pscustomobject]@{
            class_type = 'ImageToMask'
            inputs     = [pscustomobject]@{ image = @('69', 0); channel = 'red' }
        })
        $compositeMask = '70'
    }
    # Pixel-exact guarantee: the noise mask's preserve path proved unreliable on Desktop
    # 0.49.1 (black regions sometimes decode flat gray), so composite the model output
    # over the resized source (node 48) with the same mask - outside-white pixels always
    # come from the original, whatever the sampler did.
    $wf | Add-Member -MemberType NoteProperty -Name '66' -Value ([pscustomobject]@{
        class_type = 'ImageCompositeMasked'
        inputs     = [pscustomobject]@{
            destination   = @('48', 0)
            source        = @('42', 0)
            x             = 0
            y             = 0
            resize_source = $false
            mask          = @($compositeMask, 0)
        }
    })
    $wf.'9'.inputs.images = @('66', 0)
    Write-Output ("Mask: {0} (uploaded as {1}) white=edit black=preserve" -f $Mask, $upm.name)
}

# Optional Differential Diffusion: wrap the UNETLoader model so denoising becomes
# mask-aware (per-pixel variable denoise strength) instead of one global denoise pass.
# Gives the sampler context continuity across the mask border instead of treating the
# masked region as an island. Needs -Mask: DD reads the region from the latent noise
# mask (node 65). Client-side graph patch only - nothing installed on the server.
if ($DifferentialDiffusion) {
    $wf | Add-Member -MemberType NoteProperty -Name 'dd' -Value ([pscustomobject]@{
        class_type = 'DifferentialDiffusion'
        inputs     = [pscustomobject]@{ model = @('29', 0); strength = $DDStrength }
    })
    $wf.'38'.inputs.model = @('dd', 0)
    Write-Output ("DifferentialDiffusion: strength {0} (model 29 -> dd -> KSampler 38)" -f $DDStrength)
}

# Optional canvas override (replaces the source-derived width/height links on node 32)
if ($Width -gt 0) {
    $wf.'32'.inputs.width = $Width
    $wf.'32'.inputs.height = $Height
}

$wf.'43'.inputs.value = $Prompt
# Pin the PE switch OFF so node 43's raw prompt is used (node 41 on_false -> 43)
$wf.'61'.inputs.value = $false

# Randomize the edit sampler seed
$seed = Get-Random -Minimum 1 -Maximum 999999999999
$wf.'38'.inputs.seed = $seed
Write-Output ("Source: {0} | Using seed: {1} | {2}MP" -f $Source, $seed, $Megapixels)

if ($DryRun) {
    Write-Output 'DRY RUN - payload built, not queued (source/mask images were still uploaded to the server)'
    Write-Output ("  image_1 <- {0} (uploaded as {1})" -f $Source, $wf.'45'.inputs.image)
    if ($Source2) { Write-Output ("  image_2 <- {0} (node 46 LoadImage -> node 47 megapixel cap)" -f $Source2) }
    if ($Mask) { Write-Output ("  mask <- {0} (nodes 63-70 injected, KSampler latent masked + composite preserve)" -f $Mask) }
    if ($Width -gt 0) { Write-Output "  width/height: override ${Width}x${Height}" } else { Write-Output '  width/height: source-derived' }
    exit 0
}

# Queue the prompt via curl.exe with a byte-exact UTF-8 body.
$body = @{ prompt = $wf; client_id = "opencode-$([guid]::NewGuid())" } | ConvertTo-Json -Depth 100
$bodyFile = Join-Path $PSScriptRoot "comfy_body_$seed.json"
[System.IO.File]::WriteAllText($bodyFile, $body, (New-Object System.Text.UTF8Encoding($false)))
$resp = $null
for ($attempt = 1; $attempt -le 2; $attempt++) {
    $raw = curl.exe -s -X POST -H 'Content-Type: application/json' --data-binary "@$bodyFile" "$comfy/prompt"
    try {
        $candidate = $raw | ConvertFrom-Json
        if ($candidate.prompt_id) { $resp = $candidate; break }
    } catch {}
    if ($attempt -eq 2) { Remove-Item $bodyFile -ErrorAction SilentlyContinue; throw "Queue failed twice: $raw" }
    Write-Output "Queue failed (attempt $attempt), retrying in 10s: $raw"
    Start-Sleep -Seconds 10
}
Remove-Item $bodyFile -ErrorAction SilentlyContinue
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

# Pick the SaveImage output by filename prefix
$img = $null
foreach ($nodeId in $result.outputs.PSObject.Properties.Name) {
    $node = $result.outputs.$nodeId
    if ($node.images) {
        foreach ($i in $node.images) {
            if ($i.filename -like 'image_minimax_h3_image_edit*') { $img = $i; break }
        }
    }
    if ($img) { break }
}
if (-not $img) { throw "No image found in outputs" }

$out = Join-Path $PSScriptRoot "edited_$seed.png"
$url = "$comfy/view?filename=$([uri]::EscapeDataString($img.filename))&subfolder=$([uri]::EscapeDataString($img.subfolder))&type=$($img.type)"
Invoke-WebRequest -Uri $url -OutFile $out -TimeoutSec 60
$size = (Get-Item $out).Length
Write-Output "Saved: $out ($size bytes)"