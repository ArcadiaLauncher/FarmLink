"""A phone for the tests: Microsoft Edge without a window, with a small screen and several fingers.

Started by itself, it makes the website's picture of the touch controls: website/img/touch.webp"""
import base64
import itertools
import json
import os
import shutil
import socket
import subprocess
import tempfile
import time
import urllib.request
from pathlib import Path

EDGE = [Path(os.environ[name]) / "Microsoft/Edge/Application/msedge.exe" for name in ("ProgramFiles(x86)", "ProgramFiles") if name in os.environ]


class Phone:
    def __init__(self, *switches, port=9333, width=844, height=390):
        self.folder, self.numbers, self.fingers = tempfile.mkdtemp(prefix="farmlink-phone-"), itertools.count(1), {}
        edge = next((path for path in EDGE if path.exists()), None) or exit("Microsoft Edge isn't installed.")
        self.process = subprocess.Popen([edge, "--headless=new", f"--remote-debugging-port={port}", f"--user-data-dir={self.folder}", "--no-first-run", "--mute-audio",
                                         "--autoplay-policy=no-user-gesture-required", "--host-resolver-rules=MAP phone.test 127.0.0.1", *switches, "about:blank"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(100):
            try:
                page = next(tab for tab in json.load(urllib.request.urlopen(f"http://127.0.0.1:{port}/json")) if tab["type"] == "page")
                break
            except (OSError, StopIteration):
                time.sleep(0.1)
        self.line = socket.create_connection(("127.0.0.1", port), timeout=20)
        path = page["webSocketDebuggerUrl"].split(str(port), 1)[1]
        self.line.sendall(f"GET {path} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: {base64.b64encode(os.urandom(16)).decode()}\r\nSec-WebSocket-Version: 13\r\n\r\n".encode())
        self.rest = b""
        while b"\r\n\r\n" not in self.rest:
            self.rest += self.line.recv(4096)
        self.rest = self.rest.split(b"\r\n\r\n", 1)[1]
        self.size(width, height)
        self.ask("Emulation.setTouchEmulationEnabled", enabled=True, maxTouchPoints=5)
        self.ask("Emulation.setEmitTouchEventsForMouse", enabled=False)
        self.ask("Page.enable")

    def size(self, width, height):
        self.ask("Emulation.setDeviceMetricsOverride", width=width, height=height, deviceScaleFactor=2, mobile=True,
                 screenOrientation={"type": "landscapePrimary" if width > height else "portraitPrimary", "angle": 90 if width > height else 0})

    def _take(self, count):
        while len(self.rest) < count:
            piece = self.line.recv(65536)
            if not piece:
                raise ConnectionError("Edge closed the connection.")
            self.rest += piece
        taken, self.rest = self.rest[:count], self.rest[count:]
        return taken

    def ask(self, method, **params):
        number = next(self.numbers)
        data = json.dumps({"id": number, "method": method, "params": params}).encode()
        length = bytes([0x80 | len(data)]) if len(data) < 126 else b"\xfe" + len(data).to_bytes(2, "big") if len(data) < 65536 else b"\xff" + len(data).to_bytes(8, "big")
        self.line.sendall(b"\x81" + length + b"\0\0\0\0" + data)  # a mask of zeros changes nothing
        while True:
            message, last = b"", False
            while not last:
                first, second = self._take(2)
                size, last = second & 127, bool(first & 128)
                size = int.from_bytes(self._take({126: 2, 127: 8}[size]), "big") if size > 125 else size
                message += self._take(size)
            answer = json.loads(message)
            if answer.get("id") == number:
                if "error" in answer:
                    raise RuntimeError(f"{method}: {answer['error']}")
                return answer["result"]

    def open(self, url):
        self.ask("Page.navigate", url=url)
        self.wait("document.readyState === 'complete'")

    def run(self, script):
        answer = self.ask("Runtime.evaluate", expression=script, returnByValue=True, awaitPromise=True, userGesture=True)
        if "exceptionDetails" in answer:
            raise RuntimeError(answer["exceptionDetails"].get("exception", {}).get("description", answer["exceptionDetails"]))
        return answer["result"].get("value")

    def wait(self, script, seconds=15):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            try:
                if value := self.run(script):
                    return value
            except RuntimeError:
                pass  # the page is changing
            time.sleep(0.05)
        raise TimeoutError(f"The phone waited {seconds} s for: {script}")

    def middle(self, selector):
        return self.run(f"(() => {{ const r = document.querySelector({json.dumps(selector)}).getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; }})()")

    def _touch(self, kind, finger):
        x, y = self.fingers[finger]
        self.ask("Input.dispatchTouchEvent", type=kind, touchPoints=[{"x": x, "y": y, "id": finger}])  # only the finger that does something

    def down(self, finger, x, y):
        self.fingers[finger] = (x, y)
        self._touch("touchStart", finger)

    def move(self, finger, x, y):
        self.fingers[finger] = (x, y)
        self._touch("touchMove", finger)

    def up(self, finger):
        self._touch("touchEnd", finger)
        del self.fingers[finger]

    def tap(self, selector, seconds=0.05):
        self.down(9, *self.middle(selector))
        time.sleep(seconds)
        self.up(9)

    def picture(self, path):
        Path(path).parent.mkdir(exist_ok=True)
        Path(path).write_bytes(base64.b64decode(self.ask("Page.captureScreenshot", format="png")["data"]))

    def close(self):
        try:
            self.ask("Browser.close")
        except (OSError, RuntimeError):
            pass
        self.process.wait(10)
        shutil.rmtree(self.folder, ignore_errors=True)


def picture_for_website():
    """The real touch controls in front of FarmLink's own farm, because nothing from the game belongs on the website."""
    from PIL import Image
    root = Path(__file__).resolve().parent.parent
    folder = Path(tempfile.mkdtemp(prefix="farmlink-look-"))
    shutil.copytree(root / "phone" / "img", folder / "farmlink")
    for file in [*(root / "website" / "fonts").glob("*.ttf"), root / "src/FarmLink.Starter/Pictures/farm-spring.png"]:
        shutil.copy(file, folder / "farmlink")
    for name in ("controls.js", "controls.css"):
        shutil.copy(root / "phone" / name, folder)
    (folder / "look.html").write_text('''<!doctype html><link rel=stylesheet href=controls.css><script src=controls.js></script>
        <style>body { margin: 0; background: #79c943 url(farmlink/farm-spring.png) center top / auto 100% repeat-x; image-rendering: pixelated; height: 100vh; }</style><body>''', "utf-8")
    phone = Phone()
    try:
        phone.open((folder / "look.html").as_uri())
        phone.wait("document.fonts.status === 'loaded' && document.querySelector('[data-id=tool]') !== null")
        phone.down(1, 118, 270)
        phone.move(1, 150, 250)
        time.sleep(0.3)
        phone.picture(folder / "touch.png")
        Image.open(folder / "touch.png").convert("RGB").save(root / "website" / "img" / "touch.webp", lossless=True, quality=100, method=6)
    finally:
        phone.close()
        shutil.rmtree(folder, ignore_errors=True)


if __name__ == "__main__":
    picture_for_website()
