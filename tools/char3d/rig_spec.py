"""Template humanoid skeleton shared by all canonical villagers (26 bones)."""

# (bone name, parent) in parent-before-child order.
BONES = (
    ("Root", None),
    ("Hips", "Root"),
    ("Spine", "Hips"),
    ("Chest", "Spine"),
    ("Neck", "Chest"),
    ("Head", "Neck"),
    ("Shoulder.L", "Chest"),
    ("Shoulder.R", "Chest"),
    ("UpperArm.L", "Shoulder.L"),
    ("UpperArm.R", "Shoulder.R"),
    ("LowerArm.L", "UpperArm.L"),
    ("LowerArm.R", "UpperArm.R"),
    ("Hand.L", "LowerArm.L"),
    ("Hand.R", "LowerArm.R"),
    ("UpperLeg.L", "Hips"),
    ("UpperLeg.R", "Hips"),
    ("LowerLeg.L", "UpperLeg.L"),
    ("LowerLeg.R", "UpperLeg.R"),
    ("Foot.L", "LowerLeg.L"),
    ("Foot.R", "LowerLeg.R"),
    ("Toe.L", "Foot.L"),
    ("Toe.R", "Foot.R"),
    ("Cloak.Root", "Chest"),
    ("Cloak.01", "Cloak.Root"),
    ("Cloak.02", "Cloak.01"),
    ("Cloak.03", "Cloak.02"),
)

BONE_NAMES = tuple(name for name, _ in BONES)

# Cloak chain: 5 points from shoulders to hem (y = behind, z = height), H units.
_CLOAK_PTS = (
    (0.0, 0.08, 0.82),
    (0.0, 0.095, 0.70),
    (0.0, 0.11, 0.52),
    (0.0, 0.125, 0.36),
    (0.0, 0.14, 0.20),
)


def fit_bones(height_m: float = 1.75) -> dict:
    """Return {bone: (head_xyz, tail_xyz)} in armature space (Z up, facing -Y, .L = +X)."""
    H = float(height_m)

    def p(x, y, z):
        return (x * H, y * H, z * H)

    bones = {}
    bones["Root"] = (p(0, 0, 0), p(0, 0, 0.10))
    bones["Hips"] = (p(0, 0, 0.53), p(0, 0, 0.60))
    bones["Spine"] = (p(0, 0, 0.60), p(0, 0, 0.70))
    bones["Chest"] = (p(0, 0, 0.70), p(0, 0, 0.84))
    bones["Neck"] = (p(0, 0, 0.84), p(0, 0, 0.88))
    bones["Head"] = (p(0, 0, 0.88), p(0, 0, 1.0))

    for side, s in (("L", 1.0), ("R", -1.0)):
        bones[f"Shoulder.{side}"] = (p(s * 0.03, 0, 0.82), p(s * 0.11, 0, 0.82))
        bones[f"UpperArm.{side}"] = (p(s * 0.11, 0, 0.82), p(s * 0.28, 0, 0.82))
        bones[f"LowerArm.{side}"] = (p(s * 0.28, 0, 0.82), p(s * 0.44, 0, 0.82))
        bones[f"Hand.{side}"] = (p(s * 0.44, 0, 0.82), p(s * 0.52, 0, 0.82))
        bones[f"UpperLeg.{side}"] = (p(s * 0.055, 0, 0.53), p(s * 0.055, 0, 0.28))
        bones[f"LowerLeg.{side}"] = (p(s * 0.055, 0, 0.28), p(s * 0.055, 0, 0.07))
        bones[f"Foot.{side}"] = (p(s * 0.055, 0, 0.07), p(s * 0.055, -0.16, 0.02))
        bones[f"Toe.{side}"] = (p(s * 0.055, -0.16, 0.02), p(s * 0.055, -0.22, 0.02))

    names = ("Cloak.Root", "Cloak.01", "Cloak.02", "Cloak.03")
    for i, name in enumerate(names):
        x0, y0, z0 = _CLOAK_PTS[i]
        x1, y1, z1 = _CLOAK_PTS[i + 1]
        bones[name] = (p(x0, y0, z0), p(x1, y1, z1))
    return bones
