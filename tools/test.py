"""Check FarmLink with two real copies of the game on a throwaway farm.

    python tools/test.py                    every group, from an empty folder
    python tools/test.py controllers lag    only these, on the copies that are already running

Everything happens in test-run/. The group "untouched" proves that your own farms weren't touched.
Add --keep to leave the copies running afterwards.
"""
import ctypes
import hashlib
import json
import os
import random
import secrets
import shutil
import socket
import statistics
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
import winreg
import zipfile
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from types import SimpleNamespace

import pad
import screen
import sound
import stream
from common import GAME, ROOT, avoid_faulty_processors, build
from mailbox import TestMailbox
from phone import Phone
from router import OUTSIDE, TestRouter
from game import LOGS, RUN, Copy, host_settings, is_running, only_one_script, prepare, stop_all, wait_until_closed

STREAM, SERIES_X = "045E:028E", "045E:0B12"  # the streaming program's controller, and one of the host's own
FRIEND_SOUND = "Steam Streaming Speakers"  # an output that comes with Steam and can't be heard in the room
results = []


def check(what, ok, evidence=""):
    results.append((what, bool(ok)))
    print(f"  {'PASS' if ok else 'FAIL'}  {what}" + (f"  [{evidence}]" if evidence != "" else ""), flush=True)
    return ok


def start(role, *extra):
    copy = Copy(role)
    try:
        return copy.connect(timeout=0)
    except SystemExit:
        return copy.start(*extra, timeout=120)


def ready():
    """Both farmers in the farm and able to move. Starts and creates whatever is missing."""
    with ThreadPoolExecutor() as pool:
        host, friend = pool.map(lambda args: start(*args), [("host",), ("friend", "--farmlink-windowed")])
    if not host.state()["inWorld"]:
        state = host.wait("the farm or the co-op menu", lambda s: s["inWorld"] or s["subMenu"] == "CoopMenu")
        if not state["inWorld"]:
            host.ask("new farm", "Hosty", cabins=2)
    host.wait("the farm", lambda s: s["inWorld"])
    if friend.state()["waiting"] == "Away" and not friend.state()["plugged"]:  # its farmer left because an earlier test took the controller away
        friend.ask("plug", STREAM)
    if friend.wait("joining", lambda s: s["inWorld"])["menu"] == "CharacterCustomization":
        friend.ask("finish farmer", "Buddy")
    host.wait("both farmers", lambda s: len(s["online"]) == 2)
    for copy in (host, friend):
        time.sleep(0.3)
        if copy.state()["menu"] not in (None, "CharacterCustomization"):
            copy.ask("close menu")
        copy.wait("standing in the farm", lambda s: s["canMove"])
    for copy in (host, friend):
        copy.ask("step aside")
        if "stream" not in copy.state()["plugged"]:
            copy.ask("plug", STREAM)
    time.sleep(0.5)
    return host, friend


def spot(copy):
    me = copy.state()["me"]
    return me["location"], me["x"], me["y"]


def push(host, friend, pad="stream", seconds=0.4, **controls):
    """Do the same on the same controller in both copies, because Windows shows every controller to both. Says who moved."""
    before = spot(host), spot(friend)
    with ThreadPoolExecutor() as pool:
        list(pool.map(lambda copy: copy.hold(seconds, pad=pad, **controls), (host, friend)))
    after = spot(host), spot(friend)
    return {"host": before[0] != after[0], "friend": before[1] != after[1]}


def test_join():
    """The friend waits, joins by itself and creates a farmer."""
    with ThreadPoolExecutor() as pool:
        friend_start = pool.submit(start, "friend", "--farmlink-windowed")
        host_start = pool.submit(start, "host")
        friend, host = friend_start.result(), host_start.result()
    state = friend.wait("the waiting screen", lambda s: s["waiting"])
    check("friend waits while no farm is open", state["waiting"] == "FarmClosed", f"{time.monotonic() - friend.started:.0f} s after starting")
    check("friend's window never takes the focus", not state["inFront"] and state["active"])
    check("friend's settings: controller on, no waiting for the screen", state["gamepadMode"] == "ForceOn" and state["controllerMode"] and not state["vsync"])
    host.wait("the co-op menu", lambda s: s["subMenu"] == "CoopMenu")
    check("host starts in the list of farms to open", True)

    host.ask("new farm", "Hosty", cabins=2)
    host.wait("the farm", lambda s: s["inWorld"])
    opened = time.monotonic()
    state = friend.wait("creating a farmer", lambda s: s["menu"] == "CharacterCustomization", 30)
    check("friend joins by itself once the farm opens", True, f"{time.monotonic() - opened:.1f} s")
    friend.ask("plug", STREAM)
    time.sleep(0.4)
    for button in ("right", "up", "up", "up", "up", "up"):
        if friend.state()["selected"] == 536:
            break
        friend.tap(button)
    friend.tap("a")
    check("friend can type a name with the controller", friend.wait("the on-screen keyboard", lambda s: s["typing"], 5)["typing"])
    friend.tap("start")
    friend.wait("closing the keyboard", lambda s: not s["typing"], 5)
    friend.ask("finish farmer", "Buddy")
    friend.wait("standing in the farm", lambda s: s["canMove"])
    both = lambda state: sorted(farmer["name"] for farmer in state["online"]) == ["Buddy", "Hosty"]
    host.wait("the friend's name to arrive", both, 3)
    check("host sees both farmers", True)


def real_pads():
    """How many Xbox controllers Windows has. Sunshine keeps one plugged in after somebody has left the stream."""
    state = (ctypes.c_byte * 16)()
    return sum(ctypes.windll.xinput1_4.XInputGetState(slot, state) == 0 for slot in range(4))


def test_controllers():
    """Every controller belongs to one player."""
    others = real_pads()  # the test's own ones only exist inside the two copies
    host, friend = ready()
    counts = host.state()["pads"], friend.state()["pads"]
    check("the streamed controller only exists for the friend", counts == (0, 1), f"host sees {counts[0]}, friend sees {counts[1]}")
    moved = push(host, friend, leftx=-1)
    check("it moves only the friend, whose window is in the background", moved == {"host": False, "friend": True} and not friend.state()["inFront"], moved)
    time.sleep(0.5)
    x = spot(friend)[1]
    seen = next(farmer["x"] for farmer in host.state()["online"] if farmer["name"] == "Buddy")
    check("the host's copy sees the friend walk", abs(seen - x) < 4, f"{seen:.0f} and {x:.0f}")
    host.tap("start")
    state = host.state()
    check("its Start button doesn't open split screen or a menu for the host", state["copies"] == 1 and state["menu"] is None)

    for copy in (host, friend):
        copy.ask("plug", SERIES_X, pad="own")
    time.sleep(0.3)
    counts = host.state()["pads"], friend.state()["pads"]
    check("the host's own controller only exists for the host", counts == (1, 1), f"each sees {counts}")
    moved = push(host, friend, pad="own", leftx=-1)
    check("it moves only the host", moved == {"host": True, "friend": False}, moved)
    moved = push(host, friend, leftx=1)
    check("with both plugged in, the streamed one still moves only the friend", moved == {"host": False, "friend": True}, moved)
    push(host, friend, pad="own", leftx=1)
    for copy in (host, friend):
        copy.ask("unplug", pad="own")
    time.sleep(0.5)
    if host.state()["menu"]:
        host.ask("close menu")  # the game pauses when your own controller goes away

    for copy in (host, friend):
        copy.ask("unplug")
    time.sleep(0.5)
    state = friend.state()
    check("the friend's game stays as it is when their controller drops out", state["pads"] == min(others, 1) and state["menu"] is None)
    for copy in (host, friend):
        copy.ask("plug", STREAM)
    time.sleep(0.5)
    moved = push(host, friend, leftx=-1)
    check("and it works again when it comes back", moved == {"host": False, "friend": True}, moved)

    for copy in (host, friend):
        copy.ask("plug", STREAM, pad="double")  # SDL sometimes lists one controller twice, and only one of the two moves
    time.sleep(0.3)
    counts = friend.state()["pads"]
    moved = [push(host, friend, pad=name, leftx=way)["friend"] for name, way in (("double", 1), ("stream", -1), ("double", 1))]
    check("a controller that is listed twice counts once, and the one that moves is used", counts == 1 and all(moved), f"{counts}, {moved}")
    for copy in (host, friend):
        copy.ask("unplug", pad="double")
    time.sleep(0.3)
    check("also when the double goes away", push(host, friend, leftx=-1)["friend"])

    before = host.state()["rumbles"], friend.state()["rumbles"]
    for copy in (host, friend):
        copy.ask("rumble")
    time.sleep(0.3)
    felt = host.state()["rumbles"] > before[0], friend.state()["rumbles"] > before[1]
    check("the friend feels only their own game's rumble", felt == (False, True), f"from the host's game {felt[0]}, from the friend's {felt[1]}")

    host.ask("patch off", "PadFilter")
    moved = push(host, friend, leftx=1)
    host.ask("patch on", "PadFilter")
    host.ask("close menu")
    if others:
        print("    left out: the proof that the host would move without the filter, because another controller is plugged in")
    else:
        check("(proof) without the filter this test sees the host move too", moved["host"], moved)
    friend.ask("patch off", "KeepRunning")
    moved = push(host, friend, leftx=-1)
    friend.ask("patch on", "KeepRunning")
    check("(proof) without FarmLink a background copy ignores the controller", not moved["friend"], moved)
    check("and it works again afterwards", push(host, friend, leftx=1) == {"host": False, "friend": True})
    friend.ask("window event", number=13)  # what the window hears when somebody clicks on another one
    time.sleep(0.3)
    check("it goes on working after its window has lost the focus", push(host, friend, leftx=-1) == {"host": False, "friend": True} and friend.state()["active"])


def test_gamepad():
    """The same with a virtual controller in Windows itself, like the one that Sunshine plugs in."""
    host, friend = ready()
    for copy in (host, friend):
        copy.ask("unplug")
    time.sleep(0.5)
    pointer = host.state()["realPointer"]
    virtual = pad.Pad()
    try:
        friend.wait("the controller", lambda s: s["pads"] == 1, 10)
        check("a controller like Sunshine's only exists for the friend", host.state()["pads"] == 0)
        before = spot(host), spot(friend)
        virtual.hold(0.5, leftx=-1)
        moved = {"host": spot(host) != before[0], "friend": spot(friend) != before[1]}
        check("it moves only the friend, whose window is in the background", moved == {"host": False, "friend": True} and not friend.state()["inFront"], moved)
        virtual.tap("start")
        menus = host.state()["menu"], friend.state()["menu"]
        check("its Start button opens the friend's menu, and nothing for the host", menus[0] is None and menus[1] is not None and host.state()["copies"] == 1, menus)
        virtual.hold(0.5, rightx=1, righty=1)
        check("neither Windows nor Steam moves your mouse with it", host.state()["realPointer"] == pointer, f"{pointer} and {host.state()['realPointer']}")
        virtual.tap("b")
        friend.wait("no menu", lambda s: s["menu"] is None, 5)

        for copy in (host, friend):
            count = len(virtual.rumbles)
            copy.ask("rumble")
            time.sleep(0.5)
            check(f"it {'shakes' if copy is friend else 'stays still'} when the {copy.role}'s game rumbles", (len(virtual.rumbles) > count) == (copy is friend))

        delays = stick_to_picture(friend, virtual)
        check("a stick movement is in the finished picture within two frames", statistics.median(delays) < 17 and max(delays) < 34,
              f"middle {statistics.median(delays):.1f} ms, slowest {max(delays):.1f} ms")
    finally:
        virtual.unplug()
    friend.wait("the controller to go", lambda s: s["pads"] == 0, 10)
    virtual = pad.Pad()
    try:
        friend.wait("the controller", lambda s: s["pads"] == 1, 10)
        before = spot(friend)
        virtual.hold(0.5, leftx=1)
        check("after a break in the stream it works again", spot(friend) != before)
    finally:
        virtual.unplug()


def stick_to_picture(copy, virtual, samples=40):
    """Move the virtual controller's stick at random moments. How long until the finished picture shows it, in milliseconds."""
    clock, delays = ctypes.c_int64(), []
    ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(clock))
    ticks_per_ms = clock.value / 1000
    with ThreadPoolExecutor(1) as pool:
        for _ in range(samples):
            shown = pool.submit(copy.ask, "when shown")
            time.sleep(random.uniform(0.06, 0.09))
            ctypes.windll.kernel32.QueryPerformanceCounter(ctypes.byref(clock))
            virtual.set(rightx=1)
            delays.append((shown.result() - clock.value) / ticks_per_ms)
            virtual.set()
    return delays


def test_pointer():
    """The friend's menus never touch the real mouse."""
    host, friend = ready()
    friend.tap("b")
    friend.wait("the menu", lambda s: s["menu"] == "GameMenu", 5)
    first, hits, places = friend.state(), 0, set()
    state = first
    for button in ("right", "right", "down", "left", "down", "right") * 2:
        real = state["realPointer"]
        friend.tap(button)
        state = friend.state()
        places.add(tuple(state["gamePointer"]))
        spot_on_screen = [state["window"][i] + state["gamePointer"][i] for i in (0, 1)]
        # it has to move there too, because somebody's mouse may just rest at that place
        hits += state["realPointer"] != real and all(abs(spot_on_screen[i] - state["realPointer"][i]) < 45 for i in (0, 1))
    asked = state["pointerMoves"] - first["pointerMoves"]
    friend.picture("friend-menu")
    friend.tap("b")
    check("friend's pointer follows the controller", len(places) > 3, f"{len(places)} places")
    check("the real pointer never goes along", hits == 0 and asked > 0, f"the game tried {asked} times")
    check("the menu closes again", friend.wait("no menu", lambda s: s["menu"] is None, 5)["menu"] is None)


def test_lag():
    """How long a stick movement takes until the finished picture, in the friend's copy."""
    _, friend = ready()
    friend.ask("patch off", "FreshInput")
    before = friend.ask("latency", samples=60)
    friend.ask("patch on", "FreshInput")
    after = friend.ask("latency", samples=60)
    describe = lambda times: f"middle {statistics.median(times):.1f} ms, slowest {max(times):.1f} ms"
    print(f"        normal game: {describe(before)}\n        FarmLink:    {describe(after)}")
    check("FarmLink answers sooner than the normal game", statistics.median(after) < statistics.median(before) - 10)
    check("and within two frames", statistics.median(after) < 33.4)


def check_speed(host, friend, seconds):
    """Measure while the friend walks around."""
    host.wait("the clock's first step, when the game itself stutters once", lambda s: s["time"] != 600, 20)
    time.sleep(0.5)
    for copy in (host, friend):
        copy.ask("speed")
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        friend.hold(0.4, leftx=1)
        friend.hold(0.4, leftx=-1)
    for copy in (host, friend):
        speed = copy.ask("speed")
        check(f"{copy.role} runs at full speed", speed["updatesPerSecond"] > 59 and speed["framesPerSecond"] > 58 and speed["longestGapMs"] < 60, speed)
        check(f"{copy.role} doesn't keep a processor core busy for nothing", speed["processorCores"] < 0.8, f"{speed['processorCores']} cores")


def test_speed():
    """Both copies keep 60 updates and pictures a second."""
    check_speed(*ready(), seconds=12)


def go_to_sleep(friend):
    """Walk into bed and say yes, all with the controller."""
    friend.ask("pad", set={"leftx": 1})
    friend.wait("the question in bed", lambda s: s["menu"] == "DialogueBox", 10)
    friend.ask("pad", set={"leftx": 0})
    for _ in range(6):  # the first press only finishes the text
        if friend.state()["menu"] != "DialogueBox":
            break
        friend.tap("a")
        time.sleep(0.3)
    friend.wait("waiting for the other player", lambda s: s["menu"] == "ReadyCheckDialog", 5)


def test_night():
    """Sleeping saves the farm once, in the host's folder."""
    host, friend = ready()
    day = host.state()["day"]
    go_to_sleep(friend)
    check("the friend can go to bed with the controller", True)
    time.sleep(1)
    friend.picture("friend-in-bed")
    host.ask("go to bed")
    time.sleep(0.2)
    host.ask("sleep")
    for copy in (host, friend):
        copy.wait("the next morning", lambda s: s["inWorld"] and s["day"] == day + 1 and s["canMove"], 60)
    check("both wake up the next day", True, f"day {day + 2}")
    saves = [path.name for path in (host.folder / "Saves").iterdir()]
    saved = (host.folder / "Saves" / saves[0] / saves[0]).read_text("utf-8")
    check("the host's copy saved the farm with both farmers", len(saves) == 1 and all(f"<name>{name}</name>" in saved for name in ("Hosty", "Buddy")), saves)
    own = [str(path.relative_to(friend.folder)) for path in friend.folder.rglob("*") if path.is_file()]
    check("the friend's copy wrote no farm", not any("Saves" in name for name in own), own)


def test_away():
    """A farmer whose controller is gone doesn't keep the host waiting."""
    host, friend = ready()
    mine, place = farmer_id(friend), spot(friend)
    friend.ask("away limits", leave=3, close=600)
    friend.ask("unplug")
    friend.wait("the 'you were away' screen", lambda s: s["waiting"] == "Away", 15)
    host.wait("being alone", lambda s: len(s["online"]) == 1, 15)
    check("without a controller the friend's farmer leaves, so the host can sleep", True)
    time.sleep(3)
    friend.picture("friend-Away")
    check("it stays away until there's a controller", friend.state()["waiting"] == "Away")
    friend.ask("plug", STREAM)
    friend.wait("back in the farm", lambda s: s["canMove"], 30)
    check("then it returns by itself to the same place", farmer_id(friend) == mine and spot(friend) == place, spot(friend))

    friend.ask("away limits", leave=2, close=5)
    friend.ask("unplug")
    wait_until_closed(friend.pid)
    check("a copy that nobody uses any more closes", True)

    # Sunshine leaves the controller plugged in when the connection breaks off, but its log says that nobody is there
    folder = RUN / "broken stream"
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir()
    log = folder / "sunshine.log"
    log.write_text("[time]: Info: CLIENT DISCONNECTED\n")  # from an earlier stream, so it doesn't count
    stream_says = lambda what: log.open("a").write(f"[time]: Info: CLIENT {what}\n")
    friend = Copy("friend")
    starter = friend.click_starter(starter_with(), "--farmlink-windowed", f"--folder={folder}")
    friend.connect_to_started()
    friend.ask("plug", STREAM)
    stream_says("CONNECTED")
    friend.wait("the farm", lambda s: s["canMove"], 60)
    friend.ask("away limits", leave=3, close=600)
    time.sleep(5)
    check("while somebody watches, the farmer stays", friend.state()["inWorld"])
    stream_says("DISCONNECTED")
    friend.wait("the 'you were away' screen", lambda s: s["waiting"] == "Away", 15)
    host.wait("being alone", lambda s: len(s["online"]) == 1, 15)
    check("when the stream breaks off, the farmer leaves although the controller stays plugged in", friend.state()["pads"] == 1)
    stream_says("CONNECTED")
    friend.wait("back in the farm", lambda s: s["canMove"], 30)
    check("and it returns with the stream", farmer_id(friend) == mine)
    friend.quit()
    check("the starter ends with the game", starter.wait(10) == 0)


def farmer_id(copy):
    return copy.state()["me"]["id"]


def test_comeback():
    """The friend gets back into the same farmer, whatever happens."""
    host, friend = ready()
    mine = farmer_id(friend)

    friend.ask("to title")
    friend.wait("the 'you left' screen", lambda s: s["waiting"] == "LeftFarm")
    time.sleep(1.5)
    friend.picture("friend-left")
    check("leaving shows a choice instead of joining again right away", friend.state()["waiting"] == "LeftFarm")
    host.ask("busy")
    friend.tap("a")
    friend.wait("the 'farm is busy' screen", lambda s: s["waiting"] == "FarmBusy", 10)
    time.sleep(0.5)
    friend.picture("friend-FarmBusy")
    check("while the farm is busy, A shows that the friend has to wait", True)
    host.ask("not busy")
    free = time.monotonic()
    friend.wait("back in the farm", lambda s: s["canMove"], 45)
    check("then the friend joins as the same farmer", farmer_id(friend) == mine, f"{time.monotonic() - free:.1f} s")

    friend.kill()
    crashed = time.monotonic()
    friend = Copy("friend").start("--farmlink-windowed", timeout=120)
    reasons = set()
    while not (state := friend.state())["canMove"]:
        if state["waiting"]:
            if state["waiting"] not in reasons:
                friend.picture("friend-" + state["waiting"])
            reasons.add(state["waiting"])
        if time.monotonic() - crashed > 120:
            raise TimeoutError(f"The friend didn't get back in after a crash. {state}")
        time.sleep(0.2)
    check("after a crash the friend gets the same farmer back", farmer_id(friend) == mine, f"{time.monotonic() - crashed:.0f} s, screens on the way: {sorted(reasons)}")
    friend.ask("plug", STREAM)
    farm = host.state()["farm"]

    host.quit()
    state = friend.wait("the waiting screen", lambda s: s["waiting"], 60)
    check("when the host stops, the friend waits", state["waiting"] in ("ConnectionLost", "FarmClosed"), state["waiting"])
    friend.wait("noticing the farm is closed", lambda s: s["waiting"] == "FarmClosed", 20)
    time.sleep(1)
    host = Copy("host").start(timeout=120)
    state = host.wait("the farm", lambda s: s["inWorld"], 60)
    check("next time the host's farm opens by itself", state["farm"] == farm and state["multiplayer"] == 2, f"{time.monotonic() - host.started:.0f} s after starting")
    friend.wait("back in the farm", lambda s: s["canMove"], 60)
    check("and the friend is back in by itself, as the same farmer", farmer_id(friend) == mine)
    check("without ever creating a second farmer", len(host.state()["online"]) == 2)

    asked = time.monotonic()
    close_like_sunshine(friend.pid)
    wait_until_closed(friend.pid)
    closed = time.monotonic()
    host.wait("being alone", lambda s: len(s["online"]) == 1, 20)
    check("ending the game in Moonlight takes the friend out of the farm in time", closed - asked < 9, f"closed after {closed - asked:.1f} s, gone for the host after {time.monotonic() - asked:.1f} s")


def message_box(process, timeout=20, title="FarmLink", yes=False):
    """Wait for a message from this program. Returns its text and closes it, or says yes to it."""
    user, deadline = ctypes.WinDLL("user32"), time.monotonic() + timeout
    user.FindWindowExW.restype = user.GetDlgItem.restype = ctypes.c_void_p
    user.FindWindowExW.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_wchar_p]
    user.GetDlgItem.argtypes, user.PostMessageW.argtypes = [ctypes.c_void_p, ctypes.c_int], [ctypes.c_void_p, ctypes.c_uint, ctypes.c_size_t, ctypes.c_ssize_t]
    user.GetWindowTextW.argtypes, user.GetWindowThreadProcessId.argtypes = [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int], [ctypes.c_void_p, ctypes.c_void_p]
    while time.monotonic() < deadline:
        window = None
        while window := user.FindWindowExW(None, window, "#32770", title):
            owner, text = ctypes.c_ulong(), ctypes.create_unicode_buffer(1000)
            user.GetWindowThreadProcessId(window, ctypes.byref(owner))
            if owner.value == process.pid:
                if not user.GetWindowTextW(user.GetDlgItem(window, 0xFFFF), text, 1000):
                    continue  # it's only just opening
                user.PostMessageW(window, *((0x111, 1, 0) if yes else (0x10, 0, 0)))  # the OK button, or WM_CLOSE
                return text.value
        time.sleep(0.1)
    raise TimeoutError("FarmLink.exe showed no message.")


def stream_takes_sound(own):
    """Do what Sunshine does when a stream starts, and return how many seconds pass until the host's outputs are back."""
    theirs = next(output for output, name in sound.outputs().items() if FRIEND_SOUND in name)
    begin = time.monotonic()
    try:
        for use in sound.USES:
            sound.set_default(theirs, use)
        while sound.defaults() != own and time.monotonic() - begin < 3:
            time.sleep(0.01)
        return time.monotonic() - begin
    finally:
        for use in sound.USES:
            if sound.defaults()[use] == theirs:
                sound.set_default(own[use], use)


def starter_with(**settings):
    """A folder with FarmLink.exe and these settings, which the friend's copy gets too."""
    starter = RUN / "starter" / "FarmLink.exe"
    starter.parent.mkdir(exist_ok=True)
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", starter)
    for folder in (starter.parent, RUN / "mods-friend" / "FarmLink"):
        (folder / "config.json").write_text(json.dumps(settings))
    return starter


def close_like_sunshine(*processes):
    """Ask every window of these programs to close, as Sunshine does when the friend ends the game in Moonlight."""
    def ask(window, _):
        owner = ctypes.c_ulong()
        user.GetWindowThreadProcessId(ctypes.c_void_p(window), ctypes.byref(owner))
        if owner.value in processes:
            user.SendNotifyMessageW(ctypes.c_void_p(window), 0x10, None, None)  # WM_CLOSE
        return True
    user = ctypes.WinDLL("user32")
    user.EnumWindows(ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)(ask), None)


COVER, PRIVATE = (18, 24, 48), (255, 0, 255)  # the background of the cover, and of the window that stands for the host's private things
PRIVATE_WINDOW = """
import ctypes, sys, threading, tkinter
user = ctypes.WinDLL('user32')
before = user.GetForegroundWindow()
window = tkinter.Tk()
window.overrideredirect(True)
window.geometry(sys.argv[1])
window.configure(bg='#ff00ff')
window.update()
window.focus_force()
print(int(window.wm_frame(), 16), flush=True)
orders = {'leave': lambda: user.SetForegroundWindow(ctypes.c_void_p(before)),
          'stay in front': lambda: window.attributes('-topmost', True), 'be normal': lambda: window.attributes('-topmost', False)}
threading.Thread(target=lambda: [window.after(0, orders[line.strip()]) for line in sys.stdin], daemon=True).start()
window.after(90000, window.destroy)
window.mainloop()
"""


def test_cover():
    """The friend never sees what else is open on that screen, not before, during or after the game."""
    stop_all()
    user = ctypes.WinDLL("user32")
    user.GetForegroundWindow.restype = ctypes.c_void_p
    _, other, *_ = displays()
    starter, friend, pictures = starter_with(), Copy("friend"), RUN / "pictures"
    pictures.mkdir(exist_ok=True)
    # the worst case: the host has just used a window on that screen
    private = subprocess.Popen([sys.executable, "-c", PRIVATE_WINDOW, f"{other[2] - other[0]}x{other[3] - other[1]}+{other[0]}+{other[1]}"],
                               stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, bufsize=1)
    private_window = int(private.stdout.readline())
    seen, watching = [], True
    shows = lambda colour: screen.share(other, *colour)
    game_shows = lambda: shows(COVER) < 0.05 and shows(PRIVATE) == 0

    def watch():
        while watching:
            seen.append((time.monotonic(), shows(PRIVATE)))
            time.sleep(0.01)

    try:
        first = subprocess.Popen([str(starter), "cover"])  # Windows checks a new file when it starts for the first time, and that takes longer
        while shows(COVER) < 0.5:
            time.sleep(0.05)
        first.kill()
        while shows(PRIVATE) < 0.99:
            time.sleep(0.05)
        with ThreadPoolExecutor(1) as pool:
            pool.submit(watch)
            try:
                begin = time.monotonic()
                covers, starters = [subprocess.Popen([str(starter), "cover"])], [friend.click_starter(starter)]
                time.sleep(3)
                screen.save(other, pictures / "cover.png")
                friend.connect_to_started()
                friend.wait("the waiting screen", lambda s: s["waiting"])
                ready = time.monotonic()
                time.sleep(1)
                screen.save(other, pictures / "after-cover.png")
                check("the game comes to the front of its screen", game_shows(), f"{ready - begin:.0f} s after the start")
                check("without taking the focus", user.GetForegroundWindow() == private_window)
                private.stdin.write("leave\n")

                minimized = time.monotonic()
                user.ShowWindow(ctypes.c_void_p(friend.state()["windowHandle"]), 6)  # SW_MINIMIZE, like Windows+M
                time.sleep(0.3)
                while not game_shows() and time.monotonic() - minimized < 4:
                    time.sleep(0.02)
                check("the game comes back when everything gets minimized", time.monotonic() - minimized < 2.5, f"{time.monotonic() - minimized:.1f} s")
                popup = time.monotonic()
                private.stdin.write("stay in front\n")
                time.sleep(1.2)
                check("it goes in front of a message that comes up there within a second", game_shows())
                private.stdin.write("be normal\n")
                after_popup = time.monotonic()

                starters.append(friend.click_starter(starter))
                time.sleep(0.5)
                covers.append(subprocess.Popen([str(starter), "cover"]))
                time.sleep(1.5)
                check("a second start shows the game that is already open", game_shows())

                close_like_sunshine(friend.pid, *(starter.pid for starter in starters))
                asked = time.monotonic()
                for process in starters:
                    process.wait(10)
                ended = time.monotonic()
                check("ending the game in Moonlight closes the friend's copy in time", ended - asked < 9, f"{ended - asked:.1f} s")
                time.sleep(0.8)
                screen.save(other, pictures / "cover-end.png")
                for process in covers:
                    process.wait(10)
                gone = time.monotonic()
            finally:
                watching = False
        covered = next(when for when, share in seen if share < 0.01)
        check("the screen is covered at once", covered - begin < 0.8, f"after {covered - begin:.2f} s")
        looks = [(when - begin, share) for when, share in seen if covered <= when <= ended + 1 and not popup <= when <= after_popup]
        through = [when for when, share in looks if share]
        check("nothing shines through until the stream has ended", not through, f"{len(looks)} looks in {ended + 1 - covered:.0f} s" + (f", seen from {through[0]:.2f} to {through[-1]:.2f} s" if through else ""))
        check("then the screen is the host's again", 1 < gone - ended < 5 and shows(PRIVATE) > 0.99, f"{gone - ended:.1f} s later")
    finally:
        private.kill()


def app_window(process, title="FarmLink (test)"):
    """The window of FarmLink's app, with the text that it gives to screen readers."""
    user = ctypes.WinDLL("user32")
    user.FindWindowW.restype = ctypes.c_void_p
    for _ in range(100):
        if window := user.FindWindowW(None, title):
            return window
        if process.poll() is not None:
            break
        time.sleep(0.1)
    raise TimeoutError("FarmLink's window didn't open.")


PHONE_LAG = """window.lag = async (tries) => {
  const video = document.querySelector('.video-stream'), small = Object.assign(document.createElement('canvas'), { width: 64, height: 36 }), brush = small.getContext('2d', { willReadFrequently: true });
  const look = () => { brush.drawImage(video, 0, 0, 64, 36); return brush.getImageData(0, 0, 64, 36).data; };
  const differs = (a, b) => { let sum = 0; for (let i = 0; i < a.length; i += 4) sum += Math.abs(a[i] - b[i]); return sum / (a.length / 4) > 6; };
  const button = document.querySelector('[data-id=menu]'), at = button.getBoundingClientRect(), found = [];
  const touch = (kind) => button.dispatchEvent(new PointerEvent(kind, { pointerId: 77, pointerType: 'touch', bubbles: true, clientX: at.x + 9, clientY: at.y + 9 }));
  for (let i = 0; i < tries; i++) {
    await new Promise(go => setTimeout(go, 450 + Math.random() * 50));
    const before = look(), start = performance.now();
    touch('pointerdown');
    setTimeout(() => touch('pointerup'), 60);
    found.push(await new Promise(done => {
      const limit = setTimeout(() => done(null), 1200);
      const next = () => { if (differs(look(), before)) { clearTimeout(limit); done(performance.now() - start); } else video.requestVideoFrameCallback(next); };
      video.requestVideoFrameCallback(next);
    }));
  }
  return found;
}"""


def check_touch(phone, host, friend):
    """Fingers on the picture itself: menus, the toolbar and things on the map."""
    look = lambda: friend.ask("things to touch")
    where = lambda x, y: phone.run(f"(() => {{ const r = document.querySelector('.video-stream').getBoundingClientRect(); return [r.x + r.width * {x}, r.y + r.height * {y}]; }})()")

    def finger(spot, seconds=0.05, to=None, second=False):
        start = where(*spot)
        phone.down(5, *start)
        if second:
            time.sleep(0.05)
            phone.down(6, start[0] + 60, start[1])
            time.sleep(0.05)
            phone.up(6)
        time.sleep(seconds)
        if to:
            end = where(*to)
            for step in range(1, 9):
                phone.move(5, *(a + (b - a) * step / 8 for a, b in zip(start, end)))
                time.sleep(0.02)
            time.sleep(0.1)
        phone.up(5)
        time.sleep(0.35)

    real = lambda: host.state()["realPointer"]
    sticks = lambda: phone.run("getComputedStyle(document.querySelector('.area')).display") != "none"
    friend.ask("give", "(O)388", amount=10)
    check("walking around, the sticks are there", soon(sticks))
    phone.tap("[data-id=menu]", 0.1)
    friend.wait("the menu", lambda s: s["menu"] == "GameMenu", 5)
    check("in a menu, they make room", soon(lambda: not sticks(), 3))
    shown = phone.run("[...document.querySelectorAll('.touch .button:not(.small)')].filter(button => button.offsetWidth).map(button => button.dataset.id)")
    beside = phone.run("[...document.querySelectorAll('.touch .button:not(.small)')].filter(button => button.offsetWidth).every(button => button.getBoundingClientRect().left >= document.querySelector('.video-stream').getBoundingClientRect().right - 1)")
    check("OK and Back stay, next to the picture", sorted(shown) == ["do", "menu"] and beside, (shown, beside))
    phone.picture(RUN / "pictures" / "touch-menu.png")
    now = look()
    slot = next(i for i, item in enumerate(now["bag"]) if item == "Wood 10")
    empty = now["bag"].index(None)
    finger(now["slots"][slot], second=True)
    check("a second finger takes one", look()["held"] == "Wood 1", look()["held"])
    finger(now["slots"][slot])
    check("a tap puts it back", (look()["held"], look()["bag"][slot]) == (None, "Wood 10"), look()["held"])
    finger(now["slots"][slot])
    check("a tap takes a thing", look()["held"] == "Wood 10", look()["held"])
    finger(now["slots"][empty])
    check("and puts it somewhere else", look()["bag"][empty] == "Wood 10" and look()["held"] is None, look()["bag"])
    options = len(now["tabs"]) - 2
    finger(now["tabs"][options])
    if look()["scrolled"] is None:  # the order of the tabs depends on the game's version
        finger(now["tabs"][options + 1])
    check("a tap opens another tab", look()["scrolled"] == 0, look()["tab"])
    finger((0.5, 0.7), 0, to=(0.5, 0.35))
    down = look()["scrolled"]
    finger((0.5, 0.35), 0, to=(0.5, 0.8))
    check("a swipe scrolls down and up again", down > 0 and look()["scrolled"] < down, (down, look()["scrolled"]))
    finger((0.5, 0.35), 0, to=(0.5, 0.9))
    bar = look()["scrollBar"]
    finger(bar, 0.3, to=(bar[0], bar[1] + 0.3))
    check("holding drags the scroll bar", look()["scrolled"] > 3, look()["scrolled"])
    phone.tap("[data-id=menu]", 0.1)
    friend.wait("no menu", lambda s: s["menu"] is None, 5)
    check("back outside, the sticks return", soon(sticks, 3))

    # a new farmer needs a name, and a phone has no keyboard for the game
    friend.ask("farmer screen")
    soon(lambda: not sticks(), 3)
    finger(look()["nameBox"])
    check("a tap on the box for the name opens the game's keyboard", soon(lambda: friend.state()["typing"], 3))
    phone.picture(RUN / "pictures" / "touch-name.png")
    before, letters = look()["name"], look()["letters"]
    for letter in ("a", "b"):
        finger(letters[letter])
    check("tapping its letters writes the name", look()["name"] == before + "ab", (before, look()["name"]))
    finger(look()["keyboardOk"])
    check("and its OK closes it", soon(lambda: not friend.state()["typing"], 3) and look()["name"] == before + "ab")
    finger((0.02, 0.5))
    check("a tap next to the box doesn't open it", not friend.state()["typing"])
    friend.ask("close menu")
    friend.wait("no menu", lambda s: s["menu"] is None, 5)
    soon(sticks, 3)

    now = look()
    other = 3 if now["tool"] != 3 else 5
    finger(now["toolbar"][other])
    check("a tap chooses from the toolbar", look()["tool"] == other, look()["tool"])
    friend.ask("chest")
    time.sleep(0.3)
    finger(look()["floor"])
    check("a tap on the floor does nothing", friend.state()["menu"] is None and not look()["pointerShown"])
    finger(look()["chest"])
    check("a tap opens a chest next to the farmer", soon(lambda: friend.state()["menu"] == "ItemGrabMenu", 3), friend.state()["menu"])
    soon(lambda: not sticks(), 3)  # the menu button has another place in menus
    phone.tap("[data-id=menu]", 0.1)
    friend.wait("no menu", lambda s: s["menu"] is None, 5)
    before = real()
    finger((0.3, 0.5))
    check("none of this moves the host's mouse or opens the host's menu", any(real() == before for _ in range(1)) and host.state()["menu"] is None)
    # a browser without a window always refuses the full screen, so this one pretends
    phone.run("""(() => { let full = null; Object.defineProperty(document, 'fullscreenElement', { get: () => full, configurable: true });
      Element.prototype.requestFullscreen = async function () { if (!navigator.userActivation.isActive) throw new TypeError('no finger'); full = this; };
      document.exitFullscreen = async () => { full = null; }; })()""")
    phone.tap("[data-id=rows]", 0.1)
    whole = lambda: phone.run("Boolean(document.fullscreenElement)")
    check("touching the game fills the whole screen", soon(whole, 3))
    phone.tap("[data-id=full]", 0.1)
    left = soon(lambda: not whole(), 3)
    phone.tap("[data-id=rows]", 0.1)
    time.sleep(0.5)
    check("its button leaves the full screen, and it stays that way", left and not whole())
    phone.tap("[data-id=full]", 0.1)
    check("and goes back to it", soon(whole, 3))
    check("the sound is on after the first touch", phone.run("document.querySelector('audio')?.muted") is False)


def test_phone():
    """Playing in a phone's browser: the app adds Moonlight Web, the touch controls work with several fingers, and only the friend moves."""
    package = ROOT / "downloads" / "moonlight-web-x86_64-pc-windows-gnu.zip"
    if not package.exists() or not (stream.HOME / "sunshine.exe").exists():
        print(f"  left out: needs Sunshine and {package.relative_to(ROOT)}")
        return
    place = RUN / "phone"
    shutil.rmtree(place, ignore_errors=True)
    home, config = place / "Mods" / "FarmLink", place / "sunshine"
    home.mkdir(parents=True)
    config.mkdir()
    app = home / "FarmLink.exe"
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    (home / "game-stays-closed.txt").touch()

    broken = place / "broken.zip"
    broken.write_bytes(package.read_bytes()[:-1] + b"x")
    refused = subprocess.Popen([str(app), "add-phone", f"--zip={broken}"])
    message = message_box(refused)
    refused.wait(10)
    check("a wrong or damaged file is refused", "right file" in message and not (home / "phone").exists(), message)
    check("the right file is added", subprocess.run([str(app), "add-phone", f"--zip={package}"], timeout=60).returncode == 0)
    settings = home / "phone" / "server" / "config.json"
    settings.parent.mkdir()
    settings.write_text(f'{{"bind_address": "127.0.0.1:8092", "default_http_port": {stream.PORT}}}')  # another port, and the test's Sunshine

    def answers():
        try:
            with socket.create_connection(("127.0.0.1", 8091), 0.5):
                return True
        except OSError:
            return False

    host, friend = ready()
    window = sunshine = phone = None
    farmlink = subprocess.Popen([str(app), "app", f"--folder={config}"])
    try:
        window = app_window(farmlink)
        check("it starts together with the app", soon(answers))
        check("it asks no server on the internet", json.loads(settings.read_text("utf-8"))["webrtc"]["ice_servers"] == [])
        sunshine = stream.TestStream(place / "stream")
        for copy in (host, friend):
            copy.ask("unplug")
        phone = Phone()
        phone.ask("Page.addScriptToEvaluateOnNewDocument", source="window.WebSocket = class extends WebSocket { constructor(...all) { super(...all); if (String(all[0]).endsWith('/touch')) window.touchLine = this; } };")
        page = "http://phone.test:8091/"  # an ordinary address, because browsers allow more on 127.0.0.1 than a real phone gets
        phone.open(page + "j/" + (home / "phone" / "server" / "invite-key.txt").read_text())
        phone.wait("!$('pair').hidden", 30)
        pin = phone.wait("/^\\d{4}$/.test($('pin').textContent) && $('pin').textContent")
        check("the PC lists the phone under the name on the page", sunshine.type_pin(pin) == "farmlink")
        phone.wait("!$('ready').hidden", 20)
        phone.run("$('go').click()")
        begun = time.monotonic()
        size = phone.wait("(() => { const video = document.querySelector('.video-stream'); return video?.videoWidth > 300 && [video.videoWidth, video.videoHeight]; })()", 25)
        picture = time.monotonic() - begun
        check("the picture comes in 1080p", size == [1920, 1080], size)
        where = "(() => { const box = document.querySelector('.video-stream').getBoundingClientRect(); return [box.left, innerWidth - box.right, box.top, innerHeight - box.bottom].map(Math.round); })()"
        left, right, top, bottom = phone.run(where)
        check("it's in the middle of the screen", abs(left - right) <= 1 and abs(top - bottom) <= 1 and min(left, top) >= 0, [left, right, top, bottom])
        phone.run("window.app.getScreenKeyboard?.().setVisible?.(true); document.documentElement.style.setProperty('--stream-video-middle', '-48px'); document.querySelector('.hiddeninput')?.focus(); scrollTo(300, 300)")
        time.sleep(0.3)
        check("nothing moves it away, and no keyboard opens over it", phone.run(where) == [left, right, top, bottom] and phone.run("[scrollX, scrollY, document.activeElement.className]")[:2] == [0, 0] and not phone.run("document.activeElement.matches('input, textarea')"), phone.run(where))
        phone.run("window.app.getScreenKeyboard?.().setVisible?.(false)")
        def nudge():  # counting controllers isn't enough: Sunshine keeps one plugged in after somebody has left
            phone.down(1, 120, 260)
            phone.move(1, 170, 260)
            time.sleep(0.2)
            says = friend.state()["padSays"]  # nothing at all before the first controller is there
            arrived = bool(says) and not says.startswith("0.0 0.0")
            phone.up(1)
            return arrived

        check("the phone's stick arrives in the game", soon(nudge, 15))
        friend.wait("the stick at rest", lambda s: s["padSays"].startswith("0.0 0.0"), 5)
        print(f"    picture after {picture:.1f} s, controls after {time.monotonic() - begun:.1f} s")
        check("only the friend gets the phone's controller", host.state()["pads"] == 0)

        pressed = lambda: phone.run("(() => { const pad = navigator.getGamepads()[0]; return { axes: pad.axes.map(Math.round), buttons: pad.buttons.flatMap((button, i) => button.pressed ? [i] : []) }; })()")
        here, there = spot(host), spot(friend)
        phone.down(1, 120, 260)
        phone.move(1, 170, 260)
        phone.down(2, *phone.middle("[data-id=tool]"))
        phone.down(3, *phone.middle("[data-id=do]"))
        both = pressed()
        phone.picture(place / "playing.png")
        phone.up(3)
        time.sleep(0.15)
        one = pressed()
        phone.up(2)
        phone.up(1)
        time.sleep(0.15)
        check("three fingers at once: walk, tool and do", both["axes"][:2] == [1, 0] and len(both["buttons"]) == 2, both)
        check("each finger lets go of its own button", one["axes"][:2] == [1, 0] and len(one["buttons"]) == 1 and pressed() == {"axes": [0, 0, 0, 0], "buttons": []}, one)
        if friend.state()["menu"]:
            friend.ask("close menu")
        for way in (-50, 50, -50):
            phone.down(1, 160, 260)
            phone.move(1, 160 + way, 260)
            time.sleep(0.5)
            phone.up(1)
        check("the friend's farmer walks", spot(friend) != there, there)
        check("the host's doesn't", spot(host) == here, here)
        phone.down(1, 120, 260)
        phone.move(1, 170, 260)
        phone.run("dispatchEvent(new Event('blur'))")
        check("switching to another app stops walking", pressed()["axes"] == [0, 0, 0, 0])
        phone.up(1)

        class Point(ctypes.Structure):
            _fields_ = [("x", ctypes.c_long), ("y", ctypes.c_long)]

        def pointer():
            point = Point()
            ctypes.windll.user32.GetCursorPos(ctypes.byref(point))
            return point.x, point.y

        def stays():
            before = pointer()
            phone.down(1, 480, 200)
            phone.move(1, 520, 160)
            time.sleep(0.5)
            phone.up(1)
            return pointer() == before

        check("aiming doesn't move the host's mouse", any(stays() for _ in range(4)))  # several tries, because somebody may be using the mouse

        def phone_knows(menu):  # the menu button has another place in menus, and a person only taps where they see it
            phone.wait(f"document.querySelector('.touch').classList.contains('menu') === {json.dumps(menu)}", 3)
            time.sleep(0.1)  # the game looks 60 times a second, and a finger can't be faster than that either

        for button, menu in (("menu", "GameMenu"), ("craft", "GameMenu")):
            phone.tap(f"[data-id={button}]", 0.1)
            friend.wait(f"the menu after {button}", lambda s: s["menu"] == menu, 5)
            phone_knows(True)
            phone.tap("[data-id=menu]", 0.1)
            friend.wait("no menu", lambda s: s["menu"] is None, 5)
            phone_knows(False)
        check("menu and craft open and close the friend's menu", host.state()["menu"] is None)
        # the word that a menu is open can arrive while a finger is on the button for it
        phone.run("""(() => { let from = 0; window.held = 0; addEventListener('pointerdown', () => setTimeout(() => touchLine.onmessage({ data: '1' }), 5), { once: true, capture: true });
            const look = setInterval(() => { const down = navigator.getGamepads()[0].buttons[0].pressed, now = performance.now(); if (down) { from ||= now; held = now - from; } else if (from) clearInterval(look); }, 1); })()""")
        phone.tap("[data-id=menu]", 0.1)
        friend.wait("the menu", lambda s: s["menu"] == "GameMenu", 5)
        check("a menu that opens doesn't cut a press short", phone.run("held") > 60, phone.run("held"))
        phone_knows(True)
        phone.tap("[data-id=menu]", 0.1)
        friend.wait("no menu", lambda s: s["menu"] is None, 5)
        phone_knows(False)
        check_touch(phone, host, friend)
        phone.tap("[data-id=gear]")
        time.sleep(0.2)
        check("the settings open", not phone.run("document.querySelector('.panel').hidden"))
        phone.picture(place / "settings.png")
        phone.tap("[data-do=close]")
        phone.run(PHONE_LAG)
        lags = phone.run("lag(20)")
        seen = [lag for lag in lags if lag]
        check("the picture answers a finger within 80 ms", len(seen) >= 18 and statistics.median(seen) < 80, lags)
        print(f"    middle {statistics.median(seen or [0]):.0f} ms, slowest {max(seen or [0]):.0f} ms, on this PC without a network")
        gone = lambda: "CLIENT DISCONNECTED" in (place / "stream" / "sunshine.log").read_text("utf-8", "replace")
        before = gone()
        phone.open("about:blank")
        check("leaving the page ends the stream at once", not before and soon(gone, 5))
        phone.open(page)  # where "Stop playing" goes
        phone.wait("!$('ready').hidden", 20)
        check("the address is still the whole invite, for an iPhone's Home Screen", phone.run("location.pathname").startswith("/j/"))
        phone.close()
        phone = None
        ctypes.windll.user32.PostMessageW(ctypes.c_void_p(window), 0x10, None, None)
        check("it closes together with the app", farmlink.wait(10) == 0 and soon(lambda: not answers()))
    finally:
        if phone:
            phone.picture(place / "stopped-here.png")
            phone.close()
        farmlink.kill()
        if sunshine:
            sunshine.close()
            check("the screens stay as they were", sunshine.left_screens_alone(), stream.screens())
        for copy in (host, friend):
            copy.ask("plug", STREAM)


def soon(what, seconds=10):
    end = time.monotonic() + seconds
    while not (found := what()) and time.monotonic() < end:
        time.sleep(0.1)
    return found


def ask_page(address, method="GET", body=None, **headers):
    """Ask a web page like a browser that doesn't follow anything. Returns the answer's number, its lines and its text."""
    request = urllib.request.Request(address, data=body, method=method, headers={name.replace("_", "-"): value for name, value in headers.items()})
    try:
        with urllib.request.urlopen(request, timeout=10) as answer:
            return answer.status, answer.headers, answer.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as answer:
        return answer.code, answer.headers, answer.read().decode("utf-8", "replace")


def windows_of(process):
    """All open windows of a program, and the buttons in them by their text."""
    user, found = ctypes.WinDLL("user32"), {}
    kind = ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)

    def name(window):
        text = ctypes.create_unicode_buffer(200)
        user.GetWindowTextW(ctypes.c_void_p(window), text, 200)
        return text.value

    def each(window, _):
        owner = ctypes.c_ulong()
        user.GetWindowThreadProcessId(ctypes.c_void_p(window), ctypes.byref(owner))
        if owner.value == process.pid and user.IsWindowVisible(ctypes.c_void_p(window)):
            buttons = {}
            user.EnumChildWindows(ctypes.c_void_p(window), kind(lambda child, _: buttons.setdefault(name(child), child) and True), None)
            found[name(window)] = SimpleNamespace(id=window, buttons=buttons)
        return True

    user.EnumWindows(kind(each), None)
    return found


def on_screen(process):
    """The buttons that a person sees in FarmLink's window right now."""
    window = windows_of(process).get("FarmLink (test)")
    return {name for name, button in window.buttons.items() if ctypes.WinDLL("user32").IsWindowVisible(ctypes.c_void_p(button))} if window else set()


def button(process, name, seconds=15):
    """A button in FarmLink's window, as soon as it's there."""
    return soon(lambda: getattr(windows_of(process).get("FarmLink (test)"), "buttons", {}).get(name), seconds)


def visible_in(window):
    return {name for name, button in window.buttons.items() if ctypes.WinDLL("user32").IsWindowVisible(ctypes.c_void_p(button))} if window else set()


def click(button):
    ctypes.WinDLL("user32").PostMessageW(ctypes.c_void_p(button), 0xF5, None, None)  # BM_CLICK


def is_hidden_from_pictures(window):
    where = ctypes.c_ulong()
    ctypes.WinDLL("user32").GetWindowDisplayAffinity(ctypes.c_void_p(window), ctypes.byref(where))
    return where.value == 0x11


def test_pairing():
    """A new phone gets a number, also if its page opens twice or an older number still waits. Needs no game, and uses ports of its own."""
    place, package = RUN / "pairing", ROOT / "downloads" / "moonlight-web-x86_64-pc-windows-gnu.zip"
    if not package.exists():
        print(f"  left out: the phone's page needs {package.relative_to(ROOT)}")
        return
    shutil.rmtree(place, ignore_errors=True)
    home, config = place / "Mods" / "FarmLink", place / "sunshine"
    home.mkdir(parents=True)
    config.mkdir()
    app = home / "FarmLink.exe"
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    (home / "game-stays-closed.txt").touch()
    subprocess.run([str(app), "add-phone", f"--zip={package}"], timeout=60)
    settings = home / "phone" / "server" / "config.json"
    settings.parent.mkdir(exist_ok=True)
    settings.write_text(f'{{"bind_address": "127.0.0.1:18092", "default_http_port": {stream.PORT}}}')
    command = [str(app), "app", f"--folder={config}"]
    farmlink = subprocess.Popen(command)
    sunshine = phone = None
    try:
        app_window(farmlink)
        key = home / "phone" / "server" / "invite-key.txt"
        soon(key.exists)
        sunshine = stream.TestStream(place / "stream")
        waiting = lambda: len(sunshine.ask("/api/pin").get("pairings", []))
        phone, page = Phone(port=9334), f"http://phone.test:18091/j/{key.read_text()}"
        number = lambda: phone.wait("!$('pair').hidden && /^\\d{4}$/.test($('pin').textContent) && $('pin').textContent", 35)

        phone.open(page)
        first = number()
        phone.open(page)
        check("a page that opens twice shows the same number", number() == first)
        phone.open(page)
        check("also the third time, and the PC lists the phone once", number() == first and waiting() == 1)

        farmlink.kill()
        farmlink.wait(10)
        farmlink = subprocess.Popen(command)
        app_window(farmlink)
        phone.open(page)
        check("after a restart of FarmLink, the phone says that an older number still waits", phone.wait("!$('wait').hidden && $('note').textContent.includes('older number')", 15) and phone.run("$('pair').hidden && $('problem').hidden"))
        phone.picture(RUN / "pictures" / "older-number.png")
        with ThreadPoolExecutor() as pool:
            older = sunshine.ask("/api/pin")["pairings"][0]["id"]
            pool.submit(sunshine.ask, "/api/pin", {"pairing_id": older, "pin": first, "name": "Older"})  # nobody is there any more, so this only ends it in Sunshine
            second = number()
        check("and gets a new one by itself once the PC is free", bool(second) and waiting() == 1)
        check("the number works", sunshine.type_pin(second) == "farmlink" and phone.wait("!$('ready').hidden", 20))
        phone.open(page)
        check("afterwards, no number is needed", phone.wait("!$('ready').hidden", 20) and phone.run("$('pair').hidden"))
    finally:
        if phone:
            phone.close()
        if sunshine:
            sunshine.close()
            check("the screens stay as they were", sunshine.left_screens_alone(), stream.screens())
        farmlink.kill()


def test_pin():
    """FarmLink's own login for Sunshine: a phone needs no number, and the one of an Xbox is typed into FarmLink. Needs no game."""
    place, package = RUN / "pin", ROOT / "downloads" / "moonlight-web-x86_64-pc-windows-gnu.zip"
    if not package.exists():
        print(f"  left out: the phone's page needs {package.relative_to(ROOT)}")
        return
    shutil.rmtree(place, ignore_errors=True)
    home, config, xbox = place / "Mods" / "FarmLink", place / "sunshine", place / "xbox"
    home.mkdir(parents=True)
    (place / "StardewModdingAPI.exe").touch()
    app, password = home / "FarmLink.exe", secrets.token_hex(24)
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    (home / "game-stays-closed.txt").touch()
    subprocess.run([str(app), "add-phone", f"--zip={package}"], timeout=60)
    server = home / "phone" / "server"
    server.mkdir(exist_ok=True)
    (server / "config.json").write_text(f'{{"bind_address": "127.0.0.1:18092", "default_http_port": {stream.PORT}}}')
    protect = "Add-Type -A System.Security; [Convert]::ToBase64String([Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($env:PLAIN), $null, 'CurrentUser'))"
    (home / "stream-login.txt").write_text(subprocess.run(["powershell", "-NoProfile", "-Command", protect], env={**os.environ, "PLAIN": password}, capture_output=True, text=True).stdout.strip())
    sunshine = stream.TestStream(config, login=("farmlink-app", password))
    (config / "sunshine.log").write_text("") if not (config / "sunshine.log").exists() else None
    (config / "apps.json").write_text(json.dumps({"apps": [{"name": "Stardew Valley", "cmd": f'"{app}" friend'}]}))
    settings = (config / "sunshine.conf").read_text("utf-8")
    (config / "sunshine.conf").write_text(settings + ("" if "output_name" in settings else "output_name = x\n") + "audio_sink = Steam Streaming Speakers\n")  # as after the setup; this Sunshine has read its own already
    key, mailbox, router = "".join(secrets.choice("abcdefghijkmnpqrstuvwxyz23456789") for _ in range(26)), TestMailbox(), TestRouter()
    (home / "friend-link.txt").write_text(key)
    (home / "friends-from-outside.txt").touch()
    friend_page = mailbox.page(key)
    farmlink = subprocess.Popen([str(app), "app", f"--folder={config}", f"--stream-page={stream.PORT + 1}", f"--mailbox={mailbox.address}", f"--router={router.address}"], env={**os.environ, "FARMLINK_TEST_TUNNEL": "1"})
    phone = other = second = None
    devices = lambda: [device["name"] for device in json.loads((config / "sunshine_state.json").read_text("utf-8")).get("root", {}).get("named_devices", [])]
    try:
        app_window(farmlink)
        invite = server / "invite-key.txt"
        soon(invite.exists)
        phone = Phone(port=9334)
        phone.ask("Page.addScriptToEvaluateOnNewDocument", source="addEventListener('DOMContentLoaded', () => new MutationObserver(() => { if (!document.getElementById('pair').hidden) window.sawNumber = true; }).observe(document.body, {subtree: true, attributes: true}));")
        begun = time.monotonic()
        phone.open(f"http://phone.test:18091/j/{invite.read_text()}")
        phone.wait("!$('ready').hidden", 25)
        check("a new phone connects without anybody typing a number", devices() == ["farmlink"] and not phone.run("window.sawNumber === true"), f"{time.monotonic() - begun:.1f} s")

        def moonlight(folder, port):
            """Another Moonlight, under the name that an Xbox has."""
            shutil.copytree(home / "phone", folder, ignore=shutil.ignore_patterns("server"))
            (folder / "server").mkdir()
            ours["web_server"]["bind_address"] = f"127.0.0.1:{port}"
            (folder / "server" / "config.json").write_text(json.dumps(ours))
            return subprocess.Popen([str(folder / "web-server.exe")], cwd=folder, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=0x08000000)

        ours = json.loads((server / "config.json").read_text("utf-8"))
        ours["moonlight"]["pair_device_name"] = "roth"
        secret = ours["web_server"]["forwarded_header"]["username_header"]
        other = moonlight(xbox, 18095)
        visitor = {secret: "xbox", "Content-Type": "application/json"}

        def ask_other(path, body, port):
            return urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{port}/api{path}", data=json.dumps(body).encode(), headers=visitor), timeout=60)

        def begin_pairing(port=18095):
            for _ in range(40):
                try:
                    host = json.load(ask_other("/host", {"address": "127.0.0.1", "http_port": None}, port))["host"]["host_id"]
                    break
                except OSError:
                    time.sleep(0.25)
            answer = ask_other("/pair", {"host_id": host}, port)
            return json.loads(answer.readline())["Pin"], answer

        click(soon(lambda: windows_of(farmlink)["FarmLink (test)"].buttons.get("Type the PIN")))
        window = soon(lambda: windows_of(farmlink).get("Connect an Xbox"))
        check("\"Type the PIN\" opens a small window in FarmLink", bool(window), list(windows_of(farmlink)))
        user = ctypes.WinDLL("user32")
        user.FindWindowExW.restype = ctypes.c_void_p

        def box():
            found = []
            kind = ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)

            def each(child, _):
                name = ctypes.create_unicode_buffer(100)
                user.GetClassNameW(ctypes.c_void_p(child), name, 100)
                if "EDIT" in name.value.upper():
                    found.append(child)
                return True
            user.EnumChildWindows(ctypes.c_void_p(window.id), kind(each), None)
            return found[0]

        def type_number(number):
            user.SendMessageW(ctypes.c_void_p(box()), 0x0C, None, ctypes.c_wchar_p(number))  # WM_SETTEXT

        pin, answer = begin_pairing()
        window_picture(window.id, RUN / "pictures" / "pin.png")
        type_number(f"{(int(pin) + 1) % 10000:04}")
        check("a wrong number connects nobody", not soon(lambda: "roth" in devices() or "Xbox" in devices(), 3) and farmlink.poll() is None, devices())
        answer.close()
        soon(lambda: user.IsWindowEnabled(ctypes.c_void_p(box())), 20)  # it takes the next one
        pin, answer = begin_pairing()
        type_number(pin)
        check("the right one connects the Xbox", soon(lambda: len(devices()) == 2, 12), devices())
        soon(lambda: b"Paired" in answer.readline(), 5)
        window_picture(window.id, RUN / "pictures" / "pin-done.png")
        user.PostMessageW(ctypes.c_void_p(window.id), 0x10, None, None)
        check("and FarmLink's window knows it", soon(lambda: "Add another" in on_screen(farmlink), 8), on_screen(farmlink))

        second = moonlight(place / "xbox 2", 18097)
        phone.size(390, 844)
        phone.open(friend_page)
        phone.wait("!$('pin-form').hidden")
        phone.tap("#on-xbox")
        type_there = lambda number: phone.run(f"$('pin').value = '{number}'; $('pin-form').requestSubmit()")
        pin, answer = begin_pairing(18097)
        type_there(f"{(int(pin) + 1) % 10000:04}")
        check("a wrong number on the friend's page connects nobody", phone.wait("$('pin-about').textContent.includes('fit') && !$('pin-form').querySelector('button').disabled", 30) and len(devices()) == 2, devices())
        answer.close()
        pin, answer = begin_pairing(18097)
        type_there(pin)
        check("the right one there connects the Xbox, and nobody at the PC has to do anything", phone.wait("$('pin-about').textContent.startsWith('Connected')", 30) and len(devices()) == 3, devices())
        phone.run("$('pin-about').scrollIntoView({block: 'center'})")
        phone.picture(RUN / "pictures" / "friend-pin.png")

        kept = home / "stream-login.txt"
        wrong = subprocess.run(["powershell", "-NoProfile", "-Command", protect], env={**os.environ, "PLAIN": "wrong"}, capture_output=True, text=True).stdout.strip()
        kept.write_text(wrong)
        time.sleep(5)
        check("a login that doesn't work yet is kept, because Sunshine may be restarting", kept.exists())
        os.utime(kept, (time.time() - 600,) * 2)
        check("one that stopped working is forgotten", soon(lambda: not kept.exists(), 10))
    finally:
        for process in (other, second, farmlink):
            if process:
                process.kill()
        if phone:
            phone.close()
        mailbox.close()
        router.close()
        sunshine.close()
        check("the screens stay as they were", sunshine.left_screens_alone(), stream.screens())


def test_install():
    """A new PC: FarmLink puts itself into the game and gets the three other programs. SMAPI is really installed into a pretend game; the two that change Windows are not."""
    needed = {name: ROOT / "downloads" / name for name in ("SMAPI-4.5.2-installer.zip", "Sunshine-Windows-AMD64-installer.msi", "ViGEmBus_1.22.0_x64_x86_arm64.exe")}
    if not all(file.exists() for file in needed.values()) or not (stream.HOME / "sunshine.exe").exists():
        print("  left out: needs Sunshine and its installer, SMAPI's and ViGEmBus's in downloads")
        return
    stop_all()
    place = RUN / "install"
    shutil.rmtree(place, ignore_errors=True)
    game, downloads = place / "My Games" / "Stardew Valley", place / "Downloads"
    game.mkdir(parents=True)
    downloads.mkdir()
    for file in GAME.glob("Stardew*"):
        if file.is_file() and not file.name.startswith("StardewModdingAPI"):
            shutil.copy(file, game)
    first, home, config = downloads / "FarmLink.exe", game / "Mods" / "FarmLink", stream.own_copy().parent / "config"  # a real Sunshine that makes the login, but never runs
    config.mkdir()
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", first)
    process = subprocess.Popen([str(first), "app", f"--folder={config}", f"--game={game}"])
    window = soon(lambda: windows_of(process).get("Install FarmLink"))
    check("opened from Downloads, FarmLink offers to go into the game", bool(window) and "Install" in window.buttons, list(windows_of(process)))
    window_picture(window.id, RUN / "pictures" / "welcome.png")
    click(window.buttons["Install"])
    check("and does it with one click", process.wait(20) == 0 and soon(lambda: all((home / name).exists() for name in ("FarmLink.exe", "FarmLink.dll", "manifest.json"))))
    check("the files are the whole FarmLink", (home / "FarmLink.exe").read_bytes() == first.read_bytes() and (home / "FarmLink.dll").read_bytes() == (ROOT / "src/FarmLink/bin/Release/FarmLink.dll").read_bytes()
          and json.loads((home / "manifest.json").read_text("utf-8-sig"))["UniqueID"] == "FarmLink.CrossPlay")
    user = ctypes.WinDLL("user32")
    user.FindWindowW.restype = ctypes.c_void_p
    opened = soon(lambda: user.FindWindowW(None, "FarmLink (test)"))
    check("it opens there, with an icon on the desktop", bool(opened) and soon((config / "FarmLink.lnk").exists))
    number = ctypes.c_ulong()
    user.GetWindowThreadProcessId(ctypes.c_void_p(opened), ctypes.byref(number))
    user.PostMessageW(ctypes.c_void_p(opened), 0x10, None, None)
    wait_until_closed(number.value)

    class Files(BaseHTTPRequestHandler):
        broken = True

        def do_GET(self):
            body = needed[self.path[1:]].read_bytes()
            if Files.broken:
                body = body[:-1] + b"x"
            self.send_response(200)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def log_message(self, *_):
            pass

    server = ThreadingHTTPServer(("127.0.0.1", 0), Files)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    listed = [{"device_id": f"{{screen-{n}}}", "info": {"primary": n == 1}} for n in (1, 2)]
    (home / "game-stays-closed.txt").touch()
    process = subprocess.Popen([str(home / "FarmLink.exe"), "app", f"--folder={config}", "--nothing-installed", f"--downloads=http://127.0.0.1:{server.server_port}"])
    try:
        app_window(process)
        check("on a new PC there is one button for everything", soon(lambda: on_screen(process) == {"Help", "Play", "More", "Install"}), on_screen(process))
        window_picture(windows_of(process)["FarmLink (test)"].id, RUN / "pictures" / "install.png")
        click(windows_of(process)["FarmLink (test)"].buttons["Install"])
        text = message_box(process, title="FarmLink (test)")
        check("a download that was changed on the way isn't installed", "changed on the way" in text and not (game / "StardewModdingAPI.exe").exists() and not (config / "setup files").exists(), text)
        Files.broken = False
        soon(lambda: windows_of(process)["FarmLink (test)"].buttons.get("Install") and user.IsWindowEnabled(ctypes.c_void_p(windows_of(process)["FarmLink (test)"].buttons["Install"])))
        click(windows_of(process)["FarmLink (test)"].buttons["Install"])
        soon((config / "sunshine_state.json").exists, 40)
        time.sleep(1.5)
        (config / "sunshine.log").write_text("Currently available display devices:\n" + json.dumps(listed, indent=2) + "\n")  # a real one writes this list when it starts
        check("one click installs everything and sets it up", soon(lambda: on_screen(process) >= {"Type the PIN", "Get it", "Turn on"}, 60), on_screen(process))
        check("SMAPI is in the game", (game / "StardewModdingAPI.exe").exists() and (game / "smapi-internal").is_dir())
        commands = [(config / f"installed {name}.txt").read_text() for name in list(needed)[1:]]
        check("Sunshine and ViGEmBus install without questions", commands[0].startswith("msiexec.exe /i ") and all("/qn /norestart" in command for command in commands) and "/exenoui" in commands[1], commands)
        state = json.loads((config / "sunshine_state.json").read_text("utf-8"))
        check("Sunshine has a login that FarmLink made up", state["username"] == "farmlink-app" and len(state["password"]) >= 64)
        kept = (home / "stream-login.txt").read_text()
        plain = subprocess.run(["powershell", "-NoProfile", "-Command", "Add-Type -A System.Security; [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String($env:KEPT), $null, 'CurrentUser'))"],
                               env={**os.environ, "KEPT": kept}, capture_output=True, text=True).stdout.strip()
        check("only this Windows user can read it", len(plain) == 48 and plain not in kept and hashlib.sha256((plain + state["salt"]).encode()).hexdigest().lower() in (state["password"].lower(), bytes.fromhex(state["password"])[::-1].hex()))
        check("the downloads are gone again", not (config / "setup files").exists())
    finally:
        process.kill()
        server.shutdown()


def test_cabin():
    """A farm without a cabin: the host's game offers to put one up, and the friend can move in."""
    stop_all()
    prepare()  # a new farm, because the usual one has cabins
    with ThreadPoolExecutor() as pool:
        host, friend = pool.map(lambda args: start(*args), [("host",), ("friend", "--farmlink-windowed")])
    host.wait("the co-op menu", lambda s: s["subMenu"] == "CoopMenu")
    host.ask("new farm", "Hosty", cabins=0)
    host.wait("the farm", lambda s: s["inWorld"] and s["canMove"])
    before = host.ask("cabins")
    check("the farm has no cabin", before["cabins"] == [] and before["farmhands"] == 0, before)
    outside = lambda: (host.ask("go to", "Farm", x=before["house"][0], y=before["house"][1]), soon(lambda: host.ask("cabins")["question"], 8))[1]
    inside = lambda: (host.ask("go to", "FarmHouse", x=5, y=9), host.wait("being inside", lambda s: s["me"]["location"].startswith("FarmHouse") and s["canMove"]))
    check("outside, the game asks once the farm can be seen", "needs a cabin" in (outside() or "") and host.ask("cabins")["isBright"])
    time.sleep(2)  # the text has to be complete before the game takes an answer
    host.picture("cabin-question")
    host.ask("answer", "No")
    time.sleep(1.5)
    check("\"Not now\" changes nothing", host.ask("cabins")["cabins"] == [])
    inside()
    check("next time it asks again", bool(outside()))
    time.sleep(2)
    host.ask("answer", "Yes")
    soon(lambda: host.ask("cabins")["farmhands"], 8)
    after = host.ask("cabins")
    check("\"Yes\" puts one up at once", len(after["cabins"]) == 1 and after["cabins"][0][2] == 0 and after["farmhands"] == 1, after)
    check("near the house, and nothing else is gone", max(abs(after["cabins"][0][i] - after["house"][i]) for i in (0, 1)) < 25 and after["things"] == before["things"], (before["things"], after["things"]))
    time.sleep(2.5)
    host.picture("cabin-ready")
    friend.ask("plug", STREAM)
    friend.wait("creating a farmer", lambda s: s["inWorld"] and s["menu"] == "CharacterCustomization", 40)
    time.sleep(1)
    friend.ask("finish farmer", "Buddy")
    friend.wait("standing in the farm", lambda s: s["canMove"], 30)
    check("the friend comes in by itself and lives there", len(host.wait("both farmers", lambda s: len(s["online"]) == 2)["online"]) == 2)
    inside()
    check("and nobody asks any more", not outside())
    stop_all()
    prepare()  # the other groups need the usual farm


def test_outside():
    """A friend in another house: ports in a pretend router, the guard in front of the phone's page, and no address on the screen."""
    place = RUN / "outside"
    shutil.rmtree(place, ignore_errors=True)
    home, config = place / "Mods" / "FarmLink", place / "sunshine"
    home.mkdir(parents=True)
    config.mkdir()
    app, switch = home / "FarmLink.exe", home / "friends-from-outside.txt"
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    (home / "game-stays-closed.txt").touch()
    (place / "StardewModdingAPI.exe").touch()  # makes the folder look like the game's, because FarmLink only speaks of friends once everything is ready
    listed = [{"device_id": f"{{screen-{n}}}", "display_name": f"DISPLAY{n}", "info": {"primary": n == 1}} for n in (1, 2)]
    (config / "sunshine.log").write_text("[time]: Info: Currently available display devices:\n" + json.dumps(listed, indent=2) + "\n[time]: Info: more\n")
    subprocess.run([str(app), "setup", f"--folder={config}"], timeout=90)
    (config / "sunshine_state.json").write_text('{"username": "tester", "password": "x", "salt": "x", "root": {"named_devices": []}}')
    here = socket.gethostbyname_ex(socket.gethostname())[2]
    close = lambda window: ctypes.WinDLL("user32").PostMessageW(ctypes.c_void_p(window), 0x10, None, None)
    xbox = {("TCP", 47984), ("TCP", 47989), ("TCP", 48010), ("UDP", 47998), ("UDP", 47999), ("UDP", 48000)}
    phones = {("UDP", 48110), ("UDP", 48111), ("UDP", 48112)}

    def opened(router):
        process = subprocess.Popen([str(app), "app", f"--folder={config}", f"--router={router.address}"])
        return process, app_window(process)

    router = TestRouter()
    process, window = opened(router)
    try:
        time.sleep(4)
        check("looking at the router changes nothing", router.changes == [], router.changes)
        switch.touch()
        check("turned on, the ports for an Xbox lead to this PC", soon(lambda: set(router.ports) == xbox) and {entry["NewInternalClient"] for entry in router.ports.values()} <= set(here), sorted(router.ports))
        check("they close by themselves after a crash", {entry["NewLeaseDuration"] for entry in router.ports.values()} == {"600"})
        switch.unlink()
        check("turned off, they close, also in a router that refuses the usual way", soon(lambda: not router.ports))
        switch.touch()
        soon(lambda: set(router.ports) == xbox)
        close(window)
        check("closing FarmLink closes them too", process.wait(10) == 0 and not router.ports, sorted(router.ports))

        router.ports[("TCP", 47984)] = other = {"NewInternalClient": "192.0.2.50", "NewPortMappingDescription": "somebody else", "NewLeaseDuration": "0"}
        process, window = opened(router)
        soon(lambda: ("UDP", 48000) in router.ports)
        close(window)
        process.wait(10)
        check("a port of another device stays as it is", router.ports == {("TCP", 47984): other}, sorted(router.ports))
    finally:
        process.kill()
        router.close()

    package = ROOT / "downloads" / "moonlight-web-x86_64-pc-windows-gnu.zip"
    if not package.exists():
        print(f"  left out: the phone's page needs {package.relative_to(ROOT)}")
        return
    subprocess.run([str(app), "add-phone", f"--zip={package}"], timeout=60)
    settings = home / "phone" / "server" / "config.json"
    settings.parent.mkdir(exist_ok=True)
    settings.write_text(f'{{"bind_address": "127.0.0.1:8092", "default_http_port": {stream.PORT}}}')
    router = TestRouter()
    process, window = opened(router)
    try:
        page, inside = "http://127.0.0.1:8091", "http://127.0.0.1:8092"
        check("with the phone's page, its ports open too", soon(lambda: set(router.ports) == xbox | phones, 15), sorted(router.ports))
        answers = lambda: json.loads(settings.read_text("utf-8")).get("webrtc", {}).get("nat_1to1")
        check("the picture's way from outside is known", soon(lambda: answers() == {"ips": [OUTSIDE], "ice_candidate_type": "srflx"}, 15), answers())
        time.sleep(1)
        key = (home / "phone" / "server" / "invite-key.txt").read_text()
        check("nobody gets in without the link", [ask_page(page + path)[0] for path in ("/", "/stream.html", "/api/hosts", "/j/", "/j/" + "a" * 20, "/j/" + key[:-1])] == [403, 403, 403, 404, 404, 404])
        number, lines, text = ask_page(f"{page}/j/{key}")
        cookie = lines["Set-Cookie"]
        check("the link opens FarmLink's page", number == 200 and "The farm is ready!" in text)
        check("the key is safe in the browser", all(word in cookie for word in ("HttpOnly", "SameSite=Strict")) and "Secure" not in cookie and "Secure" in ask_page(f"{page}/j/{key}", X_Forwarded_Proto="https")[1]["Set-Cookie"])
        cookie = cookie.split(";")[0]
        check("with it, the friend can play", [ask_page(page + path, Cookie=cookie)[0] for path in ("/", "/stream.html", "/api/authenticate", "/api/role", "/api/settings/permissions")] == [200] * 5)
        closed = [("GET", "/admin.html"), ("GET", "/ADMIN.html"), ("GET", "/api/users"), ("POST", "/api/login"), ("POST", "/api/user"), ("PATCH", "/api/host"), ("DELETE", "/api/host"), ("GET", "/api/../admin.html"), ("GET", "/%61dmin.html"), ("GET", "/api//users")]
        found = [ask_page(page + path, method, Cookie=cookie)[0] for method, path in closed]
        check("but not change anything", found == [404] * len(closed), found)
        other = json.dumps({"address": "192.0.2.9", "http_port": None}, separators=(",", ":")).encode()
        check("and not look at other devices in the house", ask_page(page + "/api/host", "POST", other, Cookie=cookie, Content_Type="application/json")[0] == 403)
        secret = json.loads(settings.read_text("utf-8"))["web_server"]["forwarded_header"]["username_header"]
        check("the page behind it doesn't answer without the guard", ask_page(inside + "/api/hosts")[0] == 401 and ask_page(inside + "/api/hosts", X_Forwarded_User="friend")[0] == 401)
        ask_page(page + "/api/authenticate", Cookie=cookie, **{secret: "somebody"})
        check("nobody can pretend to be somebody else", "somebody" not in (home / "phone" / "server" / "data.json").read_text("utf-8"))

        def slow():
            with socket.create_connection(("127.0.0.1", 8091), 15) as line:
                line.sendall(b"GET / HTTP/1.1\r\n")
                begun = time.monotonic()
                line.recv(1)
                return time.monotonic() - begun

        check("a visitor who says nothing is sent away", 8 < slow() < 13)

        def answers_to_two(first, more):
            with socket.create_connection(("127.0.0.1", 8091), 8) as line:
                line.settimeout(3)
                line.sendall(f"GET {first} HTTP/1.1\r\nHost: a\r\nCookie: {cookie}\r\n{more}\r\n".encode())
                if "Wait" in more:
                    time.sleep(0.5)
                said = b""
                try:
                    line.sendall(b"POST /api/login HTTP/1.1\r\nHost: a\r\nContent-Length: 2\r\n\r\n{}")
                    while more := line.recv(65536):
                        said += more
                except OSError:
                    pass
                return said.count(b"HTTP/1.1 ")

        upgrade = "Upgrade: websocket\r\nConnection: keep-alive, Upgrade\r\n"
        found = [answers_to_two(first, more) for first in ("/api/hosts", "/api/host/stream/web_socket") for more in ("", upgrade, upgrade + "Wait: 1\r\n")]
        check("a second question behind an allowed one gets no answer", max(found) == 1, found)

        def touch_line(cookie, *frames, more="Upgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"):
            """What the way for the phone's fingers says, and whether it's still open after these messages."""
            with socket.create_connection(("127.0.0.1", 8091), 8) as line:
                line.settimeout(1)
                line.sendall(f"GET /touch HTTP/1.1\r\nHost: a\r\nCookie: {cookie}\r\n{more}\r\n".encode())
                said = line.recv(4096)
                if b" 101 " not in said:
                    return said.split()[1].decode(), False
                accepted = b"s3pPLMBiTxaQ9kYGzzhZRbK+xOo=" in said  # the answer to this key in the standard's own example
                try:
                    for frame in frames:
                        line.sendall(frame)
                    line.sendall(b"\x89\x82\0\0\0\0hi")  # a ping, which has to come back
                    return "101" if accepted else "wrong", line.recv(64) == b"\x8a\x02hi"
                except OSError:
                    return "101", False

        said = lambda text: bytes([0x81, 0x80 | len(text)]) + b"\0\0\0\0" + text
        refused = touch_line("nothing=1")[0], touch_line(cookie, more="")[0]
        check("fingers only get in with the invite", refused == ("403", "404") and touch_line(cookie, said(b"t 0.5 0.5")) == ("101", True), refused)
        check("nonsense from there is ignored, and too much of it hangs up", touch_line(cookie, said(b"quit"), said(b"t 9999 1"), said(b"x" * 100)) == ("101", True) and touch_line(cookie, b"\x81\xfe\xff\xff\0\0\0\0") == ("101", False))

        everything = lambda: windows_of(process)
        click(everything()["FarmLink (test)"].buttons["More"])
        check("the address is hidden", soon(lambda: "Show" in everything()["FarmLink (test)"].buttons) and not is_hidden_from_pictures(window))
        click(everything()["FarmLink (test)"].buttons["Show"])
        check("while it shows, screenshots and streams don't get the window", soon(lambda: is_hidden_from_pictures(window), 5))
        click(everything()["FarmLink (test)"].buttons["Back"])
        click(everything()["FarmLink (test)"].buttons["Show code"])
        code = soon(lambda: everything().get("Play on a phone"))
        check("they never get the window with the phone's code", soon(lambda: is_hidden_from_pictures(code.id), 5))
        close(code.id)
        soon(lambda: "Play on a phone" not in everything())
        click(everything()["FarmLink (test)"].buttons["Invite"])
        invite = soon(lambda: everything().get("Invite a friend"))
        check("an invite is one link, and never shows an address", bool(invite) and "Copy link" in invite.buttons and not any(OUTSIDE in name for name in invite.buttons), list(invite.buttons))
        close(invite.id)
        soon(lambda: "Invite a friend" not in everything())
        check("later, screenshots work again", soon(lambda: not is_hidden_from_pictures(window), 25))
        close(window)
        check("closing FarmLink closes everything", process.wait(10) == 0 and not router.ports, sorted(router.ports))
    finally:
        process.kill()
        router.close()

    for name, router in (("a router that refuses", TestRouter(refuses=True)), ("an address shared with other homes", TestRouter(outside="100.64.3.2"))):
        process, window = opened(router)
        try:
            time.sleep(3)
            click(windows_of(process)["FarmLink (test)"].buttons["Invite"])
            check(f"with {name}, FarmLink shows the way to the steps", soon(lambda: "Show me how" in visible_in(windows_of(process).get("Invite a friend")), 12) and not router.ports)
        finally:
            process.kill()
            router.close()


def startup_entry(name="FarmLink (test)"):
    """What Windows starts for it, or nothing."""
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run") as key:
        try:
            return winreg.QueryValueEx(key, name)[0]
        except OSError:
            return None


def ready_app(name):
    """A folder like the game's, where FarmLink thinks that everything is set up. Returns the program and Sunshine's pretend folder."""
    place = RUN / name
    shutil.rmtree(place, ignore_errors=True)
    home, config = place / "Mods" / "FarmLink", place / "sunshine"
    home.mkdir(parents=True)
    config.mkdir()
    app = home / "FarmLink.exe"
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    (home / "FarmLink.dll").touch()
    (home / "game-stays-closed.txt").touch()
    (place / "StardewModdingAPI.exe").touch()
    listed = [{"device_id": f"{{screen-{n}}}", "display_name": f"DISPLAY{n}", "info": {"primary": n == 1}} for n in (1, 2)]
    (config / "sunshine.log").write_text("[time]: Info: Currently available display devices:\n" + json.dumps(listed, indent=2) + "\n[time]: Info: more\n")
    subprocess.run([str(app), "setup", f"--folder={config}"], timeout=90)
    (config / "sunshine_state.json").write_text('{"username": "tester", "password": "x", "salt": "x", "root": {"named_devices": []}}')
    return app, config


def test_friend():
    """The friend's one link: the page on the website finds this PC through a pretend mailbox, asks to play, and nothing in between can be read. Needs no game."""
    app, config = ready_app("friend")
    home, started = app.parent, app.parents[2] / "smapi-internal" / "StardewModdingAPI.crash.marker"  # starting the game deletes this file
    started.parent.mkdir()
    started.touch()
    (home / "friends-from-outside.txt").touch()
    (home / "phone" / "server").mkdir(parents=True)
    (home / "phone" / "server" / "config.json").write_text('{"bind_address": "127.0.0.1:18092"}')
    user, router, box, phone, processes = ctypes.WinDLL("user32"), TestRouter(), TestMailbox(), None, []
    close = lambda window: user.PostMessageW(ctypes.c_void_p(window), 0x112, 0xF060, None)  # a click on the X

    def opened(*more):
        processes.append(subprocess.Popen([str(app), "app", f"--folder={config}", f"--router={router.address}", f"--mailbox={box.address}", *more], env={**os.environ, "FARMLINK_TEST_TUNNEL": "1"}))
        return processes[-1]

    try:
        process = opened()
        app_window(process)
        click(button(process, "Invite"))
        invite = soon(lambda: windows_of(process).get("Invite a friend"))
        window_picture(invite.id, RUN / "pictures" / "invite.png")
        click(invite.buttons["Copy link"])
        asked = soon(lambda: windows_of(process).get("FarmLink"))
        check("before the first link, FarmLink explains the mailbox and sends nothing", bool(asked) and not box.notes and not (home / "friend-link.txt").exists(), len(box.notes))
        user.PostMessageW(ctypes.c_void_p(asked.id), 0x111, 2, None)  # Cancel, so that the test doesn't touch the clipboard
        soon(lambda: "FarmLink" not in windows_of(process))
        check("without a yes there is no link", not (home / "friend-link.txt").exists())
        close(invite.id)

        key = "".join(secrets.choice("abcdefghijkmnpqrstuvwxyz23456789") for _ in range(26))
        phone = Phone(port=9335, width=390, height=844)
        phone.open(box.page(key))
        title = lambda: phone.run("$('title').textContent")
        check("the page says when FarmLink isn't open", soon(lambda: title() == "Your friend isn't there yet"), title())
        check("the friend can already choose what to play on", phone.run("!$('choose').hidden && $('ring').hidden"))
        (home / "friend-link.txt").write_text(key)
        check("the page notices by itself that the farm is ready", soon(lambda: title() == "The farm is ready!", 15), title())
        phone.picture(RUN / "pictures" / "friend-choose.png")
        phone.tap("#on-xbox")
        check("an Xbox gets the address, but only after a click", soon(lambda: phone.run("!$('xbox').hidden && !$('address').disabled"), 10) and OUTSIDE not in phone.run("document.body.innerText"))
        phone.run("$('address').click()")
        check("then it's there", phone.run("$('address').textContent") == OUTSIDE)
        phone.picture(RUN / "pictures" / "friend-xbox.png")
        check("somebody with an own login types the number in FarmLink", phone.run("$('pin-form').hidden && $('pin-about').textContent.includes('Tell the number to your friend')"))
        check("nothing in the mailbox can be read", box.notes and not any(word in json.dumps(box.notes) for word in (OUTSIDE, key, "open", "xbox")) and all(len(note["message"]) < 4000 for note in box.notes))
        check("FarmLink only writes when something changes", len(box.notes) <= 4, len(box.notes))

        for bad in ("AAAA", box.notes[-1]["message"][:-8] + "AAAAAAA=", "x" * 300):
            box.add(box.notes[-1]["topic"], bad)
        time.sleep(1)
        check("notes from strangers change nothing on the page", title() == "The farm is ready!")

        click(button(process, "More"))
        click(button(process, "Check"))
        look = soon(lambda: windows_of(process).get("Check everything"))
        time.sleep(3)
        window_picture(look.id, RUN / "pictures" / "check.png")
        check("\"Check\" opens the list of everything", bool(look) and {"Check again", "Copy for help", "Done"} <= set(look.buttons))
        close(look.id)
        soon(lambda: "Check everything" not in windows_of(process))
        window_picture(windows_of(process)["FarmLink (test)"].id, RUN / "pictures" / "more.png")

        check("Windows doesn't start FarmLink unless somebody wants it", startup_entry() is None, startup_entry())
        click(button(process, "Wait for my friend"))
        text = message_box(process, title="FarmLink (test)", yes=True)
        check("before that, it says what it means", "nobody can get into this PC" in (text or ""), text)
        check("then Windows starts it", soon(lambda: str(app) in (startup_entry() or "") and "--wait" in startup_entry()), startup_entry())

        close(app_window(process))
        check("now closing the window only sends it to wait", soon(lambda: not windows_of(process)) and process.poll() is None)
        check("while it waits, every way in is closed", soon(lambda: not router.ports), sorted(router.ports))
        check("the page offers to ask", soon(lambda: title() == "Want to play?" and phone.run("!$('ring').hidden"), 12), title())
        phone.run("scrollTo(0, 0)")
        phone.picture(RUN / "pictures" / "friend-ask.png")
        door, invite = "http://127.0.0.1:18091", (home / "phone" / "server" / "invite-key.txt").read_text()
        found = [ask_page(door + path)[0] for path in ("/", f"/j/{invite}", "/friend")] + [ask_page(door + "/friend", "POST", body)[0] for body in (b"x", b"A" * 500, b"x" * 5000)]
        check("the door opens for nothing else, not even with an invite", found == [403, 403, 404, 403, 403, 404], found)
        front = user.GetForegroundWindow()
        phone.run("$('ring').click()")
        ring = soon(lambda: windows_of(process).get("Your friend wants to play"), 12)
        check("the question comes up on the PC and doesn't take the keyboard", bool(ring) and user.GetForegroundWindow() != ring.id, front)
        window_picture(ring.id, RUN / "pictures" / "ring.png")
        check("the page says that it's waiting", soon(lambda: title() == "Your friend was asked"), title())
        click(ring.buttons["Not now"])
        check("\"Not now\" reaches the friend, and nothing opens", soon(lambda: title() == "Not right now", 12) and not router.ports and started.exists(), title())
        phone.run("$('ring').click()")
        time.sleep(4)
        check("a second question right after it doesn't bother anybody", "Your friend wants to play" not in windows_of(process))

        process.kill()
        process.wait(10)
        process = opened("--wait")
        shown = soon(lambda: windows_of(process), 4)
        check("started by Windows, FarmLink shows no window", not shown and process.poll() is None, shown or process.poll())
        soon(lambda: title() == "Want to play?", 12)
        time.sleep(2)
        phone.run("asked = 0; draw(); $('ring').click()")
        ring = soon(lambda: windows_of(process).get("Your friend wants to play"), 12)
        click(ring.buttons["Open the farm"])
        check("one click opens FarmLink and the ways in", soon(lambda: "FarmLink (test)" in windows_of(process) and len(router.ports) == 6, 15), sorted(router.ports))
        check("and the farm, even without the tick", soon(lambda: not started.exists(), 15))
        for child in subprocess.run(["powershell", "-NoProfile", "-Command", f"(Get-CimInstance Win32_Process -Filter 'ParentProcessId={process.pid}').ProcessId"], capture_output=True, text=True).stdout.split():
            message_box(SimpleNamespace(pid=int(child)))  # the game here is an empty file, so the starter complains
        check("the page goes on by itself", soon(lambda: title() == "The farm is ready!", 12), title())

        close(app_window(process))
        soon(lambda: not windows_of(process))
        again = subprocess.run([str(app), "app", f"--folder={config}", f"--router={router.address}", f"--mailbox={box.address}"], timeout=15)
        check("a click on FarmLink's icon brings the window back", again.returncode == 0 and soon(lambda: "FarmLink (test)" in windows_of(process)), list(windows_of(process)))
        click(button(process, "More"))
        click(button(process, "Wait for my friend"))
        check("without the tick, Windows doesn't start it any more", soon(lambda: startup_entry() is None), startup_entry())
        box.refuses = True
        close(app_window(process))
        check("and closing it ends it, also when the mailbox refuses", process.wait(12) == 0 and not router.ports, sorted(router.ports))
        box.refuses = False
        process = opened()
        app_window(process)
        soon(lambda: len(router.ports) == 6, 15)
        close(app_window(process))
        process.wait(12)
        check("the page says when the farm closes", soon(lambda: title() == "Your friend isn't there yet"), title())
    finally:
        for process in processes:
            process.kill()
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run", 0, winreg.KEY_SET_VALUE) as key:
            try:
                winreg.DeleteValue(key, "FarmLink (test)")
            except OSError:
                pass
        if phone:
            phone.close()
        box.close()
        router.close()


def test_onescreen():
    """Without a second monitor: FarmLink offers a screen that isn't there. The driver here is a pretend one, and Windows' screens stay as they are."""
    app, config = ready_app("onescreen")
    package = RUN / "onescreen" / "server" / "VirtualDisplayDriver-x64.Driver.Only.zip"
    package.parent.mkdir()
    sizes = "".join(f"<resolution><width>{w}</width><height>{h}</height><refresh_rate>60</refresh_rate></resolution>\n" for w, h in ((1920, 1080), (2560, 1440)))
    with zipfile.ZipFile(package, "w") as driver:
        for name, text in (("MttVDD.inf", "x"), ("mttvdd.cat", "x"), ("MttVDD.dll", "x"), ("vdd_settings.xml", f"<vdd_settings><global><g_refresh_rate>60</g_refresh_rate><g_refresh_rate>144</g_refresh_rate></global><resolutions>{sizes}</resolutions></vdd_settings>")):
            driver.writestr("VirtualDisplayDriver/" + name, text)
    before = displays()

    class Files(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def do_GET(self):
            content = (package.parent / self.path.strip("/")).read_bytes()
            self.send_response(200)
            self.send_header("Content-Length", str(len(content)))
            self.end_headers()
            self.wfile.write(content)

    server = ThreadingHTTPServer(("127.0.0.1", 0), Files)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    command = [str(app), "app", f"--folder={config}", f"--downloads=http://127.0.0.1:{server.server_port}"]
    place, processes = config / "extra screen", []

    def opened(fingerprint):
        processes.append(subprocess.Popen(command, env={**os.environ, "FARMLINK_TEST_SCREEN": fingerprint}))
        return processes[-1]

    def add(process):
        app_window(process)
        click(button(process, "I have only one"))
        return message_box(process, title="FarmLink (test)", yes=True)

    try:
        process = opened("0" * 64)
        text = add(process)
        check("with one monitor, FarmLink offers a screen and says what it does", "cheat protection" in text and "Remove" in text, text)
        check("a changed driver is refused", "changed on the way" in message_box(process, title="FarmLink (test)") and not place.exists())
        process.kill()
        process = opened(hashlib.sha256(package.read_bytes()).hexdigest())
        add(process)
        check("the right one is added, and FarmLink goes on", soon(lambda: (place / "is on").exists() and "I have only one" not in on_screen(process) and "Turn on" in on_screen(process), 20), on_screen(process))
        settings = (place / "vdd_settings.xml").read_text()
        check("it has just one size", "1920" in settings and "2560" not in settings and "144" not in settings, settings)
        ctypes.WinDLL("user32").PostMessageW(ctypes.c_void_p(app_window(process)), 0x10, None, None)
        check("closing FarmLink switches it off", process.wait(12) == 0 and place.exists() and not (place / "is on").exists())
        process = opened("0" * 64)
        app_window(process)
        check("opening it switches it on", soon(lambda: (place / "is on").exists()))
        subprocess.run([str(app), "remove-setup", f"--folder={config}"], timeout=30)
        check("removing FarmLink takes it away", not place.exists())
        check("Windows' screens stayed as they were", displays() == before)
    finally:
        for process in processes:
            process.kill()
        server.shutdown()


def test_link():
    """The invite link over the real internet, to a second Sunshine: straight to the PC, and through Cloudflare if that is blocked."""
    package, tunnel = (ROOT / "downloads" / name for name in ("moonlight-web-x86_64-pc-windows-gnu.zip", "cloudflared-windows-amd64.exe"))
    if not package.exists() or not tunnel.exists() or not (stream.HOME / "sunshine.exe").exists():
        print("  left out: needs Sunshine and the files in downloads")
        return
    place = RUN / "link"
    shutil.rmtree(place, ignore_errors=True)
    home, config = place / "Mods" / "FarmLink", place / "sunshine"
    home.mkdir(parents=True)
    config.mkdir()
    app = home / "FarmLink.exe"
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    for switch in ("game-stays-closed.txt", "friends-from-outside.txt"):
        (home / switch).touch()
    subprocess.run([str(app), "add-phone", f"--zip={package}"], timeout=60)
    shutil.copy(tunnel, home / "phone" / "cloudflared.exe")
    server = home / "phone" / "server"
    server.mkdir()
    (server / "config.json").write_text(f'{{"bind_address": "127.0.0.1:8092", "default_http_port": {stream.PORT}}}')
    key = "a" * 26
    (home / "friend-link.txt").write_text(key)
    router, mailbox, log = TestRouter(), TestMailbox(), place / "stream" / "sunshine.log"
    process = sunshine = phone = None
    listen = """const real = RTCPeerConnection.prototype.setRemoteDescription, Line = WebSocket;
        RTCPeerConnection.prototype.setRemoteDescription = function (answer) { window.ways = answer.sdp.match(/^a=candidate.*$/gm); return real.call(this, answer); };
        window.WebSocket = class extends Line { constructor(...all) { super(...all); window.slowWay ||= !String(all[0]).includes('/touch'); } };"""
    try:
        process = subprocess.Popen([str(app), "app", f"--folder={config}", f"--router={router.address}", f"--mailbox={mailbox.address}"], env={**os.environ, "FARMLINK_TEST_LINK": str(place / "link.txt")})
        app_window(process)
        sunshine = stream.TestStream(place / "stream")
        check("the link is ready", soon((place / "link.txt").exists, 40))
        link = (place / "link.txt").read_text()
        check("it's an encrypted one without an address", link.startswith("https://") and link.split("/")[2].endswith(".trycloudflare.com") and not any(part.isdigit() for part in link.split("/")[2].split(".")))
        for blocked in (False, True):
            phone = Phone(*["--webrtc-ip-handling-policy=disable_non_proxied_udp"] * blocked)  # a network that only lets web pages through
            phone.ask("Page.addScriptToEvaluateOnNewDocument", source=listen)
            for _ in range(10):
                try:
                    phone.open(link)
                    phone.wait("typeof show === 'function'", 5)
                    break
                except TimeoutError:
                    time.sleep(1)  # the internet doesn't know a new link everywhere right away
            phone.wait("!$('pair').hidden || !$('ready').hidden", 30)
            if not blocked:
                sunshine.type_pin(phone.wait("/^\\d{4}$/.test($('pin').textContent) && $('pin').textContent"))
            else:
                check("the PIN is only needed once", phone.run("$('pair').hidden"))
            phone.wait("!$('ready').hidden", 20)
            phone.run("$('go').click()")
            begun = time.monotonic()
            size = phone.wait("(() => { const video = document.querySelector('.video-stream'); return video?.videoWidth > 300 && [video.videoWidth, video.videoHeight]; })()", 45)
            check("the picture comes through Cloudflare if nothing else works" if blocked else "the picture comes straight from the PC", size == [1920, 1080] and bool(phone.run("window.slowWay")) == blocked, f"{size} after {time.monotonic() - begun:.1f} s, page: {bool(phone.run('window.slowWay'))}")
            if not blocked:
                ways = phone.run("window.ways")
                check("the PC offers its outside address with an open port", any(f" {OUTSIDE} {port} " in way for way in ways for port in (48110, 48111, 48112)))
            ended = log.read_text("utf-8", "replace").count("CLIENT DISCONNECTED")
            phone.open("about:blank")
            check("and it ends with the page", soon(lambda: log.read_text("utf-8", "replace").count("CLIENT DISCONNECTED") > ended, 6))
            phone.close()
            phone = None
        phone = Phone()
        phone.open(mailbox.page(key))
        phone.wait("document.readyState === 'complete'")
        phone.run(f"fetch('https://{link.split('/')[2]}/friend', {{method: 'POST', body: 'x'.repeat(200)}}).then(answer => window.answered = answer.status, error => window.answered = String(error))")
        check("the friend's page reaches FarmLink's door over the internet, and a note that isn't locked is refused", phone.wait("window.answered", 20) == 403, phone.run("window.answered"))
    finally:
        if phone:
            phone.close()
        if process:
            process.kill()
        if sunshine:
            sunshine.close()
            check("the screens stay as they were", sunshine.left_screens_alone(), stream.screens())
        router.close()
        mailbox.close()


def test_app():
    """FarmLink's window, and the settings it gives to Sunshine. Works on copies, so the real Sunshine stays as it is."""
    stop_all()  # the app doesn't open the game when one is already open
    home, config = RUN / "app" / "Mods" / "FarmLink", RUN / "app" / "sunshine"
    shutil.rmtree(RUN / "app", ignore_errors=True)
    home.mkdir(parents=True)
    config.mkdir()
    (RUN / "app" / "StardewModdingAPI.exe").touch()  # makes the folder look like the game's
    app = home / "FarmLink.exe"
    shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
    setup = lambda: subprocess.run([str(app), "setup", f"--folder={config}"], timeout=90).returncode
    note = lambda: (config / "farmlink-setup.txt").read_text("utf-8")
    screens = [{"device_id": f"{{screen-{n}}}", "display_name": f"DISPLAY{n}", "info": {"primary": n == 1} if n < 3 else None} for n in (3, 1, 2)]  # 3 is switched off

    def write_log(listed):
        (config / "sunshine.log").write_text("[time]: Info: Currently available display devices:\n[]\n[time]: Info: Currently available display devices:\n"
                                             + json.dumps(listed, indent=2) + "\n[time]: Info: more\n", "utf-8")

    write_log(screens)
    (config / "apps.json").write_text('{"apps": [{"name": "Other game"}]}')
    (config / "sunshine.conf").write_text("port = 5\n")
    check("the setup finishes", setup() == 0, note())
    game, = json.loads((config / "apps.json").read_text("utf-8"))["apps"]
    check("Sunshine starts this copy of FarmLink", game["cmd"] == f'"{app}" friend' and game["detached"] == [f'"{app}" cover'] and Path(game["working-dir"]) == RUN / "app")
    check("Moonlight gets a picture for the game", Path(game["image-path"]).stat().st_size > 1000)
    settings = (config / "sunshine.conf").read_text("utf-8").splitlines()
    check("the stream shows the second monitor", settings[-1] == "output_name = {screen-2}", settings[-1])
    check("the friend can't use the PC's mouse or keyboard", {"keyboard = disabled", "mouse = disabled", "origin_web_ui_allowed = pc"} <= set(settings))
    check("old Sunshine settings are kept", (config / "sunshine.conf.before-farmlink").read_text() == "port = 5\n")
    setup()
    check("also after a second setup", (config / "sunshine.conf.before-farmlink").read_text() == "port = 5\n")
    write_log(screens[1:2])
    check("with one monitor, the setup says what is missing", setup() == 1 and "second monitor" in note(), note())

    write_log(screens)
    setup()  # now everything is ready
    user, switch = ctypes.WinDLL("user32"), home / "game-stays-closed.txt"
    started = RUN / "app" / "smapi-internal" / "StardewModdingAPI.crash.marker"  # starting the game deletes this file, so it shows whether that happened
    started.parent.mkdir()
    started.touch()
    switch.touch()
    command = [str(app), "app", f"--folder={config}"]
    first = subprocess.Popen(command)
    window = app_window(first)
    check("the app opens", first.poll() is None)
    always = {"Help", "Play", "More"}
    check("before the setup is done, it only shows the next step", soon(lambda: on_screen(first) == always | {"Set up"}, 5), on_screen(first))
    (config / "sunshine_state.json").write_text('{"username": "tester", "password": "x", "salt": "x", "root": {"named_devices": [{"name": "farmlink"}]}}')
    check("then the ways to join come by themselves, and a phone doesn't count as an Xbox", soon(lambda: on_screen(first) == always | {"Type the PIN", "Get it", "Turn on"}, 8), on_screen(first))
    click(windows_of(first)["FarmLink (test)"].buttons["More"])
    check("the rest is behind \"More\"", soon(lambda: on_screen(first) >= {"Check", "Show", "Stream page", "Set up again", "Remove", "Back"} and "Type the PIN" not in on_screen(first), 5), on_screen(first))
    check("a second click shows the same window", subprocess.run(command, timeout=15).returncode == 0 and first.poll() is None)
    time.sleep(5)
    check("without the tick, the game stays closed", started.exists())
    switch.unlink()
    user.PostMessageW(ctypes.c_void_p(window), 0x10, None, None)  # WM_CLOSE
    check("and it closes", first.wait(10) == 0)

    first = subprocess.Popen(command)
    window = app_window(first)
    for _ in range(100):
        if not started.exists():
            break
        time.sleep(0.1)
    check("with the tick, the game starts together with the app", not started.exists())
    for child in subprocess.run(["powershell", "-NoProfile", "-Command", f"(Get-CimInstance Win32_Process -Filter 'ParentProcessId={first.pid}').ProcessId"], capture_output=True, text=True).stdout.split():
        message_box(SimpleNamespace(pid=int(child)))  # the game here is an empty file, so the starter complains
    user.PostMessageW(ctypes.c_void_p(window), 0x10, None, None)
    check("and the app closes again", first.wait(10) == 0)


class PretendGitHub:
    """Answers like GitHub's list of releases, with the version that a test wants to offer."""

    def __init__(self):
        self.version, self.zip, self.fingerprint, self.asked = "0.0.1", b"", None, []
        github = self

        class Answer(BaseHTTPRequestHandler):
            def do_GET(self):
                github.asked.append((self.path, dict(self.headers)))
                body = github.zip if self.path.endswith(".zip") else json.dumps({"tag_name": f"v{github.version}", "assets": [{
                    "name": "FarmLink.zip", "digest": "sha256:" + (github.fingerprint or hashlib.sha256(github.zip).hexdigest()), "browser_download_url": github.address + "/FarmLink.zip"}]}).encode()
                self.send_response(200)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def log_message(self, *_):
                pass

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Answer)
        self.address = f"http://127.0.0.1:{self.server.server_port}"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def offer(self, version, files, fingerprint=None):
        (folder := RUN / "update").mkdir(exist_ok=True)
        with zipfile.ZipFile(folder / "offer.zip", "w", zipfile.ZIP_DEFLATED) as package:
            for name, content in files.items():
                package.writestr("FarmLink/" + name, content)
        self.version, self.zip, self.fingerprint = version, (folder / "offer.zip").read_bytes(), fingerprint
        self.asked.clear()


def test_update():
    """FarmLink gets new versions by itself. Works on copies and asks a pretend GitHub."""
    stop_all()  # it doesn't update while a game is open
    place = RUN / "update"
    shutil.rmtree(place, ignore_errors=True)
    home, config = place / "game" / "Mods" / "FarmLink", place / "sunshine"
    home.mkdir(parents=True)
    config.mkdir()
    built, manifest = (build("FarmLink.Starter") / "FarmLink.exe").read_bytes(), (ROOT / "src" / "FarmLink" / "manifest.json").read_text("utf-8")
    now = json.loads(manifest)["Version"]
    old = {"FarmLink.exe": built, "manifest.json": manifest.encode(), "FarmLink.dll": b"old mod"}
    new = {"FarmLink.exe": (build("FarmLink.Starter", "9.9.9", place / "new") / "FarmLink.exe").read_bytes(), "manifest.json": manifest.replace(now, "9.9.9").encode(), "FarmLink.dll": b"new mod"}
    app, github, router = home / "FarmLink.exe", PretendGitHub(), TestRouter()
    user = ctypes.WinDLL("user32")
    (place / "game" / "StardewModdingAPI.exe").touch()
    marker, stays_closed = place / "game" / "smapi-internal" / "StardewModdingAPI.crash.marker", home / "game-stays-closed.txt"  # starting the game deletes the first one
    marker.parent.mkdir()
    listed = [{"device_id": f"{{screen-{n}}}", "info": {"primary": n == 1}} for n in (1, 2)]
    (config / "sunshine.log").write_text("Currently available display devices:\n" + json.dumps(listed, indent=2) + "\n")

    def files():
        try:
            return {name: (home / name).read_bytes() for name in old}
        except (FileNotFoundError, PermissionError):
            return {}  # they are being replaced in this moment, so they count as neither old nor new

    def leftovers():
        return [path.name for path in home.iterdir() if path.suffix in (".old", ".new")]

    def open_old(opens_game=False, more=()):
        for name, content in old.items():
            (home / name).write_bytes(content)
        stays_closed.unlink(missing_ok=True) if opens_game else stays_closed.touch()
        marker.touch()
        process = subprocess.Popen([str(app), "app", f"--folder={config}", f"--updates={github.address}/latest", *more])
        app_window(process)
        return process

    def owner():
        """The process that shows FarmLink's window now."""
        user.FindWindowW.restype = ctypes.c_void_p
        number = ctypes.c_ulong()
        user.GetWindowThreadProcessId(ctypes.c_void_p(user.FindWindowW(None, "FarmLink (test)")), ctypes.byref(number))
        return number.value

    def is_free():
        try:
            app.open("r+b").close()
            return True
        except PermissionError:
            return False

    def close():
        """Close FarmLink and wait for its end. The window goes first, the program a moment later."""
        user.FindWindowW.restype = ctypes.c_void_p
        while window := user.FindWindowW(None, "FarmLink (test)"):
            user.PostMessageW(ctypes.c_void_p(window), 0x10, None, None)
            time.sleep(0.3)
        soon(lambda: not app.exists() or is_free(), 20)

    try:
        shutil.copy(build("FarmLink.Starter") / "FarmLink.exe", app)
        subprocess.run([str(app), "setup", f"--folder={config}"], timeout=90)

        github.offer(now, new)
        process = open_old()
        asked = soon(lambda: github.asked)
        time.sleep(1.5)
        check("the newest version stays as it is", files() == old and process.poll() is None and len(github.asked) == 1)
        check("it tells GitHub nothing but its name", set(asked[0][1]) <= {"User-Agent", "Host", "Connection"} and asked[0][1]["User-Agent"] == "FarmLink" and asked[0][0] == "/latest", asked[0])
        close()

        github.offer("0.0.9", new)
        process = open_old()
        soon(lambda: github.asked)
        time.sleep(1.5)
        check("it never goes back to an older version", files() == old and process.poll() is None)
        close()

        for name, offer in (("a damaged download", (new, "0" * 64)), ("a file that isn't the version it's called", (new | {"FarmLink.exe": built}, None)), ("one without the app", ({"manifest.json": new["manifest.json"]}, None))):
            github.offer("9.9.9", *offer)
            process = open_old()
            soon(lambda: len(github.asked) >= 2)
            time.sleep(2.5)
            check(f"{name} is refused", len(github.asked) == 2 and files() == old and not leftovers() and process.poll() is None and owner() == process.pid, leftovers())
            close()

        github.offer("9.9.9", new)
        (home / "no-updates.txt").touch()
        process = open_old()
        time.sleep(3)
        check("with no-updates.txt it never asks", not github.asked and files() == old)
        close()
        (home / "no-updates.txt").unlink()

        github.offer("9.9.9", new)
        with open(home / "manifest.json", "wb") as locked:  # somebody holds the second of the three files, for example a virus scanner
            locked.write(old["manifest.json"])
            locked.flush()
            (home / "FarmLink.exe").write_bytes(built)
            (home / "FarmLink.dll").write_bytes(old["FarmLink.dll"])
            stays_closed.touch()
            process = subprocess.Popen([str(app), "app", f"--folder={config}", f"--updates={github.address}/latest"])
            app_window(process)
            soon(lambda: len(github.asked) >= 2)
            time.sleep(3)
            check("if one file can't be replaced, all old ones stay and FarmLink goes on", files() == old and not leftovers() and process.poll() is None, leftovers())
        close()

        stand_in = place / "other" / "StardewModdingAPI.exe"  # a harmless stand-in with the game's name
        stand_in.parent.mkdir()
        shutil.copy(Path(os.environ["WINDIR"]) / "System32" / "ping.exe", stand_in)
        playing = subprocess.Popen([str(stand_in), "-n", "90", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=0x08000000)
        try:
            github.offer("9.9.9", new)
            process = open_old(opens_game=True)
            soon(lambda: len(github.asked) >= 2)
            time.sleep(3)
            check("while somebody plays, it waits", files() == old and process.poll() is None)
        finally:
            playing.kill()
        ended = time.monotonic()
        check("after the game, it updates itself", soon(lambda: files() == new, 15) and process.wait(10) == 0, f"{time.monotonic() - ended:.1f} s")
        after = soon(lambda: owner() if owner() not in (0, process.pid) else 0, 15)
        check("and opens again as the new version", bool(after) and after != process.pid)
        check("its old files are gone", soon(lambda: not leftovers()), leftovers())
        time.sleep(4)
        check("this doesn't open the game", marker.exists() and owner() == after)
        close()

        process = open_old(opens_game=True)
        check("an update at the start comes before the game", soon(lambda: not marker.exists(), 25) and files() == new and process.poll() == 0)
        after = owner()
        for child in subprocess.run(["powershell", "-NoProfile", "-Command", f"(Get-CimInstance Win32_Process -Filter 'ParentProcessId={after}').ProcessId"], capture_output=True, text=True).stdout.split():
            message_box(SimpleNamespace(pid=int(child)))  # the game here is an empty file, so the starter complains
        time.sleep(1)
        window_picture(user.FindWindowW(None, "FarmLink (test)"), RUN / "pictures" / "updated.png")
        check("the new version doesn't update again and again", owner() == after and files() == new)
        close()

        package = ROOT / "downloads" / "moonlight-web-x86_64-pc-windows-gnu.zip"
        if not package.exists():
            print(f"  left out: the phone's page needs {package.relative_to(ROOT)}")
            return
        (home / "FarmLink.exe").write_bytes(built)
        subprocess.run([str(app), "add-phone", f"--zip={package}"], timeout=60)
        settings = home / "phone" / "server" / "config.json"
        settings.parent.mkdir(exist_ok=True)
        settings.write_text(f'{{"bind_address": "127.0.0.1:8092", "default_http_port": {stream.PORT}}}')
        (config / "sunshine_state.json").write_text('{"username": "tester", "password": "x", "salt": "x", "root": {"named_devices": []}}')
        (home / "friends-from-outside.txt").touch()

        def page():
            try:
                return ask_page("http://127.0.0.1:8091/")[0]
            except OSError as error:
                return type(error).__name__

        playing = subprocess.Popen([str(stand_in), "-n", "90", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=0x08000000)
        try:
            process = open_old(more=[f"--router={router.address}"])
            soon(lambda: len(github.asked) >= 2)
            check("the phone's page is open", soon(lambda: page() == 403, 15), page())
            click(soon(lambda: windows_of(process)["FarmLink (test)"].buttons.get("Invite"), 15))
            invite = soon(lambda: windows_of(process).get("Invite a friend"))
            user.PostMessageW(ctypes.c_void_p(invite.id), 0x10, None, None)
        finally:
            playing.kill()
        time.sleep(7)
        check("after an invite, it waits for the next start", files() == old and process.poll() is None and owner() == process.pid)
        close()
        process = open_old(more=[f"--router={router.address}"])
        check("then it updates", soon(lambda: files() == new, 15) and process.wait(15) == 0)
        after = soon(lambda: owner() if owner() not in (0, process.pid) else 0, 15)
        check("and the phone's page opens again", bool(after) and soon(lambda: page() == 403, 20), page())
    finally:
        if sys.exc_info()[0]:
            time.sleep(5)  # a new version may still be opening, and would disturb the next tests
        close()
        router.close()
        github.server.shutdown()


def windows_list(name="FarmLink (test)"):
    """What Windows' list of apps knows about it, or nothing."""
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, rf"Software\Microsoft\Windows\CurrentVersion\Uninstall\{name}") as entry:
            return {winreg.EnumValue(entry, i)[0]: winreg.EnumValue(entry, i)[1] for i in range(winreg.QueryInfoKey(entry)[1])}
    except FileNotFoundError:
        return None


def test_remove():
    """Taking FarmLink off the PC. Works on copies with folders of their own, so the real FarmLink and Sunshine stay as they are."""
    stop_all()  # it refuses while a copy of the game is open
    place = RUN / "remove"
    shutil.rmtree(place, ignore_errors=True)
    built, manifest = build("FarmLink.Starter") / "FarmLink.exe", ROOT / "src" / "FarmLink" / "manifest.json"
    screens = [{"device_id": f"{{screen-{n}}}", "info": {"primary": n == 1}} for n in (1, 2)]

    def install(name, apps=None, settings=None, is_mod=True):
        """A FarmLink that somebody has used, with everything it leaves on a PC."""
        home, config = place / name / "Mods" / "FarmLink", place / name / "Sunshine" / "config"
        data = config / "game data"
        for folder in (home / "phone" / "server", config, data / "FarmLink" / "friend", data / "ErrorLogs", data / "Saves" / "Farm_1", place / name / "Sunshine" / "assets"):
            folder.mkdir(parents=True)
        shutil.copy(built, app := home / "FarmLink.exe")
        (config / "sunshine.log").write_text("Currently available display devices:\n" + json.dumps(screens, indent=2) + "\n")
        (place / name / "Sunshine" / "assets" / "apps.json").write_text('{"apps": [{"name": "Desktop"}]}')
        for file, text in ((config / "apps.json", apps), (config / "sunshine.conf", settings)):
            if text is not None:
                file.write_text(text)
        assert subprocess.run([str(app), "setup", f"--folder={config}"], timeout=90).returncode == 0
        (config / "sunshine_state.json").write_text('{"username": "farmlink-app", "salt": "s", "password": "p", "root": {"uniqueid": "u", "named_devices": []}}')
        for file in ("stream-login.txt", "friend-link.txt", "FarmLink.dll", "config.json", "game-stays-closed.txt", "no-updates.txt", "FarmLink.exe.old", "manifest.json.new", "phone/web-server.exe", "phone/server/invite-key.txt"):
            (home / file).write_text("x")
        if is_mod:
            shutil.copy(manifest, home)
        else:
            (home / "manifest.json").write_text('{"UniqueID": "Somebody.Else"}')
        for file in (data / "FarmLink" / "friend" / "startup_preferences", data / "ErrorLogs" / "FarmLink-starter.txt", data / "ErrorLogs" / "SMAPI-latest.txt", data / "Saves" / "Farm_1" / "Farm_1"):
            file.write_text("x")
        return app, config

    def remove(app, config, window):
        """Click through the window that is open and return its last message."""
        process = window if isinstance(window, subprocess.Popen) else None
        button = soon(lambda: windows_of(process).get("Remove FarmLink"))
        click(button.buttons["Remove"])
        text = message_box(process, title="FarmLink (test)")
        process.wait(20)
        return text

    def left(folder):
        return sorted(str(path.relative_to(folder)) for path in folder.rglob("*") if path.is_file())

    # a PC with other games in Sunshine, removed from the app's own window
    before = '{"env": {}, "apps": [{"name": "Other game", "cmd": "other.exe"}]}', "port = 5\n"
    app, config = install("first", *before)
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run", 0, winreg.KEY_SET_VALUE) as key:
        winreg.SetValueEx(key, "FarmLink (test)", 0, winreg.REG_SZ, f'"{app}" app --wait "--folder={config}"')
    process = subprocess.Popen([str(app), "app", f"--folder={config}"])
    app_window(process)
    soon(lambda: (config / "FarmLink (Farm Link).lnk").exists() and windows_list())
    entry = windows_list() or {}
    check("Windows' list of apps knows how to remove it", entry.get("UninstallString") == f'"{app}" uninstall', entry.get("DisplayVersion"))
    click(soon(lambda: windows_of(process).get("FarmLink (test)")).buttons["More"])
    click(soon(lambda: windows_of(process)["FarmLink (test)"].buttons.get("Add to desktop")))
    check("there is an icon on the desktop", soon(lambda: (config / "FarmLink.lnk").exists()))
    click(windows_of(process)["FarmLink (test)"].buttons["Remove"])
    asked = soon(lambda: windows_of(process).get("Remove FarmLink"))
    window_picture(asked.id, RUN / "pictures" / "remove.png")
    window_picture(windows_of(process)["FarmLink (test)"].id, RUN / "pictures" / "app.png")
    click(asked.buttons["Keep FarmLink"])
    check("\"Keep FarmLink\" changes nothing", soon(lambda: "Remove FarmLink" not in windows_of(process)) and process.poll() is None and (app.parent / "FarmLink.dll").exists() and "FarmLink.exe" in (config / "apps.json").read_text())
    again = subprocess.Popen([str(app), "uninstall", f"--folder={config}"])  # as from Windows' list, while the app is open
    check("removing it from Windows' list asks in the open window", again.wait(15) == 0 and soon(lambda: "Remove FarmLink" in windows_of(process)))
    text = remove(app, config, process)
    check("it says that the farms stay", "farms are still here" in text and "stayed" not in text, text)
    check("its folder is gone", soon(lambda: not app.parent.exists(), 20) and app.parent.parent.exists(), left(app.parent.parent))
    check("its icons and its entry in the list are gone", not list(config.glob("*.lnk")) and windows_list() is None)
    check("Windows doesn't start it any more", startup_entry() is None, startup_entry())
    check("Sunshine has exactly its old settings", ((config / "apps.json").read_text(), (config / "sunshine.conf").read_text()) == before and left(config) == sorted(
        ["apps.json", "sunshine.conf", "sunshine.log", "sunshine_state.json", r"game data\ErrorLogs\SMAPI-latest.txt", r"game data\Saves\Farm_1\Farm_1"]), left(config))

    check("Sunshine forgets FarmLink's login and keeps its devices", json.loads((config / "sunshine_state.json").read_text()) == {"root": {"uniqueid": "u", "named_devices": []}})

    # somebody changed Sunshine after the setup, and it's removed from Windows' list
    app, config = install("second", *before)
    apps = json.loads((config / "apps.json").read_text("utf-8"))
    apps["apps"].append({"name": "New game", "cmd": "new.exe"})
    (config / "apps.json").write_text(json.dumps(apps, indent=4))
    with open(config / "sunshine.conf", "a") as settings:
        settings.write("fps_cap = 30\nport = 6\n")
    (app.parent / "my notes.txt").write_text("mine")
    process = subprocess.Popen([str(app), "uninstall", f"--folder={config}"])
    text = remove(app, config, process)
    check("a file that isn't FarmLink's stays, and it says so", soon(lambda: left(app.parent) == ["my notes.txt"], 20) and "my notes.txt" in text, left(app.parent))
    check("games that were added later stay in Sunshine", [game["name"] for game in json.loads((config / "apps.json").read_text("utf-8"))["apps"]] == ["Other game", "New game"])
    check("and so do settings", (config / "sunshine.conf").read_text().split() == "fps_cap = 30 port = 6".split(), (config / "sunshine.conf").read_text())

    # a new Sunshine without old settings, and FarmLink.exe in a folder with other things, such as Downloads
    app, config = install("third", is_mod=False)
    (app.parent / "phone" / "web-server.exe").unlink()
    (app.parent / "phone" / "server" / "invite-key.txt").unlink()
    (app.parent / "phone" / "photo.jpg").write_text("mine")
    process = subprocess.Popen([str(app), "uninstall", f"--folder={config}"])
    remove(app, config, process)
    check("in a folder of somebody else, only the program goes", soon(lambda: not app.exists(), 20) and left(app.parent) == ["FarmLink.dll", "config.json", "manifest.json", r"phone\photo.jpg"], left(app.parent))
    check("a new Sunshine gets its standard list of games", json.loads((config / "apps.json").read_text())["apps"] == [{"name": "Desktop"}] and (config / "sunshine.conf").read_text().strip() == "")

    # while the game is open
    app, config = install("fourth")
    game = place / "game" / "StardewModdingAPI.exe"  # a harmless stand-in with the same name
    game.parent.mkdir()
    shutil.copy(Path(os.environ["WINDIR"]) / "System32" / "ping.exe", game)
    playing = subprocess.Popen([str(game), "-n", "60", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=0x08000000)
    process = subprocess.Popen([str(app), "uninstall", f"--folder={config}"])
    try:
        click(soon(lambda: windows_of(process).get("Remove FarmLink")).buttons["Remove"])
        text = message_box(process, title="FarmLink (test)")
        check("while the game is open, it removes nothing", "still open" in text and (app.parent / "FarmLink.dll").exists() and "FarmLink.exe" in (config / "apps.json").read_text(), text.replace("\n", " "))
    finally:
        playing.kill()
        process.kill()


def window_picture(window, file):
    """A picture of a window that draws itself, so that it doesn't matter what is in front of it."""
    time.sleep(0.5)
    file.parent.mkdir(parents=True, exist_ok=True)
    screen.save_window(window, file)


def test_starter():
    """FarmLink.exe, the program behind the desktop shortcut."""
    stop_all()
    starter, marker = starter_with(FriendSoundOutput=FRIEND_SOUND), GAME / "smapi-internal" / "StardewModdingAPI.crash.marker"
    own_sound = sound.defaults()
    if marker.exists():
        raise RuntimeError(f"There is a real crash marker, so this test doesn't touch it: {marker}")
    marker.touch()
    host, friend = Copy("host"), Copy("friend")
    host_starter, friend_starter = host.click_starter(starter), friend.click_starter(starter, "--farmlink-windowed", "--testdriver-sound")
    time.sleep(1)
    away = stream_takes_sound(own_sound)
    check("your sound comes back when a stream takes it while the friend's game is still starting", away < 1 and friend_starter.poll() is None, f"{away:.2f} s")
    host.connect_to_started()
    friend.connect_to_started()
    check("both copies open when they're started in the same moment", True, f"{time.monotonic() - host.started:.0f} s")
    check("and right after a crash", not marker.exists())
    check("your starter closes, the friend's stays", host_starter.wait(10) == 0 and friend_starter.poll() is None)

    time.sleep(2)  # for the first sound
    away = stream_takes_sound(own_sound)
    check("and when a stream takes it later", away < 1, f"{away:.2f} s")
    time.sleep(1)
    sounds = host.state()["sound"], friend.state()["sound"]
    check("each copy stays on its own sound output", FRIEND_SOUND in sounds[1] and FRIEND_SOUND not in sounds[0], " / ".join(sounds))
    friend.ask("sound to", sounds[0].removeprefix("OpenAL Soft on "))
    lost = FRIEND_SOUND not in friend.state()["sound"]
    check("the friend's sound goes back by itself when it lands on yours", lost and soon(lambda: FRIEND_SOUND in friend.state()["sound"], 3), friend.state()["sound"])
    heard, end = set(), time.monotonic() + 6
    while time.monotonic() < end:
        heard |= sound.heard(friend.pid)
        time.sleep(0.1)
    check("the friend's game plays for the stream, and you hear nothing of it", len(heard) == 1 and FRIEND_SOUND in min(heard), ", ".join(heard) or "it plays nothing at all")

    second = host.click_starter(starter)
    check("a second click opens nothing new", second.wait(20) == 0 and host.state()["pid"] == host.pid and is_running(host.pid))
    second = friend.click_starter(starter)
    time.sleep(2)
    check("starting the friend's copy again joins the open one", second.poll() is None and is_running(friend.pid))

    friend.quit()
    check("when the friend quits, the streaming program notices", (friend_starter.wait(10), second.wait(10)) == (0, 0))
    host.quit()

    normal = RUN / "normal game" / "Stardew Valley.exe"  # a harmless stand-in with the same name
    normal.parent.mkdir(exist_ok=True)
    shutil.copy(Path(os.environ["WINDIR"]) / "System32" / "ping.exe", normal)
    game = subprocess.Popen([str(normal), "-n", "30", "127.0.0.1"], stdout=subprocess.DEVNULL, creationflags=0x08000000)
    try:
        blocked = host.click_starter(starter)
        text = message_box(blocked)
        check("with a normal game open, it explains instead of opening a second one", blocked.wait(10) == 1 and "already open" in text, text.replace("\n", " "))
    finally:
        game.kill()
        starter_with()


def displays():
    """The rectangles of all screens, the main one first."""
    found = []

    @ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p, ctypes.POINTER(ctypes.c_long * 4), ctypes.c_void_p)
    def add(_, __, bounds, ___):
        found.append(list(bounds.contents))
        return True

    ctypes.WinDLL("user32").EnumDisplayMonitors(None, None, add, None)
    return sorted(found, key=lambda bounds: bounds[:2] != [0, 0])


def test_fullscreen():
    """The real thing: both copies fill a screen each, and the host's runs with Steam."""
    main, other, *_ = displays()
    stop_all()
    host_settings(window_mode=0)
    (RUN / "friend" / "startup_preferences").unlink(missing_ok=True)
    (friend_settings := RUN / "mods-friend" / "FarmLink" / "config.json").write_text(json.dumps({"FriendSoundOutput": FRIEND_SOUND}))
    host, friend = Copy("host"), Copy("friend")
    try:
        with ThreadPoolExecutor() as pool:
            list(pool.map(lambda args: args[0].start(*args[1:], timeout=120), [(host, "--testdriver-steam"), (friend,)]))
        host, friend = ready()
        time.sleep(2)
        for copy, bounds in ((host, main), (friend, other)):
            check(f"{copy.role} fills {'the main screen' if bounds == main else 'the other screen'}", copy.state()["window"] == bounds, copy.state()["window"])
        check("Steam is on for the host and off for the friend", "Steam logged on: True" in host.log() and "Steam logged on" not in friend.log())
        sizes = host.state()["menuSize"], friend.state()["menuSize"]
        check("the friend's menus are bigger, for a TV across the room", sizes == (1, 1.25), sizes)
        sounds = host.state()["sound"], friend.state()["sound"]
        check("each copy has its own sound output", FRIEND_SOUND in sounds[1] and FRIEND_SOUND not in sounds[0], " / ".join(sounds))
        moved = push(host, friend, leftx=-1)
        check("the streamed controller moves only the friend", moved == {"host": False, "friend": True} and not friend.state()["inFront"], moved)
        check_speed(host, friend, seconds=8)
        friend.tap("b")
        friend.wait("the menu", lambda s: s["menu"] == "GameMenu", 5)
        time.sleep(0.5)
        screen.save(other, RUN / "pictures" / "other-screen.png")
        host.picture("host-fullscreen")
    finally:
        stop_all()
        host_settings(window_mode=1)
        friend_settings.unlink()


def own_files():
    """A fingerprint of every file in the real game's folder, except SMAPI's logs."""
    real = Path(os.environ["APPDATA"]) / "StardewValley"
    return {str(path.relative_to(real)): hashlib.sha256(path.read_bytes()).hexdigest() for path in real.rglob("*") if path.is_file() and not path.name.startswith("SMAPI")}


def test_untouched():
    """The real farms and settings are the same as before the tests."""
    now = own_files()
    different = sorted(name for name in now.keys() | own_before.keys() if now.get(name) != own_before.get(name))
    check("your own farms and settings weren't touched", not different, different or f"{len(now)} files compared")


GROUPS = {name[5:]: function for name, function in list(globals().items()) if name.startswith("test_")}

if __name__ == "__main__":
    avoid_faulty_processors()
    guard = only_one_script()
    own_before = own_files()
    chosen = [arg for arg in sys.argv[1:] if not arg.startswith("--")]
    if not chosen or "join" in chosen:  # joining for the first time needs an empty folder
        stop_all()
        prepare()
    elif not (RUN / "running.json").exists() and (RUN / "mods-host").exists():
        prepare(clean=False)  # otherwise the mods of the last test would run again
    begin = time.monotonic()
    try:
        for name in chosen or GROUPS:
            print(f"{name}: {GROUPS[name].__doc__}", flush=True)
            try:
                GROUPS[name]()
            except (TimeoutError, RuntimeError) as problem:
                check(f"{name} runs to the end", False, problem)
        for role in ("host", "friend"):
            problems = [line for line in Copy(role).problems() if "--no-terminal" not in line]
            check(f"no warnings or errors in the {role}'s log", not problems, "\n".join(problems[:5]))
    finally:
        if "--keep" not in sys.argv:
            stop_all()
        if windows_list():
            winreg.DeleteKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Uninstall\FarmLink (test)")
    failed = [what for what, ok in results if not ok]
    print(f"\n{len(results) - len(failed)} of {len(results)} checks passed in {time.monotonic() - begin:.0f} s." + "".join(f"\n  FAILED: {what}" for what in failed))
    sys.exit(bool(failed))
