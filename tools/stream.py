"""A second Sunshine for the tests, on its own ports and with its own login. The real one keeps running and isn't touched."""
import base64
import json
import secrets
import socket
import ssl
import subprocess
import time
import urllib.error
import urllib.request
from pathlib import Path

HOME = Path("C:/Program Files/Sunshine")
PORT = 48989  # its page is one port higher
HIDDEN = 0x08000000


class TestStream:
    def __init__(self, folder):
        self.folder, self.login = Path(folder), ("tester", secrets.token_hex(12))
        self.folder.mkdir(parents=True)
        inside = lambda name: (self.folder / name).as_posix()
        (self.folder / "apps.json").write_text('{"env": {}, "apps": [{"name": "Stardew Valley", "auto-detach": true}]}')
        real = (HOME / "config" / "sunshine.conf").read_text("utf-8").splitlines()
        settings = ["sunshine_name = Test", f"port = {PORT}", "origin_web_ui_allowed = pc", "keyboard = disabled", "mouse = disabled", "gamepad = x360", "gamepad_driver = vigembus",
                    "dd_configuration_option = disabled", "system_tray = disabled", "upnp = disabled", "stream_audio = disabled",
                    f"file_apps = {inside('apps.json')}", f"credentials_file = {inside('state.json')}", f"file_state = {inside('state.json')}", f"log_path = {inside('sunshine.log')}",
                    f"pkey = {inside('key.pem')}", f"cert = {inside('cert.pem')}", *(line for line in real if line.startswith("output_name"))]
        (self.folder / "sunshine.conf").write_text("\n".join(settings) + "\n", "utf-8")
        command = [str(HOME / "sunshine.exe"), inside("sunshine.conf")]
        quiet = {"cwd": HOME, "stdout": subprocess.DEVNULL, "stderr": subprocess.DEVNULL, "creationflags": HIDDEN}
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
            with urllib.request.urlopen(request, context=ssl._create_unverified_context(), timeout=10) as answer:  # it's on this PC, with a certificate of its own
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

    def close(self):
        self.process.kill()
        self.process.wait(10)
