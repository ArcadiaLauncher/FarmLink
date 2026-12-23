"""Make FarmLink's own pixel font for the website and the app: website/fonts/farmlink.ttf and farmlink-bold.ttf.

python tools/font.py     needs nothing else. Text is sharp at sizes of 10, 20, 30 ... pixels.
"""
import struct
from pathlib import Path

FOLDER = Path(__file__).parents[1] / "website" / "fonts"
UNIT, ASCENT, EM = 100, 7, 10  # font units per pixel, rows above the line, pixels per line

GLYPHS = {
    "A": ".###./#...#/#...#/#####/#...#/#...#/#...#", "B": "####./#...#/#...#/####./#...#/#...#/####.", "C": ".###./#...#/#..../#..../#..../#...#/.###.",
    "D": "####./#...#/#...#/#...#/#...#/#...#/####.", "E": "####/#.../#.../###./#.../#.../####", "F": "####/#.../#.../###./#.../#.../#...",
    "G": ".###./#...#/#..../#.###/#...#/#...#/.###.", "H": "#...#/#...#/#...#/#####/#...#/#...#/#...#", "I": "###/.#./.#./.#./.#./.#./###",
    "J": "..##/...#/...#/...#/...#/#..#/.##.", "K": "#...#/#..#./#.#../##.../#.#../#..#./#...#", "L": "#.../#.../#.../#.../#.../#.../####",
    "M": "#...#/##.##/#.#.#/#.#.#/#...#/#...#/#...#", "N": "#...#/##..#/#.#.#/#.#.#/#..##/#...#/#...#", "O": ".###./#...#/#...#/#...#/#...#/#...#/.###.",
    "P": "####./#...#/#...#/####./#..../#..../#....", "Q": ".###./#...#/#...#/#...#/#.#.#/#..#./.##.#", "R": "####./#...#/#...#/####./#.#../#..#./#...#",
    "S": ".####/#..../#..../.###./....#/....#/####.", "T": "#####/..#../..#../..#../..#../..#../..#..", "U": "#...#/#...#/#...#/#...#/#...#/#...#/.###.",
    "V": "#...#/#...#/#...#/#...#/.#.#./.#.#./..#..", "W": "#...#/#...#/#...#/#.#.#/#.#.#/##.##/#...#", "X": "#...#/#...#/.#.#./..#../.#.#./#...#/#...#",
    "Y": "#...#/#...#/.#.#./..#../..#../..#../..#..", "Z": "#####/....#/...#./..#../.#.../#..../#####",
    "a": "//.##./...#/.###/#..#/.###", "b": "#.../#.../###./#..#/#..#/#..#/###.", "c": "//.##/#../#../#../.##", "d": "...#/...#/.###/#..#/#..#/#..#/.###",
    "e": "//.##./#..#/####/#.../.###", "f": ".##/#../###/#../#../#../#..", "g": "//.###/#..#/#..#/#..#/.###/...#/.##.", "h": "#.../#.../###./#..#/#..#/#..#/#..#",
    "i": "#/./#/#/#/#/#", "j": ".#/../.#/.#/.#/.#/.#/.#/#.", "k": "#.../#.../#..#/#.#./##../#.#./#..#", "l": "#./#./#./#./#./#./.#",
    "m": "//####./#.#.#/#.#.#/#.#.#/#.#.#", "n": "//###./#..#/#..#/#..#/#..#", "o": "//.##./#..#/#..#/#..#/.##.", "p": "//###./#..#/#..#/#..#/###./#.../#...",
    "q": "//.###/#..#/#..#/#..#/.###/...#/...#", "r": "//#.#/##./#../#../#..", "s": "//.###/#.../.##./...#/###.", "t": ".#./.#./###/.#./.#./.#./..#",
    "u": "//#..#/#..#/#..#/#..#/.###", "v": "//#...#/#...#/#...#/.#.#./..#..", "w": "//#...#/#.#.#/#.#.#/#.#.#/.#.#.", "x": "//#...#/.#.#./..#../.#.#./#...#",
    "y": "//#..#/#..#/#..#/#..#/.###/...#/.##.", "z": "//####/...#/.##./#.../####",
    "0": ".###./#...#/#..##/#.#.#/##..#/#...#/.###.", "1": "..#../.##../..#../..#../..#../..#../.###.", "2": ".###./#...#/....#/...#./..#../.#.../#####",
    "3": ".###./#...#/....#/..##./....#/#...#/.###.", "4": "...#./..##./.#.#./#..#./#####/...#./...#.", "5": "#####/#..../####./....#/....#/#...#/.###.",
    "6": ".###./#..../#..../####./#...#/#...#/.###.", "7": "#####/....#/...#./..#../..#../..#../..#..", "8": ".###./#...#/#...#/.###./#...#/#...#/.###.",
    "9": ".###./#...#/#...#/.####/....#/....#/.###.",
    ".": "//////#", ",": "///////"[:5] + "/.#/#.", "!": "#/#/#/#/#/./#", "?": ".##./#..#/...#/..#./.#../..../.#..", ":": "//#/././/#".replace("././/", "././"),
    ";": "//.#/../../.#/#.", "'": "#/#", '"': "#.#/#.#", "-": "////###", "–": "////#####", "—": "////#######", "+": "//..#../..#../#####/..#../..#..",
    "=": "///####/..../####", "/": "...#/...#/..#./..#./.#../.#../#...", "\\": "#.../#.../.#../.#../..#./..#./...#", "(": ".#/#./#./#./#./#./.#", ")": "#./.#/.#/.#/.#/.#/#.",
    "[": "##/#./#./#./#./#./##", "]": "##/.#/.#/.#/.#/.#/##", "{": ".##/.#./.#./#../.#./.#./.##", "}": "##./.#./.#./..#/.#./.#./##.", "<": "/..#/.#./#../.#./..#", ">": "/#../.#./..#/.#./#..",
    "*": "/#.#/.#./#.#", "#": "/.#.#./#####/.#.#./#####/.#.#.", "%": "##..#/##..#/...#./..#../.#.../#..##/#..##", "&": ".##../#..#./#..#./.##../#.#.#/#..#./.##.#",
    "@": ".###./#...#/#.###/#.#.#/#.###/#..../.###.", "$": "..#../.####/#.#../.###./..#.#/####./..#..", "_": "//////####", "|": "#/#/#/#/#/#/#/#", "~": "///.#.#/#.#.", "^": ".#./#.#", "`": "#./.#",
    "’": ".#/.#/#.", "‘": ".#/#./#.", "“": ".#.#/#.#./#.#.", "”": ".#.#/.#.#/#.#.", "…": "//////#.#.#", "·": "///#", "•": "//.##./####/####/.##.", "×": "//#...#/.#.#./..#../.#.#./#...#",
    "→": "/..#../...#./#####/...#./..#..", "←": "/..#../.#.../#####/.#.../..#..", "✓": "/....#/...##/#.##./###../.#...", "©": ".#####./#.....#/#..##.#/#.#...#/#..##.#/#.....#/.#####.",
}
GLYPHS[","] = "/////.#/.#/#."
GLYPHS[":"] = "//#/./././#"
WIDER = {  # bold letters that would fill up otherwise
    "G": ".####./#....#/#...../#..###/#....#/#....#/.####.",
    "m": "//######./#..#..#/#..#..#/#..#..#/#..#..#", "w": "//#..#..#/#..#..#/#..#..#/#..#..#/.##.##.", "M": "#.....#/##...##/#.#.#.#/#..#..#/#.....#/#.....#/#.....#",
    "W": "#.....#/#.....#/#.....#/#..#..#/#.#.#.#/##...##/#.....#", "N": "#....#/##...#/#.#..#/#..#.#/#...##/#....#/#....#", "…": "//////#..#..#",
}
SPACE = 3


def pixels(text):
    return {(x, y) for y, row in enumerate(text.split("/")) for x, mark in enumerate(row) if mark == "#"}


def outlines(filled):
    """The edges around the pixels as closed paths, with the filled side on the right."""
    edges = {}
    for x, y in filled:
        for (dx, dy), start, end in (((0, -1), (x, y), (x + 1, y)), ((1, 0), (x + 1, y), (x + 1, y + 1)), ((0, 1), (x + 1, y + 1), (x, y + 1)), ((-1, 0), (x, y + 1), (x, y))):
            if (x + dx, y + dy) not in filled:
                edges.setdefault(start, []).append(end)
    paths = []
    while edges:
        start = point = next(iter(edges))
        path, direction = [], None
        while True:
            options = edges[point]
            # where two pixels only touch at a corner, turn right, so that each keeps its own outline
            right = lambda end: direction and (end[0] - point[0], end[1] - point[1]) == (-direction[1], direction[0])
            following = next(filter(right, options), options[0])
            options.remove(following)
            if not options:
                del edges[point]
            step = (following[0] - point[0], following[1] - point[1])
            if step != direction:
                path.append(point)
            point, direction = following, step
            if point == start:
                break
        first = (path[1][0] - path[0][0], path[1][1] - path[0][1])
        if first[0] * direction[1] == first[1] * direction[0]:
            path.pop(0)  # the start was in the middle of a straight edge
        paths.append(path)
    return paths


def glyph_data(filled):
    if not filled:
        return b"", (0, 0, 0, 0)
    paths = [[(x * UNIT, (ASCENT - y) * UNIT) for x, y in path] for path in outlines(filled)]
    points = [point for path in paths for point in path]
    xs, ys = zip(*points)
    box = (min(xs), min(ys), max(xs), max(ys))
    data, end = struct.pack(">h4h", len(paths), *box), -1
    for path in paths:
        end += len(path)
        data += struct.pack(">H", end)
    data += struct.pack(">H", 0) + b"\x01" * len(points)
    for axis in (xs, ys):
        data += b"".join(struct.pack(">h", now - before) for before, now in zip((0,) + axis, axis))
    return data + b"\0" * (-len(data) % 4), box


def checksum(data):
    data += b"\0" * (-len(data) % 4)
    return sum(struct.unpack(f">{len(data) // 4}I", data)) & 0xFFFFFFFF


def make(path, bold):
    letters = {" ": (set(), SPACE)}
    for letter, text in GLYPHS.items():
        filled = pixels(WIDER.get(letter, text) if bold else text)
        if bold:
            filled |= {(x + 1, y) for x, y in filled}
        letters[letter] = (filled, max(x for x, _ in filled) + 2)
    letters["\xa0"] = letters[" "]
    box = {(x, y) for y in range(7) for x in range(4) if x in (0, 3) or y in (0, 6)}
    order = sorted(letters)
    shapes = [(box, 5)] + [letters[letter] for letter in order]
    built = [glyph_data(filled) for filled, _ in shapes]
    glyf, loca = b"", [0]
    for data, _ in built:
        glyf += data
        loca.append(len(glyf))
    boxes = [b for data, b in built if data]
    low_x, low_y, high_x, high_y = min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes)
    advances = [width * UNIT for _, width in shapes]
    counts = [(struct.unpack(">h", data[:2])[0], struct.unpack(">H", data[8 + 2 * struct.unpack(">h", data[:2])[0]:][:2])[0] + 1) for data, _ in built if data]

    segments = [(ord(letter), number + 1) for number, letter in enumerate(order)] + [(0xFFFF, 0)]
    n = len(segments)
    power = 1 << (n.bit_length() - 1)
    table = struct.pack(">HHHHHHH", 4, 16 + 8 * n, 0, n * 2, power * 2, power.bit_length() - 1, (n - power) * 2)
    table += struct.pack(f">{n}H", *(code for code, _ in segments)) + b"\0\0" + struct.pack(f">{n}H", *(code for code, _ in segments))
    table += struct.pack(f">{n}H", *((glyph - code) & 0xFFFF for code, glyph in segments)) + b"\0\0" * n

    style, family = ("Bold" if bold else "Regular"), "FarmLink Pixel"
    names = {1: family, 2: style, 3: f"{family} {style} 1", 4: f"{family} {style}", 5: "Version 1.0", 6: f"FarmLinkPixel-{style}"}
    records, strings = b"", b""
    for number, text in names.items():
        encoded = text.encode("utf-16-be")
        records += struct.pack(">6H", 3, 1, 0x409, number, len(encoded), len(strings))
        strings += encoded

    up, down, weight = 8 * UNIT, 2 * UNIT, 700 if bold else 400
    tables = {
        "OS/2": struct.pack(">HhHHH", 4, sum(advances) // len(advances), weight, 5, 0) + struct.pack(">10h", 600, 600, 0, 100, 600, 600, 0, 300, 100, 300) + struct.pack(">h", 0) + bytes(10)
                + struct.pack(">4I", 1, 0, 0, 0) + b"FARM" + struct.pack(">HHHhhhHH", 0x20 if bold else 0x40, 32, 0x2713, up, -down, 0, up, down) + struct.pack(">II", 1, 0) + struct.pack(">hhHHH", 5 * UNIT, 7 * UNIT, 0, 32, 1),
        "cmap": struct.pack(">HHHHI", 0, 1, 3, 1, 12) + table,
        "glyf": glyf,
        "head": struct.pack(">IIIIHHqq4hHHhhh", 0x10000, 0x10000, 0, 0x5F0F3CF5, 0b1011, EM * UNIT, 3849000000, 3849000000, low_x, low_y, high_x, high_y, 1 if bold else 0, 8, 2, 1, 0),
        "hhea": struct.pack(">IhhhHhhhhhh4hhH", 0x10000, up, -down, 0, max(advances), 0, 0, high_x, 1, 0, 0, 0, 0, 0, 0, 0, len(advances)),
        "hmtx": b"".join(struct.pack(">Hh", advance, b[0]) for advance, (_, b) in zip(advances, built)),
        "loca": struct.pack(f">{len(loca)}I", *loca),
        "maxp": struct.pack(">IHHHHHHHHHHHHHH", 0x10000, len(shapes), max(points for _, points in counts), max(paths for paths, _ in counts), 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0),
        "name": struct.pack(">HHH", 0, len(names), 6 + len(records)) + records + strings,
        "post": struct.pack(">IIhhIIIII", 0x30000, 0, -UNIT, UNIT, 0, 0, 0, 0, 0),
    }
    power = 8
    font = struct.pack(">IHHHH", 0x10000, len(tables), power * 16, 3, len(tables) * 16 - power * 16)
    offset = 12 + 16 * len(tables)
    body = b""
    for tag, data in tables.items():
        font += tag.encode() + struct.pack(">III", checksum(data), offset + len(body), len(data))
        body += data + b"\0" * (-len(data) % 4)
    font += body
    head = 12 + 16 * len(tables) + sum(len(data) + -len(data) % 4 for tag, data in tables.items() if tag < "head")
    font = font[:head + 8] + struct.pack(">I", (0xB1B0AFBA - checksum(font)) & 0xFFFFFFFF) + font[head + 12:]
    path.write_bytes(font)
    print(path.name, len(shapes), "letters,", len(font) // 1024, "KB")


FOLDER.mkdir(parents=True, exist_ok=True)
make(FOLDER / "farmlink.ttf", False)
make(FOLDER / "farmlink-bold.ttf", True)
