"""Fit rendered cells into the Grab3dCharacter sprite sheet contract."""

from PIL import Image

from tools.char3d import contract as c


def _alpha_bbox(img, threshold=8):
    mask = img.getchannel("A").point(lambda a: 255 if a > threshold else 0)
    return mask.getbbox()


def _head_centroid(img, head_band=(0.0, 0.35)):
    a = img.getchannel("A")
    bbox = _alpha_bbox(img)
    if bbox is None:
        return None
    y0, y1 = bbox[1], bbox[3]
    band_end = max(y0 + 1, int(round(y0 + head_band[1] * (y1 - y0))))
    width, _ = img.size
    px = a.load()
    cols = [0] * width
    for y in range(y0, min(band_end, y1)):
        for x in range(width):
            if px[x, y] > 8:
                cols[x] += px[x, y]
    total = sum(cols)
    if total == 0:
        return None
    return sum(i * v for i, v in enumerate(cols)) / total


def fit_cell(img: Image.Image) -> Image.Image:
    """Crop to silhouette, scale to SUBJECT_H tall, seat feet on FEET_Y, centre in CELL."""
    img = img.convert("RGBA")
    bbox = _alpha_bbox(img)
    if bbox is None:
        raise ValueError("fit_cell: image has no opaque pixels")
    subject = img.crop(bbox)
    w, h = subject.size
    new_w = max(1, round(w * c.SUBJECT_H / h))
    new_h = c.SUBJECT_H
    if new_w > c.CELL:
        new_h = max(1, round(new_h * c.CELL / new_w))
        new_w = c.CELL
    subject = subject.resize((new_w, new_h), Image.LANCZOS)
    out = Image.new("RGBA", (c.CELL, c.CELL), (0, 0, 0, 0))
    out.paste(subject, ((c.CELL - new_w) // 2, c.FEET_Y - new_h), subject)
    return out


def align_row(cells, head_band=(0.0, 0.35)):
    """Shift each cell horizontally so its head-band centroid matches the row mean."""
    cells = [c_.convert("RGBA") for c_ in cells]
    cents = [_head_centroid(cell, head_band) for cell in cells]
    present = [v for v in cents if v is not None]
    if not present:
        return [cell.copy() for cell in cells]
    mean = sum(present) / len(present)
    out = []
    for cell, cent in zip(cells, cents):
        shift = 0 if cent is None else int(round(mean - cent))
        canvas = Image.new("RGBA", cell.size, (0, 0, 0, 0))
        canvas.paste(cell, (shift, 0), cell)
        out.append(canvas)
    return out


def build_sheet(rows) -> Image.Image:
    if len(rows) != 8:
        raise ValueError(f"build_sheet needs 8 rows, got {len(rows)}")
    canvas = Image.new("RGBA", (c.SHEET_W, c.SHEET_H), (0, 0, 0, 0))
    for r, row in enumerate(rows):
        if len(row) != c.WALK_COLS:
            raise ValueError(f"row {r} needs {c.WALK_COLS} cells, got {len(row)}")
        for col, cell in enumerate(row):
            if cell.size != (c.CELL, c.CELL):
                raise ValueError(f"row {r} col {col}: cell size {cell.size} != {(c.CELL, c.CELL)}")
            canvas.paste(cell.convert("RGBA"), (col * c.CELL, r * c.CELL))
    return canvas


def build_idle_sheet(cells) -> Image.Image:
    if len(cells) != 8:
        raise ValueError(f"build_idle_sheet needs 8 cells, got {len(cells)}")
    canvas = Image.new("RGBA", (c.IDLE_W, c.SHEET_H), (0, 0, 0, 0))
    for r, cell in enumerate(cells):
        if cell.size != (c.CELL, c.CELL):
            raise ValueError(f"idle row {r}: cell size {cell.size} != {(c.CELL, c.CELL)}")
        canvas.paste(cell.convert("RGBA"), (0, r * c.CELL))
    return canvas


def validate_sheet(sheet: Image.Image, cols: int):
    problems = []
    expected = (cols * c.CELL, c.SHEET_H)
    if sheet.size != expected:
        problems.append(f"sheet size {sheet.size} != {expected}")
        return problems
    for r in range(8):
        cents = []
        for col in range(cols):
            box = (col * c.CELL, r * c.CELL, (col + 1) * c.CELL, (r + 1) * c.CELL)
            cell = sheet.crop(box)
            bbox = _alpha_bbox(cell)
            if bbox is None:
                problems.append(f"row {r} col {col}: empty cell")
                continue
            if bbox[3] != c.FEET_Y:
                problems.append(
                    f"row {r} col {col}: feet baseline {bbox[3]} != {c.FEET_Y} (bottom edge)")
            if bbox[0] == 0 or bbox[1] == 0 or bbox[2] == c.CELL or bbox[3] == c.CELL:
                problems.append(f"row {r} col {col}: silhouette clipped at cell border")
            cent = _head_centroid(cell)
            if cent is not None:
                cents.append(cent)
        if cents and max(cents) - min(cents) > 3.0:
            problems.append(
                f"row {r}: body axis drift: head-band centroid spread "
                f"{max(cents) - min(cents):.1f}px > 3.0px")
    return problems
