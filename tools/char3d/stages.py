"""Stage-id dispatcher. Each task wires its runner in with register()."""

STAGE_RUNNERS = {}


def register(stage_id, fn):
    STAGE_RUNNERS[stage_id] = fn


def run(stage_id, force=False):
    if stage_id not in STAGE_RUNNERS:
        raise NotImplementedError(f"stage runner not implemented yet: {stage_id}")
    result = STAGE_RUNNERS[stage_id](force=force)
    return result or "done"
