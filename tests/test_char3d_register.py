from tests.char3d_util import collect
from tools.char3d import register

load_tests = collect(globals())


def test_solve_placement_scales_and_places():
    # part is 0.5 m tall in its own bbox, target is 1.0 m tall spanning z 0.2..1.2, centred x=0.1
    p = register.solve_placement(
        (-0.2, -0.1, 0.0), (0.2, 0.1, 0.5),
        (0.1 - 0.15, 0.1 + 0.15, 0.2, 1.2), (-0.05, 0.05))
    assert abs(p.scale - 2.0) < 1e-9
    assert abs(p.tz - 0.2) < 1e-9          # bottom lands on target bottom
    assert abs(p.tx - (0.1 - 2.0 * 0.0)) < 1e-9
    assert abs(p.ty - (0.0 - 2.0 * 0.0)) < 1e-9
    p2 = register.solve_placement(
        (-0.2, -0.1, 0.0), (0.2, 0.1, 0.5),
        (0.1 - 0.15, 0.1 + 0.15, 0.2, 1.2), (-0.05, 0.05), adjust_m=(0.01, -0.02, 0.03))
    assert abs(p2.tx - (p.tx + 0.01)) < 1e-9
    assert abs(p2.ty - (p.ty - 0.02)) < 1e-9
    assert abs(p2.tz - (p.tz + 0.03)) < 1e-9


def test_canvas_to_world_front_origin_and_scale():
    sil = (100, 100, 900, 1700)  # 1600 px tall
    x0, x1, z0, z1 = register.canvas_to_world_front((100, 100, 900, 1700), sil, 2048)
    assert abs(z0) < 1e-9 and abs(z1 - 1.75) < 1e-9
    x0, x1, z0, z1 = register.canvas_to_world_front((400, 900, 600, 1100), sil, 2048)
    assert abs((x0 + x1)) < 1e-9
    assert abs((z0 + z1) / 2 - (1700 - 1000) * 1.75 / 1600) < 1e-9


def test_canvas_to_world_side_right_view_screen_right_is_front():
    # camera on character's right side: screen right = -Y (character front)
    sil = (100, 100, 900, 1700)            # 1600 px tall, centre x = 500
    y0, y1 = register.canvas_to_world_side((256, 100, 768, 1700), sil, 2048)
    assert abs(y0 - (-(768 - 500) * 1.75 / 1600)) < 1e-6   # y_min at screen-right edge
    assert abs(y1 - (-(256 - 500) * 1.75 / 1600)) < 1e-6   # y_max at screen-left edge
