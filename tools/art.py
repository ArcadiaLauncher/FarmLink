"""Draw all pixel art for the website and the app. Everything here is FarmLink's own; nothing comes from the game's files.

python tools/art.py     needs Pillow
"""
import random
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).parents[1]
IMG = ROOT / "website" / "img"
PLUM, BARK, WOOD, AMBER, GLOW = "#3b1a2c", "#853605", "#b14e05", "#dc7b05", "#fa9305"
PAPER, CREAM, SKIN = "#fdbc6e", "#ffe9b0", "#f4b183"
LEAF = ["#0f3d34", "#1b6b38", "#3a9a35", "#7ec83a", "#c9ee5f"]
GRAY = ["#2f2b3d", "#5b5a70", "#8f93a6", "#c6cdd6", "#f3f6f5"]


def rgb(color, alpha=255):
    return tuple(int(color[i:i + 2], 16) for i in (1, 3, 5)) + (alpha,)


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


def leaves(width, height, blobs, seed, shades=LEAF, edge=None):
    """A crown of leaves: round clumps, lit from the top left."""
    dice = random.Random(seed)
    image, draw = new(width, height)
    for x, y, r in blobs:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=rgb(shades[1]))
    for x, y, r in blobs:
        for shade, size, shift in ((2, 0.82, 0.14), (3, 0.5, 0.32)):
            for _ in range(int(r * r * 1.1)):
                a, b = dice.gauss(0, 0.45), dice.gauss(0, 0.45)
                if a * a + b * b < 1:
                    px, py = int(x - r * shift + a * r * size), int(y - r * shift + b * r * size)
                    for dx, dy in ((0, 0), (1, 0), (0, 1)):
                        if 0 <= px + dx < width and 0 <= py + dy < height and image.getpixel((px + dx, py + dy))[3]:
                            image.putpixel((px + dx, py + dy), rgb(shades[shade]))
        for _ in range(int(r * 1.3)):
            px, py = int(x - r * 0.4 + dice.gauss(0, r * 0.25)), int(y - r * 0.5 + dice.gauss(0, r * 0.2))
            if 0 <= px < width and 0 <= py < height and image.getpixel((px, py))[3]:
                image.putpixel((px, py), rgb(shades[4]))
    return outline(image, edge or shades[0])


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


# ---------------------------------------------------------------- buildings

def house(width, height, wall, roof, seed, chimney=True, wide_window=True):
    """A farmhouse from the front: shingles, planks, a door, lit windows."""
    dice = random.Random(seed)
    image, draw = new(width, height)
    eaves, floor = int(height * 0.52), height - 8
    if chimney:
        draw.rectangle((width - 24, 2, width - 14, 26), fill=rgb("#8a4a3c"))
        for y in range(4, 26, 4):
            draw.line((width - 24, y, width - 14, y), fill=rgb("#5d2b2c"))
            for x in range(width - 22 + (y // 4 % 2) * 3, width - 14, 6):
                draw.line((x, y, x, y + 3), fill=rgb("#5d2b2c"))
        draw.rectangle((width - 25, 0, width - 13, 3), fill=rgb("#b5b0b8"))
        draw.line((width - 25, 3, width - 13, 3), fill=rgb("#77718a"))
    draw.rectangle((7, eaves - 2, width - 8, floor), fill=rgb(wall[1]))
    for y in range(eaves + 2, floor, 5):  # planks
        draw.line((7, y, width - 8, y), fill=rgb(wall[0]))
        draw.line((7, y + 1, width - 8, y + 1), fill=rgb(wall[2]))
        for _ in range(2):
            x = dice.randrange(10, width - 12)
            draw.line((x, y + 1, x, y + 4), fill=rgb(wall[0]))
    for x in (7, width - 11):  # corner posts
        draw.rectangle((x, eaves - 2, x + 3, floor), fill=rgb(wall[3]))
        draw.line((x, eaves - 2, x, floor), fill=rgb(wall[2]))
    top, rows = 9, (eaves - 6) // 5
    for row in range(rows + 1):  # shingles, each row a bit wider
        y = top + row * 5
        inset = int(16 * (1 - row / rows))
        draw.rectangle((inset, y, width - 1 - inset, y + 5), fill=rgb(roof[1]))
        draw.line((inset, y, width - 1 - inset, y), fill=rgb(roof[2]))
        draw.line((inset, y + 4, width - 1 - inset, y + 4), fill=rgb(roof[0]))
        for x in range(inset + (row % 2) * 4, width - inset, 8):
            draw.line((x, y, x, y + 4), fill=rgb(roof[0]))
            if dice.random() < 0.3:
                draw.rectangle((x + 2, y + 1, x + 5, y + 2), fill=rgb(roof[3]))
    draw.line((14, top - 1, width - 15, top - 1), fill=rgb(roof[3]))
    under = top + (rows + 1) * 5
    draw.rectangle((0, under, width - 1, under + 2), fill=rgb(wall[3]))
    draw.line((0, under, width - 1, under), fill=rgb(wall[2]))
    draw.rectangle((7, under + 3, width - 8, under + 4), fill=rgb(wall[0]))
    door = width // 2 - 8
    draw.rectangle((door - 2, floor - 27, door + 17, floor), fill=rgb(wall[3]))
    draw.rectangle((door, floor - 25, door + 15, floor), fill=rgb("#6b2d1d"))
    for x in (door + 1, door + 6, door + 11):
        draw.rectangle((x, floor - 24, x + 3, floor), fill=rgb("#94421f"))
        draw.line((x, floor - 24, x, floor), fill=rgb("#b9602c"))
    draw.rectangle((door + 12, floor - 13, door + 13, floor - 12), fill=rgb("#ffd257"))
    size = 15 if wide_window else 11
    for x in ((door - 2 + 11) // 2 - size // 2, (door + 17 + width - 11) // 2 - size // 2):
        y = floor - 25
        draw.rectangle((x - 1, y - 1, x + size, y + 14), fill=rgb(wall[3]))
        draw.rectangle((x + 1, y + 1, x + size - 2, y + 11), fill=rgb("#ffd257"))
        draw.rectangle((x + 1, y + 1, x + size - 2, y + 4), fill=rgb("#fff3b8"))
        draw.line((x + size // 2, y + 1, x + size // 2, y + 11), fill=rgb(wall[3]))
        draw.line((x + 1, y + 6, x + size - 2, y + 6), fill=rgb(wall[3]))
        draw.rectangle((x - 2, y + 13, x + size + 1, y + 16), fill=rgb("#94421f"))  # flower box
        for i in range(x - 1, x + size + 1, 2):
            image.putpixel((i, y + 12), rgb(LEAF[3]))
            image.putpixel((i, y + 11), rgb(dice.choice(["#ff6f91", "#ffd23f", "#fff3e0", LEAF[2]])))
    draw.rectangle((door - 5, floor + 1, door + 20, floor + 3), fill=rgb("#c6a27a"))
    draw.line((door - 5, floor + 1, door + 20, floor + 1), fill=rgb("#ecd0a0"))
    draw.rectangle((door - 7, floor + 4, door + 22, floor + 7), fill=rgb("#9c7a5c"))
    draw.line((door - 7, floor + 4, door + 22, floor + 4), fill=rgb("#c6a27a"))
    return outline(image)


def lit_windows(building):
    """Only the bright window panes, which shine through the dark at night."""
    lights = Image.new("RGBA", building.size, (0, 0, 0, 0))
    for y in range(building.height // 2, building.height - 14):
        for x in range(building.width):
            if building.getpixel((x, y)) in (rgb("#ffd257"), rgb("#fff3b8")):
                lights.putpixel((x, y), building.getpixel((x, y)))
    return lights


def tree(seed):
    image, draw = new(56, 78)
    draw.rectangle((24, 44, 32, 74), fill=rgb("#7a4526"))
    draw.rectangle((24, 44, 26, 74), fill=rgb("#a8683a"))
    draw.rectangle((31, 44, 32, 74), fill=rgb("#4d2622"))
    draw.polygon([(24, 68), (19, 75), (37, 75), (32, 68)], fill=rgb("#7a4526"))
    for y in range(50, 72, 6):
        draw.line((27, y, 27 + seed % 3, y + 3), fill=rgb("#4d2622"))
    trunk = outline(image)
    crown = leaves(54, 54, [(27, 16, 14), (14, 27, 12), (40, 27, 12), (27, 32, 15), (18, 40, 9), (37, 40, 9)], seed)
    trunk.alpha_composite(crown, (0, 0))
    return trunk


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
    "letter": ("""
................
.oooooooooooooo.
.owwwwwwwwwwwwo.
.oowwwwwwwwwwoo.
.owowwwwwwwwowo.
.owwowwwwwwowwo.
.owwwowrrwowwwo.
.owwwworrowwwwo.
.owwwowrrwowwwo.
.owwowwwwwwowwo.
.owowwwwwwwwowo.
.oowwwwwwwwwwoo.
.oooooooooooooo.
""", {"o": "#c47a48", "w": "#fff3d6", "r": "#e0413c"}),
    "key": ("""
................
...yyyy.........
..yYYYYy........
.yYy..yYy.......
.yY....Yy.......
.yY....Yyyyyyyy.
.yY....YYYYYYYYy
.yYy..yYyyyyyYYy
..yYYYYy...yYyYy
...yyyy....yY.yY
...........yy.yy
""", {"y": "#c47c10", "Y": "#ffd23f"}),
}

CROPS = ["""
........
........
........
........
...l....
....l.l.
..l.Ll..
....g...
""", """
........
..l...l.
..Ll.lL.
...LgL..
.l..g.l.
.Ll.gLL.
..LLgL..
....g...
""", """
.l..l..l
.Ll.L.lL
..LLLLL.
l.LLgLL.
LLLgggLl
.LLpppL.
..pPPPp.
..pPPPp.
"""]


def tiles():
    dice = random.Random(9)
    grass, draw = new(64, 32)  # seen from above, with tufts and a few flowers
    draw.rectangle((0, 0, 63, 31), fill=rgb("#4fa83a"))
    for _ in range(60):
        x, y = dice.randrange(64), dice.randrange(32)
        for dx, dy, shade in ((0, 0, "#3a9035"), (1, -1, "#6fc342"), (2, 0, "#3a9035")):
            grass.putpixel(((x + dx) % 64, (y + dy) % 32), rgb(shade))
    for _ in range(5):
        x, y, petal = dice.randrange(64), dice.randrange(32), dice.choice(["#ffe9b0", "#ff9fbf", "#a9d7ff"])
        for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0)):
            grass.putpixel(((x + dx) % 64, (y + dy) % 32), rgb(petal))
        grass.putpixel((x, y), rgb("#ffb02e"))

    edge, draw = new(64, 12)  # the grass that hangs over the soil
    draw.rectangle((0, 0, 63, 5), fill=rgb("#4fa83a"))
    for x in range(64):
        depth = 5 + [1, 3, 4, 2, 0, 2, 3, 1][x % 8] + dice.randrange(2)
        for y in range(depth + 1):
            edge.putpixel((x, y), rgb("#4fa83a" if y < depth - 2 else "#3a9035" if y < depth else "#1b5a33"))
        if x % 3 == 0:
            edge.putpixel((x, 1), rgb("#8bd64f"))

    soil, draw = new(64, 32)
    draw.rectangle((0, 0, 63, 31), fill=rgb("#6b3a28"))
    for _ in range(46):
        x, y = dice.randrange(64), dice.randrange(32)
        w = dice.randrange(2, 5)
        for i in range(w):
            soil.putpixel(((x + i) % 64, y), rgb("#7d4830"))
            soil.putpixel(((x + i) % 64, (y + 1) % 32), rgb("#54291f"))
    for _ in range(5):
        x, y = dice.randrange(60), dice.randrange(28)
        for dx, dy, shade in ((0, 0, GRAY[2]), (1, 0, GRAY[3]), (0, 1, GRAY[1]), (1, 1, GRAY[2]), (2, 1, GRAY[1])):
            soil.putpixel((x + dx, y + dy), rgb(shade))

    fence, draw = new(32, 22)
    for y in (6, 14):
        draw.rectangle((0, y, 31, y + 3), fill=rgb("#b9774a"))
        draw.line((0, y, 31, y), fill=rgb("#e0a870"))
        draw.line((0, y + 3, 31, y + 3), fill=rgb("#6b3a28"))
    draw.rectangle((11, 0, 18, 21), fill=rgb(PLUM))
    draw.rectangle((12, 1, 17, 21), fill=rgb("#c98a58"))
    draw.rectangle((12, 1, 13, 21), fill=rgb("#efc08a"))
    draw.rectangle((17, 2, 17, 21), fill=rgb("#8a4f34"))

    row, _ = new(96, 14)  # a bed of crops, from a seedling to a turnip
    for i in range(8):
        stage = min(2, i // 2 if i < 6 else 2)
        plant = grid(CROPS[stage], {"l": LEAF[3], "L": LEAF[2], "g": LEAF[1], "p": "#8e2a6b", "P": "#c9458f"})
        row.alpha_composite(outline(plant, LEAF[0]), (i * 12 + 1, 4))
    return {"grass": grass, "edge": edge, "soil": soil, "fence": fence, "crops": row}


def hills(colors, seed, height, waves):
    """A strip of hills that repeats without a seam."""
    import math
    dice, width = random.Random(seed), 256
    image, _ = new(width, height)
    for x in range(width):
        top = int(height * 0.45 - sum(a * math.sin(2 * math.pi * (x * n / width) + p) for n, a, p in waves))
        for y in range(max(0, top), height):
            depth = y - top
            shade = colors[0] if depth < 2 else colors[1] if depth < 9 + (x * 7 + y * 3) % 4 else colors[2]
            image.putpixel((x, y), rgb(shade))
        if dice.random() < 0.5 and top > 1:
            image.putpixel((x, top - 1), rgb(colors[1]))
    return image


def woods():
    """A row of fir trees that repeats without a seam."""
    dice, (image, _) = random.Random(21), new(256, 46)
    shades = ["#0d3339", "#14514a", "#1e6b4e", "#3a8f55"]
    for x in sorted((dice.randrange(256) for _ in range(34)), key=lambda _: dice.random()):
        tall, wide = dice.randrange(22, 40), dice.randrange(6, 9)
        for y in range(tall):
            layer = (y % 9) / 9
            half = int(wide * (y / tall) * 0.75 + layer * 3.2) if y > 1 else 0
            for dx in range(-half, half + 1):
                shade = shades[0] if abs(dx) == half or y % 9 == 8 else shades[2] if dx < 0 else shades[1]
                if dx < -half * 0.3 and y % 9 in (4, 5):
                    shade = shades[3]
                image.putpixel(((x + dx) % 256, 45 - tall + y + 1), rgb(shade))
    return image


def cloud(seed, blobs, width, height):
    image, draw = new(width, height)
    for x, y, r in blobs:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=rgb("#ffffff"))
    draw.rectangle((0, height - 3, width, height), fill=(0, 0, 0, 0))
    dice = random.Random(seed)
    for y in range(height):
        for x in range(width):
            if image.getpixel((x, y))[3]:
                low = y / height + (0.06 if (x + y) % 2 else -0.06)
                image.putpixel((x, y), rgb("#ffffff" if low < 0.5 else "#dff1fb" if low < 0.72 else "#a9d3ea"))
    return image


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
    note = frame(12, ["#8a5a3c", "#fff3d6"], "#ffeecb")
    return {"frame": panel, "slot": slot, "sign": sign, "sign-lit": lit, "note": note}


def stars():
    dice, (image, _) = random.Random(12), new(128, 96)
    for _ in range(26):
        x, y = dice.randrange(2, 126), dice.randrange(2, 94)
        image.putpixel((x, y), rgb(dice.choice(["#fff6c2", "#a9d7ff", "#ffffff"])))
        if dice.random() < 0.25:
            for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0)):
                image.putpixel((x + dx, y + dy), rgb("#6d8fc9"))
    return image


def dial(night):
    """The sun or the moon on the clock."""
    image, draw = new(17, 17)
    draw.ellipse((3, 3, 13, 13), fill=rgb("#cdd9f2" if night else "#ffd23f"))
    draw.ellipse((4, 4, 10, 10), fill=rgb("#f3f6ff" if night else "#fff3a0"))
    if night:
        draw.ellipse((7, 1, 16, 10), fill=(0, 0, 0, 0))
    else:
        for x, y in ((8, 0), (8, 16), (0, 8), (16, 8), (2, 2), (14, 2), (2, 14), (14, 14)):
            image.putpixel((x, y), rgb(GLOW))
    return image


def share(pictures):
    """The picture that chats show next to a link to the website, 1200 x 630."""
    image, draw = new(400, 210)
    for y in range(210):
        draw.line((0, y, 400, y), fill=rgb(["#2f6da3", "#4b93c4", "#74b8dc", "#a5d8ea", "#d5eeee"][min(4, y // 26)]))
    for name, x, y in (("cloud1", 24, 30), ("cloud2", 330, 24), ("hills-far", 0, 76), ("hills-far", 256, 76), ("woods", 0, 116), ("woods", 256, 116), ("hills", 0, 112), ("hills", 256, 112)):
        image.alpha_composite(pictures[name], (x, y))
    for x in range(0, 400, 64):
        for y in (160, 192):
            image.alpha_composite(pictures["grass"], (x, y)) if y + 32 <= 210 else image.alpha_composite(pictures["grass"].crop((0, 0, 64, 210 - y)), (x, y))
    for name, x, y in (("house", 40, 92), ("cabin", 268, 102), ("tree1", 0, 104), ("tree2", 344, 104), ("farmer1", 176, 158), ("farmer2", 204, 158), ("mailbox", 150, 160)):
        image.alpha_composite(pictures[name], (x, y))
    logo = pictures["logo"]
    image.alpha_composite(logo, ((400 - logo.width) // 2, 34))
    return image.resize((1200, 630), Image.NEAREST)


def poster(pictures):
    """The picture for the game in Moonlight's list, 600 x 900."""
    image, draw = new(200, 300)
    for y in range(300):
        draw.line((0, y, 200, y), fill=rgb(["#2f6da3", "#4b93c4", "#74b8dc", "#a5d8ea", "#d5eeee"][min(4, y // 34)]))
    image.alpha_composite(pictures["cloud1"], (10, 62))
    image.alpha_composite(pictures["cloud2"], (142, 84))
    image.alpha_composite(pictures["hills-far"], (0, 105))
    image.alpha_composite(pictures["hills"], (0, 140))
    draw.rectangle((0, 196, 200, 300), fill=rgb("#4fa83a"))
    for x in range(0, 200, 64):
        for y in range(200, 300, 32):
            image.alpha_composite(pictures["grass"], (x, y))
    image.alpha_composite(pictures["house"], (47, 138))
    image.alpha_composite(pictures["tree1"], (-14, 146))
    image.alpha_composite(pictures["tree2"], (158, 150))
    image.alpha_composite(pictures["farmer1"], (78, 226))
    image.alpha_composite(pictures["farmer2"], (106, 226))
    image.alpha_composite(pictures["logo"], ((200 - pictures["logo"].width) // 2, 18))
    return image.resize((600, 900), Image.NEAREST)


def main():
    IMG.mkdir(parents=True, exist_ok=True)
    (ROOT / "src/FarmLink.Starter/Sunshine").mkdir(exist_ok=True)
    pictures = {
        "logo": draw_logo(), "mark": outline(TURNIP), "mailbox": mailbox(),
        "house": house(104, 84, ["#8c5332", "#c98a58", "#e8b27c", "#6b3324"], ["#5d1f33", "#a23a3f", "#cf5b48", "#ee8a5f"], 3),
        "cabin": house(84, 74, ["#5f6f86", "#93a9bd", "#bed0da", "#3c4560"], ["#1c3f5e", "#2f6f92", "#4b9ab3", "#7cc4cb"], 8, wide_window=False),
        "tree1": tree(3), "tree2": tree(14),
        "farmer1": farmer(["#5b2b1f", "#8a4a2a"], ["#28508f", "#3f7fc4"], ["#3b3a63", "#565a91"], hat=["#b9772a", "#e8b04a", "#ffd97a"]),
        "farmer2": farmer(["#c2571f", "#ef8a3a"], ["#1b6b38", "#3a9a35"], ["#6b3a28", "#94553a"]),
        "bush": leaves(34, 22, [(9, 13, 8), (18, 9, 8), (26, 13, 7)], 5),
        "hills-far": hills(["#8fc7c9", "#6aa9b8", "#5b98ad"], 1, 70, [(1, 10, 0.4), (2, 8, 1.7), (5, 3, 0.2)]),
        "hills": hills(["#9ad46a", "#58ab55", "#3f8f52"], 2, 60, [(1, 7, 2.6), (3, 6, 0.9), (4, 3, 2.2)]),
        "woods": woods(),
        "cloud1": cloud(1, [(16, 20, 12), (32, 14, 14), (50, 17, 13), (64, 23, 9)], 74, 30),
        "cloud2": cloud(2, [(10, 14, 8), (22, 10, 10), (34, 15, 8)], 44, 22),
        **tiles(), **frames(), "stars": stars(), "sun": dial(False), "moon": dial(True),
        **{name: outline(grid(rows, colors)) for name, (rows, colors) in ITEMS.items()},
    }
    pictures |= {f"{name}-lit": lit_windows(pictures[name]) for name in ("house", "cabin")}
    for name, picture in pictures.items():
        picture.save(IMG / f"{name}.png", optimize=True)

    icon, _ = new(32, 32)
    mark = pictures["mark"].crop(pictures["mark"].getbbox())
    icon.alpha_composite(mark, ((32 - mark.width) // 2, (32 - mark.height) // 2))
    icon.resize((256, 256), Image.NEAREST).save(IMG / "icon.png", optimize=True)
    icon.resize((256, 256), Image.NEAREST).save(ROOT / "src/FarmLink.Starter/FarmLink.ico", sizes=[(size, size) for size in (16, 32, 48, 64, 128, 256)])
    share(pictures).convert("RGB").save(IMG / "share.png", optimize=True)
    poster(pictures).save(ROOT / "src/FarmLink.Starter/Sunshine/poster.png", optimize=True)

    if (sheet_path := __import__("sys").argv[1:]):  # everything on one page, to look at it
        sheet = Image.new("RGBA", (1500, 1250), rgb("#7ab8d8"))
        x = y = tallest = 0
        for picture in pictures.values():
            big = picture.resize((picture.width * 3, picture.height * 3), Image.NEAREST)
            if x + big.width > sheet.width:
                x, y, tallest = 0, y + tallest + 9, 0
            sheet.alpha_composite(big, (x, y))
            x, tallest = x + big.width + 9, max(tallest, big.height)
        sheet.save(sheet_path[0])
    print(f"{len(pictures)} pictures, {sum((IMG / f'{name}.png').stat().st_size for name in pictures) / 1024:.0f} KB")


main()
