"""A virtual Xbox 360 controller in Windows, plugged in the way Sunshine does it. Needs its driver, ViGEmBus. Only the tests use this."""
import ctypes
import struct
import threading
import time
from ctypes import byref, c_uint, c_void_p, c_wchar_p

kernel = ctypes.WinDLL("kernel32", use_last_error=True)
manager = ctypes.WinDLL("cfgmgr32")
for function, takes in ((kernel.CreateFileW, [c_wchar_p, c_uint, c_uint, c_void_p, c_uint, c_uint, c_void_p]), (kernel.CreateEventW, [c_void_p] * 4)):
    function.argtypes, function.restype = takes, c_void_p
kernel.DeviceIoControl.argtypes = [c_void_p, c_uint, c_void_p, c_uint, c_void_p, c_uint, c_void_p, c_void_p]
kernel.GetOverlappedResult.argtypes = [c_void_p, c_void_p, c_void_p, c_uint]
kernel.CloseHandle.argtypes = [c_void_p]

BUS = bytes.fromhex("222BE496 E9F5 F842 B043ED0F932F014F")  # the driver's id, {96E42B22-F5E9-42F8-B043-ED0F932F014F}
ONLY_CONNECTED, READ_WRITE, SHARED, EXISTING, OVERLAPPED = 0, 0xC0000000, 3, 3, 0x40000000
WAITING = 997  # ERROR_IO_PENDING
WRITE, BOTH = 2, 3
BUTTONS = {"up": 0x1, "down": 0x2, "left": 0x4, "right": 0x8, "start": 0x10, "back": 0x20, "lb": 0x100, "rb": 0x200, "a": 0x1000, "b": 0x2000, "x": 0x4000, "y": 0x8000}


def _code(number, access):
    return 0x2A << 16 | access << 14 | (0x801 + number) << 2


PLUG_IN, UNPLUG, WAIT_UNTIL_READY, NEXT_RUMBLE, REPORT = _code(0, WRITE), _code(1, WRITE), _code(3, WRITE), _code(0x200, BOTH), _code(0x201, WRITE)


class _Request(ctypes.Structure):  # OVERLAPPED
    _fields_ = [("internal", c_void_p * 2), ("offset", c_void_p), ("event", c_void_p)]


def _bus_path():
    length = c_uint()
    manager.CM_Get_Device_Interface_List_SizeW(byref(length), BUS, None, ONLY_CONNECTED)
    paths = ctypes.create_unicode_buffer(max(length.value, 1))
    manager.CM_Get_Device_Interface_ListW(BUS, None, paths, length, ONLY_CONNECTED)
    if not paths.value:
        raise RuntimeError("The controller driver ViGEmBus isn't installed.")
    return paths.value


class Pad:
    """Plugged in from the moment it's created until unplug()."""

    def __init__(self):
        self.rumbles = []  # when the game made it shake
        self.bus = kernel.CreateFileW(_bus_path(), READ_WRITE, SHARED, None, EXISTING, OVERLAPPED, None)
        if self.bus == c_void_p(-1).value:
            raise ctypes.WinError(ctypes.get_last_error())
        for self.number in range(1, 17):  # the streaming program may have some already
            try:
                self._ask(PLUG_IN, struct.pack("<IIIHH", 16, self.number, 0, 0x045E, 0x028E))
                break
            except OSError:
                if self.number == 16:
                    raise
        self._ask(WAIT_UNTIL_READY, struct.pack("<II", 8, self.number))
        threading.Thread(target=self._listen, daemon=True).start()

    def set(self, *buttons, leftx=0.0, lefty=0.0, rightx=0.0, righty=0.0):
        """Hold these buttons and sticks, and let go of all others."""
        sticks = [round(value * 32767) for value in (leftx, lefty, rightx, righty)]
        self._ask(REPORT, struct.pack("<IIHBBhhhh", 20, self.number, sum(BUTTONS[button] for button in buttons), 0, 0, *sticks))

    def hold(self, seconds, *buttons, **sticks):
        self.set(*buttons, **sticks)
        time.sleep(seconds)
        self.set()

    def tap(self, button):
        self.hold(0.08, button)
        time.sleep(0.12)

    def unplug(self):
        if self.bus:
            bus, self.bus = self.bus, None
            self._ask(UNPLUG, struct.pack("<II", 8, self.number), bus)
            kernel.CloseHandle(bus)

    def _listen(self):
        bus = self.bus
        try:
            while True:
                large, small = self._ask(NEXT_RUMBLE, struct.pack("<II4x", 12, self.number), bus)[8:10]
                if large or small:
                    self.rumbles.append(time.monotonic())
        except OSError:
            pass  # unplugged

    def _ask(self, code, data, bus=None):
        buffer, request, done = ctypes.create_string_buffer(data, len(data)), _Request(event=kernel.CreateEventW(None, True, False, None)), c_uint()
        try:
            started = kernel.DeviceIoControl(bus or self.bus, code, buffer, len(data), buffer, len(data), byref(done), byref(request))
            if not started and ctypes.get_last_error() != WAITING or not kernel.GetOverlappedResult(bus or self.bus, byref(request), byref(done), True):
                raise ctypes.WinError(ctypes.get_last_error())
            return buffer.raw
        finally:
            kernel.CloseHandle(request.event)
