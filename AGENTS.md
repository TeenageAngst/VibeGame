# VibeGame project instructions

## Showing images
Whenever an image is produced or discussed (generated art, sprites, renders,
review sheets), open it for the owner in the in-app browser instead of relying
on the file panel or a path mention. Mechanism: point `art/preview.html`
at the file (images must sit in or below that HTML's folder) and open it as a tab;
reopening the same path reloads the tab with the new image.

## Art direction for generated assets
Dark-fantasy, Diablo-style: gritty painterly isometric (2:1), weathered materials,
desaturated earth tones, moody lighting. Never cute, chibi, or mobile-game
stylization. Generated sprites are rolled on a flat pure-green (#00FF00)
chroma-key background so `art/_scripts/cleanup.py` can key them out.

## Asset pipeline
ComfyUI toolkit lives in `comfy_tools_export/` (server: http://localhost:8188,
iterate at 4MP, hero at 8MP, never resize outputs). Raw rolls are local-only
(gitignored); cleaned sprites land in `art/_generated/clean/` under the
256x512 RGBA contract (feet at y=480). Ground tiles are full-bleed rolls masked
by `art/_scripts/make_ground_tile.py` into `art/terrain/views/` (diamond
256x139 at y=373). Fit-to-frame helpers live beside it: `fit_sprite.py` (crops),
`fit_fence.py` / `make_corner.py` / `retfit_rail_joins.py` (fences),
`fit_creature.py`, `fit_objects.py`, `fit_crop_ladder.py`.

## Godot Editor MCP
The project is wired to a live Godot editor via the godot-mcp MCP server
(tools under `tools["godot-mcp"]` in Code Mode). Read `docs/godot-mcp.md`
before any Godot work — it covers toolset gating, the playtest loop, the
runtime probe, and the gotchas (protocol pin, port 9080, probe settle time,
debugger client caps). Capability matrix: `docs/godot-mcp-capabilities.md`.
Load the `godot-getting-started` / `godot-playtest-and-debug` /
`godot-expert` skills for the workflows.

### DDT pipeline for Godot work
1. Implement the change.
2. Dispatch the **playtester** agent (`subagent` tool, `agent: "playtester"`,
   global at `~/.config/opencode/agents/playtester.md`): change description +
   expected behaviors + scene + project root. It first-passes the change
   against the live game and returns a PASS/FAIL/INCONCLUSIVE/BUSY verdict.
3. Fix anything it FAILs; re-dispatch until PASS (it is report-only — it
   never edits). INCONCLUSIVE usually means the environment (editor restart
   needed — see `docs/godot-mcp.md` restart checklist); BUSY means a play
   session is running — wait for it to end, then re-dispatch.
4. Hand off to the owner for the hands-on playtest (the feel check).
5. Only after owner confirmation, write lock-in tests. Then PR.

The playtester holds the single editor play session while it runs; file
work (scripts, art, docs) may continue in parallel.