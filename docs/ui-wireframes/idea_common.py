"""Shared helpers for the alternative-idea wireframes (img_ideas/, spec_ideas.json)."""
from wf_draw import ACC, FILL, FILL3, INK, LINE, MUTED, WHITE, Canvas

OUT = "img_ideas/"
DARK = (20, 24, 32)
LIGHT = (180, 188, 200)
MAPBG = (232, 238, 246)
WARN_BG = (255, 241, 214)


def make(img, label, tag, build):
    c = Canvas(label, tag)
    build(c)
    return {"img": img, "regions": c.finish(OUT + img)}


def idea(code, group, title, window, intro, fig, caption, pros, cons, fit):
    """One alternative concept: a wireframe plus its trade-offs."""
    return {
        "code": code, "group": group, "title": title, "window": window, "intro": intro,
        "figure": dict(fig, caption=caption), "pros": pros, "cons": cons, "fit": fit,
    }


def header(c, title, sub="", y=56, h=60):
    """Plain page header strip (not a numbered region)."""
    c.rect(24, y, 1552, h, fill=FILL, radius=6)
    c.text(40, y + 10, title, 24, True)
    if sub:
        c.text(40, y + 40, sub, 13, False, MUTED)


def video(c, x, y, w, h, label, size=16):
    c.rect(x, y, w, h, fill=DARK, outline=LINE, radius=5)
    c.ctext(x, y, w, h, label, size, True, LIGHT)


def spark(c, x, y, w, h, seed=1, color=INK, width=2, rising=False):
    """Small polyline placeholder for a sparkline."""
    pts = []
    n = 8
    for i in range(n):
        v = ((i * 7 + seed * 13) % 10) / 10
        if rising:
            v = min(1.0, v * 0.4 + i / n)
        pts.append((x + i * w / (n - 1), y + h - v * h))
    c.poly(pts, color, width)


def chip(c, x, y, glyph, label, size=13, w=None):
    w = w or int(len(label) * size * 0.55) + 40
    c.rect(x, y, w, 28, fill=WHITE, radius=4)
    c.glyph(x + 14, y + 14, glyph, 6, INK)
    c.text(x + 28, y + 14, label, size, True, anchor="lm")
    return x + w + 6


def phone(c, x, y, w=330, h=800):
    """Portrait phone frame; returns the inner screen rect."""
    c.rect(x, y, w, h, fill=WHITE, outline=INK, width=4, radius=28)
    c.rect(x + w / 2 - 40, y + 12, 80, 10, fill=FILL3, outline=None, radius=5)
    return (x + 14, y + 34, w - 28, h - 60)


__all__ = ["ACC", "FILL", "FILL3", "INK", "LINE", "MUTED", "WHITE", "DARK", "LIGHT", "MAPBG", "WARN_BG",
           "make", "idea", "header", "video", "spark", "chip", "phone"]
