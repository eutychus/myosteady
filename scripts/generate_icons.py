#!/usr/bin/env python3
"""Generate Myosteady app/tray icons deterministically (no external assets)."""
from __future__ import annotations

import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

SIZE = 1024
OUT = Path(__file__).resolve().parent.parent / "assets"
ICO_SIZES = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]


def rounded_mask(size: int, radius: int) -> Image.Image:
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return mask


def gradient(width: int, height: int, start: tuple[int, int, int], end: tuple[int, int, int]) -> Image.Image:
    img = Image.new("RGB", (width, height))
    px = img.load()
    for y in range(height):
        for x in range(width):
            t = (x * 0.45 / max(1, width - 1)) + (y * 0.55 / max(1, height - 1))
            px[x, y] = tuple(round(start[i] + (end[i] - start[i]) * t) for i in range(3))
    return img


def cursor_points(size: int) -> list[tuple[float, float]]:
    # A clean pointer arrow pointing up-left, centered slightly right.
    pts = [
        (0.36, 0.17),
        (0.36, 0.74),
        (0.49, 0.62),
        (0.59, 0.84),
        (0.68, 0.80),
        (0.58, 0.58),
        (0.75, 0.57),
    ]
    return [(x * size, y * size) for x, y in pts]


def build(active: bool) -> Image.Image:
    start = (9, 76, 158) if active else (75, 85, 99)
    end = (13, 164, 147) if active else (107, 114, 128)
    base = gradient(SIZE, SIZE, start, end).convert("RGBA")
    base.putalpha(rounded_mask(SIZE, 224))

    # Soft inner highlight.
    highlight = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    hd = ImageDraw.Draw(highlight)
    hd.ellipse((-SIZE * 0.25, -SIZE * 0.55, SIZE * 0.9, SIZE * 0.35), fill=(255, 255, 255, 34))
    base = Image.alpha_composite(base, highlight)

    # Steady rings behind the cursor.
    rings = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    rd = ImageDraw.Draw(rings)
    cx, cy = SIZE * 0.54, SIZE * 0.52
    for radius, alpha, width in ((0.345, 85, 28), (0.255, 130, 24)):
        r = SIZE * radius
        rd.ellipse((cx - r, cy - r, cx + r, cy + r), outline=(255, 255, 255, alpha), width=width)
    base = Image.alpha_composite(base, rings)

    # Cursor arrow with a subtle shadow.
    pts = cursor_points(SIZE)
    shadow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.polygon([(x + 16, y + 22) for x, y in pts], fill=(0, 0, 0, 95))
    shadow = shadow.filter(ImageFilter.GaussianBlur(18))
    base = Image.alpha_composite(base, shadow)

    arrow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    ad = ImageDraw.Draw(arrow)
    ad.polygon(pts, fill=(255, 255, 255, 255))
    ad.line(pts + [pts[0]], fill=(255, 255, 255, 255), width=22, joint="curve")
    base = Image.alpha_composite(base, arrow)

    if not active:
        # A diagonal "off" slash for the paused icon.
        slash = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
        sl = ImageDraw.Draw(slash)
        sl.line((SIZE * 0.2, SIZE * 0.2, SIZE * 0.8, SIZE * 0.8), fill=(255, 255, 255, 235), width=62)
        sl.line((SIZE * 0.2, SIZE * 0.8, SIZE * 0.8, SIZE * 0.2), fill=(255, 255, 255, 235), width=62)
        base = Image.alpha_composite(base, slash)

    return base


def store_assets(icon: Image.Image) -> None:
    """MSIX/Store logo assets derived from the main icon."""
    assets = OUT.parent / "packaging" / "msix" / "Assets"
    assets.mkdir(parents=True, exist_ok=True)
    resample = Image.Resampling.LANCZOS
    squares = {
        "StoreLogo.png": 50,
        "Square44x44Logo.png": 44,
        "Square150x150Logo.png": 150,
        "LargeTile.png": 310,
        "Square310x310Logo.png": 310,
        "SmallTile.png": 71,
    }
    for name, size in squares.items():
        icon.resize((size, size), resample).save(assets / name)

    for name, (width, height) in {
        "Wide310x150Logo.png": (310, 150),
        "SplashScreen.png": (620, 300),
    }.items():
        canvas = gradient(width, height, (9, 76, 158), (13, 164, 147)).convert("RGBA")
        tile = icon.resize((height, height), resample)
        canvas.alpha_composite(tile, ((width - height) // 2, 0))
        canvas.save(assets / name)
    print(f"wrote MSIX/store assets to {assets}")


def main() -> int:
    OUT.mkdir(parents=True, exist_ok=True)
    active_icon = None
    for active, stem in ((True, "icon"), (False, "icon-off")):
        img = build(active)
        if active:
            active_icon = img
        # Transparent corners are preserved by the mask.
        img.save(OUT / f"{stem}.png")
        ico = OUT / f"{stem}.ico"
        img.save(ico, format="ICO", sizes=ICO_SIZES)
        print(f"wrote {OUT / (stem + '.png')} and {ico}")
    if active_icon is not None:
        store_assets(active_icon)
    return 0


if __name__ == "__main__":
    sys.exit(main())
