"""Build + validate the final Tracer sprite sheets from rendered cells (system Python).

CLI:
  python tools/char3d/build_sheets.py --walk-dir <dir> --idle-dir <dir> \
      --walk-out <png> --idle-out <png>

Walk cells: <walk-dir>/row<r>_c<cc>.png (8 rows x 12 cols, 512x512 RGBA).
Idle cells: <idle-dir>/row<r>.png (8 rows, 512x512 RGBA).
Fits each cell to the sheet contract, validates, checks the walk loop is not frozen,
and writes both final sheets.
"""

import argparse
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from PIL import Image

from tools.char3d import contract as c
from tools.char3d import qa, sheet


def _load(path) -> Image.Image:
    img = Image.open(path).convert("RGBA")
    if img.size != (c.CELL * 2, c.CELL * 2):
        print(f"[build] note: {path.name} is {img.size}, expected "
              f"{(c.CELL * 2, c.CELL * 2)} (cells are fit by silhouette anyway)")
    return img


def _harden_and_seat(img: Image.Image) -> Image.Image:
    """Crisp the anti-aliased alpha, then re-seat feet exactly on the baseline.

    Rendered cells have soft alpha edges; after LANCZOS scaling the bottom row can
    fall under the validator's alpha threshold (baseline 239 instead of 240).
    Threshold alpha, then shift so the silhouette bottom edge lands on FEET_Y.
    """
    a = img.getchannel("A").point(lambda v: 255 if v > 8 else 0)
    hard = img.copy()
    hard.putalpha(a)
    bbox = a.getbbox()
    if bbox is None:
        return hard
    dy = c.FEET_Y - bbox[3]
    if dy == 0:
        return hard
    out = Image.new("RGBA", hard.size, (0, 0, 0, 0))
    out.paste(hard, (0, dy), hard)
    return out


def _fit(cell) -> Image.Image:
    return _harden_and_seat(sheet.fit_cell(cell))


def build(walk_dir: Path, idle_dir: Path, walk_out: Path, idle_out: Path):
    rows = []
    for r in range(8):
        cells = [_load(walk_dir / f"row{r}_c{cc:02d}.png") for cc in range(c.WALK_COLS)]
        rows.append(sheet.align_row([_fit(cell) for cell in cells]))
    walk = sheet.build_sheet(rows)

    idle_cells = [_fit(_load(idle_dir / f"row{r}.png")) for r in range(8)]
    idle_cells = sheet.align_row(idle_cells)
    idle = sheet.build_idle_sheet(idle_cells)

    problems = sheet.validate_sheet(walk, c.WALK_COLS) + sheet.validate_sheet(idle, 1)
    frozen = []
    for r in range(8):
        for i in range(c.WALK_COLS):
            delta = qa.frame_delta(rows[r][i], rows[r][(i + 1) % c.WALK_COLS])
            if delta <= 0.002:
                frozen.append(f"row {r} frames {i}->{(i + 1) % c.WALK_COLS}: delta {delta:.4f}")
    if problems or frozen:
        for p in problems + frozen:
            print("[build] PROBLEM:", p)
        raise RuntimeError(f"sheet validation failed ({len(problems)} problems, "
                           f"{len(frozen)} frozen pairs)")

    walk_out.parent.mkdir(parents=True, exist_ok=True)
    walk.save(walk_out)
    idle.save(idle_out)
    print(f"[build] wrote {walk_out} {walk.size}")
    print(f"[build] wrote {idle_out} {idle.size}")
    print("[build] validation: no problems, no frozen frames")


def main(argv=None):
    ap = argparse.ArgumentParser(prog="build_sheets.py")
    ap.add_argument("--walk-dir", required=True)
    ap.add_argument("--idle-dir", required=True)
    ap.add_argument("--walk-out", required=True)
    ap.add_argument("--idle-out", required=True)
    args = ap.parse_args(argv)
    build(Path(args.walk_dir), Path(args.idle_dir), Path(args.walk_out), Path(args.idle_out))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())