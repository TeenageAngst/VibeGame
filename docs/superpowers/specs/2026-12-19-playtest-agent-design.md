# Playtest Agent — design (2026-12-19)

## Intent

A first-pass playtester for the DDT pipeline: while the main agent iterates
on a feature, it dispatches this agent to verify the change against a live
Godot editor through the godot-mcp MCP server. The human's hands-on
playtest remains the final gate before PR. The agent must be **portable** —
usable in any Godot 4.x project with the godot-mcp addon, not hardwired to
VibeGame.

## Goals

- An agent (custom OpenCode agent definition) that: receives a change
  description + expected behaviors, drives the game via MCP (play, simulate
  input, read live state, assert, read console), and returns a structured
  verdict (pass / fail / broken + evidence).
- Built on a **verified** understanding of the MCP server: every toolset and
  major workflow exercised live before the agent is written, so the agent's
  playbook encodes what actually works — not what the docs claim.
- Portable: lives in the global config (`~/.config/opencode/agent/`), takes
  project specifics (project path, main scene, feature spec) as input, and
  degrades gracefully when a project lacks the addon.

## Non-goals

- Not a replacement for human playtesting ("does it feel good" stays human).
- No vision-based playtesting (screenshots don't flow into agent context).
- The agent reports; it does not fix code. The calling session fixes and
  re-dispatches.
- No scripted regression-suite generation (possible future evolution: the
  agent's confirmed assertions become locked-in scenarios).

## Constraints (verified 2026-12-19, see docs/godot-mcp.md)

- One driver at a time: single editor play session; agent runs must not
  overlap human play or another agent.
- Toolsets are gated; the agent must enable what it needs per session.
- Probe settle time after editor restart (~8s); debugger client caps require
  editor restart to recover.
- Assertion-based verification only; console output is the error channel.

## Approach

Chosen: custom agent file + dispatch playbook (of three considered:
skill-only, scripted harness; harness deferred as a possible future step).

### Phase 1 — Capability survey & verification (before building anything)

1. Enumerate all 29 toolsets and their tools via the server's own discovery
   (`godot_list_toolsets`, `godot_describe_tool`, upstream tool-contracts
   doc).
2. Live-verify the workflows a playtester needs, against VibeGame:
   runtime (play/stop/inspect/monitor), input (key/mouse/action/sequences),
   testing (scenarios/assertions/stress/screenshots-diff), scripts (read/
   parse errors), debugger (force break/step/evaluate), batch, physics
   queries, profiling monitors, analysis. Record verified/not-broken/
   unsupported per tool in `docs/godot-mcp-capabilities.md`.
3. Verify custom-agent dispatch mechanics (subagent tool with a custom
   agent name; fallback: `general` agent instructed to follow the agent
   file).

### Phase 2 — The agent

- `~/.config/opencode/agent/playtester.md`: role, input contract (change
  description, expected behaviors, scene, project root), the verified MCP
  workflow (from Phase 1 results + `godot-playtest-and-debug` skill), safety
  rules (dry_run/confirm, no code edits, single-session etiquette), and a
  structured report format.
- Portable by construction: no VibeGame paths; project root and main scene
  are inputs. A short "porting to a new project" checklist (install addon,
  enable plugin, register probe) ships with it.

### Phase 3 — Pipeline integration (per project)

- VibeGame `AGENTS.md` DDT flow becomes: implement → dispatch playtester →
  fix loop → human playtest → lock-in tests → PR.
- Same one-paragraph addition goes into any future project's AGENTS.md.

## What's left to the builder

- Exact report schema (proposal: verdict, per-behavior results with
  evidence, console errors, reproduction steps for failures).
- How much of Phase 1's capability matrix to inline in the agent vs. point
  at the docs file (proposal: inline the verified playtest-critical subset,
  link the rest).
- Whether stress testing (`godot_testing_run_stress_test`) belongs in the
  default first pass or only on request.

## Size

Small-to-medium: Phase 1 is the bulk (exploration + live verification);
Phase 2 is one agent file + dispatch verification; Phase 3 is doc edits.