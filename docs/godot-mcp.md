# Godot Editor MCP — setup, workflow, and hard-won gotchas

How the godot-editor-mcp integration works in this project, and the
operational lessons from getting it running on 2026-12-19.

## What it is

Three pieces:

1. **Python MCP server** (`godot-editor-mcp`, pip package
   `godot-editor-mcp`, v2026.12.11). Registered in OpenCode's global config
   (`C:\Users\wooho\.config\opencode\opencode.json`) as `godot-mcp`. Spawned
   via uvx; owns a WebSocket **bridge listener** on `ws://localhost:9080`.
2. **Godot addon** (`addons/godot_mcp/`, in-repo). Runs inside the Godot
   editor, dials the bridge as a WebSocket **client**, and executes commands
   (scene edits, play sessions, debugger) in the live editor.
3. **Runtime probe** (`MCPRuntimeProbe` autoload,
   `res://addons/godot_mcp/mcp_runtime_probe.gd`). Runs **in the game**
   during editor play sessions; answers live inspection/input/debugger
   queries over the EngineDebugger channel. No-ops outside debug sessions
   and in exported builds. Already registered in `project.godot` — keep it.

OpenCode reaches the server's tools through Code Mode:
`tools["godot-mcp"].godot_<name>(...)` inside `execute`. Discover with
`tools.search({ query: "godot ..." })` first.

## Config (already applied — do not redo)

- `~/.config/opencode/opencode.json` → `mcp.servers.godot-mcp`:
  full `uvx.exe` path (`C:\Users\wooho\AppData\Roaming\Python\
  Python313\Scripts\uvx.exe`) + `"protocol": "2026-07-28"`. Both are
  required (see Gotchas).
- `project.godot` → `[editor_plugins]` enables
  `res://addons/godot_mcp/plugin.cfg`, and `[autoload]` has
  `MCPRuntimeProbe`.
- Skills installed at `~/.config/opencode/skills/`: `godot-getting-started`,
  `godot-playtest-and-debug`, `godot-expert` (with `references/`). Load them
  before Godot work; the playtest skill encodes the full debug loop.

## Core protocol (the server enforces this)

Tools are gated into **toolsets**. Only `core` and `inspection` are enabled
by default. Before calling any gated tool:

1. `godot_get_server_info()` — capability snapshot + bridge state + fixes.
2. `godot_list_toolsets()` — authoritative enabled state.
3. `godot_enable_toolset(category)` — accepts comma-separated lists or
   bundles (`author`, `playtest`, `ship`).
4. Then call the tool. Gated tool → `PRECONDITION_FAILED [required=toolset]`.

**Safety convention:** mutating tools take `dry_run=True` (preview);
destructive tools (delete/overwrite, `register_autoload`) require
`confirm=True`. Read-only tools need neither.

**Toolsets enabled so far:** tracked live by `godot_list_toolsets()` — the
only authoritative source (a server restart resets gating to core +
inspection).

## Workflow: playtest loop

```text
godot_enable_toolset("runtime")            # + input/testing for live driving
godot_runtime_play_scene(scene_path="res://scenes/Main.tscn")
godot_runtime_is_playing()
godot_runtime_get_game_scene_tree()        # LIVE hierarchy
godot_runtime_get_game_output({})          # game console: prints/errors
godot_runtime_read_property / monitor_property / find_ui_elements
godot_input_simulate_key / _action / _mouse / play_sequence
godot_testing_run_test_scenario(scene=..., setup_ms=8000,
  settle_ms=500, stop_after=true, assertions=[...])   # DDT lock-in
godot_runtime_stop_scene()
```

Smoke test ("does it run at all"): `godot_debug_workflow(scene=...,
expected_timeout=true)` — games that never quit always time out; a timeout
is success. Headless `run_and_capture` and parse-checks work here via the
`GODOT_MCP_GODOT_BIN` env var in the MCP config (see Gotchas).

## Workflow: screenshots

`godot_runtime_capture_game_screenshot` / `godot_editor_capture_screenshot`
return **base64 PNGs in the tool result** — calling them from `execute`
floods the model context (megabytes). Do NOT call them directly unless the
image is small or you genuinely need to see it.

Working pattern: standalone helper script
(`%TEMP%\opencode\mcp_shot.py` pattern — plain JSON-RPC over stdio to
`godot-editor-mcp.exe`, enable toolset, call tool, decode PNG to disk).
BUT each server instance tries to bind port 9080, so the helper only works
when OpenCode's server isn't holding the bridge. When both are needed,
prefer: user looks at the editor window directly, or display images via
`art/preview.html` per AGENTS.md.

## Workflow: playtest agent

A portable first-pass playtester agent lives at
`~/.config/opencode/agents/playtester.md` (global, project-agnostic).
Dispatch it via the `subagent` tool with `agent: "playtester"`, giving it:
change description, expected behaviors, scene path, project root. It plays
the game through MCP, verifies behaviors via state assertions (no
screenshots), checks the console, and returns a fixed-schema verdict
(`PASS / FAIL / INCONCLUSIVE / BUSY` + per-behavior evidence + repro steps).
Report-only: it never edits files. DDT flow: implement → playtester first
pass → fix loop → owner's hands-on playtest → lock-in tests → PR.
Capability matrix and quirks: `docs/godot-mcp-capabilities.md`.

## Gotchas (all hit for real on 2026-12-19)

1. **`"protocol": "2026-07-28"` is required** in the OpenCode MCP entry.
   Without it the server's initialize handshake is rejected and every call
   fails with "connection is serving the 2026-07-28 protocol".
2. **Use the full `uvx.exe` path** in the command array; bare `uvx` doesn't
   resolve when OpenCode spawns it.
3. **The addon must be enabled in `project.godot`** (`[editor_plugins]`).
   Installing the addon files is not enough — the bridge stays offline
   without this.
4. **Only ONE godot-mcp server can own port 9080.** A second instance
   (e.g. a helper script) fails with `BRIDGE_DISCONNECTED` / winerror 10048.
   One editor ↔ one server.
5. **Probe needs settle time after editor restart:** the C# assembly rebuild
   slows the first boot. Use `setup_ms: 8000` in test scenarios (1500 is not
   enough); "runtime probe never connected" right after a restart usually
   means *too impatient*, not *broken*.
6. **Debugger client caps:** repeated play/stop cycles can exhaust the
   editor's debugger session limits ("max client limits reached" in the
   editor log). Symptom: probe stops connecting even with the autoload
   registered. **Fix: restart the Godot editor.**
7. **Binaries are not on PATH.** `godot-editor-mcp` exe:
   `C:\Users\wooho\AppData\Roaming\Python\Python313\Scripts\`. Godot editor:
   `C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\...\Godot_v4.7.2-stable_mono_win64.exe`.
   The MCP config sets `GODOT_MCP_GODOT_BIN` (console exe — unlocks
   parse-check + headless run) and `GODOT_MCP_PROJECT_DIR` (parse-check
   fallback when the bridge is down).
8. **C# project:** `csharp_build: false` until the first play; GDScript
   works regardless. C# changes need a build before runtime.
9. **Editing `project.godot` while the editor is open is unsafe** — the
   editor keeps its own copy and overwrites on exit. Enable plugins/autoloads
   via the editor (or MCP tools) or edit with the editor closed.
10. **Two editor instances on one project** cause lock warnings; the bridge
    connects to whichever owns the addon. Keep exactly one open.

## Restart checklist (bridge offline?)

1. Is the editor running with `D:\VibeGame`? (`Get-Process *Godot_v*`)
2. `godot_get_server_info()` → `bridge.connected`, `next_steps`.
3. Editor up but offline → restart editor (client caps, stale addon state).
4. Server-side bind error → another godot-mcp process holds 9080; kill it.

## Reference docs (upstream)

- Tutorial: https://github.com/hybridindie/godot-mcp (docs/site/guides-walkthrough.md)
- Tool contracts: https://github.com/hybridindie/godot-mcp/blob/main/docs/tool-contracts.md
- The `godot-expert` skill's `references/` folder has offline Godot 4.x guides.