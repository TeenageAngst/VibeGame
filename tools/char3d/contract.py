"""Sprite sheet contract shared with scripts/Grab3dCharacter.cs."""

# Tracer parts kit (canonical order). Lives here because Blender-stage scripts
# need it and must not import PIL-dependent modules (Blender's python has no Pillow).
TRACER_PARTS = ("head", "body", "cloak", "boots", "gear")

CELL = 256
SUBJECT_H = 230
FEET_Y = 240
WALK_COLS = 12
SHEET_W = 3072
SHEET_H = 2048
IDLE_W = 256
WALK_FPS = 12

# Sheet row order (Grab3dCharacter.SheetRows).
ROW_ORDER = ("s", "sw", "w", "nw", "n", "ne", "e", "se")
# Facing index order (Grab3dCharacter.FacingNames, clockwise from east).
FACING_NAMES = ("e", "se", "s", "sw", "w", "nw", "n", "ne")
# Character yaw about +Z (degrees) that makes a -Y-facing character move in each row's
# screen direction with a fixed front camera (screen down = s).
ROW_YAW_DEG = {"s": 0, "sw": -45, "w": -90, "nw": -135, "n": 180, "ne": 135, "e": 90, "se": 45}
# 2:1 dimetric/isometric camera elevation (atan(1/2)).
ELEVATION_DEG = 26.565
