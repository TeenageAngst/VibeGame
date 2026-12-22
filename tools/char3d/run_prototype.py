"""Prototype driver: --status, --check, --stage <id> [--force], --gate <G#> pass|reject "note"."""

import argparse
import sys
import urllib.request
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import state, stages  # noqa: E402
BLENDER_EXE = Path(r"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe")
ANCHOR = REPO / "art/characters/sheets/comfy-tracer-fantasy-238184040549.png"
REQUIRED_NODES = ("Pixal3DMultiViewConditioning", "Save3DAdvanced", "ImageCropToMask",
                  "InvertMask", "LoadImage", "Trellis2ShapeStage", "Trellis2UpsampleStage",
                  "Trellis2TextureStage")
SERVER = "http://localhost:8188"


def _get_json(path, timeout=10):
    import json
    with urllib.request.urlopen(SERVER + path, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8"))


def cmd_status():
    st = state.load()
    print(state.render(st))
    print()
    print("Next action:", state.next_action(st))


def cmd_gate(gate_id, verdict, note):
    st = state.load()
    try:
        sid = state.stage_for_gate(gate_id)
    except ValueError as exc:
        print(f"error: {exc}")
        return 2
    if verdict == "pass":
        state.set_stage(st, sid, "confirmed", note=note, artifacts=st.get("stages", {}).get(sid, {}).get("artifacts", []))
    elif verdict == "reject":
        state.set_stage(st, sid, "awaiting-owner", note=f"REJECTED: {note}")
    else:
        print("error: verdict must be pass or reject")
        return 2
    state.add_note(st, f"{gate_id} {verdict}: {note}")
    state.save(st)
    print(f"Recorded {gate_id} {verdict} on {sid}. Next: {state.next_action(st)}")
    return 0


def cmd_check():
    ok = True

    def report(name, passed, detail=""):
        nonlocal ok
        ok = ok and passed
        print(f"[{'OK' if passed else 'FAIL'}] {name}{(' - ' + detail) if detail else ''}")

    try:
        _get_json("/system_stats")
        report("ComfyUI /system_stats", True)
    except Exception as exc:
        report("ComfyUI /system_stats", False, repr(exc))
    try:
        from tools.char3d import comfy
        info = comfy.object_info()
        missing = [n for n in REQUIRED_NODES if n not in info]
        report("ComfyUI required nodes", not missing,
               "missing: " + ", ".join(missing) if missing else "all present")
    except Exception as exc:
        report("ComfyUI required nodes", False, repr(exc))
    report("Blender exe", BLENDER_EXE.exists(), str(BLENDER_EXE))
    report("Tracer fantasy anchor", ANCHOR.exists(), str(ANCHOR))
    return 0 if ok else 1


def cmd_stage(stage_id, force):
    st = state.load()
    if not state.is_unlocked(st, stage_id) and not force:
        print(f"error: stage {stage_id} is locked (predecessor not complete); use --force")
        return 2
    from tools.char3d import stages as _stages
    try:
        result = _stages.run(stage_id, force=force)
    except NotImplementedError as exc:
        print(f"error: {exc}")
        return 2
    state.set_stage(st, stage_id, result, command=f"run_prototype.py --stage {stage_id}")
    state.add_note(st, f"stage {stage_id} -> {result}")
    state.save(st)
    print(f"Stage {stage_id}: {result}. Next: {state.next_action(st)}")
    return 0


def main(argv=None):
    ap = argparse.ArgumentParser(prog="run_prototype.py")
    ap.add_argument("--status", action="store_true")
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--stage", default=None)
    ap.add_argument("--force", action="store_true")
    ap.add_argument("--gate", nargs=3, metavar=("GATE", "VERDICT", "NOTE"), default=None)
    args = ap.parse_args(argv)
    if args.status:
        cmd_status()
        return 0
    if args.check:
        return cmd_check()
    if args.gate:
        return cmd_gate(*args.gate)
    if args.stage:
        if args.stage not in [sid for sid, _ in state.STAGES]:
            print(f"error: unknown stage {args.stage}")
            return 2
        return cmd_stage(args.stage, args.force)
    ap.print_help()
    return 0


if __name__ == "__main__":
    sys.exit(main())
