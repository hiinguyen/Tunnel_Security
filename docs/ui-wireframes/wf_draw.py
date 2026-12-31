"""Low-fidelity wireframe primitives (Pillow). Grayscale boxes plus numbered badges.

Every region registered with Canvas.region() is drawn as a labelled box and also recorded,
so the Word document can render the same numbered table next to the picture.
"""
from PIL import Image, ImageDraw, ImageFont

W, H = 1600, 900
INK = (34, 40, 49)
MUTED = (105, 114, 126)
LINE = (130, 138, 150)
FILL = (240, 243, 247)
FILL2 = (223, 228, 235)
FILL3 = (205, 212, 222)
WHITE = (255, 255, 255)
ACC = (30, 79, 163)
RED = (176, 58, 58)
FONT_DIR = "C:/Windows/Fonts/"


def font(size, bold=False):
    return ImageFont.truetype(FONT_DIR + ("segoeuib.ttf" if bold else "segoeui.ttf"), size)


class Canvas:
    def __init__(self, window_label, monitor_tag=""):
        self.im = Image.new("RGB", (W, H), WHITE)
        self.d = ImageDraw.Draw(self.im)
        self.regions = []
        self._badges = []
        self.d.rectangle((0, 0, W, 40), fill=INK)
        self.text(16, 8, window_label, 19, True, WHITE)
        if monitor_tag:
            self.text(W - 16, 8, monitor_tag, 17, False, (190, 198, 210), anchor="ra")
        self.d.rectangle((0, 40, W - 1, H - 1), outline=INK, width=2)

    # ---- basic drawing -------------------------------------------------
    def text(self, x, y, s, size=16, bold=False, color=INK, anchor="la"):
        self.d.text((x, y), s, font=font(size, bold), fill=color, anchor=anchor)

    def ctext(self, x, y, w, h, s, size=16, bold=False, color=INK):
        self.d.text((x + w / 2, y + h / 2), s, font=font(size, bold), fill=color, anchor="mm")

    def rect(self, x, y, w, h, fill=None, outline=LINE, width=2, dashed=False, radius=6):
        if dashed:
            if fill:
                self.d.rounded_rectangle((x, y, x + w, y + h), radius, fill=fill)
            self._dash_rect(x, y, w, h, outline, width)
        else:
            self.d.rounded_rectangle((x, y, x + w, y + h), radius, fill=fill, outline=outline, width=width)

    def _dash_rect(self, x, y, w, h, color, width, dash=9, gap=6):
        for (x1, y1, x2, y2) in ((x, y, x + w, y), (x, y + h, x + w, y + h), (x, y, x, y + h), (x + w, y, x + w, y + h)):
            self.line_dashed(x1, y1, x2, y2, color, width, dash, gap)

    def line_dashed(self, x1, y1, x2, y2, color=LINE, width=2, dash=9, gap=6):
        length = max(abs(x2 - x1), abs(y2 - y1))
        if length == 0:
            return
        dx, dy = (x2 - x1) / length, (y2 - y1) / length
        pos = 0
        while pos < length:
            end = min(pos + dash, length)
            self.d.line((x1 + dx * pos, y1 + dy * pos, x1 + dx * end, y1 + dy * end), fill=color, width=width)
            pos += dash + gap

    def line(self, x1, y1, x2, y2, color=LINE, width=2):
        self.d.line((x1, y1, x2, y2), fill=color, width=width)

    def poly(self, pts, color=LINE, width=3):
        self.d.line(pts, fill=color, width=width, joint="curve")

    def btn(self, x, y, w, h, label, primary=False, size=15):
        self.rect(x, y, w, h, fill=ACC if primary else WHITE, outline=ACC if primary else LINE, width=2, radius=5)
        self.ctext(x, y, w, h, label, size, True, WHITE if primary else INK)

    def field(self, x, y, w, h, label="", size=15):
        self.rect(x, y, w, h, fill=WHITE, outline=LINE, width=2, radius=5)
        if label:
            self.text(x + 12, y + h / 2, label, size, False, MUTED, anchor="lm")

    def seg(self, x, y, items, active=0, h=36, pad=18, size=15):
        cx = x
        for i, it in enumerate(items):
            w = int(font(size, True).getlength(it)) + pad * 2
            self.rect(cx, y, w, h, fill=ACC if i == active else WHITE, outline=ACC if i == active else LINE, radius=4)
            self.ctext(cx, y, w, h, it, size, True, WHITE if i == active else INK)
            cx += w - 2
        return cx

    def bars(self, x, y, w, h, n, gap=14, seed=3):
        """Vertical bars of varying height (chart placeholder)."""
        bw = (w - gap * (n + 1)) / n
        for i in range(n):
            bh = h * (0.25 + 0.7 * (((i * 37 + seed * 11) % 10) / 10))
            self.d.rectangle((x + gap + i * (bw + gap), y + h - bh, x + gap + i * (bw + gap) + bw, y + h), fill=FILL3, outline=LINE)

    def rows(self, x, y, w, h, n, cols=(0.12, 0.34, 0.28, 0.14, 0.12), highlight=()):
        """n table rows made of short grey bars, one bar per column."""
        rh = h / n
        for r in range(n):
            ry = y + r * rh
            if r in highlight:
                self.d.rectangle((x, ry, x + w, ry + rh - 2), fill=(255, 241, 214))
            self.line(x, ry + rh - 1, x + w, ry + rh - 1, FILL3, 1)
            cx = x + 10
            for c in cols:
                cw = w * c
                self.d.rounded_rectangle((cx, ry + rh * 0.3, cx + cw * 0.72, ry + rh * 0.7), 3, fill=FILL3)
                cx += cw

    def glyph(self, x, y, kind, size=11, color=INK):
        s = size
        if kind == "triangle":
            self.d.polygon([(x, y - s), (x + s, y + s * 0.8), (x - s, y + s * 0.8)], fill=color)
        elif kind == "diamond":
            self.d.polygon([(x, y - s), (x + s, y), (x, y + s), (x - s, y)], fill=color)
        elif kind == "square":
            self.d.rectangle((x - s * 0.8, y - s * 0.8, x + s * 0.8, y + s * 0.8), fill=color)
        elif kind == "ring":
            self.d.ellipse((x - s * 0.8, y - s * 0.8, x + s * 0.8, y + s * 0.8), outline=color, width=3)
        else:
            self.d.ellipse((x - s * 0.8, y - s * 0.8, x + s * 0.8, y + s * 0.8), fill=color)

    # ---- regions -------------------------------------------------------
    def region(self, n, name, rect, shows, purpose, fill=FILL, label=True, dashed=False, badge=(0, 0), lsize=16):
        x, y, w, h = rect
        self.rect(x, y, w, h, fill=fill, outline=ACC if dashed else LINE, width=2, dashed=dashed)
        if label:
            self.text(x + 12, y + 8, name, lsize, True, INK)
        self._badges.append((x + badge[0], y + badge[1], n))
        self.regions.append({"n": n, "name": name, "shows": shows, "purpose": purpose})

    def finish(self, path):
        for (x, y, n) in self._badges:
            self.d.ellipse((x - 15, y - 15, x + 15, y + 15), fill=ACC, outline=WHITE, width=2)
            self.d.text((x, y), str(n), font=font(17, True), fill=WHITE, anchor="mm")
        self.im.save(path)
        return self.regions
