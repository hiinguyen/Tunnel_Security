"""Render every wireframe PNG into ./img and write spec.json for build_docx.js.

Run from this folder:  python make_wireframes.py
"""
import json
from pathlib import Path

from wf_pages_a import pages_a
from wf_pages_b import pages_b


def main() -> None:
    Path("img").mkdir(exist_ok=True)
    pages = pages_a() + pages_b()
    Path("spec.json").write_text(json.dumps(pages, ensure_ascii=False, indent=2), encoding="utf-8")
    figures = sum(len(p["figures"]) for p in pages)
    regions = sum(len(f["regions"]) for p in pages for f in p["figures"])
    print(f"{len(pages)} pages, {figures} figures, {regions} regions")


if __name__ == "__main__":
    main()
