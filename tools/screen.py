"""What is really on a screen, the way a stream shows it. Only the tests use this."""
import ctypes
import struct
import zlib
from ctypes import byref, c_int, c_uint, c_void_p

user, gdi = ctypes.WinDLL("user32"), ctypes.WinDLL("gdi32")
for library, name, takes in ((user, "GetDC", [c_void_p]), (user, "ReleaseDC", [c_void_p] * 2), (gdi, "CreateCompatibleDC", [c_void_p]), (gdi, "SelectObject", [c_void_p] * 2),
                             (gdi, "CreateDIBSection", [c_void_p, c_void_p, c_uint, c_void_p, c_void_p, c_uint]), (gdi, "DeleteObject", [c_void_p]), (gdi, "DeleteDC", [c_void_p]),
                             (gdi, "SetStretchBltMode", [c_void_p, c_int]), (gdi, "StretchBlt", [c_void_p, c_int, c_int, c_int, c_int] * 2 + [c_uint])):
    function = getattr(library, name)
    function.argtypes, function.restype = takes, c_void_p
COPY, SKIP_PIXELS = 0x00CC0020, 3  # SRCCOPY, COLORONCOLOR


def look(bounds, width=64, height=36):
    """The picture on this part of the desktop, made smaller. Four bytes for each pixel: blue, green, red, nothing."""
    left, top, right, bottom = bounds
    screen, pixels = user.GetDC(None), c_void_p()
    memory = gdi.CreateCompatibleDC(screen)
    picture = gdi.CreateDIBSection(memory, struct.pack("<IiiHH6I", 40, width, -height, 1, 32, *[0] * 6), 0, byref(pixels), None, 0)
    before = gdi.SelectObject(memory, picture)
    try:
        gdi.SetStretchBltMode(memory, SKIP_PIXELS)
        gdi.StretchBlt(memory, 0, 0, width, height, screen, left, top, right - left, bottom - top, COPY)
        gdi.GdiFlush()
        return ctypes.string_at(pixels, width * height * 4)
    finally:
        gdi.SelectObject(memory, before)
        gdi.DeleteObject(picture)
        gdi.DeleteDC(memory)
        user.ReleaseDC(None, screen)


def share(bounds, red, green, blue):
    """How much of this part of the desktop has this colour, from 0 to 1."""
    pixels, wanted = look(bounds), bytes((blue, green, red))
    return sum(pixels[i:i + 3] == wanted for i in range(0, len(pixels), 4)) / (len(pixels) / 4)


def save(bounds, path):
    """Save this part of the desktop as a PNG file."""
    width, height = bounds[2] - bounds[0], bounds[3] - bounds[1]
    write(path, look(bounds, width, height), width, height)


def save_window(window, path):
    """Save the inside of a window as a PNG file. It draws itself into the picture, so nothing in front of it matters."""
    user.GetClientRect.argtypes, user.PrintWindow.argtypes = [c_void_p] * 2, [c_void_p, c_void_p, c_uint]
    user.GetClientRect(window, byref(size := (c_int * 4)()))
    width, height = size[2:]
    screen, pixels = user.GetDC(None), c_void_p()
    memory = gdi.CreateCompatibleDC(screen)
    picture = gdi.CreateDIBSection(memory, struct.pack("<IiiHH6I", 40, width, -height, 1, 32, *[0] * 6), 0, byref(pixels), None, 0)
    before = gdi.SelectObject(memory, picture)
    try:
        user.PrintWindow(window, memory, 3)  # only the inside, and also what the graphics card draws
        gdi.GdiFlush()
        write(path, ctypes.string_at(pixels, width * height * 4), width, height)
    finally:
        gdi.SelectObject(memory, before)
        gdi.DeleteObject(picture)
        gdi.DeleteDC(memory)
        user.ReleaseDC(None, screen)


def write(path, pixels, width, height):
    """Write a PNG file from what look() returns."""
    pixels = bytearray(pixels)
    pixels[0::4], pixels[2::4], pixels[3::4] = pixels[2::4], pixels[0::4], b"\xff" * (width * height)
    rows = b"".join(b"\0" + pixels[y * width * 4:(y + 1) * width * 4] for y in range(height))
    part = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + part(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)) + part(b"IDAT", zlib.compress(rows, 1)) + part(b"IEND", b""))
