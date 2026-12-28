import numpy as np
from PIL import Image

from tests.char3d_util import collect
from tools.char3d import sheet as s

load_tests = collect(globals())


def _cell(box=(200, 100, 300, 300), w=512, h=512):
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    im.paste((200, 180, 150, 255), box)
    return im


def _figure(dx):
    """Body block with a head block offset by dx pixels."""
    im = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    im.paste((90, 70, 50, 255), (200, 230, 300, 330))       # body
    im.paste((210, 180, 150, 255), (215 + dx, 120, 285 + dx, 230))  # head
    return im


def _head_band_centroid(img):
    a = np.asarray(img.getchannel("A"), dtype=np.float64)
    ys, xs = np.nonzero(a > 8)
    y0, y1 = ys.min(), ys.max() + 1
    band_end = int(round(y0 + 0.35 * (y1 - y0)))
    sub = a[y0:band_end, :]
    cols = sub.sum(axis=0)
    return float((cols * np.arange(sub.shape[1])).sum() / cols.sum())


def test_fit_cell_scales_to_230_and_seats_feet_at_240():
    out = s.fit_cell(_cell())
    assert out.size == (256, 256)
    bbox = out.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
    assert bbox[3] - bbox[1] == 230
    assert bbox[3] == 240
    assert abs((bbox[0] + bbox[2]) / 2 - 128) <= 1


def test_build_sheet_shape_and_rejects_wrong_grid():
    cell = s.fit_cell(_cell())
    rows = [[cell.copy() for _ in range(12)] for _ in range(8)]
    sheet = s.build_sheet(rows)
    assert sheet.size == (3072, 2048)
    assert s.build_idle_sheet([cell.copy() for _ in range(8)]).size == (256, 2048)
    try:
        s.build_sheet(rows[:7])
        assert False
    except ValueError:
        pass


def test_align_row_centres_head_band():
    fitted = [s.fit_cell(_figure(dx)) for dx in (-30, 0, 40)]
    before = [_head_band_centroid(c) for c in fitted]
    aligned = s.align_row(fitted)
    after = [_head_band_centroid(c) for c in aligned]
    mean_before = sum(before) / len(before)
    for c in after:
        assert abs(c - round(mean_before)) <= 1.5
    assert max(after) - min(after) <= 3.0


def test_validate_sheet_reports_empty_and_baseline():
    bad = Image.new("RGBA", (3072, 2048), (0, 0, 0, 0))
    problems = s.validate_sheet(bad, 12)
    assert any("empty" in p for p in problems)

    cell = s.fit_cell(_cell())
    rows = [[cell.copy() for _ in range(12)] for _ in range(8)]
    sheet = s.build_sheet(rows)
    assert s.validate_sheet(sheet, 12) == []

    # shift one cell down 5 px: feet leave the baseline
    dropped = rows[3][5]
    shifted = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    shifted.paste(dropped, (0, 5))
    rows[3][5] = shifted
    problems = s.validate_sheet(s.build_sheet(rows), 12)
    assert any(("baseline" in p.lower() or "feet" in p.lower()) for p in problems)
