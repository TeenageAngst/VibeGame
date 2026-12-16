# VibeGame project instructions

## Showing images
Whenever an image is produced or discussed (generated art, sprites, renders,
review sheets), open it for the owner in the in-app browser instead of relying
on the file panel or a path mention. Mechanism: point `art/_generated/preview.html`
at the file (images must sit in or below that HTML's folder) and open it as a tab;
reopening the same path reloads the tab with the new image.

## Art direction for generated assets
Dark-fantasy, Diablo-style: gritty painterly isometric (2:1), weathered materials,
desaturated earth tones, moody lighting. Never cute, chibi, or mobile-game
stylization. Generated sprites are rolled on a flat pure-green (#00FF00)
chroma-key background so `art/_generated/cleanup.py` can key them out.

## Asset pipeline
ComfyUI toolkit lives in `comfy_tools_export/` (server: http://localhost:8188,
iterate at 4MP, hero at 8MP, never resize outputs). Raw rolls land in
`art/_generated/raw/`, cleaned sprites in `art/_generated/clean/` under the
256x512 RGBA contract (feet at y=480; tile diamonds 256x139 at y=373).