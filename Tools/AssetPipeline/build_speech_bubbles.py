"""Cartoon speech bubbles over the mine's stuck monkeys (StuckMonkeyView): "HELP!!" while it waits, a heart once rescued.

White bubble, thick black outline, a tail pointing down at the monkey. The text uses the game's own font
(Black Han Sans, OFL, already in Resources). Run from the repository root:

    python Tools/AssetPipeline/build_speech_bubbles.py
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / "Unity/Assets/Game/Content/UI/Resources/MuhanokUI"
OUT = UI / "Bubbles"
FONT = UI / "BlackHanSans-Regular.ttf"

W, H = 512, 384          # final size; drawn at 4x and scaled down for smooth edges
S = 4
OUTLINE = 15             # final pixels
BODY = (22, 20, 490, 284)  # bubble ellipse box (final pixels)
TAIL = [(200, 250), (284, 250), (212, 352)]  # tail triangle, tip at the bottom (toward the monkey)


def bubble():
    big = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(big)
    o = OUTLINE * S
    x0, y0, x1, y1 = [v * S for v in BODY]
    tail = [(x * S, y * S) for x, y in TAIL]
    # Black: the body grown by the outline, and the tail with a thick edge. White: the exact body and tail on top.
    d.ellipse([x0 - o, y0 - o, x1 + o, y1 + o], fill="black")
    d.polygon(tail, fill="black")
    d.line(tail + [tail[0], tail[1]], fill="black", width=o * 2, joint="curve")
    tip = tail[2]
    d.ellipse([tip[0] - o, tip[1] - o, tip[0] + o, tip[1] + o], fill="black")
    d.ellipse([x0, y0, x1, y1], fill="white")
    d.polygon(tail, fill="white")
    return big, d


def save(img, name):
    OUT.mkdir(parents=True, exist_ok=True)
    img.resize((W, H), Image.LANCZOS).save(OUT / name)


def help_bubble():
    big, d = bubble()
    font = ImageFont.truetype(str(FONT), 112 * S)
    text = "HELP!!"
    l, t, r, b = d.textbbox((0, 0), text, font=font)
    cx, cy = (BODY[0] + BODY[2]) / 2 * S, (BODY[1] + BODY[3]) / 2 * S
    d.text((cx - (l + r) / 2, cy - (t + b) / 2 + 4 * S), text, font=font, fill=(20, 16, 14, 255))
    save(big, "Help.png")


def heart_bubble():
    big, d = bubble()
    cx, cy = (BODY[0] + BODY[2]) / 2 * S, (BODY[1] + BODY[3]) / 2 * S + 6 * S
    import math
    red = (232, 46, 70, 255)
    # The classic heart curve, scaled to sit inside the bubble.
    k = 6.2 * S
    pts = [(cx + k * 16 * math.sin(t) ** 3, cy - k * (13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)) - 8 * S)
           for t in (i / 200 * 2 * math.pi for i in range(200))]
    d.polygon(pts, fill=red)
    # A small highlight so it reads as a sticker, not a flat blot.
    d.ellipse([cx - 66 * S, cy - 74 * S, cx - 36 * S, cy - 46 * S], fill=(255, 190, 200, 255))
    save(big, "Heart.png")


if __name__ == "__main__":
    help_bubble()
    heart_bubble()
    print("wrote", OUT)
