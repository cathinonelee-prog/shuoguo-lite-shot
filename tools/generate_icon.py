"""Generate the SnapPin application icon (multi-resolution .ico)."""

from __future__ import annotations

import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


SIZE = 1024
OUTPUT = Path(__file__).resolve().parents[1] / "src" / "SnapPin.App" / "Assets" / "SnapPin.ico"
PNG_OUTPUT = OUTPUT.with_name("SnapPin.png")


def lerp(a: float, b: float, t: float) -> int:
    return round(a + (b - a) * t)


def make_icon() -> Image.Image:
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))

    # Background: diagonal blue-to-violet gradient clipped to a rounded square.
    mask = Image.new("L", (SIZE, SIZE), 0)
    ImageDraw.Draw(mask).rounded_rectangle((72, 72, SIZE - 72, SIZE - 72), radius=238, fill=255)
    gradient = Image.new("RGBA", (SIZE, SIZE))
    pixels = gradient.load()
    for y in range(SIZE):
        for x in range(SIZE):
            t = min(1.0, max(0.0, (x * 0.45 + y * 0.75) / (SIZE * 1.2)))
            pixels[x, y] = (
                lerp(28, 88, t),
                lerp(142, 72, t),
                lerp(255, 238, t),
                255,
            )
    image.paste(gradient, (0, 0), mask)

    # Soft top-left highlight for depth.
    glow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((-180, -320, 760, 520), fill=(255, 255, 255, 46))
    glow = glow.filter(ImageFilter.GaussianBlur(95))
    image = Image.alpha_composite(image, Image.composite(glow, Image.new("RGBA", (SIZE, SIZE)), mask))

    draw = ImageDraw.Draw(image)
    white = (255, 255, 255, 252)

    # Four viewfinder corners. Each arm gets a round cap for a friendly, app-like look.
    thickness = 58
    half = thickness // 2
    arm = 150
    left, right = 264, SIZE - 264
    top, bottom = 284, SIZE - 284

    def line(p1: tuple[int, int], p2: tuple[int, int]) -> None:
        draw.line((p1, p2), fill=white, width=thickness)
        for px, py in (p1, p2):
            draw.ellipse((px - half, py - half, px + half, py + half), fill=white)

    # Top-left
    line((left, top), (left + arm, top))
    line((left, top), (left, top + arm))
    # Top-right
    line((right, top), (right - arm, top))
    line((right, top), (right, top + arm))
    # Bottom-left
    line((left, bottom), (left + arm, bottom))
    line((left, bottom), (left, bottom - arm))
    # Bottom-right
    line((right, bottom), (right - arm, bottom))
    line((right, bottom), (right, bottom - arm))

    # Golden "snap" sparkle at the upper-right.
    cx, cy = 780, 234
    outer, inner = 88, 26
    points: list[tuple[float, float]] = []
    for index in range(8):
        angle = -math.pi / 2 + index * math.pi / 4
        radius = outer if index % 2 == 0 else inner
        points.append((cx + math.cos(angle) * radius, cy + math.sin(angle) * radius))
    draw.polygon(points, fill=(255, 209, 84, 255))

    # Tiny center shutter dot adds contrast at small sizes without visual noise.
    draw.ellipse((SIZE / 2 - 46, SIZE / 2 - 46, SIZE / 2 + 46, SIZE / 2 + 46), fill=(255, 255, 255, 245))
    draw.ellipse((SIZE / 2 - 25, SIZE / 2 - 25, SIZE / 2 + 25, SIZE / 2 + 25), fill=(10, 132, 255, 255))
    return image


def main() -> None:
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    master = make_icon()
    sizes = [(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)]
    frames = [master.resize(size, Image.Resampling.LANCZOS) for size in sizes]
    frames[-1].save(
        OUTPUT,
        format="ICO",
        sizes=sizes,
        append_images=frames[:-1],
    )
    master.resize((256, 256), Image.Resampling.LANCZOS).save(PNG_OUTPUT, format="PNG")
    print(f"Wrote {OUTPUT} ({OUTPUT.stat().st_size} bytes)")
    print(f"Wrote {PNG_OUTPUT} ({PNG_OUTPUT.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
