"""Shared by the tools: this PC's settings and the rule to stay off its faulty processor core."""
import csv
import ctypes
import json
import os
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MACHINE = json.loads((ROOT / "tools" / "machine.json").read_text())
GAME = Path(MACHINE["gamePath"])
PROTECTED_GAMES = ("rainbowsix", "robloxplayer", "fortnite", "valorant", "r5apex", "cod", "destiny2", "eldenring", "tslgame", "cs2", "dayz", "rustclient")


def avoid_faulty_processors():
    """Keep this process, and everything it starts, off the processors in machine.json."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.GetCurrentProcess.restype = ctypes.c_void_p
    kernel.GetProcessAffinityMask.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_size_t), ctypes.POINTER(ctypes.c_size_t)]
    kernel.SetProcessAffinityMask.argtypes = [ctypes.c_void_p, ctypes.c_size_t]
    own, system = ctypes.c_size_t(), ctypes.c_size_t()
    kernel.GetProcessAffinityMask(kernel.GetCurrentProcess(), ctypes.byref(own), ctypes.byref(system))
    mask = system.value
    for number in MACHINE.get("skipProcessors", []):
        mask &= ~(1 << number)
    if not kernel.SetProcessAffinityMask(kernel.GetCurrentProcess(), mask):
        raise ctypes.WinError(ctypes.get_last_error())


def no_protected_game():
    """Never open test windows while a game with anti-cheat is open. One without a window has been closed and only left a process behind."""
    user, with_window = ctypes.WinDLL("user32"), set()

    @ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
    def look(window, _):
        if user.IsWindowVisible(ctypes.c_void_p(window)):
            process = ctypes.c_ulong()
            user.GetWindowThreadProcessId(ctypes.c_void_p(window), ctypes.byref(process))
            with_window.add(process.value)
        return True

    user.EnumWindows(look, None)
    listed = subprocess.run(["tasklist", "/FO", "CSV", "/NH"], capture_output=True, text=True).stdout
    for name, process, *_ in csv.reader(listed.splitlines()):
        if name.lower().startswith(PROTECTED_GAMES) and int(process) in with_window:
            raise SystemExit(f"{name} is open. Close that game before testing.")


def build(project, version=None, to=None):
    """Build one project and return the folder with its files. The tests can ask for another version, in a folder of its own."""
    if project == "FarmLink.Starter":
        build("FarmLink")  # the app contains the mod
    env = os.environ | {"DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1"}
    folder = ROOT / "src" / project
    result = subprocess.run([MACHINE["dotnet"], "build", str(folder), "-c", "Release", "-v", "quiet", "--disable-build-servers", f"-p:GamePath={GAME}",
                             *([f"-p:Version={version}", f"-p:OutputPath={to}{os.sep}", f"-p:IntermediateOutputPath={to}-parts{os.sep}"] if to else [])],
                            env=env, capture_output=True, text=True)
    if result.returncode:
        raise SystemExit("\n".join(sorted(set(line for line in result.stdout.splitlines() if "error" in line))) or result.stdout + result.stderr)
    return Path(to) if to else folder / "bin" / "Release"


def deploy(project, mods_folder):
    """Copy a built mod into a mods folder. Its config.json stays as it is."""
    source, target = build(project), Path(mods_folder) / project
    target.mkdir(parents=True, exist_ok=True)
    for name in ("manifest.json", f"{project}.dll", f"{project}.pdb"):
        (target / name).write_bytes((source / name).read_bytes())
    return target
