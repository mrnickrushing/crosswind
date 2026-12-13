"""Google Play phone screenshots for Crosswind: each App Store shot (docs/appstore/screens/iphone_N.jpg) under a
caption strip styled like an airport departures board (night-blue panel, amber text, a yellow taxiway edge), in the
game's own type (Barlow Condensed Bold, Barlow Semi Condensed SemiBold).

    python3 Tools/art/play_shots.py    -> docs/play/screens/phone_1..6.jpg
    play-publish images com.rushingtech.crosswind docs/play/screens
"""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
SRC = os.path.join(ROOT, "docs", "appstore", "screens")
OUT = os.path.join(ROOT, "docs", "play", "screens")
FONTS = os.path.join(ROOT, "Assets", "Resources", "Fonts")
HEAD = os.path.join(FONTS, "BarlowCondensed-Bold.ttf")
SUB = os.path.join(FONTS, "BarlowSemiCondensed-SemiBold.ttf")

# (App Store shot, headline, line under it), in the order a shopper sees them.
BOARD = [
    (1, "RUN YOUR OWN AIRPORT", "Sign airlines and turn every flight round, from a grass strip to an international hub"),
    (3, "DESIGN THE TERMINAL", "Coffee bars, shops, lounges and seating, laid out the way you want"),
    (4, "PLAN EVERY HOUR OF THE DAY", "Set charters down on a stand, hour by hour, and keep the runway moving"),
    (2, "KEEP PASSENGERS HAPPY", "Short queues, food, shops and seating keep travellers smiling"),
    (6, "HIRE A TEAM OF SPECIALISTS", "Managers send your crews, and specialists give your airport its edge"),
    (5, "YOUR AIRPORT NEVER SLEEPS", "Flights land day and night, and keep earning while you're away"),
]

W, H, STRIP = 1920, 1080, 196
NIGHT, NIGHT_LOW = (14, 26, 52), (7, 14, 30)
AMBER, WHITE, EDGE = (255, 196, 61), (244, 247, 252), (250, 214, 40)


def sized(path, text, size, width):
    while size > 20 and ImageFont.truetype(path, size).getlength(text) > width:
        size -= 2
    return ImageFont.truetype(path, size)


def strip(d):
    for y in range(STRIP):
        t = y / STRIP
        d.line([(0, y), (W, y)], fill=tuple(int(NIGHT[i] * (1 - t) + NIGHT_LOW[i] * t) for i in range(3)))
    for y in range(0, STRIP - 14, 6):   # the faint rows of a split-flap board
        d.line([(0, y), (W, y)], fill=(18, 32, 62))
    d.rectangle([0, STRIP - 12, W, STRIP - 1], fill=(30, 30, 30))   # taxiway edge: a yellow line on asphalt
    d.rectangle([0, STRIP - 9, W, STRIP - 5], fill=EDGE)
    for x in range(0, W, 96):   # edge lights
        d.ellipse([x + 44, STRIP - 10, x + 52, STRIP - 3], fill=(120, 190, 255))


def make(n, head, sub, index):
    shot = Image.open(os.path.join(SRC, "iphone_%d.jpg" % n)).convert("RGB")
    h = round(shot.height * W / shot.width)
    shot = shot.resize((W, h), Image.LANCZOS)
    view = H - STRIP
    page = Image.new("RGB", (W, H), NIGHT_LOW)
    page.paste(shot.crop((0, (h - view) // 2, W, (h - view) // 2 + view)), (0, STRIP))
    d = ImageDraw.Draw(page)
    strip(d)
    f = sized(HEAD, head, 92, W - 180)
    d.text((W // 2, 74), head, font=f, fill=WHITE, anchor="mm")
    s = sized(SUB, sub, 40, W - 200)
    d.text((W // 2, 144), sub, font=s, fill=AMBER, anchor="mm")
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, "phone_%d.jpg" % index)
    page.save(path, quality=92)
    return path


if __name__ == "__main__":
    for i, (n, head, sub) in enumerate(BOARD, 1):
        print(make(n, head, sub, i))
