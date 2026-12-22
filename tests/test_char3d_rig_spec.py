from tests.char3d_util import collect
from tools.char3d import rig_spec

load_tests = collect(globals())


def _close(a, b, tol=1e-9):
    return all(abs(x - y) <= tol for x, y in zip(a, b))


def test_bone_list_and_order():
    names = [n for n, _ in rig_spec.BONES]
    assert len(names) == 26 and len(set(names)) == 26
    assert names[0] == "Root"
    seen = set()
    for name, parent in rig_spec.BONES:
        if parent is None:
            assert name == "Root"
        else:
            assert parent in seen, f"{name} parent {parent} not listed before child"
        seen.add(name)
    assert [n for n, p in rig_spec.BONES if p is None] == ["Root"]
    bones = rig_spec.fit_bones(1.75)
    assert set(bones) == set(names)


def test_left_right_are_mirrored():
    bones = rig_spec.fit_bones(1.75)
    for name, _ in rig_spec.BONES:
        if not name.endswith(".L"):
            continue
        right = name[:-2] + ".R"
        lh, lt = bones[name]
        rh, rt = bones[right]
        assert lh[0] > 0 and rh[0] < 0
        assert abs(lh[0] + rh[0]) < 1e-9
        assert abs(lh[1] - rh[1]) < 1e-9 and abs(lh[2] - rh[2]) < 1e-9
        assert abs(lt[0] + rt[0]) < 1e-9
        assert abs(lt[1] - rt[1]) < 1e-9 and abs(lt[2] - rt[2]) < 1e-9


def test_chain_continuity_and_heights_scale():
    b = rig_spec.fit_bones(1.75)
    assert _close(b["LowerArm.L"][0], b["UpperArm.L"][1])
    assert _close(b["Hand.L"][0], b["LowerArm.L"][1])
    assert _close(b["LowerLeg.L"][0], b["UpperLeg.L"][1])
    assert _close(b["Foot.L"][0], b["LowerLeg.L"][1])
    assert _close(b["Toe.L"][0], b["Foot.L"][1])
    assert _close(b["Cloak.01"][0], b["Cloak.Root"][1])
    assert _close(b["Cloak.02"][0], b["Cloak.01"][1])
    assert _close(b["Cloak.03"][0], b["Cloak.02"][1])
    # .L side is +X, character faces -Y (toe forward), top of head at H
    assert b["Head"][1][2] > b["Head"][0][2]
    assert abs(b["Head"][1][2] - 1.75) < 1e-9
    assert b["Toe.L"][0][1] < 0 and abs(b["Toe.L"][0][2] - 0.02 * 1.75) < 1e-9
    assert b["Cloak.Root"][0][1] > 0   # cloak hangs behind (+Y)
    # scaling is linear in height
    b2 = rig_spec.fit_bones(1.0)
    assert abs(b["UpperLeg.L"][0][2] - 0.53 * 1.75) < 1e-9
    assert abs(b2["UpperLeg.L"][0][2] - 0.53) < 1e-9
