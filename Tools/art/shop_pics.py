#!/usr/bin/env python3
"""The STORE's pictures: each product shown as what it holds, put together from the icons already rendered (icon_models.py).
  python3 Tools/art/shop_pics.py     # -> Assets/Resources/UI/Icons/shop_*.png (free, offline)
"""
import os
from PIL import Image
D = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "Assets", "Resources", "UI", "Icons")

def pic(name, *parts):
    im = Image.new("RGBA", (256, 256))
    for icon, size, x, y in parts:          # centre x, y; back to front
        a = Image.open(os.path.join(D, icon + ".png")).convert("RGBA").resize((size, size), Image.LANCZOS)
        layer = Image.new("RGBA", im.size); layer.paste(a, (x - size // 2, y - size // 2)); im = Image.alpha_composite(im, layer)
    im.save(os.path.join(D, "shop_" + name + ".png"))

pic("gems_small", ("gem", 130, 84, 120), ("gem", 130, 172, 116), ("gem", 150, 128, 172))
pic("gems_medium", ("gem", 100, 84, 62), ("gem", 100, 172, 62), ("gem", 116, 128, 74), ("box", 200, 128, 160), ("gem", 84, 214, 214))
pic("gems_large", ("gem", 96, 60, 66), ("gem", 96, 196, 66), ("gem", 110, 128, 52), ("gem", 110, 96, 92), ("gem", 110, 164, 92), ("box", 196, 128, 168), ("gem", 92, 40, 208), ("gem", 92, 216, 208), ("gem", 80, 128, 226))
pic("starter", ("rail_build", 200, 128, 96), ("gem", 110, 66, 190), ("gem", 110, 190, 190), ("gem", 120, 128, 200))
pic("warp", ("clock", 214, 112, 128), ("bolt", 170, 190, 150))
pic("double", ("runway", 236, 128, 108), ("coins", 170, 150, 180))
pic("adpass", ("star", 200, 116, 122), ("bolt", 190, 168, 140))
