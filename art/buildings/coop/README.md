# Coop building — placeholder

No generated assets yet. When the pipeline runs for this building, assets land in:

- `raw/` — green-screen roll sources (`comfy-coop-*.png`)
- `views/` — keyed rotation views + detail crops (`coop-view1..4.png`, `coop-detail-*.png`)
- `sheets/` — generated turnaround sheet (`comfy-coop-turnaround.png`)
- `_scratch/` — debug crops / diff maps / rejected variants (not deliverables)

Gospel doc target: `docs/art/coop-building.md` (template: `workshop-building.md`).
Builder target: `art/_scripts/make_coop_sheet.py` (mirror `make_barn_sheet.py`).
