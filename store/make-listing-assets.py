from pathlib import Path
from PIL import Image, ImageDraw
import sys

root = Path(__file__).resolve().parent.parent
out = root / "store" / "screenshots"
logo_out = root / "store" / "listing-assets"
out.mkdir(parents=True, exist_ok=True)
logo_out.mkdir(parents=True, exist_ok=True)

def cover_16x9(source, target, size=(1920, 1080)):
    im = Image.open(source).convert("RGB")
    tw, th = size
    ratio = max(tw / im.width, th / im.height)
    nw, nh = round(im.width * ratio), round(im.height * ratio)
    im = im.resize((nw, nh), Image.Resampling.LANCZOS)
    left = (nw - tw) // 2
    top = (nh - th) // 2
    im = im.crop((left, top, left + tw, top + th))
    im.save(target, optimize=True)
    print(f"{target.name}: {im.size} <- {Path(source).name}")

def padded(source, target, size=(1920, 1080), bg=(14, 19, 27)):
    im = Image.open(source).convert("RGB")
    tw, th = size
    ratio = min(tw / im.width, th / im.height)
    nw, nh = round(im.width * ratio), round(im.height * ratio)
    im = im.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGB", (tw, th), bg)
    canvas.paste(im, ((tw - nw) // 2, (th - nh) // 2))
    canvas.save(target, optimize=True)
    print(f"{target.name}: padded {im.size} <- {Path(source).name}")

# 1920x1080 screenshots. Sources are refreshed by the release UI suite/docs screenshots.
jobs = [
    ("01-system-detailed.png", root / "docs" / "images" / "system-page.png", "cover"),
    ("02-system-basic.png", root / "docs" / "images" / "system-basic.png", "cover"),
    ("03-home.png", root / "tests" / "ui" / ".work" / "shots" / "quiet-polish" / "home-2560.png", "cover"),
    ("04-settings.png", root / "docs" / "images" / "settings-listening.png", "cover"),
    ("05-whats-new.png", root / "docs" / "images" / "updates-whats-new.png", "pad"),
    ("06-voice-controls.png", root / "tests" / "ui" / ".work" / "shots" / "commands" / "commands-voice-controls-maximized-2560.png", "cover"),
]
for name, src, mode in jobs:
    if not src.exists():
        print("skip (missing):", name, src)
        continue
    if mode == "pad":
        padded(src, out / name)
    else:
        cover_16x9(src, out / name)

icon = Image.open(root / "docs" / "images" / "icon.png").convert("RGBA")
icon.resize((300, 300), Image.Resampling.LANCZOS).save(logo_out / "StoreLogo-300.png", optimize=True)
print("StoreLogo-300.png: 300x300")
