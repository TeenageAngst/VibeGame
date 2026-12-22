from tests.char3d_util import collect
from tools.char3d import anim

load_tests = collect(globals())


def test_walk_is_a_loop_and_legs_are_half_cycle_opposite():
    assert anim.walk_pose(1.0) == anim.walk_pose(0.0)
    for p in (0.1, 0.25, 0.4, 0.73):
        left = anim.walk_pose(p)["UpperLeg.L"][0]
        right = anim.walk_pose((p + 0.5) % 1.0)["UpperLeg.R"][0]
        assert abs(left - right) < 1e-6   # right leg half a cycle later mirrors the left
        assert anim.walk_pose(p)["LowerLeg.L"][0] >= 0.0   # knees never hyperextend


def test_arms_lowered_in_idle_and_walk_and_hips_bob_double_frequency():
    idle = anim.idle_pose()
    assert idle["UpperArm.L"][1] == 70 and idle["UpperArm.R"][1] == -70
    assert anim.walk_pose(0.0)["UpperArm.L"][1] == 70
    z = lambda p: anim.walk_hips_offset(p)[2]
    assert abs(z(0.0) - z(0.5)) < 1e-9 and abs(z(0.0) - z(0.25)) > 0.01


def test_cloak_chain_animates_with_lag():
    p = anim.walk_pose(0.2)
    cloak = [p[b][0] for b in ("Cloak.Root", "Cloak.01", "Cloak.02", "Cloak.03")]
    assert len(set(round(v, 3) for v in cloak)) > 1
    # every cloak segment gets its own phase-shifted key
    assert len({round(v, 3) for v in cloak}) == 4


def test_idle_is_only_the_base_pose():
    idle = anim.idle_pose()
    assert set(idle) == {"UpperArm.L", "UpperArm.R", "LowerArm.L", "LowerArm.R"}
    assert idle["LowerArm.L"] == (0, 8, 0) and idle["LowerArm.R"] == (0, -8, 0)
    assert anim.WALK_FRAMES == 12
