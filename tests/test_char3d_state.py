from tests.char3d_util import collect
from tools.char3d import state

load_tests = collect(globals())


def test_state_roundtrip_next_action_and_unlock(tmp_path):
    p = tmp_path / "STATE.md"
    st = state.load(p)
    assert state.next_action(st).startswith("Run 1-turnaround")
    assert state.is_unlocked(st, "1-turnaround")
    state.set_stage(st, "1-turnaround", "awaiting-owner", note="review G1")
    state.add_note(st, "owner: cloak looks good")
    state.save(st, p)
    text = p.read_text(encoding="utf-8")
    assert "1-turnaround" in text and "awaiting-owner" in text and "cloak looks good" in text
    st2 = state.load(p)
    assert st2["stages"]["1-turnaround"]["status"] == "awaiting-owner"
    assert not state.is_unlocked(st2, "2-parts")          # awaiting-owner does not unlock
    state.set_stage(st2, "1-turnaround", "confirmed")
    assert state.is_unlocked(st2, "2-parts")


def test_set_stage_rejects_unknown_status_or_stage(tmp_path):
    st = state.load(tmp_path / "STATE.md")
    for bad in (("nope", "done"), ("1-turnaround", "finished")):
        try:
            state.set_stage(st, *bad)
            assert False
        except ValueError:
            pass


def test_stage_for_gate_and_completion(tmp_path):
    st = state.load(tmp_path / "STATE.md")
    assert state.stage_for_gate("G3") == "4-assembly"
    state.set_stage(st, "3-rolls", "done")
    state.set_stage(st, "4-assembly", "confirmed")
    assert state.is_complete(st, "3-rolls")
    assert state.is_complete(st, "4-assembly")
    state.set_stage(st, "1-turnaround", "blocked", note="turnaround drifted")
    assert state.next_action(st) == "1-turnaround is blocked: turnaround drifted"
