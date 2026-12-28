"""Store screenshots for Crosswind: each picture from the game (Tools/store-shot.sh) under a caption strip styled like an
airport departures board (night-blue panel, amber text, a yellow taxiway edge), in the game's own type (Barlow Condensed
Bold, Barlow Semi Condensed SemiBold).

    python3 Tools/art/play_shots.py apple DIR  -> docs/appstore/screens/{iphone,ipad}_1..6.jpg, from DIR/{iphone,ipad}_N.png
    python3 Tools/art/play_shots.py    -> docs/play/screens/phone_1..6.jpg, from docs/play/raw/phone_N.jpg
    play-publish images com.rushingtech.crosswind docs/play/screens
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
SRC = os.path.join(ROOT, "docs", "play", "raw")
APPLE = os.path.join(ROOT, "docs", "appstore", "screens")
OUT = os.path.join(ROOT, "docs", "play", "screens")
FONTS = os.path.join(ROOT, "Assets", "Resources", "Fonts")
HEAD = os.path.join(FONTS, "BarlowCondensed-Bold.ttf")
SUB = os.path.join(FONTS, "BarlowSemiCondensed-SemiBold.ttf")

# (picture, headline, line under it), in the order a shopper sees them.
BOARD = [
    (1, "RUN YOUR OWN AIRPORT", "Sign airlines and turn every flight round, from a grass strip to an international hub"),
    (3, "DESIGN THE TERMINAL", "Coffee bars, shops, lounges and seating, laid out the way you want"),
    (4, "PLAN EVERY HOUR OF THE DAY", "Set charters down on a stand, hour by hour, and keep the runway moving"),
    (2, "KEEP PASSENGERS HAPPY", "Short queues, food, shops and seating keep travellers smiling"),
    (6, "HIRE A TEAM OF SPECIALISTS", "Managers send your crews, and specialists give your airport its edge"),
    (5, "YOUR AIRPORT NEVER SLEEPS", "Flights land day and night, and keep earning while you're away"),
]

# The App Store's: one line, large enough to read in the search results.
APPLE_BOARD = [
    (1, "RUN YOUR OWN AIRPORT, UP CLOSE"),
    (3, "DESIGN THE WHOLE TERMINAL"),
    (2, "GROW A GRASS STRIP INTO A HUB"),
    (4, "PLAN EVERY HOUR OF THE DAY"),
    (5, "FLIGHTS LAND DAY AND NIGHT"),
    (6, "HIRE MANAGERS TO RUN IT FOR YOU"),
]
APPLE_SIZES = {"iphone": (2868, 1320, 220), "ipad": (2752, 2064, 300)}

W, H, STRIP = 1920, 1080, 196
NIGHT, NIGHT_LOW = (14, 26, 52), (7, 14, 30)
AMBER, WHITE, EDGE = (255, 196, 61), (244, 247, 252), (250, 214, 40)


def sized(path, text, size, width):
    while size > 20 and ImageFont.truetype(path, size).getlength(text) > width:
        size -= 2
    return ImageFont.truetype(path, size)


def strip(d, w=W, tall=STRIP):
    k = tall / 196   # the lines grow with the strip
    for y in range(tall):
        t = y / tall
        d.line([(0, y), (w, y)], fill=tuple(int(NIGHT[i] * (1 - t) + NIGHT_LOW[i] * t) for i in range(3)))
    for y in range(0, round(tall - 14 * k), round(6 * k)):   # the faint rows of a split-flap board
        d.line([(0, y), (w, y)], fill=(18, 32, 62))
    d.rectangle([0, tall - 12 * k, w, tall - 1], fill=(30, 30, 30))   # taxiway edge: a yellow line on asphalt
    d.rectangle([0, tall - 9 * k, w, tall - 5 * k], fill=EDGE)
    for x in range(0, w, round(96 * k)):   # edge lights
        d.ellipse([x + 44 * k, tall - 10 * k, x + 52 * k, tall - 3 * k], fill=(120, 190, 255))

def apple(src, device, n, head, index):
    w, h, tall = APPLE_SIZES[device]
    shot = Image.open(os.path.join(src, "%s_%d.png" % (device, n))).convert("RGB")
    assert shot.size == (w, h - tall), "take it with Tools/store-shot.sh " + device
    page = Image.new("RGB", (w, h), NIGHT_LOW)
    page.paste(shot, (0, tall))
    d = ImageDraw.Draw(page)
    strip(d, w, tall)
    d.text((w // 2, tall * 0.47), head, font=sized(HEAD, head, round(tall * 0.74), w - 200), fill=WHITE, anchor="mm")
    path = os.path.join(APPLE, "%s_%d.jpg" % (device, index))
    page.save(path, quality=92)
    return path

def make(n, head, sub, index):
    shot = Image.open(os.path.join(SRC, "phone_%d.jpg" % n)).convert("RGB")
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
    if sys.argv[1:2] == ["apple"]:
        for i, (n, head) in enumerate(APPLE_BOARD, 1):
            for device in APPLE_SIZES:
                print(apple(sys.argv[2], device, n, head, i))
    else:
        for i, (n, head, sub) in enumerate(BOARD, 1):
            print(make(n, head, sub, i))
