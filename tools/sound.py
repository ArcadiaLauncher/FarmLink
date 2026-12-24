"""Windows' sound outputs: the defaults, read and changed the way Sunshine does it, and what is playing where. Only the tests use this."""
import ctypes
from ctypes import POINTER, addressof, byref, c_float, c_uint, c_void_p, c_wchar_p

ole = ctypes.OleDLL("ole32")
ole.CoInitializeEx.argtypes = [c_void_p, c_uint]
ole.CoInitializeEx(None, 0)
USES = range(3)  # Windows has a default for games, for music and for voice chat
PLAYBACK, ACTIVE, READ = 0, 1, 0


def _guid(text):
    guid = (ctypes.c_byte * 16)()
    ole.CLSIDFromString(c_wchar_p(text), guid)
    return guid


def _create(kind, functions):
    thing = c_void_p()
    ole.CoCreateInstance(_guid(kind), None, 23, _guid(functions), byref(thing))
    return thing


def _call(thing, number, *arguments):
    """Call a Windows object's function by its place in the object's list of functions."""
    function = ctypes.cast(thing, POINTER(POINTER(c_void_p)))[0][number]
    ctypes.WINFUNCTYPE(ctypes.HRESULT, *[c_void_p] * (1 + len(arguments)))(function)(thing, *arguments)


def _get(thing, number, *arguments, kind=c_void_p):
    result = kind()
    _call(thing, number, *arguments, byref(result))
    return result


_devices = _create("{BCDE0395-E52F-467C-8E3D-C4579291692E}", "{A95664D2-9614-4F35-A746-DE8DB63617E6}")
_settings = _create("{870AF99C-171D-4F9E-AF0D-E63DF40C2BC9}", "{F8679F50-850A-41CF-9C72-430F290290C8}")
_NAME = (ctypes.c_byte * 20)(*bytes(_guid("{A45C254E-DF1C-4EFD-8020-67D146A850E0}")), 14, 0, 0, 0)


_SESSIONS, _SESSION, _METER = (_guid(kind) for kind in ("{77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F}", "{bfb7ff88-7239-4fc9-8fa2-07c950be9c6d}", "{C02216F6-8C67-4B5B-9D00-D008E73E0064}"))


def heard(program):
    """The full names of the outputs on which the program with this process id makes a sound right now."""
    every, names = _get(_devices, 3, PLAYBACK, ACTIVE), set()
    for i in range(_get(every, 3, kind=c_uint).value):
        device = _get(every, 4, i)
        playing = _get(_get(device, 3, addressof(_SESSIONS), 23, None), 5)
        for number in range(_get(playing, 3, kind=c_uint).value):
            one = _get(_get(playing, 4, number), 0, addressof(_SESSION))
            if _get(one, 14, kind=c_uint).value == program and _get(_get(one, 0, addressof(_METER)), 3, kind=c_float).value > 0.0005:
                names.add(ctypes.wstring_at(_get(_get(device, 4, READ), 5, _NAME, kind=c_void_p * 3)[1]))
    return names


def defaults():
    """The ids of the three default outputs."""
    return [_get(_get(_devices, 4, PLAYBACK, use), 5, kind=c_wchar_p).value for use in USES]


def set_default(output, use):
    _call(_settings, 13, c_wchar_p(output), use)


def outputs():
    """The id and full name of every output."""
    every, found = _get(_devices, 3, PLAYBACK, ACTIVE), {}
    for i in range(_get(every, 3, kind=c_uint).value):
        device = _get(every, 4, i)
        name = _get(_get(device, 4, READ), 5, _NAME, kind=c_void_p * 3)
        found[_get(device, 5, kind=c_wchar_p).value] = ctypes.wstring_at(name[1])
    return found


if __name__ == "__main__":
    now = defaults()
    for output, name in outputs().items():
        print(f"{name}  [default for {', '.join(kind for kind, of in zip(('games', 'music', 'voice chat'), now) if of == output) or 'nothing'}]")
