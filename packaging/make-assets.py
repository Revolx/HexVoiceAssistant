from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parent
assets = root / "Assets"
assets.mkdir(exist_ok=True)
icon = Image.open(root.parent / "docs" / "images" / "icon.png").convert("RGBA")
brand_bg = (14, 19, 27)  # matches the app window background #0E131B

def square(name, size):
    im = icon.resize((size, size), Image.Resampling.LANCZOS)
    im.save(assets / name, optimize=True)

for nm, sz in [("Square44x44Logo.png", 44), ("Square150x150Logo.png", 150), ("Square310x310Logo.png", 310), ("StoreLogo.png", 50)]:
    square(nm, sz)

def font(name, size):
    for candidate in (name, "segoeuib.ttf", "seguisb.ttf", "arialbd.ttf", "arial.ttf"):
        try:
            return ImageFont.truetype("C:/Windows/Fonts/" + candidate, size)
        except Exception:
            pass
    return ImageFont.load_default()

# Wide tile 310x150: icon + two-line brand, subtle gradient and accent rule.
w, h = 310, 150
wide = Image.new("RGB", (w, h), brand_bg)
d = ImageDraw.Draw(wide)
for y in range(h):
    t = y / max(1, h - 1)
    d.line([(0, y), (w, y)], fill=(int(11 + 7 * t), int(16 + 12 * t), int(23 + 20 * t)))
wide.paste(icon.resize((96, 96), Image.Resampling.LANCZOS), (20, 27), icon.resize((96, 96), Image.Resampling.LANCZOS))
d.text((130, 36), "Hex", font=font("segoeuib.ttf", 32), fill=(245, 248, 255))
d.text((131, 78), "Voice Assistant", font=font("segoeui.ttf", 17), fill=(203, 213, 225))
d.line([(131, 108), (278, 108)], fill=(74, 144, 255), width=3)
wide.save(assets / "Wide310x150Logo.png", optimize=True)

# Splash 620x300 — same brand as the app loading screen.
sw, sh = 620, 300
splash = Image.new("RGB", (sw, sh), brand_bg)
d = ImageDraw.Draw(splash)
for y in range(sh):
    t = y / max(1, sh - 1)
    d.line([(0, y), (sw, y)], fill=(int(11 + 5 * t), int(16 + 8 * t), int(23 + 12 * t)))
sz = 112
si = icon.resize((sz, sz), Image.Resampling.LANCZOS)
splash.paste(si, (88, 94), si)
d.text((232, 112), "Hex Voice Assistant", font=font("segoeuib.ttf", 31), fill=(245, 248, 255))
d.text((233, 158), "Voice commands and a live System dashboard", font=font("segoeui.ttf", 14), fill=(160, 174, 192))
d.line([(233, 188), (524, 188)], fill=(59, 130, 246), width=3)
splash.save(assets / "SplashScreen.png", optimize=True)

# Unplated taskbar tile: full-bleed icon, same as square.
square("Square44x44Logo.targetsize-44_altform-unplated.png", 44)
print("generated:", ", ".join(sorted(p.name for p in assets.glob("*.png"))))
