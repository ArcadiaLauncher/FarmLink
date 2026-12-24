"""Draw all pixel art for the website and the app. Everything here is FarmLink's own; nothing comes from the game's files.

python tools/art.py     needs Pillow
"""
import random
from pathlib import Path

from PIL import Image, ImageDraw

import scene
import touch

ROOT = Path(__file__).parents[1]
IMG = ROOT / "website" / "img"
APP = ROOT / "src/FarmLink.Starter/Pictures"
PHONE = ROOT / "phone" / "img"
PLUM, BARK, WOOD, AMBER, GLOW = "#3b1a2c", "#853605", "#b14e05", "#dc7b05", "#fa9305"
PAPER, CREAM, SKIN = "#fdbc6e", "#ffe9b0", "#f4b183"
LEAF = ["#0f3d34", "#1b6b38", "#3a9a35", "#7ec83a", "#c9ee5f"]
GRAY = ["#2f2b3d", "#5b5a70", "#8f93a6", "#c6cdd6", "#f3f6f5"]


def rgb(color, alpha=255):
    return tuple(int(color[i:i + 2], 16) for i in (1, 3, 5)) + (alpha,)


LOSSLESS = {"lossless": True, "quality": 100, "method": 6}  # for the website's biggest pictures: WebP needs less than half of the space


def save(picture, path):
    """With at most 256 colours a picture needs a quarter of the space, and looks the same."""
    few = picture.quantize(256, method=Image.Quantize.FASTOCTREE) if picture.getcolors(256) is None else picture
    few.save(path, **(LOSSLESS if path.suffix == ".webp" else {"optimize": True}))


def new(width, height):
    image = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    return image, ImageDraw.Draw(image)


def grid(rows, colors):
    """A picture from text: one letter for each pixel, a dot for nothing."""
    rows = [row for row in rows.strip("\n").split("\n")]
    image, _ = new(max(map(len, rows)), len(rows))
    for y, row in enumerate(rows):
        for x, letter in enumerate(row):
            if letter in colors:
                image.putpixel((x, y), rgb(colors[letter]))
    return image


def outline(image, color=PLUM):
    """Put a one pixel line around everything that isn't empty."""
    big, _ = new(image.width + 2, image.height + 2)
    solid = lambda x, y: 0 <= x < image.width and 0 <= y < image.height and image.getpixel((x, y))[3] > 0
    for y in range(big.height):
        for x in range(big.width):
            if not solid(x - 1, y - 1) and any(solid(x - 1 + dx, y - 1 + dy) for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0))):
                big.putpixel((x, y), rgb(color))
    big.alpha_composite(image, (1, 1))
    return big


# ---------------------------------------------------------------- the mark: a turnip that is also a controller

TURNIP = grid("""
.......gG.....Gg........
......gGGg...gGLg.......
.......gGLg.gGLg........
........gGLgGLg.........
....GGg..gGGGg..gGG.....
...gGLGGg.gGg.gGGLGg....
....ggGGGGgGgGGGGgg.....
.......ppPPPPPpp........
.....pPPWWPPPPPPPp......
....pPWWPPPPPPPPPPp.....
...pPWPPPPPPPPPPPPPp....
...pPPPkPPPPPPPbPPPp....
..pPPPkkkPPPPPbbbPPPp...
..pPPPPkPPPPrPPbPPPPp...
..pPPPPPPPPrrrPPPPPPp...
..pwwwPPwwPPrPPwwwwwp...
...wwwwwwwwwwwwwwwwd....
...dwwwwwwwwwwwwwwdd....
....dwwwwwwwwwwwwdd.....
.....ddwwwwwwwwddd......
.......ddwwwwdd.........
.........dwwd...........
..........wd............
..........w.............
""", {"g": LEAF[1], "G": LEAF[2], "L": LEAF[3], "p": "#8e2a6b", "P": "#c9458f", "W": "#f29bc4", "w": "#fff3e0", "d": "#e0b9b4", "k": PLUM, "b": "#3f8fd6", "r": "#ffd23f"})

# ---------------------------------------------------------------- the name, in thick wooden letters

GLYPHS = {
    "F": ["#########", "#########", "###......", "###......", "#######..", "#######..", "###......", "###......", "###......", "###......", "###......"],
    "a": [".........", ".........", ".........", ".######..", ".#######.", ".....###.", ".#######.", "########.", "###..###.", "########.", ".####.##."],
    "r": ["........", "........", "........", "###.###.", "#######.", "#######.", "###.....", "###.....", "###.....", "###.....", "###....."],
    "m": [".............", ".............", ".............", "###.###.###..", "############.", "#############", "###..###..###", "###..###..###", "###..###..###", "###..###..###", "###..###..###"],
    "L": ["###......", "###......", "###......", "###......", "###......", "###......", "###......", "###......", "###......", "#########", "#########"],
    "i": ["###", "###", "...", "###", "###", "###", "###", "###", "###", "###", "###"],
    "n": [".........", ".........", ".........", "###.###..", "########.", "#########", "###...###", "###...###", "###...###", "###...###", "###...###"],
    "k": ["###......", "###......", "###......", "###..###.", "###.###..", "######...", "#####....", "######...", "###.###..", "###..###.", "###...###"],
}


def draw_logo():
    width = sum(len(GLYPHS[letter][0]) + 2 for letter in "FarmLink") * 2 + 8
    face, _ = new(width, 26)
    x = 3
    for letter in "FarmLink":
        rows = GLYPHS[letter]
        for y, row in enumerate(rows):
            for i, mark in enumerate(row):
                if mark == "#":
                    for dx in range(2):
                        for dy in range(2):
                            face.putpixel((x + i * 2 + dx, 2 + y * 2 + dy), (255, 255, 255, 255))
        x += (len(rows[0]) + 2) * 2 - (1 if letter in "rF" else 0)
    dice, solid = random.Random(4), lambda px, py: 0 <= px < face.width and 0 <= py < face.height and face.getpixel((px, py))[3] > 0
    letters, _ = new(face.width, face.height)
    for y in range(face.height):
        for px in range(face.width):
            if solid(px, y):
                shade = ["#ffe27a", "#ffd257", "#ffbe3b", "#fba526", "#ee8a17", "#dc7b05"][min(5, max(0, (y - 2) // 4))]
                if (y % 6 == 4 and dice.random() < 0.55) or dice.random() < 0.025:
                    shade = "#e08a1c" if y < 14 else "#b9590a"  # the grain of the wood
                if not solid(px, y - 1) or not solid(px - 1, y):
                    shade = "#fff6c2"
                elif not solid(px, y + 1) or not solid(px + 1, y):
                    shade = WOOD
                letters.putpixel((px, y), rgb(shade))
    board = outline(outline(letters, BARK), PLUM)
    logo, _ = new(board.width, board.height + 5)
    shadow = Image.new("RGBA", board.size, rgb(PLUM))
    for depth in (4, 3, 2, 1):
        logo.paste(shadow, (0, depth), board)
    logo.alpha_composite(board)
    return logo.crop(logo.getbbox())


# ---------------------------------------------------------------- people, 16 x 32 like in most farm games

def farmer(hair, shirt, trousers, hat=None):
    rows = """
................
....hhhhhhh.....
...hHHhhhhhh....
..hHHhhhhhhhh...
..hHhhhhhhhhh...
..hhhshhshhhh...
..hhsssssssh....
..hsekssksesh...
...ssksskss.....
...sssssssss....
....sssmsss.....
.....sssss......
...cCCsssCCc....
..cCCCCCCCCCc...
..cCcCCCCCcCc...
..cCcCCCCCcCc...
..cCcCCCCCcCc...
..ss.tTTTt.ss...
.....tTTTt......
.....tTtTt......
.....tTtTt......
.....tTtTt......
.....bb.bb......
....bbb.bbb.....
"""
    colors = {"h": hair[0], "H": hair[1], "s": SKIN, "e": "#fff3e0", "k": PLUM, "m": "#c4633f", "c": shirt[0], "C": shirt[1], "t": trousers[0], "T": trousers[1], "b": "#6b3a22"}
    body = grid(rows, colors)
    if hat:
        draw = ImageDraw.Draw(body)
        draw.rectangle((4, 0, 11, 3), fill=rgb(hat[1]))
        draw.line((4, 0, 11, 0), fill=rgb(hat[2]))
        draw.rectangle((4, 3, 11, 3), fill=rgb("#b5303d"))
        draw.rectangle((1, 4, 14, 5), fill=rgb(hat[1]))
        draw.line((1, 5, 14, 5), fill=rgb(hat[0]))
    return outline(body)


# ---------------------------------------------------------------- things for the inventory, 16 x 16

ITEMS = {
    "computer": ("""
.gggggggggggggg.
.gaaaaaaaaaaaag.
.gacccccccccfag.
.gacffccccccfag.
.gacfccccgccfag.
.gaccccggGgcfag.
.gacgggGGGGgfag.
.gagGGGGGGGGGag.
.gaaaaaaaaaaaag.
.gggggggggggggg.
......wggw......
.....wwggww.....
...gwwwwwwwwg...
...gggggggggg...
""", {"g": GRAY[1], "a": GRAY[2], "w": GRAY[3], "c": "#6cc5f0", "f": "#e6fbff"}),
    "screens": ("""
gggggggggg......
gccccccccg......
gcfcccccclLLLLLl
gccccccccLssssSl
gccGcccccLsyyssl
gcGGGccccLssssSl
gGGGGGGGGLssssSl
gggggggggLsLGssl
...gww...LGGGGGl
..gwwwg..lLLLLLl
............lW..
...........lWWl.
""", {"g": GRAY[1], "w": GRAY[3], "c": "#6cc5f0", "f": "#e6fbff", "L": WOOD, "l": BARK, "s": "#1f4d80", "S": "#2f6da3", "y": "#ffe27a", "W": AMBER}),
    "pad": ("""
................
....ggg..ggg....
..ggwwwggwwwgg..
.gwwwwwwwwwwwwg.
.gwkwwwggwwwywg.
gwkkkwwGgwwbwrwg
gwwkwwwwwwwwgwwg
gwwwwkkwwkkwwwwg
gwwwwkkwwkkwwwwg
gwwwwwwwwwwwwwwg
gwwwwgggggdwwwdg
gwwwgg....ggwwdg
.gwgg......ggdg.
..gg........gg..
""", {"g": GRAY[1], "w": GRAY[4], "d": GRAY[3], "k": GRAY[0], "G": LEAF[2], "y": "#ffd23f", "b": "#3f8fd6", "r": "#e0413c"}),
    "phone": ("""
...gggggggggg...
..gkkkkkkkkkkg..
..gkkkkggkkkkg..
..gccccccccccg..
..gcfccccccccg..
..gcccccccyccg..
..gcccGccyyycg..
..gccGGGccyccg..
..gcGGGGGccccg..
..gGGGGGGGGGGg..
..gccccccccccg..
..gkkkkwwkkkkg..
...gggggggggg...
""", {"g": GRAY[1], "k": GRAY[0], "w": GRAY[3], "c": "#6cc5f0", "f": "#e6fbff", "y": "#ffd23f", "G": LEAF[2]}),
    "router": ("""
...b........b...
..b...b..b...b..
..b..b....b..b..
..b...b..b...b..
...b...kk...b...
.......kk.......
.......kk.......
.......kk.......
.oooooooooooooo.
oAAAAAAAAAAAAAAo
oAaaaaaaaaaaaaao
oaayayaraaaaaaao
oaaaaaaaaaaaaaao
.oooooooooooooo.
..oo........oo..
""", {"b": "#6cc5f0", "k": GRAY[1], "o": BARK, "A": GLOW, "a": AMBER, "y": "#c9ee5f", "r": "#ffe9b0"}),
    "key": ("""
...yyyy.........
..yYYYYy........
.yYw..YYy.......
.yY....Yo.......
.yY....YYyyyyyy.
.yY....YYYYYYYYo
.yYY..YYooYoYYoo
..oYYYYo..o.Yo..
...oooo.....oo..
""", {"y": "#fff0a0", "Y": "#ffc928", "o": "#c97a0c", "w": "#fffbe0"}),
    "chest": ("""
..yYYYYYYYYYYy..
.yYYYYYYYYYYYYy.
.ybbbbbbbbbbbby.
yYbccccccccccbYy
yYbddddddddddbYy
yYbbbbbkkbbbbbYy
ykkkkkkwwkkkkkky
yYbccccwwccccbYy
yYbcccckkccccbYy
yYbddddddddddbYy
yYbccccccccccbYy
yYbddddddddddbYy
.yYYYYYYYYYYYYy.
""", {"y": "#8a4a1a", "Y": "#dc7b05", "b": "#853605", "c": "#f9a448", "d": "#c16b1b", "k": PLUM, "w": "#ffd257"}),
    "home": ("""
.......rr.......
......rRRr......
.....rRRRRr.....
....rRRRRRRr....
...rRRRRRRRRr...
..rRRRRRRRRRRr..
.rRRRRRRRRRRRRr.
...pPpPpPpPpP...
...pPwwPddDpP...
...pPwwPdDDpP...
...pPpPPdDDpP...
...pPpPPdDDpP...
...pPpPPdDDpP...
""", {"r": "#7d090b", "R": "#d9512a", "p": "#e58d34", "P": "#f9a448", "w": "#7fb0ea", "d": "#743118", "D": "#a8541c"}),
    "letter": ("""
.wwwwwwwwwwwwww.
wsWWWWWWWWWWWWsw
wWsWWWWWWWWWWsWw
wWWsWWWWWWWWsWWw
wWWWsWWWWWWsWWWw
wWWWWssrrssWWWWw
wWWWsWrrrrWsWWWw
wWWsWWrrrrWWsWWw
wWsWWWWrrWWWWsWw
wsWWWWWWWWWWWWsw
.wwwwwwwwwwwwww.
""", {"w": "#d9b48a", "W": "#fff6e0", "s": "#d9b48a", "r": "#d92b2b"}),
    "chicken": ("""
.......rr.......
......rrrr......
.....wwwwww.....
....wwwwwwww....
....wkwwwwww....
...yywwwwwwww...
....rwwwwwwwwww.
....rwwwwwwwwwww
.....wwwwwwdwwww
....wwwwdwwwdwww
....wwwwwddddww.
....dwwwwwwwwwd.
.....dwwwwwwdd..
......dddddd....
.......y..y.....
......yy.yy.....
""", {"w": "#fffaf0", "d": "#dcc3bd", "k": PLUM, "r": "#e0413c", "y": "#ffb02e"}),
}

def ground_tiles():
    """The soil behind the page and the grass that hangs over it, for one season."""
    found = {}
    for season, colors in scene.SEASONS.items():
        dice, dark = random.Random(9), {"spring": "#8a4a1e", "summer": "#824418", "fall": "#7a3a22", "winter": "#8fb8dc"}[season]
        light, deep = {"winter": ("#a5cbe8", "#7aa6d0")}.get(season, ("#9c5826", "#6f3816"))
        soil, draw = new(64, 64)
        draw.rectangle((0, 0, 63, 63), fill=rgb(dark))
        for _ in range(90):
            x, y, wide = dice.randrange(64), dice.randrange(64), dice.randrange(2, 6)
            for i in range(wide):
                soil.putpixel(((x + i) % 64, y), rgb(light))
                soil.putpixel(((x + i + 1) % 64, (y + 1) % 64), rgb(deep))
        for _ in range(4):
            x, y = dice.randrange(58), dice.randrange(58)
            soil.alpha_composite(grid(".st.\nsstd\nsddd", {"s": "#937966", "t": "#b8a284", "d": "#58474e"}), (x, y))
        edge, _ = new(64, 14)
        shades = colors["grass"]
        for x in range(64):
            depth = 7 + [1, 3, 5, 2, 0, 3, 4, 1][x % 8] + dice.randrange(2)
            for y in range(min(14, depth + 1)):
                edge.putpixel((x, y), rgb(shades[0] if y == depth else shades[1] if y >= depth - 2 else shades[dice.choice((1, 2, 2, 2, 3, 3, 4))]))
        found |= {f"soil-{season}": soil, f"edge-{season}": edge}
    return found


def mailbox():
    return outline(grid("""
...bbbbbbbb...
..bBBBBBBBBb..
.bBBBBBBBBBBbr
.bBBBBBBBBBBrr
.bkkkkBBBBBBbr
.bkwwkBBBBBBb.
.bkwwkBBBBBBb.
.bbbbbbbbbbbb.
.....wWWd.....
.....wWWd.....
.....wWWd.....
.....wWWd.....
.....wWWd.....
.....wWWd.....
""", {"b": "#2f6da3", "B": "#58a6d8", "k": PLUM, "w": "#efc08a", "W": "#c98a58", "d": "#8a4f34", "r": "#e0413c"}))


def frames():
    """Wooden frames that CSS stretches around boxes of any size: the outer pixels stay as they are."""
    def frame(size, lines, paper, corner=1):
        image, draw = new(size, size)
        for i, line in enumerate(lines + [paper]):
            draw.rectangle((i, i, size - 1 - i, size - 1 - i), fill=rgb(line))
        for x, y in ((0, 0), (size - 1, 0), (0, size - 1), (size - 1, size - 1)):
            image.putpixel((x, y), (0, 0, 0, 0))
        return image

    panel = frame(24, ["#5b2b2a", BARK, AMBER, GLOW, WOOD, BARK], PAPER)
    draw = ImageDraw.Draw(panel)
    draw.line((6, 6, 17, 6), fill=rgb("#d79f6f"))  # the shadow of the frame on the paper
    draw.line((6, 6, 6, 17), fill=rgb("#d79f6f"))
    for x in (1, 18):  # knots on the corners
        for y in (1, 18):
            draw.rectangle((x, y, x + 4, y + 4), fill=rgb(BARK))
            draw.rectangle((x + 1, y + 1, x + 3, y + 3), fill=rgb(GLOW))
            draw.rectangle((x + 1, y + 1, x + 2, y + 2), fill=rgb("#ffd257"))
    slot, draw = new(12, 12)  # an inventory slot looks pressed in
    draw.rectangle((0, 0, 11, 11), fill=rgb("#d68f54"))
    draw.rectangle((1, 1, 11, 11), fill=rgb("#ffe0a0"))
    draw.rectangle((1, 1, 10, 10), fill=rgb("#ffc677"))
    sign = frame(12, ["#5b2b2a", AMBER, GLOW, WOOD], "#ffc576")
    lit = frame(12, ["#5b2b2a", GLOW, "#ffd257", AMBER], "#ffe9b0")
    tab, draw = new(12, 12)  # the toolbar's slots
    draw.rectangle((0, 0, 11, 11), fill=rgb("#dc7b05"))
    draw.rectangle((1, 1, 10, 10), fill=rgb("#ffd9a0"))
    draw.rectangle((2, 2, 10, 10), fill=rgb("#fdbc6e"))
    bar = frame(12, ["#5b2b2a", AMBER, GLOW, WOOD], "#3b1a2c")
    note = frame(12, ["#8a5a3c", "#fff3d6"], "#ffeecb")
    return {"frame": panel, "slot": slot, "sign": sign, "sign-lit": lit, "note": note, "tool": tab, "bar": bar}


def stars():
    dice, (image, _) = random.Random(12), new(128, 96)
    for _ in range(26):
        x, y = dice.randrange(2, 126), dice.randrange(2, 94)
        image.putpixel((x, y), rgb(dice.choice(["#fff6c2", "#a9d7ff", "#ffffff"])))
        if dice.random() < 0.25:
            for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0)):
                image.putpixel((x + dx, y + dy), rgb("#6d8fc9"))
    return image


def cloud(blobs, width, height):
    image, draw = new(width, height)
    for x, y, r in blobs:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=rgb("#ffffff"))
    draw.rectangle((0, height - 3, width, height), fill=(0, 0, 0, 0))
    for y in range(height):
        for x in range(width):
            if image.getpixel((x, y))[3]:
                low = y / height + (0.06 if (x + y) % 2 else -0.06)
                image.putpixel((x, y), rgb("#ffffff" if low < 0.5 else "#dff1fb" if low < 0.72 else "#b4d9ee"))
    return image


def in_the_air():
    """What drifts through each season: petals, seeds, leaves, snow. Fits together on all sides."""
    shapes = {"spring": (["aab", ".bb"], [("#ffc0dc", "#ff8fc0"), ("#fff3f8", "#ffc0dc")], 15), "summer": ([".a.", "aba", ".a."], [("#ffffff", "#ffe9a0")], 8),
              "fall": ([".aa.", "aabb", ".bba", "b..."], [("#fdbf2e", "#e0701a"), ("#f07a2a", "#b8341a")], 14), "winter": ([".a.", "aba", ".a."], [("#ffffff", "#ffffff"), ("#e6f8ff", "#ffffff")], 30)}
    found = {}
    for season, (rows, shades, many) in shapes.items():
        dice, (image, _) = random.Random(5), new(128, 128)
        for i in range(many):
            x, y, (a, b) = dice.randrange(128), dice.randrange(128), dice.choice(shades)
            for dy, row in enumerate(["a"] if season == "winter" and i % 3 else rows[::dice.choice((1, -1))]):
                for dx, letter in enumerate(row):
                    if letter != ".":
                        image.putpixel(((x + dx) % 128, (y + dy) % 128), rgb(a if letter == "a" else b))
        found[f"air-{season}"] = image
    return found


def clock():
    """The clock: a round piece of sky, and three plates for the day, the weather and the time."""
    image, draw = new(76, 58)
    for grow, shade in ((0, "#5b2b2a"), (1, AMBER), (2, GLOW), (3, WOOD)):  # round part
        draw.ellipse((grow, 2 + grow, 53 - grow, 55 - grow), fill=rgb(shade))
    sky = ["#26305e", "#3f4a86", "#6a78b8", "#9bb0e6", "#96d5ff", "#bff2ff", "#d8faff"]
    for y in range(58):
        for x in range(28):
            if (x - 26.5) ** 2 + (y - 28.5) ** 2 < 22.6 ** 2:
                image.putpixel((x, y), rgb(sky[max(0, min(6, 6 - int((y - 5 + (x + y) % 2) / 7)))]))
    for x, y in ((20, 45), (24, 40), (15, 41), (22, 49)):
        image.putpixel((x, y), rgb("#fff6c2"))
    draw.rectangle((26, 0, 75, 57), fill=rgb("#5b2b2a"))
    for i, shade in enumerate((AMBER, GLOW, WOOD)):
        draw.rectangle((27 + i, 1 + i, 74 - i, 56 - i), fill=rgb(shade))
    draw.rectangle((30, 4, 71, 53), fill=rgb(AMBER))
    for top, bottom in ((4, 18), (39, 53)):
        draw.rectangle((30, top, 71, bottom), fill=rgb(BARK))
        draw.rectangle((31, top + 1, 70, bottom - 1), fill=rgb("#ffd9a0"))
        draw.rectangle((31, top + 1, 70, top + 1), fill=rgb("#fff0cc"))
        draw.rectangle((31, bottom - 2, 70, bottom - 1), fill=rgb(PAPER))
    for left in (31, 54):
        draw.rectangle((left, 21, left + 16, 36), fill=rgb(BARK))
        draw.rectangle((left + 1, 22, left + 15, 35), fill=rgb("#a1edff"))
    draw.rectangle((49, 25, 52, 32), fill=rgb(GLOW))
    draw.rectangle((50, 26, 51, 31), fill=rgb("#ffd257"))
    return image


def corner_icons():
    """Small pictures for the clock: the weather and the season."""
    flower = lambda petal, middle: {"p": petal, "m": middle, "g": "#1b7900", "l": "#5ab81d"}
    return {
        "season-spring": grid("""
....pp.....
...pppp....
.pppmmppp..
.pppmmppp..
...pppp....
....pp..ll.
.ll..g.ll..
..ll.gll...
...lgg.....
""", flower("#ff8fc8", "#ffe14a")),
        "season-summer": grid("""
...p.p.p...
..ppppppp..
.pppmmmppp.
..pmmmmmp..
.pppmmmppp.
..ppppppp..
...p.g.p...
..ll.g.ll..
...llgll...
""", flower("#ffc928", "#8a4a1a")),
        "season-fall": grid("""
.....a.....
..a.aaa.a..
..aabbbaa..
.aabbcbbaa.
aabbbcbbbaa
..aabcbaa..
.aaaacaaaa.
.....c.....
.....c.....
""", {"a": "#e0501a", "b": "#fdbf2e", "c": "#8a2a14"}),
        "season-winter": grid("""
.....a.....
..a..a..a..
...a.a.a...
....aba....
.aaabbbaaa.
....aba....
...a.a.a...
..a..a..a..
.....a.....
""", {"a": "#ffffff", "b": "#5aa2e4"}),
        "weather-day": grid("""
.....o.....
..o.....o..
....yyy....
...ywwyy...
.o.ywyyy.o.
...yyyyy...
....yyy....
..o.....o..
.....o.....
""", {"o": "#fa9305", "y": "#ffd23f", "w": "#fff8c8"}),
        "weather-night": grid("""
....www....
..wwwa..s..
.wwwa......
.www.....s.
.www.......
.wwwa...a..
..wwwaaww..
....www....
...........
""", {"w": "#f3f6ff", "a": "#a9b8e8", "s": "#fff6c2"}),
        "sun": grid(".yy.\nyway\nyyay\n.yy.".replace("a", "y"), {"y": "#ffd23f", "w": "#fff8c8"}),
        "tick": grid("""
..........gg
.........gGg
........gGg.
.gg....gGg..
gGGg..gGg...
.gGGggGg....
..gGGGg.....
...gGg......
....g.......
""", {"g": "#0b4a14", "G": "#34ab00"}),
        "moon": grid(".ww.\nwwa.\nwaa.\n.ww.", {"w": "#f3f6ff", "a": "#a9b8e8"}),
    }


def portrait():
    """Clover, the chicken who explains things in the dialogue box, 60 x 60."""
    image, draw = new(60, 60)
    line, white, cream, shade, deep = "#4a170e", "#fffdf4", "#f6e6d0", "#e0bfae", "#b98a86"
    for box in ((20, 0, 30, 14), (28, 1, 37, 14), (14, 5, 23, 16)):  # comb
        draw.ellipse(box, fill=rgb(line))
        draw.ellipse((box[0] + 1, box[1] + 1, box[2] - 1, box[3] - 1), fill=rgb("#d92b2b"))
        draw.ellipse((box[0] + 2, box[1] + 2, box[0] + 5, box[1] + 6), fill=rgb("#ff7a5c"))
    draw.ellipse((3, 32, 57, 84), fill=rgb(line))  # body
    draw.ellipse((4, 33, 56, 84), fill=rgb(cream))
    draw.ellipse((9, 9, 47, 48), fill=rgb(line))  # head
    draw.ellipse((10, 10, 46, 47), fill=rgb(cream))
    draw.rectangle((11, 30, 46, 46), fill=rgb(cream))
    draw.ellipse((12, 11, 41, 38), fill=rgb(white))
    for x in range(60):  # shade on the right and below the head, in small feathers
        for y in range(8, 60):
            if image.getpixel((x, y)) in (rgb(cream), rgb(white)):
                far = x + (y * 3) % 5 + (3 if y % 4 == 0 else 0)
                if far > 45 and y < 44 or far > 53:
                    image.putpixel((x, y), rgb(shade))
                elif 46 <= y + (x * 5) % 7 // 2 <= 50 and 12 < x < 46:
                    image.putpixel((x, y), rgb(shade if (x + y) % 5 else deep))
    for x, y in ((14, 53), (24, 56), (33, 53), (43, 56), (19, 58), (38, 58), (48, 52)):  # feathers on the chest
        draw.line((x, y, x + 2, y + 2), fill=rgb(shade))
        draw.line((x + 2, y + 2, x + 4, y), fill=rgb(shade))
    for x in (14, 34):  # eyes
        draw.rectangle((x, 22, x + 5, 30), fill=rgb(line))
        draw.rectangle((x + 1, 21, x + 4, 31), fill=rgb(line))
        draw.rectangle((x + 1, 26, x + 4, 29), fill=rgb("#7a3a1c"))
        draw.rectangle((x + 1, 22, x + 2, 24), fill=rgb("#ffffff"))
        draw.point((x + 4, 29), fill=rgb("#ffd9a0"))
    for x in (10, 38):  # cheeks
        draw.rectangle((x, 32, x + 5, 34), fill=rgb("#ffb0a0"))
        draw.line((x + 1, 35, x + 4, 35), fill=rgb("#ffc8b4"))
    draw.polygon([(20, 30), (33, 30), (30, 38), (26, 40), (23, 38)], fill=rgb(line))  # beak
    draw.polygon([(21, 31), (32, 31), (29, 36), (24, 36)], fill=rgb("#ffb02e"))
    draw.line((23, 31, 28, 31), fill=rgb("#ffe08a"))
    draw.polygon([(24, 37), (29, 37), (27, 39)], fill=rgb("#e0701a"))
    draw.rectangle((24, 41, 29, 45), fill=rgb("#d92b2b"))
    draw.line((24, 41, 24, 44), fill=rgb("#ff7a5c"))
    return image


EVERYBODY = ("farmer1", 300, 92), ("farmer2", 328, 92), ("chicken", 356, 98), ("chicken", 272, 104)


def everybody(picture, pictures, left=0, top=0, people=EVERYBODY):
    """Put the two farmers and the chickens on a picture of the farm."""
    for name, x, floor in people:
        scene.shadow(picture, x - left, scene.SKY + floor - top - 1, 14, 5)
        picture.alpha_composite(pictures[name], (x - pictures[name].width // 2 - left, scene.SKY + floor - pictures[name].height - top))
    return picture


def share(farm, pictures):
    """The picture that chats show next to a link to the website, 1200 x 630."""
    image = everybody(farm.crop((120, 30, 520, 240)), pictures, 120, 30)
    logo = pictures["logo"]
    image.alpha_composite(logo, ((400 - logo.width) // 2, 14))
    return image.resize((1200, 630), Image.NEAREST)


def poster(farm, pictures):
    """The picture for the game in Moonlight's list, 600 x 900."""
    image, draw = new(200, 300)
    top = 30
    draw.rectangle((0, 0, 200, top), fill=farm.getpixel((0, 0)))
    image.alpha_composite(farm.crop((150, 0, 350, scene.HEIGHT)), (0, top))
    everybody(image, pictures, 150, -top)
    image.alpha_composite(pictures["cloud1"], (8, 60))
    image.alpha_composite(pictures["logo"], ((200 - pictures["logo"].width) // 2, 22))
    return image.resize((600, 900), Image.NEAREST)


def smoke():
    image, draw = new(9, 9)
    draw.ellipse((0, 1, 7, 8), fill=rgb("#ffffff", 190))
    draw.ellipse((3, 0, 8, 5), fill=rgb("#ffffff", 190))
    return image


def main():
    for folder in (IMG, APP, PHONE):
        folder.mkdir(parents=True, exist_ok=True)
        for old in folder.glob("*.png"):
            old.unlink()
    (APP.parent / "Sunshine").mkdir(exist_ok=True)
    pictures = {
        "logo": draw_logo(), "mark": outline(TURNIP), "mailbox": mailbox(),
        "farmer1": farmer(["#5b2b1f", "#8a4a2a"], ["#28508f", "#3f7fc4"], ["#3b3a63", "#565a91"], hat=["#b9772a", "#e8b04a", "#ffd97a"]),
        "farmer2": farmer(["#c2571f", "#ef8a3a"], ["#1b6b38", "#3a9a35"], ["#6b3a28", "#94553a"]),
        "cloud1": cloud([(16, 20, 12), (32, 14, 14), (50, 17, 13), (64, 23, 9)], 74, 30), "cloud2": cloud([(10, 14, 8), (22, 10, 10), (34, 15, 8)], 44, 22),
        **ground_tiles(), **frames(), **in_the_air(), **corner_icons(), "stars": stars(), "clock": clock(), "portrait": portrait(), "smoke": smoke(),
        **{name: outline(grid(rows, colors)) for name, (rows, colors) in ITEMS.items()},
    }
    farms = {season: scene.farm(season, pictures) for season in scene.SEASONS}
    pictures |= {f"farm-{season}": picture for season, (picture, _) in farms.items()} | {"farm-lit": farms["spring"][1]}
    pictures |= {f"sky-{season}": scene.sky(colors) for season, colors in scene.SEASONS.items()}
    farms = {season: (scene.with_sky(season, picture), lights) for season, (picture, lights) in farms.items()}
    unused = {"mark", "mailbox"}  # only parts of other pictures
    for name, picture in pictures.items():
        if name not in unused:
            save(picture, IMG / (f"{name}.webp" if name.removeprefix("farm-") in farms else f"{name}.png"))

    left, top, tall = 134, scene.SKY - 60, 132  # the piece of the farm at the top of the app
    for season, (picture, lights) in farms.items():
        people = (("farmer1", 314, 53), ("farmer2", 336, 53), ("chicken", 359, 54))
        save(everybody(picture.crop((left, top, left + 368, top + tall)), pictures, left, top, people), APP / f"farm-{season}.png")
    save(farms["spring"][1].crop((left, top, left + 368, top + tall)), APP / "farm-lit.png")
    for name in ("logo", "slot", "frame", "note", "tick", "home", "screens", "router", "key", "pad", "phone", "letter", *(f"{kind}-{season}" for kind in ("soil", "edge") for season in farms)):
        save(pictures[name], APP / f"{name}.png")

    for name, picture in touch.pictures(new, rgb, grid).items():
        save(picture, PHONE / f"{name}.png")

    icon, _ = new(32, 32)
    mark = pictures["mark"].crop(pictures["mark"].getbbox())
    icon.alpha_composite(mark, ((32 - mark.width) // 2, (32 - mark.height) // 2))
    for folder in (IMG, PHONE):
        icon.resize((256, 256), Image.NEAREST).save(folder / "icon.png", optimize=True)
    icon.resize((256, 256), Image.NEAREST).save(APP.parent / "FarmLink.ico", sizes=[(size, size) for size in (16, 32, 48, 64, 128, 256)])
    share(farms["spring"][0], pictures).convert("RGB").save(IMG / "share.png", optimize=True)
    poster(farms["spring"][0], pictures).save(APP.parent / "Sunshine/poster.png", optimize=True)

    if (sheet_path := __import__("sys").argv[1:]):  # everything on one page, to look at it
        sheet = Image.new("RGBA", (1500, 1500), rgb("#7ab8d8"))
        x = y = tallest = 0
        for picture in [p for name, p in pictures.items() if p.width < 200]:
            big = picture.resize((picture.width * 3, picture.height * 3), Image.NEAREST)
            if x + big.width > sheet.width:
                x, y, tallest = 0, y + tallest + 9, 0
            sheet.alpha_composite(big, (x, y))
            x, tallest = x + big.width + 9, max(tallest, big.height)
        sheet.save(sheet_path[0])
    print(f"{len(pictures)} pictures, {sum(file.stat().st_size for file in IMG.glob('*.png')) / 1024:.0f} KB")


main()
