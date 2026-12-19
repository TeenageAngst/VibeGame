# Playtest Agent Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a portable first-pass playtest agent that verifies Godot changes through the godot-mcp MCP server, built on a live-verified understanding of the server's capabilities.

**Architecture:** Phase 1 surveys and live-verifies every MCP workflow against VibeGame, recording results in `docs/godot-mcp-capabilities.md`. Phase 2 writes a global, project-agnostic agent definition at `~/.config/opencode/agent/playtester.md` whose playbook encodes only verified behavior. Phase 3 wires the agent into VibeGame's DDT pipeline docs.

**Tech Stack:** godot-editor-mcp 2026.12.11 (MCP over stdio, WebSocket bridge :9080), Godot 4.7.2 mono, OpenCode custom agents + Code Mode (`tools["godot-mcp"]` inside `execute`).

**Spec:** `docs/superpowers/specs/2026-12-19-playtest-agent-design.md`

## Global Constraints

- Agent is **report-only**: it never edits code, scenes, or project settings (read-only inspection + play/input/assert is its whole write surface; the play session itself is the only mutation).
- Agent file is **portable**: zero VibeGame-specific paths; project root, main scene, and feature spec are inputs.
- Toolset gating protocol is mandatory: `godot_get_server_info` → `godot_list_toolsets` → `godot_enable_toolset` before gated calls.
- Single-driver etiquette: the lock is the **play session**, not the project. Agent checks `godot_runtime_is_playing()` and refuses to start (BUSY) if a session is already running (human or another agent may be playing). Concurrent file-level work by other agents (scripts, art pipeline, docs) is allowed and does NOT block the playtester; the agent file must state that edits made during a play session are not reflected in the running game and need a fresh session to take effect.
- Probe settle time: ≥8000 ms `setup_ms` after editor restart; never conclude "probe broken" from one fast attempt.
- All MCP work happens via `execute` + `tools["godot-mcp"]`; no direct file edits to `project.godot` while the editor is open.
- Verification results are recorded honestly: verified / broken / unsupported per tool, with the observed error when something fails.

## Review Focus

- Agent dispatched while a human or another agent is playing → must detect via `is_playing` and return BUSY, not hijack the session. Concurrent *file* work by other agents is fine and must not be treated as BUSY. (Task 5 step: rule in agent file; Task 6 step: verified in dry run.)
- Gated tool called before `enable_toolset` → `PRECONDITION_FAILED [required=toolset]`; agent must recover, not abort. (Task 5, Task 6.)
- Stale probe / debugger client caps mid-run → agent must distinguish "restart editor needed" from "feature broken" and report the former as inconclusive, not fail. (Task 5 rule; Tasks 2–3 establish the signatures.)
- Verdict format drift → report schema fixed in the agent file; dry run must produce it exactly. (Task 6.)
- Portability leak → agent file contains no absolute D:\VibeGame or user paths; grep-checked. (Task 6 step.)

---

### Task 1: Capability survey — enumerate toolsets and tools

**Files:**
- Create: `docs/godot-mcp-capabilities.md`

**Interfaces:**
- Consumes: live MCP server (bridge online).
- Produces: `docs/godot-mcp-capabilities.md` with a toolset×tools matrix; Tasks 2–3 append a "Live verification" column/section per toolset.

- [ ] **Step 1: Dump the full toolset list**

Via `execute`: `tools["godot-mcp"].godot_list_toolsets()` (search the catalog for the exact signature first). Record every toolset name, enabled state, tool count, min_godot.

- [ ] **Step 2: Dump tool names per toolset**

For each toolset, call `godot_enable_toolset({category})` (enabling is harmless and returns the tool list with input schemas) and record tool names. Alternatively use `tools.search({query: "godot"})` pages. Prefer the enable-toolset route: schemas come with it.

- [ ] **Step 3: Write `docs/godot-mcp-capabilities.md`**

Structure: one section per toolset; under each, a table `| tool | purpose (one line) | key params | live-verified |` with the live-verified column empty (`—`) at this stage. Header notes server version, date, and that verification targets VibeGame/Godot 4.7.2.

- [ ] **Step 4: Verify completeness**

Count: 29 toolsets expected; every toolset from Step 1 has a section. Fix any omissions.

- [ ] **Step 5: Commit**

```bash
git add docs/godot-mcp-capabilities.md
git commit -m "docs: godot-mcp capability survey"
```

---

### Task 2: Live-verify core playtest workflows (runtime, input, testing, scripts)

**Files:**
- Modify: `docs/godot-mcp-capabilities.md` (runtime, input, testing, scripts sections)

**Interfaces:**
- Consumes: Task 1 matrix; running Godot editor with bridge online (`godot_get_server_info` → `bridge.connected == true`).
- Produces: verified flags + observed quirks per tool in those four sections; Task 5's agent playbook cites these results.

- [ ] **Step 1: Runtime verification**

Live, in order: `godot_runtime_play_scene({scene_path: <main scene>})` (setup tolerant: retry once on TIMEOUT — the session may still start), `godot_runtime_is_playing()` → `playing: true`, `godot_runtime_get_game_scene_tree()` → non-empty tree, `godot_runtime_get_game_output({})` → entries array, `godot_runtime_read_property` on a known node, `godot_runtime_find_ui_elements({name_contains: "HUD"})`, then `godot_runtime_stop_scene()`. Record each result or error verbatim.

- [ ] **Step 2: Input verification**

Play again; `godot_input_simulate_key({key: "W", pressed: true})` then `pressed: false`; `godot_input_simulate_action` on a default action (`ui_accept`); `godot_input_simulate_mouse` (move only); `godot_input_play_sequence` with 2 events; `godot_input_get_stats()` → injected count > 0; `godot_input_record()` → `godot_input_stop_recording()` returns captured events. Stop scene after.

- [ ] **Step 3: Testing verification**

`godot_testing_run_test_scenario` with 2 trivial assertions (known node name + a visible flag) → `passed: true`; one deliberately wrong assertion → `passed: false` with `actual` populated; `godot_testing_run_stress_test()` → record behavior/duration (mark "on request only" if slow). Stop scene after.

- [ ] **Step 4: Scripts verification**

`godot_scripts_get_parse_errors` on an existing project script → `ok: true`; `godot_scripts_read` on it → content returned. Do NOT write scripts (report-only constraint applies to the agent, but keep this task mutation-free anyway).

- [ ] **Step 5: Update the four sections in `docs/godot-mcp-capabilities.md`**

Fill live-verified column (✅ / ❌ / ⚠️ partial) and add a "Quirks observed" bullet list per section (e.g. play_scene TIMEOUT-but-running, settle times).

- [ ] **Step 6: Commit**

```bash
git add docs/godot-mcp-capabilities.md
git commit -m "docs: live-verify runtime/input/testing/scripts toolsets"
```

---

### Task 3: Live-verify supporting workflows (debugger, batch, physics, profiling, analysis, scene_edit, editor)

**Files:**
- Modify: `docs/godot-mcp-capabilities.md` (remaining toolset sections)

**Interfaces:**
- Consumes: Task 1 matrix; bridge online.
- Produces: verified flags for the supporting toolsets; establishes which are safe for the agent to use vs. forbidden (mutating ones).

- [ ] **Step 1: Read-only supporting toolsets**

Verify with real calls against VibeGame, no mutations: `godot_inspection_*` spot-checks, `godot_analysis_*` (one call, e.g. signal flow or unused resources), `godot_profiling_get_performance_monitors()` while a scene plays, `godot_runtime_physics_space_query` (intersect_ray if a physics world exists; record ⚠️/❌ honestly if the project has none), `godot_editor_capture_screenshot` — call it ONLY via the stdio helper pattern or accept the base64 hit once at small timeout; if impractical, mark ⚠️ "returns base64 in result; do not call from agent context" (already presumed in spec).

- [ ] **Step 2: Debugger toolset (play session required)**

Play a scene; `godot_debugger_force_break()` → game pauses; `godot_debugger_evaluate_expression({expression: "1+1"})` → 2; `godot_debugger_continue_execution()` → resumes; stop. Record the known 4.7 limitations (stack frames/frame variables UNSUPPORTED) as observed.

- [ ] **Step 3: Mutating toolsets — dry-run only**

For `scene_edit`, `batch`, `physics`, `resources_edit`: call one representative mutating tool each with `dry_run: true` and record the reported plan. Never confirm a mutation. `godot_batch_find_nodes_by_type` and `godot_batch_set_property` dry-run suffice.

- [ ] **Step 4: Update remaining sections in `docs/godot-mcp-capabilities.md`**

Same table/quirks format. Add a top-of-file "Agent safety classes" note: which toolsets are agent-allowed (read + play/input/assert + dry-run) vs. forbidden (confirmed mutations, scene_edit writes, export).

- [ ] **Step 5: Commit**

```bash
git add docs/godot-mcp-capabilities.md
git commit -m "docs: live-verify supporting toolsets, dry-run mutating ones"
```

---

### Task 4: Verify dispatch mechanics for a custom agent

**Files:**
- Modify: `docs/godot-mcp-capabilities.md` (new "Dispatch" section)

**Interfaces:**
- Consumes: nothing from Tasks 2–3 beyond a live bridge.
- Produces: the dispatch method Task 6 uses: either `subagent` with `agent: "playtester"`, or `agent: "general"` + instructions to read the agent file.

- [ ] **Step 1: Write a minimal throwaway agent file**

Create `C:\Users\wooho\.config\opencode\agent\playtester-probe.md`: frontmatter-free minimal markdown saying "Reply with exactly: PROBE_OK". (Adjust to OpenCode's agent-file format — check an existing global agent or OpenCode docs for required frontmatter, e.g. `description`, `mode`.)

- [ ] **Step 2: Try custom-name dispatch**

Dispatch `subagent` with `agent: "playtester-probe"` and prompt "say PROBE_OK". Record whether the harness accepts custom agent names.

- [ ] **Step 3: If rejected, verify the fallback**

Dispatch `agent: "general"` with a prompt instructing it to read the probe file and follow it. Record result.

- [ ] **Step 4: Record in `docs/godot-mcp-capabilities.md` → "Dispatch" section**

Which method works, exact invocation shape. Delete `playtester-probe.md` afterwards.

- [ ] **Step 5: Commit**

```bash
git add docs/godot-mcp-capabilities.md
git commit -m "docs: verified playtester dispatch mechanics"
```

---

### Task 5: Author the portable playtester agent

**Files:**
- Create: `C:\Users\wooho\.config\opencode\agent\playtester.md` (global)

**Interfaces:**
- Consumes: Tasks 2–4 results (verified tool behaviors, quirks, dispatch method, safety classes).
- Produces: the agent definition Task 6 dry-runs. Input contract (in the file): **change description**, **expected behaviors** (list), **scene path** (default: project main scene), **project root**.

- [ ] **Step 1: Write the agent file**

Contents, in order:
1. Role: first-pass playtester in a DDT pipeline; reports, never fixes.
2. Input contract: the four inputs above; refuse-and-ask if expected behaviors are missing.
3. Preflight: `godot_get_server_info` → bridge must be connected (else report INCONCLUSIVE with the restart checklist from `docs/godot-mcp.md` of the target project, if present); `godot_runtime_is_playing()` → if a session is running, report BUSY and stop (single-driver etiquette). The lock is the play session only: other agents' file-level work may continue in parallel; note in the report that concurrent edits are not reflected in the running game.
4. Protocol: load `godot-getting-started` + `godot-playtest-and-debug` skills if available; enable only needed toolsets; gating recovery on PRECONDITION_FAILED.
5. Loop per expected behavior: play scene (setup_ms ≥ 8000 after restart) → drive via input simulation → assert via `godot_testing_run_test_scenario` or `read_property` → collect console via `get_game_output` → classify PASS/FAIL/INCONCLUSIVE.
6. Failure handling: distinguish feature-fail from environment-fail (probe never connected after retry, debugger caps → INCONCLUSIVE + "restart editor" note). Reproduction steps required for every FAIL (exact inputs, sequence, observed vs expected).
7. Report schema (fixed): verdict line (`PASS|FAIL|INCONCLUSIVE|BUSY`), per-behavior table, console errors, repro steps, environment notes.
8. Porting checklist for new projects: install addon, enable plugin, register probe, note main scene.
9. Hard rules: no mutations (no dry_run=false mutating calls, no script/scene/setting writes), no screenshots into context, one play session at a time (file work by others is unaffected), stop the scene when done.

- [ ] **Step 2: Portability grep**

Run: `Select-String -Path "$env:USERPROFILE\.config\opencode\agent\playtester.md" -Pattern "VibeGame|D:\\\\|wooho"`
Expected: no matches (the porting checklist may say "the target project", never concrete paths).

- [ ] **Step 3: Format check**

Frontmatter/metadata matches whatever Task 4 Step 1 established as the valid agent-file format.

- [ ] **Step 4: Commit the capabilities doc note + keep agent file out of the repo**

The agent file lives in global config (not this repo). Record its path + a copy of the report schema in `docs/godot-mcp.md` (§ Workflow: playtest agent) so the project documents its existence.

```bash
git add docs/godot-mcp.md
git commit -m "docs: reference portable playtester agent"
```

---

### Task 6: End-to-end dry run

**Files:**
- Modify: `docs/godot-mcp-capabilities.md` (dry-run result note)

**Interfaces:**
- Consumes: Task 5 agent file, Task 4 dispatch method.
- Produces: proof the dispatched agent returns the fixed report schema; fixes found go back to Task 5's file.

- [ ] **Step 1: Dispatch a realistic dry run**

Using the verified dispatch method, send: change description "HUD InfluenceBar exists and is visible at startup", expected behaviors: ["game boots without console errors", "HUD visible", "InfluenceBar node present under HUD"], scene = project main scene, project root = VibeGame.

- [ ] **Step 2: Validate the report**

Expected: verdict line matching the schema; 3/3 behavior rows with evidence; console section. If the agent edited files, violated safety rules, or produced a freeform report → fix the agent file, re-dispatch.

- [ ] **Step 3: Negative check**

Dispatch again while the previous run's session is (or should be) active, or with a bogus scene path. Expected: BUSY verdict or honest INCONCLUSIVE/FAIL with repro — never a crash or a silent hang.

- [ ] **Step 4: Record + commit**

Append dry-run results to `docs/godot-mcp-capabilities.md` → "Dispatch".

```bash
git add docs/godot-mcp-capabilities.md
git commit -m "docs: playtester agent dry-run verified"
```

---

### Task 7: Pipeline integration (VibeGame)

**Files:**
- Modify: `D:\VibeGame\AGENTS.md` (Godot Editor MCP section)

**Interfaces:**
- Consumes: working agent (Task 6).
- Produces: the DDT flow every future session in this repo follows.

- [ ] **Step 1: Update the Godot Editor MCP section in AGENTS.md**

Append: DDT pipeline for Godot work — implement → dispatch `playtester` agent (first pass, report-only) → fix loop → owner's hands-on playtest → lock-in tests → PR. Note the agent is global (`~/.config/opencode/agent/playtester.md`), portable, and requires the bridge online.

- [ ] **Step 2: Commit**

```bash
git add AGENTS.md
git commit -m "docs: wire playtester agent into DDT pipeline"
```

---

## Post-plan notes

- The capabilities doc is a living document: when a toolset version changes, re-verify the affected section.
- Future evolution (out of scope): promote confirmed dry-run assertions into locked-in test scenarios per the DDT lock-in rule.