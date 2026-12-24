"""The pictures for the phone's touch controls (phone/). art.py saves them."""
import math

BARK, WOOD, AMBER, GLOW, PLUM, PAPER = "#853605", "#b14e05", "#dc7b05", "#fa9305", "#3b1a2c", "#fdbc6e"
STEEL = {"d": "#5b5a70", "s": "#a9b1c4", "l": "#eef3f8", "w": "#7a3d14", "W": "#b9692a"}

ICONS = {
    "tool": ("""
.....ddddd......
...ddssllsd.....
..dssddddsWd....
..dd....wWWwd...
........wWwdsd..
.......wWw.dsd..
......wWw...dld.
.....wWw....dld.
....wWw.....dsd.
...wWw......dsd.
..wWw........d..
.wWw............
.ww.............
""", STEEL),
    "do": ("""
......kk........
.....kwsk.......
.....kwsk.......
.....kwskkk.....
.....kwskwskk...
.....kwskwskwsk.
.kkk.kwswwswwsk.
kwwskkwwwwwwwsk.
.kwwskwwwwwwwsk.
..kwwwwwwwwwwsk.
...kwwwwwwwwssk.
....kwwwwwwwsk..
.....kwwwwwssk..
......kkkkkkk...
""", {"k": PLUM, "w": "#ffe3c2", "s": "#f0b184"}),
    "menu": ("""
.....kkkkkk.....
....kwwwwwwk....
....kw....wk....
..kkkkkkkkkkkk..
.kbbbbbbbbbbbbk.
.kbBBBBBBBBBBbk.
.kbBBBBBBBBBBbk.
.kbbbbbyybbbbbk.
.kkkkkkyykkkkkk.
.kbBBBByyBBBBbk.
.kbBBBBBBBBBBbk.
.kbBBBBBBBBBBbk.
.kbbbbbbbbbbbbk.
..kkkkkkkkkkkk..
""", {"k": PLUM, "b": "#8a4a1a", "B": "#c9782e", "w": "#8a4a1a", "y": "#ffd23f"}),
    "craft": ("""
..kkkkkkkkk.....
.kslllllsssk....
.ksssssssssskk..
.kdsssssssssssk.
.kddddddddddddk.
..kkkkwWkkkkkk..
.....kwWk.......
.....kwWk.......
.....kwWk.......
.....kwWk.......
.....kwWk.......
.....kwWk.......
.....kwWk.......
......kk........
""", STEEL | {"k": PLUM}),
    "last": ("""
......kk
....kkgk
..kkgggk
kkgggggk
kgggyyyk
kkgyyyyk
..kkyyyk
....kkyk
......kk
""", {"k": PLUM, "g": "#ffe27a", "y": GLOW}),
    "journal": ("""
.kkkkkkkkkkk.
kpPPPPPPPPPpk
kpPPPrrPPPPpk
.kPPPrrPPPk..
.kPPPrrPPPk..
.kPPPrrPPPk..
.kPPPPPPPPk..
.kPPPrrPPPk..
.kPPPrrPPPkk.
kpPPPPPPPPPpk
kppppppppppPk
.kkkkkkkkkkk.
""", {"k": PLUM, "p": "#d79f6f", "P": "#fff0c8", "r": "#d92b2b"}),
    "rows": ("""
kkkkkkkkkkkkk
kyykyykyykyyk
kyykyykyykyyk
kkkkkkkkkkkkk
.............
...k.....k...
..kgk...kgk..
.kgggk..kgk..
..kgk..kgggk.
..kgk...kgk..
...k.....k...
kkkkkkkkkkkkk
kppkppkppkppk
kppkppkppkppk
kkkkkkkkkkkkk
""", {"k": PLUM, "y": "#ffd257", "p": "#d68f54", "g": "#ffe9b0"}),
    "gear": ("""
....kkkkk....
..kkkgggkkk..
.kggkgggkggk.
.kgggggggggk.
kkkggkkkggkkk
kggggk.kggggk
kgggk...kgggk
kggggk.kggggk
kkkggkkkggkkk
.kgggggggggk.
.kggkgggkggk.
..kkkgggkkk..
....kkkkk....
""", {"k": PLUM, "g": "#c6cdd6"}),
    "full": ("""
kkkkkk...kkkkkk
kyyyyk...kyyyyk
kyykkk...kkkyyk
kykk.......kkyk
kyk.........kyk
kkk.........kkk
...............
kkk.........kkk
kyk.........kyk
kykk.......kkyk
kyykkk...kkkyyk
kyyyyk...kyyyyk
kkkkkk...kkkkkk
""", {"k": PLUM, "y": "#ffe9b0"}),
    "turn": ("""
..kkkkkkk.......
..kccccck.......
..kcffcck..yyy..
..kcfccck....yy.
..kccccck.....y.
..kccccck...yyyy
..kccccck....yy.
..kccccck.......
..kkkkkkk.......
kkkkkkkkkkkkkkk.
kccccccccccccck.
kcffcccccccccck.
kcfccGccccGccck.
kGGGGGGGGGGGGGk.
kkkkkkkkkkkkkkk.
""", {"k": PLUM, "c": "#6cc5f0", "f": "#e6fbff", "y": "#ffd23f", "G": "#3a9a35"}),
}


def disc(new, rgb, size, rings, middle, shine=None):
    """A round button: rings from the outside in, and light from the top left."""
    image, _ = new(size, size)
    centre = (size - 1) / 2
    for y in range(size):
        for x in range(size):
            away = size / 2 - math.hypot(x - centre, y - centre)
            if away < 0:
                continue
            color = rings[int(away)] if away < len(rings) else middle
            if shine and len(rings) <= away < len(rings) + 2:
                color = shine if x + y < size - 1 else color
            image.putpixel((x, y), rgb(*color) if isinstance(color, tuple) else rgb(color))
    return image


def pictures(new, rgb, grid):
    found = {f"touch-{name}": grid(rows, colors) for name, (rows, colors) in ICONS.items()}
    found["touch-next"] = found["touch-last"].transpose(0)
    wood = [PLUM, BARK, AMBER, GLOW, WOOD]
    found["touch-button"] = disc(new, rgb, 40, wood, PAPER, "#ffe0a0")
    found["touch-pressed"] = disc(new, rgb, 40, [PLUM, BARK, GLOW, "#ffd257", AMBER], "#ffe9b0", "#ffffff")
    found["touch-big"] = disc(new, rgb, 52, wood, "#ffcf5c", "#fff0a8")
    found["touch-big-pressed"] = disc(new, rgb, 52, [PLUM, BARK, GLOW, "#ffd257", AMBER], "#fff0b0", "#ffffff")
    found["touch-base"] = disc(new, rgb, 64, [PLUM, BARK, AMBER, GLOW, WOOD, BARK], (PLUM, 120))
    found["touch-knob"] = disc(new, rgb, 32, [PLUM, BARK, AMBER, GLOW], "#fdbc6e", "#ffe9b0")
    return found
