"""Makes Assets/Fonts/Allo: nine weights of Allo, fully round, cut down to the scripts it has.

Only needed when the font changes. Needs: pip install fonttools
    python scripts/Make-Allo.py <AlloVariable.ttf from Allo 1.2.5>

WPF can only use a variable font at its default look, and Allo's default isn't fully round.
"""
import os, sys
from fontTools.subset import Options, Subsetter
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Fonts", "Allo")
WEIGHTS = {100: "Thin", 200: "ExtraLight", 300: "Light", 400: "Regular", 500: "Medium", 600: "SemiBold", 700: "Bold", 800: "ExtraBold", 900: "Black"}
# Latin, Cyrillic, Vietnamese, punctuation, currency, arrows and the few signs that turn up in song titles.
KEEP = [(0x20, 0x24F), (0x2B0, 0x36F), (0x400, 0x4FF), (0x1E00, 0x1EFF), (0x2000, 0x206F), (0x20A0, 0x20BF), (0x2100, 0x2193), (0x2200, 0x22FF)]

os.makedirs(OUT, exist_ok=True)
for weight, name in WEIGHTS.items():
    font = instantiateVariableFont(TTFont(sys.argv[1]), {"wght": weight, "ROND": 100, "opsz": 12}, inplace=True, overlap=True)
    options = Options()
    options.layout_features = ["kern", "mark", "mkmk", "ccmp", "locl"]
    options.name_IDs = ["*"]
    options.notdef_outline = True
    cutter = Subsetter(options)
    cutter.populate(unicodes=[c for a, b in KEEP for c in range(a, b + 1)])
    cutter.subset(font)
    table = font["name"]
    for record in list(table.names):
        if record.nameID in (1, 2, 3, 4, 6, 16, 17, 21, 22, 25) or record.nameID > 255:
            table.removeNames(nameID=record.nameID)
    for number, text in {1: f"Allo {name}", 2: "Regular", 3: f"Allo {name} rounded, for pod", 4: f"Allo {name}", 6: f"Allo-{name}", 16: "Allo", 17: name}.items():
        table.setName(text, number, 3, 1, 0x409)
    if "STAT" in font:
        del font["STAT"]
    font["OS/2"].usWeightClass = weight
    font["OS/2"].fsSelection = font["OS/2"].fsSelection & ~0b100001 | 0b1000000
    font["head"].macStyle = 0
    font.save(os.path.join(OUT, f"Allo-{name}.ttf"))
    print(name, len(font.getGlyphOrder()), os.path.getsize(os.path.join(OUT, f"Allo-{name}.ttf")) // 1024, "KB")
