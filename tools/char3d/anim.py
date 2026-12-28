"""Pose math for the shared 12-frame walk cycle and idle pose (armature-space degrees)."""

import math

WALK_FRAMES = 12

_BASE = {
    "UpperArm.L": (0.0, 70.0, 0.0),
    "UpperArm.R": (0.0, -70.0, 0.0),
    "LowerArm.L": (0.0, 8.0, 0.0),
    "LowerArm.R": (0.0, -8.0, 0.0),
}


def _r(v: float) -> float:
    return round(float(v), 9)


def walk_pose(phase: float) -> dict:
    """Armature-space Euler XYZ degrees per bone for walk phase (0..1)."""
    phase = float(phase) % 1.0
    t = 2.0 * math.pi * phase
    s = math.sin(t)
    c = math.cos(t)
    pose = {k: tuple(v) for k, v in _BASE.items()}
    pose["UpperLeg.L"] = (-25.0 * s, 0.0, 0.0)
    pose["UpperLeg.R"] = (25.0 * s, 0.0, 0.0)
    pose["LowerLeg.L"] = (35.0 * max(0.0, c), 0.0, 0.0)
    pose["LowerLeg.R"] = (35.0 * max(0.0, -c), 0.0, 0.0)
    pose["UpperArm.L"] = (18.0 * s, 70.0, 0.0)
    pose["UpperArm.R"] = (-18.0 * s, -70.0, 0.0)
    pose["Foot.L"] = (10.0 * s, 0.0, 0.0)
    pose["Foot.R"] = (-10.0 * s, 0.0, 0.0)
    pose["Hips"] = (0.0, 0.0, 4.0 * s)
    pose["Spine"] = (0.0, 0.0, -2.0 * s)
    pose["Chest"] = (0.0, 0.0, -4.0 * s)
    pose["Cloak.Root"] = (3.0 + 6.0 * math.sin(t - 0.8), 0.0, 0.0)
    pose["Cloak.01"] = (4.0 * math.sin(t - 1.1), 0.0, 0.0)
    pose["Cloak.02"] = (5.0 * math.sin(t - 1.4), 0.0, 0.0)
    pose["Cloak.03"] = (6.0 * math.sin(t - 1.7), 0.0, 0.0)
    return pose


def walk_hips_offset(phase: float) -> tuple:
    """Armature-space translation of Hips in metres (double-frequency bob)."""
    t = 2.0 * math.pi * phase
    return (0.0, 0.0, 0.02 * math.cos(2.0 * t))


def idle_pose() -> dict:
    """Base arms-lowered pose only."""
    return {k: tuple(v) for k, v in _BASE.items()}
