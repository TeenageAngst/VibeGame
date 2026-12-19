# godot-mcp capability matrix

Live survey of the godot-editor-mcp server (package v2026.12.11,
serverInfo 4.1.6, contract_version 1), verified against VibeGame /
Godot 4.7.2-stable on 2026-12-19. Living document: re-verify a section
when the server or addon version changes.

Legend: ✅ verified live · ⚠️ works with caveats · ❌ broken/unsupported ·
— not yet verified (schemas are fetchable at runtime via
`godot_describe_tool` / `godot_enable_toolset` responses).

## Toolsets (29)

`core` (always on, 18 tools), `inspection` (11, on by default), then gated:
scene_edit (24, ≥4.4), runtime (13), scripts (6), resources_edit (5),
project (8), editor (1), physics (4), animation (8), scene_3d (8, ≥4.4),
particles (5), navigation (5), audio (6), tilemap (9, ≥4.4), theme_ui (5),
shader (6), input_map (5, ≥4.4), input (7), testing (5), profiling (2),
batch (4), analysis (10), export (3), debugger (11), asset_import (3),
visual_shader (11, ≥4.8), project_scaffold (1), composite (4).

Bundles: `author`, `playtest`, `ship` (enable_toolset accepts them).

## Safety classes (server-declared)

Counts depend on which toolsets are enabled at query time — the survey
caught read_only 39 / mutating 5 / destructive 4 / runtime 13 with a
partial toolset set; a fully-enabled server reports more. The classes and
their membership are stable; the numbers are not.

- **read_only** (39): health/info/describe/list tools, all `inspection_*`,
  `editor_capture_screenshot`, runtime *readers* (`is_playing`,
  `get_game_scene_tree`, `capture_game_screenshot`, `get_game_output`,
  `get_property_samples`, `read_property`, `find_ui_elements`,
  `get_velocity_at_point`, `physics_space_query`), `input_get_stats`,
  `testing_assert_node_state`, `testing_compare_screenshots`,
  `debug_workflow`, `resources_edit_read_resource_file`.
- **mutating** (5): undo, redo, checkpoint_restore, vcs_snapshot,
  resources_edit_set_resource_property.
- **destructive** (4): vcs_restore, resources_edit create_resource /
  register_autoload / unregister_autoload.
- **runtime** (13): run_and_capture, play_scene, stop_scene,
  monitor_property, all input simulators + record, testing run_tests /
  run_test_scenario / run_stress_test.

**Agent safety policy:** the playtest agent may use read_only + runtime
tools; everything mutating/destructive is forbidden (confirmed or not).

## core (always enabled)

| tool | purpose | verified |
|---|---|---|
| godot_get_server_info | capability + bridge snapshot, next steps | ✅ |
| godot_health_check | bridge/bind diagnostics | ✅ (via info) |
| godot_list_toolsets | authoritative enabled state | ✅ |
| godot_enable_toolset / godot_disable_toolset | gate tools; bundles supported | ✅ |
| godot_describe_tool | schema/consent token for a tool | — |
| godot_describe_class | Godot class properties/methods | — |
| godot_list_tools_by_safety_class | safety-class map | ✅ |
| godot_debug_workflow | parse+tree+run one-shot report | ✅ (run skipped: no godot binary on PATH) |
| godot_undo / godot_redo / godot_list_history | editor undo stack | — |
| godot_checkpoint_create / _restore | named editor checkpoints | — |
| godot_vcs_snapshot / godot_vcs_restore | file snapshots / restore | — |
| godot_check_for_updates | server update check | — |
| godot_read_resource | read a godot:// context resource by URI | — |

## inspection (enabled by default)

| tool | purpose | verified |
|---|---|---|
| godot_inspection_get_project_info | name, version, main scene, autoloads, input actions | ✅ |
| godot_inspection_get_active_scene | currently open scene | ✅ (via info) |
| godot_inspection_list_scenes | scene files + editor state | — |
| godot_inspection_get_scene_tree | EDITOR scene tree | — |
| godot_inspection_get_selected_node | editor selection | — |
| godot_inspection_get_node_properties / _property / _property_list / _groups | node data | — |
| godot_inspection_snapshot_subtree / godot_inspection_diff_snapshots | subtree snapshots + diff | — |

## runtime

| tool | purpose | verified |
|---|---|---|
| godot_runtime_play_scene | start editor play session | ✅ (first call may TIMEOUT while session still starts — retry is_playing) |
| godot_runtime_stop_scene | stop session | ✅ |
| godot_runtime_is_playing | session state | ✅ |
| godot_runtime_get_game_scene_tree | LIVE hierarchy | ✅ |
| godot_runtime_get_game_output | game console ring (prints/errors) | ✅ |
| godot_runtime_read_property | one-shot live property read | ✅ |
| godot_runtime_find_ui_elements | locate Controls by name/text + rect | ✅ |
| godot_runtime_monitor_property / _get_property_samples | per-frame property capture (dedupe by default) | ⚠️ capture starts (`monitoring: true`); sample polling not completed in survey |
| godot_runtime_capture_game_screenshot | base64 PNG of game frame | ⚠️ returns base64 in result — do NOT call from agent context |
| godot_runtime_run_and_capture | headless run + capture | ✅ (needs GODOT_MCP_GODOT_BIN; never-quitting game → timed_out:true, zero errors) |
| godot_runtime_get_velocity_at_point / _physics_space_query | physics read-back | — (see physics section) |

## input

| tool | purpose | verified |
|---|---|---|
| godot_input_simulate_key | key press/release (keycode+physical) | ✅ |
| godot_input_simulate_action | InputMap action press/release | ✅ |
| godot_input_simulate_mouse | move/click | ✅ |
| godot_input_play_sequence | replay event list with delays | ✅ |
| godot_input_record / _stop_recording | capture real input for replay | ✅ (captures injected events too — injection reaches the real input pipeline) |
| godot_input_get_stats | injected/acknowledged counts | ✅ (sequence events don't count toward `injected`) |

## testing

| tool | purpose | verified |
|---|---|---|
| godot_testing_run_test_scenario | play + events + assertions in one call | ✅ (passed:true with 3 assertions) |
| godot_testing_assert_node_state | single live assertion | ✅ (wrong expectation → passed:false with `actual` populated) |
| godot_testing_run_tests | project test runner | — |
| godot_testing_run_stress_test | random-input fuzz | — (on request only) |
| godot_testing_compare_screenshots | base64 image diff | — |

## scripts

| tool | purpose | verified |
|---|---|---|
| godot_scripts_read / _list / _get_for_node | read GDScript | ✅ (read + list; no binary needed) |
| godot_scripts_write / _patch | write/patch GDScript | — (forbidden for agent) |
| godot_scripts_get_parse_errors | parse check a script | ✅ (needs GODOT_MCP_GODOT_BIN) |

## debugger (play session required)

| tool | purpose | verified |
|---|---|---|
| godot_debugger_set_breakpoint / _remove_ / _clear | breakpoints by file:line | — |
| godot_debugger_force_break | pause game next frame | ✅ (`breaked: true`) |
| godot_debugger_step_into / _over / _out | stepping | — |
| godot_debugger_continue_execution | resume | ✅ (`running: true`) |
| godot_debugger_evaluate_expression | eval in running game's global scope | ✅ (works while breaked: `1+1` → 2) |
| godot_debugger_get_stack_frames / _get_frame_variables | paused-frame stack/vars | ❌ on Godot 4.7 by design (#677 — engine serves its own debugger only) |

## batch / analysis / profiling / physics / editor

| tool | purpose | verified |
|---|---|---|
| godot_batch_find_nodes_by_type | find nodes by type (param: `node_type`) | ✅ (searches the ACTIVE EDITOR scene — Main.tscn nodes not found while MenuDemo.tscn was open) |
| godot_batch_set_property / _cross_scene_set_property | batch mutations | ✅ dry_run (noop receipt, `undoable: true`) |
| godot_batch_get_dependencies | dependency analysis | — |
| godot_analysis_project_stats | scene/script/resource/node counts | ✅ (9 scenes, 60 scripts, 1303 resources) |
| godot_analysis_* (other 9) | signal flow, circular deps, integrity | — |
| godot_profiling_get_performance_monitors / _get_editor_performance | FPS/draw calls/memory (game or editor) | ✅ editor-side (145 fps, 233 draw calls); game-side during play not separately evidenced |
| godot_physics_setup_body / _setup_collision / _set_layers / _add_raycast | physics authoring | ✅ dry_run shape (validates node against ACTIVE EDITOR scene; param is `properties: {}`) |
| godot_runtime_physics_space_query | physics space queries | ❌ on Godot 4.7 (4.8+ API — `intersect_ray_into` UNSUPPORTED) |
| godot_editor_capture_screenshot | base64 PNG of editor viewport | ⚠️ same base64 caveat as game screenshot |

## Authoring toolsets (all forbidden for the playtest agent)

scene_edit (24), resources_edit writes, project (settings/files), animation
(8), scene_3d (8), particles (5), navigation (5), audio (6), tilemap (9),
theme_ui (5), shader (6), input_map (5), export (3), asset_import (3),
visual_shader (11, ≥4.8), project_scaffold (1), composite (4).

## Known environment quirks (VibeGame, 2026-12-19)

- Server env (set in the OpenCode MCP entry):
  `GODOT_MCP_GODOT_BIN` → Godot console exe (unlocks parse-check +
  headless run), `GODOT_MCP_PROJECT_DIR` → `D:\VibeGame` (parse-check
  fallback when the bridge is down).
- **Config reloads can orphan server processes.** After editing
  opencode.json, check for zombies holding :9080
  (`Get-NetTCPConnection -LocalPort 9080` + match PIDs to
  `godot-editor-mcp` command lines); kill them or the new server logs
  `bridge_bind_error` and reports the bridge offline while a peer looks
  connected. Symptom combo: `bridge_connected: false` + non-null
  `bridge_bind_error` in `godot_health_check`.
- Server restart (config edit) **resets enabled toolsets** to core +
  inspection — re-enable what you need.
- After `godot_enable_toolset`, the Code Mode catalog only refreshes on the
  **next** `tools.search` call — search again before calling the new tool.
- First play after editor restart: C# rebuild → use `setup_ms ≥ 8000`;
  play_scene may TIMEOUT once while the session still starts. Probe readers
  fail with `runtime_probe not connected` for a few seconds after play
  starts — settle, then retry once.
- Repeated play/stop cycles can exhaust debugger client caps → probe stops
  connecting → restart editor.
- Probe requires the `MCPRuntimeProbe` autoload (registered).
- One MCP server instance can own the :9080 bridge listener at a time.
- The editor addon stops retrying the bridge after a while — after any
  server-side outage, restart the editor if the bridge stays offline.

## Dispatch

Verified 2026-12-19: the `subagent` tool **accepts custom agent names** —
dispatching `agent: "playtester"` (defined at
`~/.config/opencode/agent/playtester.md`) works; no `general`-agent fallback
needed. The probe agent (`mode: subagent` frontmatter, minimal body) was
accepted and answered, then deleted.

The playtester agent file is global and portable (no project paths — grep-
verified). It receives change description, expected behaviors, scene, and
project root per dispatch, and returns the fixed report schema defined in
its file.

### Dry runs (2026-12-19, VibeGame)

- **Positive** (boot + HUD visible + InfluenceBar present): `VERDICT: PASS`,
  3/3 behaviors with evidence (tree paths, property reads, UI rects), clean
  console, scene stopped. Followed preflight → settle-retry → observe →
  cleanup exactly.
- **Negative** (nonexistent scene): structured `RESOURCE_NOT_FOUND` from
  play_scene, no session started, no cleanup needed, honest report. Found
  one schema gap (FAIL behavior under a PASS verdict when the dispatch
  framed failure as expected) — rule added to the agent file.
- **Permission enforcement**: `permissions: [{action: edit, effect: deny}]`
  (V2 frontmatter; also `shell` denied) removes write/edit/shell from the
  agent's toolset at provisioning — verified by dispatching it and asking
  it to write a file: no write tool existed to call, no file created.
  Report-only is enforced mechanically, not just by prompt.