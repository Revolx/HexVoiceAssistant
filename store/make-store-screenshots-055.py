#!/usr/bin/env python3
"""Compose the Hex Voice Assistant 0.55 Microsoft Store screenshot set.

Reads the off-screen page captures produced by store/capture-store-screenshots-055.ps1
(tests/ui/.work/shots-055/raw) and writes eight 1920x1080 PNGs to store/screenshots-055/.

Every image is a curated dark card: brand + eyebrow, a short feature headline, a one-line
caption, and the pure client-area app screenshot (no Windows title bar, no window border)
scaled into a rounded, shadowed frame. The small white caption/eyebrow text is drawn fresh;
the app UI itself is the unmodified capture apart from scaling.

Run with the bundled Python (Pillow + numpy):
    python store/make-store-screenshots-055.py
    python store/make-store-screenshots-055.py --raw <raw dir> --out <out dir>
"""
from __future__ import annotations

import argparse
import json
import os
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT_W, OUT_H = 1920, 1080
FONT_DIR = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"

# Canvas layout (see README for the design notes).
MARGIN_X = 160
FRAME_W = 1600
FRAME_RADIUS = 22
FRAME_BOTTOM = 1050

# The eight Store shots, in Store order (0.55 refresh of the 0.54 set). eyebrow/headline/caption
# are the exact copy used in the image; README.md repeats them. The captions only claim what
# the capture actually shows. 0.55 changes: the stale "NEW IN 0.54"/"NEW IN 0.53" eyebrows are
# removed, and the System caption names the now-clickable Live overview and private IP previews.
SHOTS = [
    {
        "slug": "home", "out": "01-home.png", "eyebrow": "YOUR ASSISTANT",
        "headline": "Your PC, by voice.",
        "caption": "Open apps, control media and ask about your system — hands-free or push-to-talk.",
    },
    {
        "slug": "handsfree", "out": "02-hands-free.png", "eyebrow": "HANDS-FREE",
        "headline": "Sharper wake, on every speaker.",
        "caption": "Natural wake variants, strict matching and a speaker guard that covers every playback device.",
    },
    {
        "slug": "commands", "out": "03-commands.png", "eyebrow": "COMMANDS",
        "headline": "Just say what you want.",
        "caption": "Natural phrases for apps, media, power and Windows — add your own in seconds.",
    },
    {
        "slug": "snippets", "out": "04-snippets-notes.png", "eyebrow": "SNIPPETS & NOTES",
        "headline": "Snippets & notes, saved on this PC.",
        "caption": "Save clipboard text as a snippet, insert or copy it by voice, and jot down quick voice notes.",
    },
    {
        "slug": "system", "out": "05-system-quick-controls.png", "eyebrow": "QUICK CONTROLS",
        "headline": "Brightness, volume and timers at a glance.",
        "caption": "Quick controls at the top of System — plus a clickable Live overview with private IPv4/IPv6 previews.",
    },
    {
        "slug": "updates", "out": "06-updates.png", "eyebrow": "UPDATES",
        "headline": "What's new, right in the app.",
        "caption": "Quiet Microsoft Store checks, Automatic checks and clear release notes — no popups.",
    },
    {
        "slug": "support", "out": "07-support.png", "eyebrow": "SUPPORT",
        "headline": "Help and safe diagnostics.",
        "caption": "Copy a privacy-safe diagnostics summary or open a ticket on GitHub — nothing is sent automatically.",
    },
    {
        "slug": "pro", "out": "08-pro.png", "eyebrow": "PRO",
        "headline": "Go further with Pro.",
        "caption": "Voice Routines, System alerts, profiles, App actions and more — one-time unlock.",
    },
]

# Palette
BG_TOP = (9, 12, 19)
BG_BOTTOM = (5, 7, 11)
TEXT_PRIMARY = (245, 248, 253)
TEXT_SECONDARY = (166, 178, 197)
ACCENT = (124, 160, 255)


def font(name: str, size: int, variation: str | None = None) -> ImageFont.FreeTypeFont:
    f = ImageFont.truetype(str(FONT_DIR / name), size)
    if variation:
        try:
            f.set_variation_by_name(variation)
        except Exception:
            pass
    return f


def make_background() -> Image.Image:
    """Deep navy canvas: soft accent glows, a faint dot grid and subtle grain."""
    yy, xx = np.mgrid[0:OUT_H, 0:OUT_W].astype(np.float32)
    t = yy / (OUT_H - 1)
    base = np.zeros((OUT_H, OUT_W, 3), np.float32)
    for i in range(3):
        base[..., i] = BG_TOP[i] + (BG_BOTTOM[i] - BG_TOP[i]) * t
    glows = [
        (1730, 30, 860, 620, (62, 112, 255), 0.46),
        (80, 1090, 780, 560, (22, 172, 156), 0.15),
        (1130, 1130, 920, 420, (116, 74, 232), 0.13),
    ]
    for cx, cy, rx, ry, col, strength in glows:
        g = np.exp(-(((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2) * 1.9) * strength
        for i in range(3):
            base[..., i] += g * col[i]
    # Subtle dot grid, fading toward the edges.
    dots = Image.new("L", (OUT_W, OUT_H), 0)
    dd = ImageDraw.Draw(dots)
    step = 34
    for gy in range(17, OUT_H, step):
        for gx in range(17, OUT_W, step):
            dd.ellipse((gx - 1, gy - 1, gx, gy), fill=255)
    dot_arr = np.asarray(dots, np.float32) / 255.0
    edge = np.clip(1.0 - np.abs(xx - OUT_W * 0.55) / (OUT_W * 0.62), 0.0, 1.0) * np.clip(1.0 - yy / (OUT_H * 1.05), 0.0, 1.0)
    base += (dot_arr * (6.0 + 16.0 * edge))[..., None]
    # Fine grain to stop banding.
    rng = np.random.default_rng(540)
    base += rng.normal(0.0, 1.5, (OUT_H, OUT_W, 1)).astype(np.float32)
    img = Image.fromarray(np.clip(base, 0, 255).astype(np.uint8), "RGB").convert("RGBA")

    # Faint hexagon watermark, top right, echoing the app mark.
    hexes = Image.new("RGBA", (OUT_W, OUT_H), (0, 0, 0, 0))
    hd = ImageDraw.Draw(hexes)
    import math
    for radius, alpha in ((250, 26), (360, 18), (480, 12)):
        pts = []
        for k in range(6):
            a = math.radians(60 * k + 30)
            pts.append((1800 + radius * math.cos(a), -10 + radius * math.sin(a)))
        hd.line(pts + [pts[0]], fill=(128, 160, 255, alpha), width=2)
    img = Image.alpha_composite(img, hexes.filter(ImageFilter.GaussianBlur(0.6)))
    return img


def rounded_mask(w: int, h: int, radius: int, inset: float = 0.0, ss: int = 3) -> Image.Image:
    big = Image.new("L", (w * ss, h * ss), 0)
    ImageDraw.Draw(big).rounded_rectangle(
        [int(inset * ss), int(inset * ss), w * ss - 1 - int(inset * ss), h * ss - 1 - int(inset * ss)],
        radius=int(radius * ss), fill=255)
    return big.resize((w, h), Image.LANCZOS)


def draw_tracked(draw: ImageDraw.ImageDraw, x: float, baseline: float, text: str, f: ImageFont.FreeTypeFont,
                 fill, tracking: float) -> float:
    """Draw letter-spaced text left of the baseline; returns the x after the last glyph."""
    for ch in text:
        draw.text((x, baseline), ch, font=f, fill=fill, anchor="ls")
        x += f.getlength(ch) + tracking
    return x - tracking


def tracked_width(text: str, f: ImageFont.FreeTypeFont, tracking: float) -> float:
    return sum(f.getlength(ch) for ch in text) + tracking * max(0, len(text) - 1)


def draw_header(canvas: Image.Image, shot: dict, logo: Image.Image, version_text: str) -> None:
    draw = ImageDraw.Draw(canvas)
    x0, x1 = MARGIN_X, MARGIN_X + FRAME_W
    # --- Brand row (icon + Hex Voice Assistant + eyebrow pill, version pill right) ---
    icon = logo.resize((46, 46), Image.LANCZOS)
    canvas.alpha_composite(icon, (x0, 26))
    f_hex = font("SegUIVar.ttf", 30, "Semibold Text")
    f_sub = font("segoeui.ttf", 19)
    baseline = 62
    draw.text((x0 + 58, baseline), "Hex", font=f_hex, fill=TEXT_PRIMARY, anchor="ls")
    hexw = f_hex.getlength("Hex")
    draw.text((x0 + 58 + hexw + 11, baseline), "Voice Assistant", font=f_sub, fill=TEXT_SECONDARY, anchor="ls")
    namew = hexw + 11 + f_sub.getlength("Voice Assistant")
    # Eyebrow pill
    f_eye = font("seguisb.ttf", 14)
    tracking = 1.7
    text = shot["eyebrow"]
    tw = tracked_width(text, f_eye, tracking)
    px = int(x0 + 58 + namew + 22)
    pill = (px, 39, px + int(tw) + 26, 67)
    draw.rounded_rectangle(pill, radius=14, fill=(92, 132, 255, 38), outline=(126, 160, 255, 96), width=1)
    draw_tracked(draw, px + 13, 59, text, f_eye, (174, 196, 255, 255), tracking)
    # Version pill (right aligned)
    f_ver = font("seguisb.ttf", 17)
    vw = f_ver.getlength(version_text)
    vpw = int(vw) + 50
    vx = x1 - vpw
    draw.rounded_rectangle((vx, 36, x1, 70), radius=17, fill=(255, 255, 255, 10), outline=(255, 255, 255, 30), width=1)
    draw.ellipse((vx + 15, 49, vx + 23, 57), fill=(126, 160, 255, 255))
    draw.text((vx + 31, 59), version_text, font=f_ver, fill=(205, 214, 230), anchor="ls")

    # --- Headline: auto-fit to the frame width ---
    size = 62
    while size > 40:
        f_head = font("SegUIVar.ttf", size, "Semibold Display")
        bb = f_head.getbbox(shot["headline"])
        if (bb[2] - bb[0]) <= FRAME_W - 4:
            break
        size -= 1
    glyph_top = 88
    y_draw = glyph_top - bb[1]
    draw.text((x0 - 2, y_draw), shot["headline"], font=f_head, fill=TEXT_PRIMARY, anchor="la")
    head_bottom = glyph_top + (bb[3] - bb[1])
    # --- Caption (one line, auto-fit) ---
    csize = 25
    while csize > 18:
        f_cap = font("segoeui.ttf", csize)
        cb = f_cap.getbbox(shot["caption"])
        if (cb[2] - cb[0]) <= FRAME_W:
            break
        csize -= 1
    cap_top = head_bottom + 14
    draw.text((x0, cap_top - cb[1]), shot["caption"], font=f_cap, fill=TEXT_SECONDARY, anchor="la")
    cap_bottom = cap_top + (cb[3] - cb[1])
    return cap_bottom


def compose(shot: dict, raw_dir: Path, manifest: dict, logo: Image.Image, out_dir: Path) -> Image.Image:
    crop = manifest["crop"]
    draw_path = raw_dir / f"draw-{shot['slug']}.png"
    src = Image.open(draw_path).convert("RGB")
    client = src.crop((crop["x"], crop["y"], crop["x"] + crop["width"], crop["y"] + crop["height"]))
    cw, ch = client.size
    if (cw, ch) != (1904, 1002):
        print(f"  note: {shot['slug']} client crop is {cw}x{ch} (expected 1904x1002)")

    frame_h = int(round(FRAME_W * ch / cw))
    frame_x, frame_y = MARGIN_X, FRAME_BOTTOM - frame_h

    canvas = make_background()
    cap_bottom = draw_header(canvas, shot, logo, "Version 0.55.0")
    if frame_y < cap_bottom + 14:
        print(f"  WARN: header bottom {cap_bottom} too close to frame top {frame_y} ({shot['slug']})")

    # --- Drop shadow + accent halo behind the frame ---
    shadow = Image.new("RGBA", (OUT_W, OUT_H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.rounded_rectangle((frame_x - 6, frame_y + 14, frame_x + FRAME_W + 6, FRAME_BOTTOM + 10),
                         radius=FRAME_RADIUS + 6, fill=(0, 0, 0, 175))
    shadow = shadow.filter(ImageFilter.GaussianBlur(30))
    canvas = Image.alpha_composite(canvas, shadow)
    halo = Image.new("RGBA", (OUT_W, OUT_H), (0, 0, 0, 0))
    ImageDraw.Draw(halo).rounded_rectangle((frame_x + 18, frame_y + 26, frame_x + FRAME_W - 18, FRAME_BOTTOM + 2),
                                           radius=FRAME_RADIUS + 8, fill=(62, 112, 255, 66))
    halo = halo.filter(ImageFilter.GaussianBlur(46))
    canvas = Image.alpha_composite(canvas, halo)

    # --- Rounded screenshot ---
    outer = rounded_mask(FRAME_W, frame_h, FRAME_RADIUS, 0.0)
    inner = rounded_mask(FRAME_W, frame_h, FRAME_RADIUS, 1.6)
    resized = client.resize((FRAME_W, frame_h), Image.LANCZOS)
    frame = Image.new("RGBA", (FRAME_W, frame_h), (0, 0, 0, 0))
    frame.paste(resized, (0, 0), outer)
    border_alpha = ImageChops.subtract(outer, inner)
    border = Image.new("RGBA", (FRAME_W, frame_h), (233, 240, 255, 0))
    border.putalpha(border_alpha.point(lambda v: int(v * 0.26)))
    frame = Image.alpha_composite(frame, border)
    canvas.alpha_composite(frame, (frame_x, frame_y))
    return canvas.convert("RGB")


def validate(img: Image.Image, name: str) -> None:
    assert img.size == (OUT_W, OUT_H), f"{name}: wrong size {img.size}"
    arr = np.asarray(img.convert("RGB"), dtype=np.float32)
    top = arr[:24]  # top band must be the dark canvas, never a pale title bar (brand icon starts at y=26)
    lum = 0.2126 * top[..., 0] + 0.7152 * top[..., 1] + 0.0722 * top[..., 2]
    assert lum.mean() < 40, f"{name}: top band too bright (mean {lum.mean():.1f})"
    assert lum.max() < 120, f"{name}: top band has a pale pixel ({lum.max():.0f})"
    assert arr[:, :, :].mean() < 80, f"{name}: image unexpectedly bright"


def main() -> int:
    ap = argparse.ArgumentParser(description="Compose the 0.55 Store screenshots")
    ap.add_argument("--raw", default=str(ROOT / "tests" / "ui" / ".work" / "shots-055" / "raw"))
    ap.add_argument("--out", default=str(Path(__file__).resolve().parent / "screenshots-055"))
    ap.add_argument("--logo", default=str(Path(__file__).resolve().parent / "listing-assets" / "StoreLogo-300.png"))
    args = ap.parse_args()
    raw_dir = Path(args.raw)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    manifest = json.loads((raw_dir / "manifest.json").read_text(encoding="utf-8"))
    logo = Image.open(args.logo).convert("RGBA")
    print(f"raw dir:  {raw_dir}")
    print(f"out dir:  {out_dir}")
    for shot in SHOTS:
        img = compose(shot, raw_dir, manifest, logo, out_dir)
        validate(img, shot["out"])
        path = out_dir / shot["out"]
        img.save(path, "PNG", optimize=True)
        print(f"  wrote {path.name}  {img.size[0]}x{img.size[1]}  {path.stat().st_size // 1024} KB")
    print("OK: wrote", len(SHOTS), "images at 1920x1080; top 24 rows verified dark.")
    return 0


if __name__ == "__main__":
    sys.exit(main())