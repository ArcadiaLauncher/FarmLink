"""Paints the farm at the top of the website and of the app, once for each season. art.py uses it."""
import math
import random

from PIL import Image, ImageDraw

WIDTH, SKY, GROUND = 640, 122, 150  # the ground is seen from above, the sky and the mountains from the front
HEIGHT = SKY + GROUND
LINE = "#4a170e"

# grass: dark edge, shadow, middle, light, tip / soil: shadow, dark, middle, light, stones / leaves: line, dark, middle, light, tip
SEASONS = {
    "spring": dict(grass=["#2b5a45", "#328530", "#44a318", "#5ab81d", "#7ed32c"], soil=["#c98622", "#e09c1d", "#ebab22", "#f7b72c", "#fbd267"],
                   leaves=["#04260f", "#0b4a14", "#1b7900", "#34ab00", "#7be01a"], fir=["#0c302a", "#114534", "#1b7049", "#29a157"],
                   flowers=["#ff9fd0", "#fff3e0", "#ffe14a"], sky=["#3a7fd0", "#5aa2e4", "#86c3f1", "#b5e0f8", "#e2f6fa"], hill=["#7fb8d6", "#5f9cc6", "#4f86b4"], near=["#6cc04a", "#3f9a4a", "#2c7a4c"]),
    "summer": dict(grass=["#17503a", "#1f7a2c", "#2f9a1c", "#48b41c", "#86d62e"], soil=["#c07a1c", "#d89422", "#e6a62c", "#f3b53a", "#f9d27a"],
                   leaves=["#03240f", "#0a4413", "#14690a", "#2b9606", "#62c814"], fir=["#0a2b2a", "#0f4034", "#196645", "#259452"],
                   flowers=["#ffcf2e", "#ff7a3c", "#5ab4ff"], sky=["#1f74d4", "#3f97ea", "#6fbdf6", "#a4defb", "#dcf6fb"], hill=["#6fb2dc", "#4f94cc", "#3f7cb8"], near=["#57b43a", "#2f8f40", "#1f7044"]),
    "fall": dict(grass=["#963a21", "#bf5a30", "#e07a35", "#f2933a", "#fbb540"], soil=["#a85c30", "#c37238", "#d88643", "#e59a52", "#f3bd7c"],
                 leaves=["#4a0f14", "#8f2414", "#c9431a", "#ee7a1e", "#fdbf2e"], fir=["#1a2f2a", "#274534", "#3f6b3e", "#6f9a44"],
                 flowers=["#992155", "#fdd32e", "#fff0c8"], sky=["#5b74b8", "#8f97cc", "#c8b4cf", "#f0cdb8", "#fbe6c4"], hill=["#c79aa8", "#a97c98", "#8c6688"], near=["#e08a3a", "#b8602f", "#8c442e"]),
    "winter": dict(grass=["#6ebcfb", "#9edcff", "#e9fbff", "#ffffff", "#ffffff"], soil=["#84c9f4", "#aee6fb", "#c7f6ff", "#dcfcff", "#ffffff"],
                   leaves=["#3f5f8c", "#7fa9d0", "#b9dcf2", "#e6f8ff", "#ffffff"], fir=["#123a44", "#1c5550", "#3f8a78", "#eefcff"],
                   flowers=["#c4e8ff", "#a9c8ff", "#ffffff"], sky=["#4a78b8", "#6f9fd2", "#9cc6e6", "#c9e4f2", "#f0fafc"], hill=["#d6ebf8", "#a8cbe6", "#8bb2d6"], near=["#f4fcff", "#c3e2f4", "#9cc8e6"]),
}
WOOD = ["#4a170e", "#743118", "#964a13", "#c16b1b", "#e58d34", "#f9a448", "#ffca7a"]
ROOF = ["#5a0a16", "#8a1512", "#b73c19", "#d9512a", "#f58a4a"]
TEAL = ["#0f2f45", "#15506a", "#1f7a8c", "#3aa5a8", "#86dccb"]
STONE = ["#3b3040", "#58474e", "#746161", "#937966", "#b8a284"]
SNOW = ["#8cc4ee", "#d3f0fd", "#ffffff"]


def rgb(color, alpha=255):
    return tuple(int(color[i:i + 2], 16) for i in (1, 3, 5)) + (alpha,)


def new(width, height):
    image = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    return image, ImageDraw.Draw(image)


def outline(image, color=LINE):
    big, _ = new(image.width + 2, image.height + 2)
    filled = image.getchannel("A").load()
    solid = lambda x, y: 0 <= x < image.width and 0 <= y < image.height and filled[x, y] > 0
    for y in range(big.height):
        for x in range(big.width):
            if not solid(x - 1, y - 1) and any(solid(x - 1 + dx, y - 1 + dy) for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0))):
                big.putpixel((x, y), rgb(color))
    big.alpha_composite(image, (1, 1))
    return big


def shadow(image, x, y, width, height, strength=70):
    """A soft oval on the ground below a thing."""
    dark, draw = new(image.width, image.height)
    draw.ellipse((x - width / 2, y - height / 2, x + width / 2, y + height / 2), fill=(20, 10, 60, strength))
    image.alpha_composite(dark)


# ---------------------------------------------------------------- the ground

def is_soil(x, y):
    """Where the grass has worn away: a yard in front of the houses, a road through the farm, and the field."""
    wobble = 3 * math.sin(x / 9) + 2 * math.sin(x / 4.3 + 1) + 1.5 * math.sin(y / 5)
    yard = ((x - 300) / 215) ** 2 + ((y - 84) / 34) ** 2 < 1 + wobble / 34
    road = abs(y - 92 - 5 * math.sin(2 * math.pi * x / WIDTH * 2)) < 11 + wobble * 0.6
    return yard or road


def ground(colors, seed):
    dice = random.Random(seed)
    image, _ = new(WIDTH, GROUND)
    put = image.putpixel
    grass, soil = [[rgb(c) for c in colors[name]] for name in ("grass", "soil")]
    bare = [[is_soil(x, y) for x in range(WIDTH)] for y in range(GROUND)]
    for y in range(GROUND):
        for x in range(WIDTH):
            put((x, y), soil[2] if bare[y][x] else grass[2])
    for _ in range(2600):  # soft streaks in the soil
        x, y, shade = dice.randrange(WIDTH), dice.randrange(GROUND), dice.choice((1, 1, 3, 3, 3))
        for i in range(dice.randrange(2, 6)):
            if bare[y][(x + i) % WIDTH]:
                put(((x + i) % WIDTH, y), soil[shade])
    for _ in range(150):  # little stones and holes
        x, y = dice.randrange(WIDTH - 3), dice.randrange(GROUND - 3)
        if bare[y][x] and bare[y + 2][x + 2]:
            for dx, dy, shade in ((0, 0, 4), (1, 0, 4), (0, 1, 0), (1, 1, 0)) if dice.random() < 0.6 else ((0, 0, 0), (1, 0, 0), (2, 1, 0), (1, 1, 1)):
                put((x + dx, y + dy), soil[shade])
    for _ in range(9500):  # blades of grass, light over dark
        x, y = dice.randrange(WIDTH), dice.randrange(2, GROUND)
        if not bare[y][x]:
            shade, tall = dice.choice((1, 1, 3, 3, 3, 4)), dice.randrange(2, 5)
            for i in range(tall):
                if y - i >= 0 and not bare[y - i][x]:
                    put((x, y - i), grass[shade])
            if shade == 4:
                put(((x + 1) % WIDTH, y), grass[1])
    for x in range(WIDTH):  # the grass hangs over the soil
        for y in range(1, GROUND):
            if bare[y][x] and not bare[y - 1][x]:
                tall = 2 + (x * 7 + x // 3) % 4
                for i in range(tall):
                    if y + i < GROUND:
                        put((x, y + i), grass[0] if i == tall - 1 else grass[1] if i >= tall - 2 else grass[2 + (x % 3 == 0)])
                if y + tall < GROUND:
                    put((x, y + tall), soil[0])
            if not bare[y][x] and bare[y - 1][x]:
                tall = 1 + (x * 5 + x // 2) % 4
                for i in range(tall):
                    if y - i >= 0:
                        put((x, y - i), grass[4] if i == tall - 1 else grass[3])
    for _ in range(46):
        x, y, petal = dice.randrange(3, WIDTH - 3), dice.randrange(6, GROUND - 3), rgb(dice.choice(colors["flowers"]))
        if not any(bare[y + dy][x + dx] for dx in (-2, 2) for dy in (-2, 2)):
            for dx, dy in ((0, 1), (1, 0), (0, -1), (-1, 0)):
                put((x + dx, y + dy), petal)
            put((x, y), rgb("#ffd23f"))
            put((x, y + 2), grass[0])
    return image


# ---------------------------------------------------------------- plants

def crown(width, height, blobs, shades, seed, dots=None):
    """Leaves in round clumps. Every leaf is a small wedge with a light tip and a dark lower edge, as in a drawing by hand."""
    dice = random.Random(seed)
    image, draw = new(width, height)
    for x, y, r in blobs:
        draw.ellipse((x - r, y - r, x + r, y + r), fill=rgb(shades[1]))
    inside = image.getchannel("A").load()
    spots = []
    for x, y, r in blobs:
        for _ in range(int(r * r * 0.52)):
            angle, far = dice.random() * math.tau, math.sqrt(dice.random())
            spots.append((x + math.cos(angle) * r * far, y + math.sin(angle) * r * far, (math.cos(angle + 2.4) * far + 1) / 2, y + math.sin(angle) * r * far))
    for x, y, light, _ in sorted(spots, key=lambda spot: spot[2]):
        x, y = int(x), int(y)
        shade = 2 if light < 0.5 else 3 if light < 0.86 else 4
        for dx, dy, tone in ((0, 0, shade), (1, 0, shade), (-1, 1, shade), (0, 1, shade), (1, 1, max(1, shade - 1)), (2, 1, max(1, shade - 1)), (0, 2, max(0, shade - 2)), (1, 2, max(0, shade - 2))):
            if 0 <= x + dx < width and 0 <= y + dy < height and inside[x + dx, y + dy]:
                image.putpixel((x + dx, y + dy), rgb(shades[tone]))
    for _ in range(26 if dots else 0):
        x, y = map(int, dice.choice(spots)[:2])
        for dx, dy in ((0, 0), (1, 0), (0, 1)):
            if 0 <= x + dx < width and 0 <= y + dy < height and inside[x + dx, y + dy]:
                image.putpixel((x + dx, y + dy), rgb(dots))
    return outline(image, shades[0])


def tree(colors, seed, dots=None):
    image, draw = new(60, 84)
    draw.rectangle((25, 46, 35, 80), fill=rgb("#8a4a1a"))
    draw.polygon([(25, 70), (18, 81), (42, 81), (35, 70)], fill=rgb("#8a4a1a"))
    for x, shade in ((25, "#b8702a"), (26, "#b8702a"), (27, "#d99040"), (31, "#6a3414"), (34, "#54260f"), (35, "#54260f")):
        draw.line((x, 46, x, 79), fill=rgb(shade))
    draw.line((29, 58, 29, 66), fill=rgb("#54260f"))
    trunk = outline(image)
    trunk.alpha_composite(crown(60, 60, [(30, 17, 15), (16, 28, 14), (44, 28, 14), (30, 34, 17), (19, 43, 10), (41, 43, 10)], colors["leaves"], seed, dots))
    return trunk


def fir(colors, seed, tall=76):
    dark, shade, middle, light = colors["fir"]
    dice, (image, draw) = random.Random(seed), new(46, tall)
    draw.rectangle((20, tall - 22, 26, tall - 2), fill=rgb("#743118"))
    draw.line((21, tall - 22, 21, tall - 2), fill=rgb("#b8702a"))
    layers = 5
    for layer in range(layers - 1, -1, -1):  # from the bottom up, each layer lies over the one below
        top, half = layer * (tall - 26) / layers, 9 + layer * 3
        for y in range(20):
            wide = int(half * (y + 1) / 20)
            for dx in range(-wide, wide + 1):
                rough = (dx * 5 + layer * 3) % 7 // 2
                if y + rough < 20:
                    tone = middle if dx < -wide * 0.1 else shade
                    if y > 14 - (dx * 3) % 5:
                        tone = dark if dx > 0 else shade
                    if dx < 0 and (dx * 3 + y * 5 + layer) % 11 < 2 or (light == "#eefcff" and y < 9 and dice.random() < 0.75):
                        tone = light
                    image.putpixel((23 + dx, int(top) + y + rough), rgb(tone))
    return outline(image, "#071c1c")


def bush(colors, seed):
    return crown(30, 22, [(9, 13, 8), (20, 13, 8), (15, 9, 8)], colors["leaves"], seed)


def weed(colors, seed):
    dice, (image, _) = random.Random(seed), new(15, 13)
    shades = colors["leaves"]
    for angle in range(-80, 81, 32):
        for far in range(11):
            x, y = 7 + math.sin(math.radians(angle)) * far * 0.68, 12 - math.cos(math.radians(angle)) * far
            for dx in (0, 1):
                if 0 <= int(x) + dx < 15 and 0 <= int(y) < 13:
                    image.putpixel((int(x) + dx, int(y)), rgb(shades[4 if far > 8 else 3 if dx == 0 else 2]))
    return outline(image, shades[0])


def rock(seed, wide=16):
    image, draw = new(wide, 13)
    draw.ellipse((0, 1, wide - 1, 12), fill=rgb(STONE[1]))
    draw.ellipse((1, 0, wide - 3, 9), fill=rgb(STONE[2]))
    draw.ellipse((2, 0, wide - 7, 6), fill=rgb(STONE[3]))
    draw.line((4, 2, 7, 1), fill=rgb(STONE[4]))
    draw.line((wide - 7, 4, wide - 5, 8), fill=rgb(STONE[0]))
    return outline(image, "#2b2030")


CROPS = {  # leaves: d m l, fruit: a b c
    "spring": ("""
...l....l...
.l.ml..lm.l.
.ml.mllm.lm.
..mmlmmlmm..
l..dmmmmd..l
mll.dmmd.llm
.dmmaaaammd.
...abbbbca..
..abcbbbbba.
..abbbbbbba.
..aabbbbbaa.
...aaaaaaa..
""", ["#8e2a6b", "#d64f9c", "#ffc0e0"]),
    "summer": ("""
...aaaaaa...
..abbabbba..
.abbccccbba.
.abccddccba.
.bbccddccbb.
.abbccccbba.
..abbabbba..
...aaaaaa...
.ll..mm..ll.
.mmllmmllmm.
...mmmmmm...
.....mm.....
""", ["#d97a0c", "#ffc928", "#8a4a1a"]),
    "fall": ("""
.....mm..ll.
.ll..md.lmm.
.mml.mmlm...
..aaabbaaa..
.abbcbbcbba.
abbccbbbcbba
abbcbbbbbbba
abbcbbbbbbba
abbbbbbbbbba
.abbabbabba.
..aaaaaaaa..
............
""", ["#a83a0e", "#f0761a", "#ffb04a"]),
}


def crop(season, stage):
    rows, fruit = CROPS[season]
    colors = dict(zip("abc", fruit)) | {"d": "#0f5a1e", "m": "#2f9a22", "l": "#86d62e"}
    image, _ = new(12, 12)
    for y, row in enumerate(rows.strip("\n").split("\n")):
        for x, letter in enumerate(row):
            if letter in colors:
                image.putpixel((x, y), rgb(colors[letter]))
    if stage == 0:  # still small: only leaves
        image, _ = new(12, 12)
        for x, y, shade in ((5, 9, "d"), (5, 8, "m"), (5, 7, "m"), (4, 6, "m"), (3, 5, "l"), (2, 5, "l"), (6, 6, "m"), (7, 5, "l"), (8, 4, "l"), (8, 5, "m"), (3, 6, "m"), (5, 10, "d"), (6, 8, "l"), (7, 7, "l")):
            image.putpixel((x, y), rgb(colors[shade]))
    return outline(image, "#123a1a" if stage == 0 or season != "fall" else "#5a1a10")


def field(season, columns, rows):
    """Tilled soil with crops in rows. In winter only the snow lies on it."""
    snow = season == "winter"
    dark, middle, light = ("#6fb4e4", "#a6dcf8", "#ffffff") if snow else ("#6b2f12", "#9a4f1c", "#c07428")
    image, draw = new(columns * 16, rows * 16)
    for row in range(rows):
        for column in range(columns):
            x, y = column * 16, row * 16
            draw.rounded_rectangle((x, y, x + 15, y + 15), 3, fill=rgb(middle))
            for i in (3, 8, 13):
                draw.line((x + 1, y + i, x + 14, y + i), fill=rgb(dark))
                draw.line((x + 2, y + i - 1, x + 13, y + i - 1), fill=rgb(light))
    image = outline(image, "#4f93cc" if snow else LINE)
    if not snow:
        for row in range(rows):
            for column in range(columns):
                image.alpha_composite(crop(season, 0 if (column + row * 2) % 5 == 0 else 1), (column * 16 + 2, row * 16))
    return image


# ---------------------------------------------------------------- buildings

def planks(draw, box, tones, seed, step=5):
    """A wall of upright boards."""
    dice, (left, top, right, bottom) = random.Random(seed), box
    for x in range(left, right + 1):
        place = (x - left) % step
        draw.line((x, top, x, bottom), fill=rgb(tones[1] if place == 0 else tones[4] if place == 1 else tones[3]))
    for x in range(left + 2, right - 2, step):
        for _ in range(3):
            y = dice.randrange(top + 2, max(top + 3, bottom - 5))
            draw.line((x + 1, y, x + 1, y + dice.randrange(2, 5)), fill=rgb(tones[2]))


def shingles(image, inside, tones, seed, snow):
    """Fill the part of the roof where inside(x, y) is true with rows of tiles, light at the top edge of each."""
    dice, broken = random.Random(seed), {}
    for y in range(image.height):
        for x in range(image.width):
            if inside(x, y):
                row = y // 6
                tile = (x + row % 2 * 5) // 10
                tone = broken.setdefault((row, tile), dice.choice((2, 2, 2, 3, 3, 1)))
                place = y % 6
                if (x + row % 2 * 5) % 10 == 0 or place == 5:
                    tone = 0 if place == 5 else 1
                elif place == 0:
                    tone = 4 if tone == 3 else 3
                image.putpixel((x, y), rgb(tones[tone]))
                if snow and y < 0.62 * image.height and (not inside(x, y - 6 - (x * 3) % 5) or dice.random() < 0.1):
                    image.putpixel((x, y), rgb(SNOW[2] if place != 5 else SNOW[1]))


def window(image, x, y, shutter):
    draw = ImageDraw.Draw(image)
    draw.rectangle((x - 5, y, x + 17, y + 15), fill=rgb(LINE))
    for left in (x - 4, x + 13):
        draw.rectangle((left, y + 1, left + 3, y + 14), fill=rgb(shutter[1]))
        draw.line((left, y + 1, left, y + 14), fill=rgb(shutter[2]))
        for i in range(y + 3, y + 14, 3):
            draw.line((left + 1, i, left + 2, i), fill=rgb(shutter[0]))
    draw.rectangle((x + 1, y + 1, x + 11, y + 14), fill=rgb("#f9a448"))
    draw.rectangle((x + 2, y + 2, x + 10, y + 13), fill=rgb("#7fb0ea"))
    draw.polygon([(x + 2, y + 2), (x + 8, y + 2), (x + 2, y + 9)], fill=rgb("#daf0ff"))
    draw.line((x + 6, y + 2, x + 6, y + 13), fill=rgb("#f9a448"))
    draw.line((x + 2, y + 7, x + 10, y + 7), fill=rgb("#f9a448"))


def panes(building):
    """Only the glass, lit from inside. It lies over the building at night."""
    lights, _ = new(building.width, building.height)
    for y in range(building.height):
        for x in range(building.width):
            pixel = building.getpixel((x, y))
            if pixel in (rgb("#7fb0ea"), rgb("#daf0ff")):
                lights.putpixel((x, y), rgb("#ffd257" if pixel == rgb("#7fb0ea") else "#fff3b8"))
    return lights


def house(tones, roof, shutter, door, snow, seed, width=118):
    """A farmhouse: a gable over the door, a porch with steps, a brick chimney."""
    image, draw = new(width, 100)
    middle, floor, eaves = width // 2, 86, 46
    # chimney
    for y in range(2, 34):
        for x in range(width - 27, width - 14):
            joint = y % 5 == 0 or (x + (y // 5 % 2) * 3) % 6 == 0
            image.putpixel((x, y), rgb("#7d3a1c" if joint else "#d9792a" if (x + y // 5) % 4 else "#f0963e"))
    draw.rectangle((width - 29, 0, width - 12, 3), fill=rgb(STONE[3] if not snow else SNOW[2]))
    draw.line((width - 29, 4, width - 12, 4), fill=rgb(STONE[0]))
    # walls
    planks(draw, (6, eaves - 6, width - 7, floor - 12), tones, seed)
    draw.rectangle((6, eaves + 1, width - 7, eaves + 3), fill=rgb(tones[1]))
    for x in (6, width - 10):
        draw.rectangle((x, eaves, x + 3, floor - 12), fill=rgb(tones[5]))
        draw.line((x + 3, eaves, x + 3, floor - 12), fill=rgb(tones[2]))
    # the roof, then the gable in front of it
    top, _ = new(width, eaves + 1)
    shingles(top, lambda x, y: 12 <= y <= eaves and abs(x - width / 2 + 0.5) <= width / 2 - 12 + (y - 12) * 0.36, roof, seed, snow)
    image.alpha_composite(top)
    draw.line((0, eaves + 1, width - 1, eaves + 1), fill=rgb(tones[5]))
    draw.line((0, eaves + 2, width - 1, eaves + 2), fill=rgb(tones[2]))
    for y in range(20, eaves + 6):
        half = int((y - 18) * 0.95)
        for x in range(middle - half, middle + half):
            place = (x - middle) % 5
            image.putpixel((x, y), rgb(tones[1] if place == 0 else tones[4] if place == 1 else tones[3]))
    for i in range(0, eaves - 8):  # both sides of the gable's roof
        for side in (-1, 1):
            x, y = middle + side * i - (side > 0), 12 + i
            if abs(x - middle) < 33:
                draw.rectangle((x - 2, y, x + 2, y + 6), fill=rgb(roof[2]))
                draw.line((x - 2, y, x + 2, y), fill=rgb(SNOW[2] if snow else roof[4]))
                draw.line((x - 2, y + 1, x + 2, y + 1), fill=rgb(SNOW[2] if snow else roof[3]))
                draw.line((x - 2, y + 6, x + 2, y + 6), fill=rgb(roof[0]))
                if i % 6 == 0:
                    draw.line((x, y + 2, x, y + 5), fill=rgb(roof[1]))
    draw.ellipse((middle - 5, 27, middle + 4, 36), fill=rgb(tones[1]))
    draw.ellipse((middle - 4, 28, middle + 3, 35), fill=rgb("#7fb0ea"))
    draw.line((middle - 3, 30, middle - 1, 28), fill=rgb("#daf0ff"))
    # door and windows
    draw.rectangle((middle - 10, 50, middle + 9, floor - 12), fill=rgb(tones[1]))
    draw.rectangle((middle - 9, 51, middle + 8, floor - 12), fill=rgb(tones[5]))
    draw.rectangle((middle - 7, 53, middle + 6, floor - 12), fill=rgb(door[1]))
    draw.line((middle - 7, 53, middle - 7, floor - 12), fill=rgb(door[2]))
    draw.rectangle((middle - 4, 55, middle + 3, 60), fill=rgb("#7fb0ea"))
    draw.line((middle - 4, 57, middle - 2, 55), fill=rgb("#daf0ff"))
    draw.rectangle((middle - 4, 63, middle + 3, floor - 14), outline=rgb(door[0]))
    draw.rectangle((middle + 4, 64, middle + 5, 65), fill=rgb("#ffd257"))
    for x in (17, width - 30):
        window(image, x, 53, shutter)
    # the porch
    draw.rectangle((1, floor - 12, width - 2, floor - 6), fill=rgb(tones[4]))
    draw.line((1, floor - 12, width - 2, floor - 12), fill=rgb(tones[6]))
    draw.line((1, floor - 9, width - 2, floor - 9), fill=rgb(tones[3]))
    draw.line((1, floor - 6, width - 2, floor - 6), fill=rgb(tones[1]))
    planks(draw, (3, floor - 5, width - 4, floor + 5), [tones[0], tones[1], tones[1], tones[2], tones[3]], seed + 1, 4)
    for x in range(4, width - 4, 6):  # the rail
        if abs(x - middle) > 17:
            draw.rectangle((x, floor - 20, x + 1, floor - 11), fill=rgb(tones[5]))
            draw.line((x + 1, floor - 20, x + 1, floor - 11), fill=rgb(tones[2]))
    for left, right in ((1, middle - 16), (middle + 15, width - 2)):
        draw.rectangle((left, floor - 22, right, floor - 20), fill=rgb(SNOW[2] if snow else tones[5]))
        draw.line((left, floor - 20, right, floor - 20), fill=rgb(tones[1]))
    for i in range(3):  # steps
        y = floor - 6 + i * 5
        draw.rectangle((middle - 15, y, middle + 14, y + 4), fill=rgb(tones[4]))
        draw.line((middle - 15, y, middle + 14, y), fill=rgb(tones[6]))
        draw.line((middle - 15, y + 4, middle + 14, y + 4), fill=rgb(tones[1]))
    draw.rectangle((middle - 8, floor - 11, middle + 7, floor - 8), fill=rgb("#a3121f"))
    draw.line((middle - 8, floor - 11, middle + 7, floor - 11), fill=rgb("#d9413a"))
    return outline(image)


def fence(posts, snow):
    image, draw = new(posts * 16, 22)
    for y in (7, 14):
        draw.rectangle((0, y, posts * 16 - 1, y + 3), fill=rgb("#8a5a3a"))
        draw.line((0, y, posts * 16 - 1, y), fill=rgb("#c08a58"))
        draw.line((0, y + 3, posts * 16 - 1, y + 3), fill=rgb("#43261f"))
    for x in range(5, posts * 16, 16):
        draw.rectangle((x - 1, 0, x + 6, 21), fill=rgb("#2f1a1a"))
        draw.rectangle((x, 1, x + 5, 20), fill=rgb("#7a4e36"))
        draw.line((x, 2, x, 20), fill=rgb("#b98556"))
        draw.line((x + 1, 2, x + 1, 20), fill=rgb("#9a6a48"))
        draw.rectangle((x, 1, x + 5, 2), fill=rgb("#d9ac78" if not snow else "#ffffff"))
    return image


def pond(snow):
    width, height = 92, 44
    image, _ = new(width, height)
    tones = ["#8fd0f4", "#b4e6fb", "#d8f6ff", "#ffffff"] if snow else ["#2a5f98", "#307aad", "#3b97c1", "#8fd0ea"]
    for y in range(height):
        for x in range(width):
            far = ((x - 46) / 45) ** 2 + ((y - 22) / 21) ** 2 + 0.05 * math.sin(x / 4) + 0.05 * math.sin(y / 3 + x / 9)
            if far < 1:
                deep = ((x - 46) / 45) ** 2 + ((y - 27) / 21) ** 2 + 0.05 * math.sin(x / 4)
                tone = "#5b2b2a" if far > 0.93 else "#b8823c" if deep > 0.98 and y < 22 else tones[0] if deep > 0.84 and y < 24 else tones[1]
                if tone == tones[1] and (x * 3 + y * 11) % 37 < 5 and y % 4 == 0:
                    tone = tones[2]
                if tone == tones[1] and (x * 5 + y * 7) % 101 < 3:
                    tone = tones[3]
                image.putpixel((x, y), rgb(tone))
    if not snow:
        draw = ImageDraw.Draw(image)
        for x, y in ((26, 26), (62, 18), (57, 31)):
            draw.ellipse((x, y, x + 9, y + 5), fill=rgb("#1b6b38"))
            draw.ellipse((x, y, x + 8, y + 4), fill=rgb("#5ab81d"))
            draw.line((x + 5, y + 2, x + 8, y + 1), fill=rgb("#307aad"))
        draw.rectangle((64, 17, 66, 19), fill=rgb("#ffb3dc"))
    return image


def snowman():
    image, draw = new(18, 28)
    for box in ((1, 13, 16, 27), (3, 4, 14, 15)):
        draw.ellipse(box, fill=rgb("#b9dcf6"))
        draw.ellipse((box[0], box[1], box[2] - 2, box[3] - 2), fill=rgb("#ffffff"))
    draw.rectangle((4, 0, 13, 4), fill=rgb("#b98a2a"))
    draw.rectangle((1, 5, 16, 6), fill=rgb("#e8b04a"))
    draw.line((4, 4, 13, 4), fill=rgb("#a3121f"))
    for x, y in ((6, 9), (10, 9), (8, 18), (8, 22)):
        draw.rectangle((x, y, x + 1, y + 1), fill=rgb("#2f2b3d"))
    draw.line((8, 11, 11, 11), fill=rgb("#f0761a"))
    draw.rectangle((4, 13, 13, 15), fill=rgb("#d9413a"))
    draw.rectangle((11, 15, 13, 19), fill=rgb("#b5303d"))
    return outline(image, "#4a6a9c")


# ---------------------------------------------------------------- the sky

def sky(colors, width=2):
    """Only the colours, as a strip that repeats, so clouds and stars fit between it and the hills."""
    image, draw = new(width, HEIGHT)
    bands = colors["sky"]
    edges = [0, 30, 54, 74, 92, SKY + 8]
    for i, shade in enumerate(bands):
        draw.rectangle((0, edges[i], width, HEIGHT), fill=rgb(shade))
        for x in range(0, width, 2):  # a dithered edge between two colours
            if i:
                draw.point((x + edges[i] % 2, edges[i] - 1), fill=rgb(shade))
                draw.point((x, edges[i]), fill=rgb(bands[i - 1]))
    return image


def hills(colors):
    image, _ = new(WIDTH, HEIGHT)
    for shades, base, waves in ((colors["hill"], 66, [(2, 13, 0.4), (5, 7, 1.7), (11, 3, 0.2), (23, 1.5, 1)]), (colors["near"], 98, [(3, 7, 2.6), (7, 4, 0.9), (17, 1.5, 2.2)])):
        for x in range(WIDTH):
            top = int(base - sum(a * math.sin(2 * math.pi * x * n / WIDTH + p) for n, a, p in waves))
            slope = sum(a * n * math.cos(2 * math.pi * x * n / WIDTH + p) for n, a, p in waves)
            for y in range(top, SKY + 10):
                deep = y - top
                image.putpixel((x, y), rgb(shades[0] if deep < 2 or slope > 14 and deep < 12 - (x * 5 + y * 3) % 7 else shades[1] if deep < 20 + (x * 7 + y * 3) % 5 else shades[2]))
    return image


# ---------------------------------------------------------------- all of it

def farm(season, props):
    """Everything below the sky, and the lit windows. Left and right edge fit together, so it can repeat on wide screens."""
    colors, snow = SEASONS[season], season == "winter"
    image = hills(colors)
    image.alpha_composite(ground(colors, 7), (0, SKY))
    dice = random.Random(11)
    lights, _ = new(WIDTH, HEIGHT)
    dots = {"spring": "#ffb3dc"}.get(season)
    trees = [tree(colors, 1), tree(colors, 2, dots), tree(colors, 3)]
    firs = [fir(colors, 1), fir(colors, 2, 68), fir(colors, 3, 82)]

    def place(picture, x, floor, dark=0):
        """Put something on the ground: x is its middle, floor its lowest line."""
        if dark > 60:  # a house: a strip of shade in front of the wall
            shade, draw = new(image.width, image.height)
            draw.rounded_rectangle((x - dark // 2 + 3, floor - 12, x + dark // 2 - 3, floor + 3), 3, fill=(20, 10, 60, 80))
            image.alpha_composite(shade)
        elif dark:
            shadow(image, x, floor - 2, dark, max(6, dark // 4))
        for shift in (-WIDTH, 0, WIDTH):
            left, top = x - picture.width // 2 + shift, floor - picture.height
            if left < WIDTH and left + picture.width > 0:
                part = picture.crop((max(0, -left), max(0, -top), min(picture.width, WIDTH - left), picture.height))
                image.alpha_composite(part, (max(0, left), max(0, top)))

    things = []  # (floor, picture, x, shadow): what stands further down is drawn later
    for x in range(8, WIDTH, 30):  # the wood behind the farm
        things.append((SKY + 6 + dice.randrange(9), dice.choice(firs + trees[:1] + trees[2:]), x + dice.randrange(-6, 7), 26))
    for x in range(20, WIDTH, 46):
        things.append((SKY + 18 + dice.randrange(6), bush(colors, x), x + dice.randrange(-9, 10), 24))
    home = house(WOOD, ROOF, ["#4a4326", "#5e7a32", "#9bb96b"], ["#5a2410", "#a8541c", "#dc8a3a"], snow, 3)
    cabin = house(["#2f2430", "#4b3a40", "#6e5a56", "#9a8470", "#b8a284", "#d8c6a2", "#f2e6c8"], TEAL, ["#7a2a1c", "#b8452a", "#e87a4a"], ["#123a5a", "#2a6a9c", "#5aa5d0"], snow, 8, 100)
    things += [(SKY + 62, home, 218, 128), (SKY + 58, cabin, 424, 108)]
    things += [(SKY + 40, trees[1], 118, 40), (SKY + 58, trees[0], 60, 40), (SKY + 50, trees[2], 520, 40), (SKY + 70, firs[2], 588, 34), (SKY + 78, firs[0], 14, 34)]
    things += [(SKY + 138, field(season, 7, 2), 190, 0), (SKY + 108, fence(8, snow), 190, 0), (SKY + 136, pond(snow), 470, 0)]
    things += [(SKY + 68, props["mailbox"], 292, 16), (SKY + 128, rock(1), 396, 18), (SKY + 134, rock(2, 12), 410, 12), (SKY + 122, rock(3), 538, 18)]
    things += [(SKY + 142, bush(colors, 6), 560, 26), (SKY + 146, bush(colors, 7), 96, 26), (SKY + 146, trees[0], 612, 40), (SKY + 148, trees[1], 40, 40)]
    for x, floor in ((92, 84), (130, 96), (356, 118), (372, 132), (506, 84), (556, 100), (330, 140), (270, 146), (432, 146)):
        things.append((SKY + floor, weed(colors, x), x, 0))
    if snow:
        things.append((SKY + 116, snowman(), 350, 18))
    for floor, picture, x, dark in sorted(things, key=lambda thing: thing[0]):
        place(picture, x, floor, dark)
        cut = picture.getchannel("A")
        if picture in (home, cabin):
            lights.alpha_composite(panes(picture), (x - picture.width // 2, floor - picture.height))
        elif 0 <= x - picture.width // 2 and x + picture.width <= WIDTH:  # something in front of a window hides its light
            lights.paste((0, 0, 0, 0), (x - picture.width // 2, floor - picture.height), cut)
    return image, lights


def with_sky(season, picture):
    whole = sky(SEASONS[season], WIDTH)
    whole.alpha_composite(picture)
    return whole


if __name__ == "__main__":  # only to look at it: python tools/scene.py folder
    import sys
    from pathlib import Path
    for name in SEASONS:
        picture, _ = farm(name, {"mailbox": Image.open(Path(__file__).parents[1] / "website/img/mailbox.png").convert("RGBA")})
        with_sky(name, picture).resize((WIDTH * 2, HEIGHT * 2), Image.NEAREST).save(Path(sys.argv[1]) / f"farm-{name}.png")
