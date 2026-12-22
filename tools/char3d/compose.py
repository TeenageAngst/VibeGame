"""Pure-PIL review image composition helpers (run with the system Python).

CLI:
  python tools/char3d/compose.py turnaround --aligned <sheet.png> --render <r.png> ... --out <out.png>
  python tools/char3d/compose.py strip --out <out.png> --image <a.png> --image <b.png> ...
  python tools/char3d/compose.py grid --out <out.png> --columns 4 --image <a.png> ...
"""

import argparse
from pathlib import Path

from PIL import Image


def _fit_height(img: Image.Image, height: int) -> Image.Image:
    w, h = img.size
    nw = max(1, int(round(w * height / float(h))))
    return img.resize((nw, height), Image.LANCZOS)


def load_rgba(path) -> Image.Image:
    return Image.open(path).convert("RGBA")


def compose_turnaround(aligned_sheet, renders, out_path, height: int = 880) -> Path:
    """Aligned labelled turnaround beside the four rendered T-pose views."""
    aligned = _fit_height(load_rgba(aligned_sheet), height)
    tiles = [_fit_height(load_rgba(r), height) for r in renders]
    width = aligned.width + sum(t.width for t in tiles)
    out = Image.new("RGBA", (width, height), (26, 32, 36, 255))
    out.alpha_composite(aligned, (0, 0))
    x = aligned.width
    for tile in tiles:
        out.alpha_composite(tile, (x, 0))
        x += tile.width
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out.convert("RGB").save(out_path)
    return out_path


def compose_strip(images, out_path, background=(26, 32, 36, 255)) -> Path:
    """Concatenate images horizontally at their native size."""
    imgs = [load_rgba(p) for p in images]
    h = max(i.height for i in imgs)
    w = sum(i.width for i in imgs)
    out = Image.new("RGBA", (w, h), background)
    x = 0
    for img in imgs:
        out.alpha_composite(img, (x, (h - img.height) // 2))
        x += img.width
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out.convert("RGB").save(out_path)
    return out_path


def compose_grid(images, out_path, columns: int = 4, cell: int = 256,
                 background=(26, 32, 36, 255)) -> Path:
    """Grid of images resized into square cells."""
    columns = max(1, int(columns))
    rows = (len(images) + columns - 1) // columns
    out = Image.new("RGBA", (columns * cell, rows * cell), background)
    for idx, p in enumerate(images):
        img = load_rgba(p)
        img.thumbnail((cell, cell), Image.LANCZOS)
        cx = (idx % columns) * cell + (cell - img.width) // 2
        cy = (idx // columns) * cell + (cell - img.height) // 2
        out.alpha_composite(img, (cx, cy))
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out.convert("RGB").save(out_path)
    return out_path


def main(argv=None):
    ap = argparse.ArgumentParser(prog="compose.py")
    sub = ap.add_subparsers(dest="cmd", required=True)
    p_t = sub.add_parser("turnaround")
    p_t.add_argument("--aligned", required=True)
    p_t.add_argument("--render", action="append", required=True)
    p_t.add_argument("--out", required=True)
    p_t.add_argument("--height", type=int, default=880)
    p_s = sub.add_parser("strip")
    p_s.add_argument("--image", action="append", required=True)
    p_s.add_argument("--out", required=True)
    p_g = sub.add_parser("grid")
    p_g.add_argument("--image", action="append", required=True)
    p_g.add_argument("--columns", type=int, default=4)
    p_g.add_argument("--cell", type=int, default=256)
    p_g.add_argument("--out", required=True)
    args = ap.parse_args(argv)
    if args.cmd == "turnaround":
        print(compose_turnaround(args.aligned, args.render, args.out, args.height))
    elif args.cmd == "strip":
        print(compose_strip(args.image, args.out))
    elif args.cmd == "grid":
        print(compose_grid(args.image, args.out, args.columns, args.cell))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
