"""Start, control and stop the two test copies of the game.

    python tools/game.py start friend [extra arguments]
    python tools/game.py friend state
    python tools/game.py friend tap start
    python tools/game.py friend pad leftx=1
    python tools/game.py stop
"""
import json
import msvcrt
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

from common import GAME, ROOT, avoid_faulty_processors, deploy, no_protected_game

RUN = ROOT / "test-run"
REMEMBERING = threading.Lock()
PORTS = {"host": 50101, "friend": 50102}
LOGS = Path(os.environ["APPDATA"]) / "StardewValley" / "ErrorLogs"
NO_CONSOLE = 0x08000000
NO_LOG = "(no log)"
STARTING = threading.Lock()


class Copy:
    """One running copy of the game."""

    def __init__(self, role):
        self.role = role
        self.connection = None
        self.process = None
        self.launched = 0

    @property
    def folder(self):
        return RUN / self.role

    @property
    def mods(self):
        return RUN / f"mods-{self.role}"

    @property
    def test_switches(self):
        return ["--mods-path", str(self.mods), f"--farmlink-data={self.folder}", f"--testdriver-port={PORTS[self.role]}"]

    def start(self, *extra, timeout=90):
        args = [str(GAME / "StardewModdingAPI.exe"), "--no-terminal", f"--farmlink-{self.role}", *self.test_switches, *extra]
        no_protected_game()
        with STARTING, open(RUN / f"{self.role}-console.txt", "w") as console:
            self.started, self.launched = time.monotonic(), time.time() - 1
            self.process = subprocess.Popen(args, cwd=GAME, creationflags=NO_CONSOLE, stdin=subprocess.DEVNULL, stdout=console, stderr=console)
            remember(self.role, self.process.pid)
            # SMAPI crashes when two copies choose their log file at the same moment, so the next one waits for this one.
            while self.process.poll() is None and self.log() == NO_LOG and time.monotonic() < self.started + timeout:
                time.sleep(0.1)
        self.connect(timeout)
        return self

    def click_starter(self, starter, *extra):
        """Start it with FarmLink.exe, like the desktop shortcut does. Returns the running FarmLink.exe."""
        no_protected_game()
        self.started, self.launched = time.monotonic(), time.time() - 1
        return subprocess.Popen([str(starter), self.role, f"--farmlink-game={GAME}", *self.test_switches, *extra])

    def connect_to_started(self, timeout=60):
        self.connect(timeout)
        remember(self.role, self.state()["pid"])
        return self

    def connect(self, timeout=5):
        deadline = time.monotonic() + timeout
        while True:
            try:
                sock = socket.create_connection(("127.0.0.1", PORTS[self.role]), timeout=2)
                break
            except OSError:
                if self.process and self.process.poll() is not None:
                    raise SystemExit(f"The {self.role} copy closed with exit code {self.process.returncode} while starting.\n" + (RUN / f"{self.role}-console.txt").read_text()[-3000:])
                if time.monotonic() > deadline:
                    raise SystemExit(f"The {self.role} copy didn't answer within {timeout} seconds.\n" + self.log(tail=25))
                time.sleep(0.2)
        sock.settimeout(120)
        self.connection = sock.makefile("rw", encoding="utf-8", newline="\n")
        return self

    def ask(self, do, text=None, **values):
        self.connection.write(json.dumps({"do": do, "text": text, **values}) + "\n")
        self.connection.flush()
        answer = json.loads(self.connection.readline() or '{"error": "the copy closed"}')
        if "error" in answer:
            raise RuntimeError(f"{self.role}: {do}: {answer['error']}")
        return answer["ok"]

    def state(self):
        return self.ask("state")

    def wait(self, what, condition, timeout=60):
        """Wait until the state meets the condition. Returns the state, or raises with the last one."""
        deadline = time.monotonic() + timeout
        while True:
            state = self.state()
            if condition(state):
                return state
            if time.monotonic() > deadline:
                self.picture("timeout-" + self.role)
                raise TimeoutError(f"The {self.role} copy never got to: {what}.\n{json.dumps(state)}")
            time.sleep(0.1)

    def hold(self, seconds, pad="stream", **controls):
        """Hold sticks or buttons for a while, then let go."""
        self.ask("pad", pad=pad, set=controls)
        time.sleep(seconds)
        self.ask("pad", pad=pad, set={name: 0 for name in controls})
        time.sleep(0.15)

    def tap(self, button, pad="stream"):
        self.ask("tap", button, pad=pad)
        time.sleep(0.25)

    def picture(self, name):
        path = RUN / "pictures" / f"{name}.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        self.ask("screenshot", str(path))
        return path

    @property
    def pid(self):
        return json.loads((RUN / "running.json").read_text())[self.role]

    def quit(self):
        """Close it the normal way."""
        self.ask("quit")
        wait_until_closed(self.pid)

    def kill(self):
        """End it like a crash."""
        end(self.pid)

    def log(self, tail=None):
        """This copy's newest SMAPI log."""
        newest, found = self.launched, NO_LOG
        for path in LOGS.glob("SMAPI-latest*.txt"):
            try:
                changed, text = path.stat().st_mtime, path.read_text("utf-8", "replace")
            except FileNotFoundError:
                continue  # SMAPI deletes old logs whenever a copy starts
            if changed > newest and str(self.mods) in text:
                newest, found = changed, text
        return "\n".join(found.splitlines()[-tail:]) if tail else found

    def problems(self):
        """Warnings and errors in the log."""
        return [line for line in self.log().splitlines() if " ERROR " in line[:40] or " WARN " in line[:40] or " ALERT " in line[:40]]


def only_one_script():
    """Two test scripts at once would start and stop each other's copies."""
    guard = open(Path(tempfile.gettempdir()) / "farmlink-tools.lock", "w")
    try:
        msvcrt.locking(guard.fileno(), msvcrt.LK_NBLCK, 1)
    except OSError:
        raise SystemExit("Another test script is still running. Stop that one first.")
    return guard


def remember(role, pid):
    path = RUN / "running.json"
    with REMEMBERING:  # both copies can start at the same time
        running = json.loads(path.read_text()) if path.exists() else {}
        running[role] = pid
        path.write_text(json.dumps(running))


def is_running(pid):
    listed = subprocess.run(["tasklist", "/FI", f"PID eq {pid}", "/FO", "CSV", "/NH"], capture_output=True, text=True).stdout
    return "StardewModdingAPI.exe" in listed


def wait_until_closed(pid, timeout=30):
    deadline = time.monotonic() + timeout
    while is_running(pid):
        if time.monotonic() > deadline:
            raise TimeoutError(f"The copy with process id {pid} is still running after {timeout} seconds.")
        time.sleep(0.2)
    time.sleep(0.5)  # until Windows lets go of its files


def end(pid):
    subprocess.run(["taskkill", "/F", "/PID", str(pid)], capture_output=True)
    wait_until_closed(pid)


def stop_all():
    """Stop only the copies that these tools started, and wait until they have let go of their files."""
    path = RUN / "running.json"
    for role, pid in (json.loads(path.read_text()) if path.exists() else {}).items():
        if not is_running(pid):
            continue
        end(pid)
        print(f"Stopped the {role} copy ({pid}).")
    path.unlink(missing_ok=True)


def host_settings(window_mode):
    """Write the host copy's settings: 0 is full screen without a border, 1 a small window. The game fills in the rest."""
    (RUN / "host" / "startup_preferences").write_text(
        f"<StartupPreferences><windowMode>{window_mode}</windowMode><displayIndex>0</displayIndex></StartupPreferences>", "utf-8")


def prepare(clean=True):
    """Build both mods, put them in empty test folders and let the host copy open in a small window."""
    if clean and RUN.exists():
        shutil.rmtree(RUN)
    for role in PORTS:
        (RUN / role).mkdir(parents=True, exist_ok=True)
        for project in ("FarmLink", "FarmLink.TestDriver"):
            target = RUN / f"mods-{role}" / project
            if role == "host":
                deploy(project, target.parent)
            else:
                shutil.copytree(RUN / "mods-host" / project, target, dirs_exist_ok=True)
    if clean:
        host_settings(window_mode=1)


if __name__ == "__main__":
    avoid_faulty_processors()
    if sys.argv[1:2] in (["prepare"], ["update"], ["start"], ["stop"]):
        guard = only_one_script()
    match sys.argv[1:]:
        case ["prepare"]:
            stop_all()
            prepare()
        case ["update"]:
            stop_all()
            prepare(clean=False)
        case ["start", role, *extra]:
            copy = Copy(role).start(*extra)
            print(f"{role} answers after {time.monotonic() - copy.started:.1f} s")
        case ["stop"]:
            stop_all()
        case [role, "log"]:
            print(Copy(role).log())
        case [role, "problems"]:
            print("\n".join(Copy(role).problems()) or "none")
        case [role, "picture", name]:
            print(Copy(role).connect().picture(name))
        case [role, "pad", *controls]:
            print(Copy(role).connect().ask("pad", set={name: float(value) for name, value in (c.split("=") for c in controls)}))
        case [role, do, *text]:
            *words, last = [do, *text]
            values = {}
            if "=" in last:
                name, value = last.split("=")
                values, words = {name: int(value)}, words
            else:
                words.append(last)
            print(json.dumps(Copy(role).connect().ask(words[0], " ".join(words[1:]) or None, **values)))
        case _:
            print(__doc__)
