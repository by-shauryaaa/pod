"""Makes Controls/SystemShapes.cs: the big letters of the System, Pomodoro and Files mods, and the icons that change weight, as outlines at a few weights.

Only needed when the shapes change. Needs: pip install fonttools
    python scripts/Make-SystemShapes.py

The small fonts beside this script are cut down to just these characters:
  allo.ttf     Allo 1.205, optical size 32, roundness 100 (SIL Open Font License 1.1)
  symbols.ttf, symbols-music.ttf, symbols-dictation.ttf, symbols-pomodoro.ttf, symbols-files.ttf  Material Symbols Rounded (Apache License 2.0)
Every weight of a shape has the same points in the same order, so pod can blend between them.
"""
import io, os
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "shapes")
OUT = os.path.join(HERE, "..", "..", "Controls", "SystemShapes.cs")

LETTERS = "ABCabc0123456789%:?defknorsuyghijlmpqtvwxz"
LETTER_CUTS = [100, 250, 400, 650, 900]
# weight, fill
ICON_CUTS = [(100, 0), (400, 0), (100, 1), (400, 1), (700, 1)]
ICONS = {"Bolt": 0xEA0B, "Leaf": 0xEC1A, "SignIn": 0xF728, "Plane": 0xE195, "PlaneOff": 0xE194, "Restart": 0xF053}
MUSIC_ICONS = {"VolumeUp": 0xE050, "VolumeOff": 0xE04F, "Check": 0xE5CA, "Refresh": 0xE5D5, "Error": 0xE000}
DICTATION_ICONS = {"Close": 0xE5CD, "Settings": 0xE8B8, "Copy": 0xE14D, "PasteOff": 0xE4F8, "MicOff": 0xE02B, "Hearing": 0xE023}
POMODORO_ICONS = {"Play": 0xE037, "Pause": 0xE034}
FILES_ICONS = {"Download": 0xE171, "DownloadDone": 0xE9AA, "Folder": 0xE2C7}
# The font has the ear facing the other way from the drawing pod started with.
MIRRORED = {"Hearing"}
# Never move, so one weight is enough.
STILL = {"Mic": 0xE001, "Camera": 0xE002}  # their filled drawings, given a code of their own in symbols.ttf


def cut(name, **axes):
    return instantiateVariableFont(TTFont(os.path.join(HERE, name)), axes, inplace=True, overlap=False)


def outline(font, glyph):
    coords, ends, flags = font["glyf"][glyph].getCoordinates(font["glyf"])
    return [(round(x), round(y)) for x, y in coords], list(ends), [f & 1 for f in flags]


def shape(outlines, advances):
    points, ends, flags = zip(*outlines)
    assert all(e == ends[0] for e in ends) and all(f == flags[0] for f in flags), "the cuts don't match"
    # contours, points, cuts; the advance per cut; the last point of each contour; which points are on the curve; x, y per cut
    data = [len(ends[0]), len(points[0]), len(outlines), *advances, *ends[0], *flags[0]]
    for cut_points in points:
        for x, y in cut_points:
            data += [x, y]
    return data


def main():
    shapes = {}
    fonts = [cut("allo.ttf", wght=w) for w in LETTER_CUTS]
    names = fonts[0].getBestCmap()
    for c in LETTERS:
        glyph = names[ord(c)]
        shapes[c] = shape([outline(f, glyph) for f in fonts], [f["hmtx"][glyph][0] for f in fonts])
    for source, icons in (("symbols.ttf", ICONS), ("symbols-music.ttf", MUSIC_ICONS), ("symbols-dictation.ttf", DICTATION_ICONS),
                          ("symbols-pomodoro.ttf", POMODORO_ICONS), ("symbols-files.ttf", FILES_ICONS)):
        fonts = [cut(source, wght=w, FILL=f) for w, f in ICON_CUTS]
        for name, code in icons.items():
            glyph = fonts[0].getBestCmap()[code]
            outlines = [outline(f, glyph) for f in fonts]
            if name in MIRRORED:
                outlines = [([(960 - x, y) for x, y in points], ends, flags) for points, ends, flags in outlines]
            shapes[name] = shape(outlines, [960] * len(fonts))
    font = cut("symbols.ttf", wght=500, FILL=1)
    for name, code in STILL.items():
        glyph = font.getBestCmap()[code]
        shapes[name] = shape([outline(font, glyph)], [960])

    data, starts = [], {}
    for name, values in shapes.items():
        starts[name] = len(data)
        data += values
    lines, line = [], "       "
    for v in data:
        if len(line) + len(str(v)) > 150:
            lines.append(line)
            line = "       "
        line += f" {v},"
    lines.append(line)
    icons = "\n".join(f"    public const int {name} = {starts[name]};" for name in [*ICONS, *MUSIC_ICONS, *DICTATION_ICONS, *POMODORO_ICONS, *FILES_ICONS, *STILL])
    letters = ", ".join(f"'{c}' => {starts[c]}" for c in LETTERS)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"""namespace AgyPet.Controls;

// Made by scripts/Make-SystemShapes.py; don't edit by hand. Letters: Allo by Josh Puckett (SIL Open Font License 1.1).
// Icons: Material Symbols Rounded (Apache License 2.0). ShapeBlend explains the layout.
// The numbers stay in the exe's read-only data, so they take no memory until a pop-up needs them.
internal static class SystemShapes
{{
    public const double LetterEm = 2048, LetterAscent = 1984, LetterDescent = 494, IconEm = 960;
{icons}

    public static int Letter(char c) => c switch {{ {letters}, _ => throw new ArgumentOutOfRangeException(nameof(c)) }};

    public static ReadOnlySpan<short> Data => new short[]
    {{
""" + "\n".join(lines) + "\n    };\n}\n")
    print(len(shapes), "shapes,", len(data) * 2 // 1024, "KB")


if __name__ == "__main__":
    main()
