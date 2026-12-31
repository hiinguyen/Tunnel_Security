"""Render every alternative-idea wireframe into ./img_ideas and write spec_ideas.json for build_ideas_docx.js.

Run from this folder:  python make_ideas.py
"""
import json
from pathlib import Path

from idea_dash import ideas_dash
from idea_new import ideas_new
from idea_ops import ideas_ops


def main() -> None:
    Path("img_ideas").mkdir(exist_ok=True)
    ideas = ideas_dash() + ideas_ops() + ideas_new()
    Path("spec_ideas.json").write_text(json.dumps(ideas, ensure_ascii=False, indent=2), encoding="utf-8")
    regions = sum(len(i["figure"]["regions"]) for i in ideas)
    print(f"{len(ideas)} ideas, {regions} regions")


if __name__ == "__main__":
    main()
