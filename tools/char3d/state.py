"""Pipeline progress state (single source of truth on disk: STATE.md)."""

import datetime
import json
import re
from pathlib import Path

STATE_PATH = Path("art/characters/raw/tracer3d/STATE.md")

# stage id, review gate (None = automatic stage)
STAGES = (
    ("1-turnaround", "G1"),
    ("2-parts", "G2"),
    ("3-rolls", None),
    ("4-assembly", "G3"),
    ("5-rig", "G4"),
    ("6-anim", "G5"),
    ("7-sprites", "G6"),
    ("8-playtest", "G7"),
)
STATUSES = ("todo", "done", "awaiting-owner", "confirmed", "blocked")
_JSON_RE = re.compile(r"<!-- STATE-JSON\n(.*?)\n-->", re.S)


def _stage_ids():
    return [sid for sid, _ in STAGES]


def stage_for_gate(gate_id: str):
    for sid, gate in STAGES:
        if gate == gate_id:
            return sid
    raise ValueError(f"unknown gate: {gate_id}")


def _gate_of(stage_id: str):
    for sid, gate in STAGES:
        if sid == stage_id:
            return gate
    raise ValueError(f"unknown stage: {stage_id}")


def load(path: Path = STATE_PATH) -> dict:
    path = Path(path)
    if path.exists():
        text = path.read_text(encoding="utf-8")
        m = _JSON_RE.search(text)
        if m:
            try:
                data = json.loads(m.group(1))
                data.setdefault("stages", {})
                data.setdefault("notes", [])
                return data
            except json.JSONDecodeError:
                pass
    return {"stages": {}, "notes": []}


def set_stage(state: dict, stage_id: str, status: str, note: str = "",
              command: str = "", artifacts=None) -> None:
    if stage_id not in _stage_ids():
        raise ValueError(f"unknown stage: {stage_id}")
    if status not in STATUSES:
        raise ValueError(f"unknown status: {status}")
    state.setdefault("stages", {})[stage_id] = {
        "status": status,
        "note": note,
        "command": command,
        "artifacts": list(artifacts or []),
        "updated": datetime.date.today().isoformat(),
    }


def add_note(state: dict, text: str) -> None:
    state.setdefault("notes", []).append(
        f"{datetime.date.today().isoformat()}: {text}")


def is_complete(state: dict, stage_id: str) -> bool:
    entry = state.get("stages", {}).get(stage_id)
    if not entry:
        return False
    if entry["status"] == "confirmed":
        return True
    return entry["status"] == "done" and _gate_of(stage_id) is None


def is_unlocked(state: dict, stage_id: str) -> bool:
    ids = _stage_ids()
    idx = ids.index(stage_id)
    if idx == 0:
        return True
    return is_complete(state, ids[idx - 1])


def next_action(state: dict) -> str:
    for sid, gate in STAGES:
        entry = state.get("stages", {}).get(sid)
        status = entry["status"] if entry else "todo"
        note = (entry or {}).get("note", "")
        if status == "confirmed":
            continue
        if status == "done" and gate is None:
            continue
        if status == "todo":
            hint = f" (review gate {gate})" if gate else ""
            return f"Run {sid}{hint}"
        if status == "awaiting-owner":
            extra = f" -- {note}" if note else ""
            return f"Awaiting owner verdict on {sid} ({gate}){extra}"
        if status == "done":
            return f"Hand off {sid} to owner for review gate {gate}"
        if status == "blocked":
            return f"{sid} is blocked: {note}"
    return "All stages confirmed - prototype complete"


def save(state: dict, path: Path = STATE_PATH) -> None:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    lines = ["# Tracer 3D pipeline state", "",
             "| stage | gate | status | note | command | artifacts |",
             "|---|---|---|---|---|---|"]
    for sid, gate in STAGES:
        entry = state.get("stages", {}).get(sid, {})
        status = entry.get("status", "todo")
        note = entry.get("note", "").replace("|", "/").replace("\n", " ")
        cmd = entry.get("command", "").replace("|", "/")
        arts = ", ".join(entry.get("artifacts", [])).replace("|", "/")
        lines.append(f"| {sid} | {gate or '-'} | {status} | {note} | {cmd} | {arts} |")
    lines += ["", f"Next action: {next_action(state)}", "", "## Notes", ""]
    lines += [f"- {n}" for n in state.get("notes", [])] or ["- (none)"]
    lines += ["", "<!-- STATE-JSON", json.dumps(state, indent=2, ensure_ascii=False), "-->", ""]
    path.write_text("\n".join(lines), encoding="utf-8")


def render(state: dict) -> str:
    """Human-readable state without touching disk."""
    lines = ["| stage | gate | status | note |", "|---|---|---|---|"]
    for sid, gate in STAGES:
        entry = state.get("stages", {}).get(sid, {})
        lines.append(f"| {sid} | {gate or '-'} | {entry.get('status', 'todo')} | "
                     f"{entry.get('note', '')} |")
    lines.append(f"Next: {next_action(state)}")
    return "\n".join(lines)
