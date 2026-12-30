"""Stage-id dispatcher. Each task wires its runner in with register()."""

import os
import shutil
import subprocess
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]


def resolve_blender_exe() -> Path:
    env = os.environ.get("BLENDER_EXE")
    if env:
        return Path(env)
    found = shutil.which("blender")
    if found:
        return Path(found)
    for cand in (
        Path(r"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe"),
        Path(r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe"),
        Path.home() / ".local/bin/blender",
    ):
        if cand.exists():
            return cand
    return Path(r"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe")


BLENDER_EXE = resolve_blender_exe()

STAGE_RUNNERS = {}

# Pure-Python stages importable in the system interpreter.
_PY_STAGES = (
    ("tools.char3d.turnaround", "1-turnaround"),
    ("tools.char3d.parts", "2-parts"),
    ("tools.char3d.generate_parts", "3-rolls"),
)

# Blender stages: bpy only exists inside Blender, so they run as subprocesses.
# Each writes its review section and returns awaiting-owner for the gate.
_BLENDER_STAGES = {
    "4-assembly": "tools/char3d/blender/assemble.py",
    "5-rig": "tools/char3d/blender/rig.py",
    "6-anim": "tools/char3d/blender/animate.py",
    "7-sprites": "tools/char3d/blender/render_sprites.py",
}


def register(stage_id, fn):
    STAGE_RUNNERS[stage_id] = fn


def run(stage_id, force=False):
    if stage_id not in STAGE_RUNNERS:
        _lazy_wire()
    if stage_id not in STAGE_RUNNERS:
        raise NotImplementedError(f"stage runner not implemented yet: {stage_id}")
    result = STAGE_RUNNERS[stage_id](force=force)
    return result or "done"


def _blender_runner(rel_path: str):
    script = REPO / rel_path

    def _run(force: bool = False):
        if not script.exists():
            raise NotImplementedError(f"missing Blender stage script: {script}")
        cmd = [str(BLENDER_EXE), "--background", "--python", str(script)]
        # Blender exits 0 even when the --python script raises, so a clean exit
        # code alone proves nothing: treat any traceback in the output as failure.
        proc = subprocess.run(cmd, cwd=str(REPO), capture_output=True, text=True,
                              encoding="utf-8", errors="replace")
        out = (proc.stdout or "") + "\n" + (proc.stderr or "")
        if proc.returncode != 0 or "Traceback (most recent call last)" in out:
            tail = out[-3000:]
            print(tail)
            raise RuntimeError(
                f"{script.name} failed (exit {proc.returncode}); see output above")
        return "awaiting-owner"

    return _run


def _lazy_wire():
    """Import stage modules that exist so far and register their run() functions."""
    import importlib
    for mod, stage_id in _PY_STAGES:
        try:
            m = importlib.import_module(mod)
        except ImportError:
            continue
        fn = getattr(m, "run", None)
        if callable(fn) and stage_id not in STAGE_RUNNERS:
            STAGE_RUNNERS[stage_id] = fn
    for stage_id, rel in _BLENDER_STAGES.items():
        if stage_id not in STAGE_RUNNERS:
            STAGE_RUNNERS[stage_id] = _blender_runner(rel)