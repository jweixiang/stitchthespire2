#!/usr/bin/env python3
"""Build the Steam Workshop preview image (512x512) from a game screenshot.

The preview is the single asset that decides what people see in the Workshop
grid, so it is generated rather than hand-assembled: one screenshot in, one
final PNG out, same layout on every release.

    python scripts/make-preview.py docs/shots/custom-run.png \
        --crop 610,330,700,300 \
        --highlight 0.52 \
        --out docs/preview-512.png

`--crop x,y,w,h` selects the ACT1/ACT2/ACT3 panel inside the screenshot (the
only part that matters at 200px in the grid). `--highlight` draws the gold
underline at a fraction of the crop height -- use it to point at the ACT2 row.

Layout without a screenshot (empty frame for manual compositing):

    python scripts/make-preview.py --template --out docs/preview-template.png

Requires Pillow (bundled with the repo's Python distribution).
"""

from __future__ import annotations

import argparse

from PIL import Image, ImageDraw, ImageFilter, ImageFont

SIZE = 512

# --- layout ---------------------------------------------------------------
MARGIN = 24
TITLE_Y = 42
SUBTITLE_Y = 70
TAG_Y = 90
PANEL_BOX = (MARGIN, 106, SIZE - MARGIN, 418)  # template guide only; shots use card_for()
CAPTION_Y = 438

# --- copy and colour ------------------------------------------------------
TITLE = "STITCH THE SPIRE 2"
SUBTITLE = "one seed per act"
TAG = "SINGLEPLAYER  \u00b7  CUSTOM RUN"
CAPTION = "Act 2's map, events, boss and Ancient"

BG_TOP = (10, 13, 18)
BG_BOTTOM = (20, 26, 34)
GOLD = (201, 165, 77)
TEXT = (244, 239, 230)
MUTED = (154, 160, 168)
TRACKED = (108, 115, 125)

FONT_CANDIDATES = (
    "C:/Windows/Fonts/segoeuib.ttf",
    "C:/Windows/Fonts/arialbd.ttf",
    "C:/Windows/Fonts/bahnschrift.ttf",
    "/System/Library/Fonts/Helvetica.ttc",
    "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
)


def load_font(size: int) -> ImageFont.FreeTypeFont:
    for path in FONT_CANDIDATES:
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            continue
    return ImageFont.load_default(size=size)


def gradient(width: int, height: int) -> Image.Image:
    img = Image.new("RGB", (width, height))
    px = img.load()
    for y in range(height):
        t = y / max(height - 1, 1)
        row = tuple(round(a + (b - a) * t) for a, b in zip(BG_TOP, BG_BOTTOM))
        for x in range(width):
            px[x, y] = row
    return img


def spaced(draw: ImageDraw.ImageDraw, cx: int, cy: int, text: str,
           font: ImageFont.FreeTypeFont, fill, spacing: float) -> None:
    widths = [draw.textlength(ch, font=font) for ch in text]
    total = sum(widths) + spacing * max(len(text) - 1, 0)
    x = cx - total / 2
    for ch, w in zip(text, widths):
        draw.text((x, cy), ch, font=font, fill=fill, anchor="lm")
        x += w + spacing


def wrap(draw: ImageDraw.ImageDraw, text: str, font: ImageFont.FreeTypeFont,
         max_width: float) -> list[str]:
    lines, cur = [], ""
    for word in text.split():
        candidate = f"{cur} {word}".strip()
        if draw.textlength(candidate, font=font) <= max_width:
            cur = candidate
        else:
            if cur:
                lines.append(cur)
            cur = word
    if cur:
        lines.append(cur)
    return lines


def contain(img: Image.Image, box: tuple[int, int, int, int]) -> tuple[Image.Image, tuple[int, int]]:
    bw, bh = box[2] - box[0], box[3] - box[1]
    scale = min(bw / img.width, bh / img.height)
    size = (max(1, round(img.width * scale)), max(1, round(img.height * scale)))
    resized = img.resize(size, Image.LANCZOS)
    return resized, (box[0] + (bw - size[0]) // 2, box[1] + (bh - size[1]) // 2)


def frame(img: Image.Image, box: tuple[int, int, int, int], radius: int = 10) -> Image.Image:
    """Draw the screenshot inside `box` with a gold border; the shot bleeds to the edge."""
    shot, pos = contain(img, (box[0] + 1, box[1] + 1, box[2] - 1, box[3] - 1))

    mask = Image.new("L", (shot.width, shot.height), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, shot.width - 1, shot.height - 1), 6, 255)
    out = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))

    shadow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle(
        (box[0] + 2, box[1] + 8, box[2] + 2, box[3] + 8), radius, fill=(0, 0, 0, 145))
    out.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(9)))
    out.paste(shot, pos, mask)

    ImageDraw.Draw(out).rounded_rectangle(box, radius, outline=(*GOLD, 235), width=2)
    return out


def card_for(size: tuple[int, int]) -> tuple[int, int, int, int]:
    """Fit a shot of `size` into the space between the header and the caption."""
    area = (MARGIN, 104, SIZE - MARGIN, 424)
    aw, ah = area[2] - area[0], area[3] - area[1]
    scale = min(aw / size[0], ah / size[1])
    w, h = round(size[0] * scale), round(size[1] * scale)
    left = (SIZE - w) // 2
    top = area[1] + (ah - h) // 2
    return left, top, left + w, top + h


def build(shot: Image.Image | None, box: tuple[int, int, int, int] | None,
          highlight: float | None) -> Image.Image:
    base = gradient(SIZE, SIZE).convert("RGBA")
    layer = ImageDraw.Draw(base)

    title_font = load_font(27)
    subtitle_font = load_font(16)
    tag_font = load_font(10)
    caption_font = load_font(13)

    spaced(layer, SIZE // 2, TITLE_Y, TITLE, title_font, TEXT, 1.6)
    spaced(layer, SIZE // 2, SUBTITLE_Y, SUBTITLE, subtitle_font, GOLD, 0.8)
    spaced(layer, SIZE // 2, TAG_Y, TAG, tag_font, TRACKED, 2.6)

    if shot is None:
        dashed = ImageDraw.Draw(base)
        for x in range(PANEL_BOX[0], PANEL_BOX[2], 14):
            dashed.line((x, PANEL_BOX[1] + 1, x + 7, PANEL_BOX[1] + 1), fill=(*TRACKED, 160), width=2)
            dashed.line((x, PANEL_BOX[3] - 1, x + 7, PANEL_BOX[3] - 1), fill=(*TRACKED, 160), width=2)
        for y in range(PANEL_BOX[1], PANEL_BOX[3], 14):
            dashed.line((PANEL_BOX[0] + 1, y, PANEL_BOX[0] + 1, y + 7), fill=(*TRACKED, 160), width=2)
            dashed.line((PANEL_BOX[2] - 1, y, PANEL_BOX[2] - 1, y + 7), fill=(*TRACKED, 160), width=2)
        dashed.text(((PANEL_BOX[0] + PANEL_BOX[2]) // 2, (PANEL_BOX[1] + PANEL_BOX[3]) // 2 - 14),
                    "paste the ACT1 / ACT2 / ACT3", font=caption_font, fill=MUTED, anchor="mm")
        dashed.text(((PANEL_BOX[0] + PANEL_BOX[2]) // 2, (PANEL_BOX[1] + PANEL_BOX[3]) // 2 + 6),
                    "panel crop here", font=caption_font, fill=MUTED, anchor="mm")
        dashed.text(((PANEL_BOX[0] + PANEL_BOX[2]) // 2, (PANEL_BOX[1] + PANEL_BOX[3]) // 2 + 28),
                    "~450 x 300 px final", font=tag_font, fill=TRACKED, anchor="mm")
    else:
        assert box is not None
        shot_img = shot.crop(box)
        card = card_for(shot_img.size)
        base = Image.alpha_composite(base, frame(shot_img, card))
        if highlight is not None:
            placed, pos = contain(shot_img, (card[0] + 1, card[1] + 1, card[2] - 1, card[3] - 1))
            frac = min(max(highlight, 0.0), 1.0)
            band = max(28, round(placed.height * 0.20))
            centre = pos[1] + round(placed.height * frac)
            top = max(pos[1] + 2, centre - band // 2)
            bottom = min(pos[1] + placed.height - 2, centre + band // 2)
            overlay = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
            ImageDraw.Draw(overlay).rounded_rectangle(
                (pos[0] + 6, top, pos[0] + placed.width - 6, bottom),
                radius=7, fill=(*GOLD, 40), outline=(*GOLD, 215), width=2)
            base = Image.alpha_composite(base, overlay)
        layer = ImageDraw.Draw(base)

    lines = wrap(layer, CAPTION, caption_font, SIZE - 2 * MARGIN - 20)
    for i, line in enumerate(lines):
        layer.text((SIZE // 2, CAPTION_Y + i * 18), line,
                   font=caption_font, fill=MUTED, anchor="ma")

    return base.convert("RGB")


def parse_crop(value: str) -> tuple[int, int, int, int]:
    parts = [int(p) for p in value.replace(" ", "").split(",")]
    if len(parts) != 4:
        raise argparse.ArgumentTypeError("--crop expects x,y,w,h")
    return tuple(parts)  # type: ignore[return-value]


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("shot", nargs="?", help="screenshot to crop the panel out of")
    parser.add_argument("--crop", type=parse_crop, help="x,y,w,h of the panel inside the screenshot")
    parser.add_argument("--highlight", type=float,
                        help="0..1 fraction of the crop height for the gold underline (e.g. 0.52 for ACT2)")
    parser.add_argument("--template", action="store_true", help="emit the empty layout instead")
    parser.add_argument("--out", default="docs/preview-512.png")
    parser.add_argument("--size", type=int, default=SIZE)
    args = parser.parse_args()

    if args.template or not args.shot:
        result = build(None, None, None)
    else:
        if args.crop is None:
            parser.error("--crop is required with a screenshot")
        with Image.open(args.shot) as img:
            shot = img.convert("RGB")
        x, y, w, h = args.crop
        box = (max(0, x), max(0, y), min(shot.width, x + w), min(shot.height, y + h))
        if box[2] - box[0] < 8 or box[3] - box[1] < 8:
            parser.error("--crop falls outside the screenshot")
        result = build(shot, box, args.highlight)

    if args.size != SIZE:
        result = result.resize((args.size, args.size), Image.LANCZOS)
    result.save(args.out, optimize=True)
    print(f"wrote {args.out} ({result.width}x{result.height})")


if __name__ == "__main__":
    main()
