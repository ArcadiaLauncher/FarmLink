"""A second Sunshine for the tests, on its own ports and with its own login. The real one keeps running and isn't touched.

It runs from a copy of the program. Sunshine keeps a note next to its program about how the screens were before a stream. A second one started
from the same place reads that note too, and changes the screens back in the middle of somebody's evening.
"""
import base64
import ctypes
import json
import secrets
import shutil
import socket
import ssl
import subprocess
import time
import urllib.error
import urllib.request
from pathlib import Path

HOME = Path("C:/Program Files/Sunshine")
COPY = Path(__file__).resolve().parent.parent / "test-run" / "sunshine-program"
PORT = 48989  # its page is one port higher
HIDDEN = 0x08000000


def own_copy():
    """The installed program without its settings, logins and notes."""
    shutil.rmtree(COPY / "config", ignore_errors=True)
    new, old = (HOME / "sunshine.exe").stat(), (COPY / "sunshine.exe")
    if not old.exists() or (old.stat().st_size, int(old.stat().st_mtime)) != (new.st_size, int(new.st_mtime)):
        shutil.rmtree(COPY, ignore_errors=True)
        shutil.copytree(HOME, COPY, ignore=lambda folder, names: ["config"] if Path(folder) == HOME else [])
    if (COPY / "config").exists():
        raise RuntimeError(f"{COPY / 'config'} can't be removed, so the test could change the screens.")
    return COPY / "sunshine.exe"


def screens():
    """Place, size and refresh rate of every screen that is on. Only reads them."""
    class Mode(ctypes.Structure):
        _fields_ = [("name", ctypes.c_wchar * 32), ("versions", ctypes.c_ushort * 2), ("size", ctypes.c_ushort), ("extra", ctypes.c_ushort), ("fields", ctypes.c_uint32),
                    ("x", ctypes.c_int32), ("y", ctypes.c_int32), ("turned", ctypes.c_uint32), ("fixed", ctypes.c_uint32), ("printer", ctypes.c_short * 5), ("form", ctypes.c_wchar * 32),
                    ("logical", ctypes.c_ushort), ("bits", ctypes.c_uint32), ("width", ctypes.c_uint32), ("height", ctypes.c_uint32), ("flags", ctypes.c_uint32), ("rate", ctypes.c_uint32),
                    ("rest", ctypes.c_uint32 * 8)]
    found = {}
    for number in range(1, 17):
        mode = Mode(size=ctypes.sizeof(Mode))
        if ctypes.windll.user32.EnumDisplaySettingsW(f"\\\\.\\DISPLAY{number}", -1, ctypes.byref(mode)) and mode.width:
            found[number] = (mode.x, mode.y, mode.width, mode.height, mode.rate)
    return found


class TestStream:
    def __init__(self, folder, sound=None, login=None):
        self.folder, self.login = Path(folder), login or ("tester", secrets.token_hex(12))
        self.folder.mkdir(parents=True)
        self.screens = screens()
        inside = lambda name: (self.folder / name).as_posix()
        (self.folder / "apps.json").write_text('{"env": {}, "apps": [{"name": "Stardew Valley", "auto-detach": true}]}')
        real = (HOME / "config" / "sunshine.conf").read_text("utf-8").splitlines()
        settings = ["sunshine_name = Test", f"port = {PORT}", "bind_address = 127.0.0.1", "origin_web_ui_allowed = pc", "keyboard = disabled", "mouse = disabled", "gamepad = x360", "gamepad_driver = vigembus",
                    "dd_configuration_option = disabled", "system_tray = disabled", "upnp = disabled", *(["stream_audio = enabled", f"audio_sink = {sound}", "virtual_sink = none", "install_steam_audio_drivers = disabled"] if sound else ["stream_audio = disabled"]),
                    f"file_apps = {inside('apps.json')}", f"credentials_file = {inside('sunshine_state.json')}", f"file_state = {inside('sunshine_state.json')}", f"log_path = {inside('sunshine.log')}",
                    f"pkey = {inside('key.pem')}", f"cert = {inside('cert.pem')}", *(line for line in real if line.startswith("output_name"))]
        (self.folder / "sunshine.conf").write_text("\n".join(settings) + "\n", "utf-8")
        command = [str(own_copy()), inside("sunshine.conf")]
        quiet = {"cwd": COPY, "stdout": subprocess.DEVNULL, "stderr": subprocess.DEVNULL, "creationflags": HIDDEN}
        subprocess.run([*command, "--creds", *self.login], timeout=30, **quiet)
        self.process = subprocess.Popen(command, **quiet)
        for _ in range(150):
            try:
                socket.create_connection(("127.0.0.1", PORT), 1).close()
                return
            except OSError:
                time.sleep(0.2)
        self.close()
        raise TimeoutError("The test's Sunshine didn't start.")

    def ask(self, path, data=None):
        page = f"https://localhost:{PORT + 1}"
        request = urllib.request.Request(page + path, data=data and json.dumps(data).encode(), headers={
            "Authorization": "Basic " + base64.b64encode(":".join(self.login).encode()).decode(), "Content-Type": "application/json", "Origin": page})
        try:
            with urllib.request.urlopen(request, context=ssl._create_unverified_context(), timeout=30) as answer:  # it's on this PC, with a certificate of its own
                return json.load(answer)
        except urllib.error.HTTPError as problem:
            return {"error": problem.code}

    def type_pin(self, pin):
        """What the host does on Sunshine's page. Returns the name in the list there."""
        for _ in range(20):
            if waiting := self.ask("/api/pin").get("pairings"):
                if str(self.ask("/api/pin", {"pairing_id": waiting[0]["id"], "pin": pin, "name": "Phone"}).get("status")).lower() == "true":
                    return waiting[0]["name"]
            time.sleep(0.5)

    def left_screens_alone(self):
        log = (self.folder / "sunshine.log").read_text("utf-8", "replace")
        return screens() == self.screens and "change back the display" not in log and "Enabling all" not in log

    def close(self):
        self.process.kill()
        self.process.wait(10)
