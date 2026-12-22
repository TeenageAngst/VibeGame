from tests.char3d_util import collect
from tools.char3d import contract as c

load_tests = collect(globals())


def test_game_order_and_yaw_table():
    assert c.ROW_ORDER == ("s", "sw", "w", "nw", "n", "ne", "e", "se")
    assert c.FACING_NAMES == ("e", "se", "s", "sw", "w", "nw", "n", "ne")
    # Grab3dCharacter.SheetRows row order -> FacingNames index (e,se,s,sw,w,nw,n,ne)
    assert [c.FACING_NAMES.index(d) for d in c.ROW_ORDER] == [2, 3, 4, 5, 6, 7, 0, 1]
    assert c.ROW_YAW_DEG["s"] == 0 and c.ROW_YAW_DEG["n"] == 180
    assert c.SUBJECT_H == 230 and c.FEET_Y == 240


def test_sheet_dimensions_and_render_elevation():
    assert c.CELL == 256
    assert c.WALK_COLS == 12
    assert c.SHEET_W == 3072 and c.SHEET_H == 2048
    assert c.IDLE_W == 256
    assert c.WALK_FPS == 12
    assert abs(c.ELEVATION_DEG - 26.565) < 1e-3
