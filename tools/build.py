"""Build the mod and its app.

--install   also put them into the game, with FarmLink's app on the desktop
--package   also make the file that people download: release/FarmLink.zip"""
import json
import shutil
import subprocess
import sys
import zipfile

from common import GAME, MACHINE, ROOT, avoid_faulty_processors, build, deploy


def package():
    """A zip with one folder that belongs into the game's Mods folder."""
    mod, app = build("FarmLink"), build("FarmLink.Starter")
    version, inside = json.loads((mod / "manifest.json").read_text("utf-8"))["Version"], (app / "FarmLink.exe").read_bytes()
    if f"{version}.0".encode("utf-16-le") not in inside:  # the updater refuses a release whose parts don't match
        raise SystemExit(f"FarmLink.exe isn't version {version}. Change the version in both projects and in manifest.json.")
    file = ROOT / "release" / "FarmLink.zip"
    with zipfile.ZipFile(file, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as package:
        for source in (mod / "manifest.json", mod / "FarmLink.dll", app / "FarmLink.exe"):
            package.write(source, f"FarmLink/{source.name}")
    return file


avoid_faulty_processors()
if "--install" in sys.argv:
    folder = deploy("FarmLink", GAME / "Mods")
    app, old = folder / "FarmLink.exe", folder / "FarmLink.old.exe"
    built = build("FarmLink.Starter") / "FarmLink.exe"
    try:
        old.unlink(missing_ok=True)
        shutil.copy(built, app)
    except PermissionError:  # the app is open: Windows can't replace it, but it can rename it
        if not old.exists():
            app.rename(old)
        shutil.copy(built, app)
        print("FarmLink is open. Close it and open it again to get the new version.")
    settings = folder / "config.json"
    if not settings.exists():  # the mod adds all other settings at the first start
        settings.write_text(json.dumps({"SkipProcessors": MACHINE.get("skipProcessors", [])}), "utf-8")
    print("Installed to", folder)
    subprocess.run([folder / "FarmLink.exe", "shortcut"], check=True)
elif "--package" in sys.argv:
    print("Package:", package())
else:
    print("Built in", build("FarmLink"), "and", build("FarmLink.Starter"))
