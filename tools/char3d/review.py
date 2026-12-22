"""Cumulative local review bundle (one HTML page, one section per gate key)."""

import hashlib
import html as _html
import json
import shutil
from dataclasses import dataclass, field
from pathlib import Path

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".gif"}

CSS = """
  html, body { margin: 0; background: #14181c; color: #cfe0d6; }
  body { font: 14px/1.5 monospace; padding: 18px 24px 60px; }
  h1 { font-size: 18px; margin: 0 0 6px; }
  h2 { color: #cfe0d6; font: 600 16px/1.4 monospace; margin: 28px 0 8px;
       border-bottom: 1px solid #2c3a42; padding-bottom: 4px; }
  .meta { color: #7f958a; font-size: 12px; margin-bottom: 12px; }
  .cap { color: #9fb3a8; font-size: 13px; max-width: 1200px; margin: 8px 0; white-space: pre-wrap; }
  .grid { display: grid; gap: 10px; align-items: end; }
  .tile { display: flex; flex-direction: column; gap: 4px; }
  .tile img { max-width: 100%; height: auto; background:
      repeating-conic-gradient(#20272c 0 25%, #1a2024 0 50%) 0 0 / 16px 16px;
      box-shadow: 0 0 12px rgba(0,0,0,.6); }
  .tile .name { color: #7f958a; font-size: 11px; word-break: break-all; }
"""


@dataclass
class Section:
    key: str
    heading: str = ""
    images: list = field(default_factory=list)
    caption: str = ""
    columns: int = 1


def _stable_name(src: Path, sources: dict) -> str:
    """Reuse `src.name` when free or already owned by this exact source path."""
    src = Path(src)
    resolved = str(src.resolve())
    ext = src.suffix.lower() or ".png"
    if sources.get(src.name) == resolved:
        return src.name
    if src.name not in sources:
        sources[src.name] = resolved
        return src.name
    digest = hashlib.sha1(resolved.encode("utf-8")).hexdigest()[:8]
    name = f"{src.stem}_{digest}{ext}"
    sources[name] = resolved
    return name


def _collect_images(images):
    """Expand image refs: files, or directories (all images sorted)."""
    out = []
    for item in images:
        p = Path(item)
        if p.is_dir():
            out.extend(sorted(f for f in p.iterdir() if f.suffix.lower() in IMAGE_EXTS))
        else:
            out.append(p)
    return out


def write_review(bundle_dir, title: str, sections: list) -> Path:
    bundle_dir = Path(bundle_dir)
    img_dir = bundle_dir / "img"
    img_dir.mkdir(parents=True, exist_ok=True)
    sections_file = bundle_dir / "sections.json"

    stored = []
    if sections_file.exists():
        try:
            stored = json.loads(sections_file.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            stored = []

    sources_file = bundle_dir / "sources.json"
    sources = {}
    if sources_file.exists():
        try:
            sources = json.loads(sources_file.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            sources = {}

    by_key = {s["key"]: s for s in stored}
    order = [s["key"] for s in stored]
    for sec in sections:
        names = []
        for src in _collect_images(sec.images):
            src = Path(src)
            if not src.exists():
                continue
            name = _stable_name(src, sources)
            shutil.copyfile(src, img_dir / name)
            names.append(name)
        entry = {
            "key": sec.key,
            "heading": sec.heading or sec.key,
            "caption": sec.caption,
            "columns": int(sec.columns or 1),
            "images": names,
        }
        if sec.key not in by_key:
            order.append(sec.key)
        by_key[sec.key] = entry

    stored = [by_key[k] for k in order if k in by_key]
    sections_file.write_text(json.dumps(stored, indent=2, ensure_ascii=False), encoding="utf-8")
    sources_file.write_text(json.dumps(sources, indent=2, ensure_ascii=False), encoding="utf-8")

    parts = [
        "<!DOCTYPE html>", "<html>", "<head>", '<meta charset="utf-8">',
        f"<title>{_html.escape(title)}</title>", "<style>" + CSS + "</style>",
        "</head>", "<body>",
        f"<h1>{_html.escape(title)}</h1>",
        '<div class="meta">cumulative review bundle - latest attempt per gate key</div>',
    ]
    for sec in stored:
        parts.append(f"<h2>{_html.escape(sec['heading'])}</h2>")
        if sec.get("caption"):
            parts.append(f'<div class="cap">{_html.escape(sec["caption"])}</div>')
        cols = max(1, int(sec.get("columns", 1)))
        if sec["images"]:
            parts.append(f'<div class="grid" style="grid-template-columns:repeat({cols}, minmax(0, 1fr));">')
            for name in sec["images"]:
                parts.append(
                    '<div class="tile">'
                    f'<img src="img/{_html.escape(name)}" alt="{_html.escape(name)}">'
                    f'<div class="name">{_html.escape(name)}</div>'
                    "</div>")
            parts.append("</div>")
    parts += ["</body>", "</html>", ""]
    html_path = bundle_dir / "index.html"
    html_path.write_text("\n".join(parts), encoding="utf-8")
    return html_path
