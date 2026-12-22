"""Stage-id dispatcher. Each task wires its runner in with register()."""

STAGE_RUNNERS = {}


def register(stage_id, fn):
    STAGE_RUNNERS[stage_id] = fn


def run(stage_id, force=False):
    if stage_id not in STAGE_RUNNERS:
        _lazy_wire()
    if stage_id not in STAGE_RUNNERS:
        raise NotImplementedError(f"stage runner not implemented yet: {stage_id}")
    result = STAGE_RUNNERS[stage_id](force=force)
    return result or "done"


def _lazy_wire():
    """Import stage modules that exist so far and register their run() functions."""
    import importlib
    for mod, stage_id in (
        ("tools.char3d.turnaround", "1-turnaround"),
        ("tools.char3d.parts", "2-parts"),
        ("tools.char3d.generate_parts", "3-rolls"),
        ("tools.char3d.blender.assemble", "4-assembly"),
        ("tools.char3d.rig", "5-rig"),
        ("tools.char3d.blender.animate", "6-anim"),
        ("tools.char3d.blender.render_sprites", "7-sprites"),
    ):
        try:
            m = importlib.import_module(mod)
        except ImportError:
            continue
        fn = getattr(m, "run", None)
        if callable(fn) and stage_id not in STAGE_RUNNERS:
            STAGE_RUNNERS[stage_id] = fn
