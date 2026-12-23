# Decisions
Numbered, never renumbered. Don't delete; mark as superseded.

## D-001: Stream a second copy instead of real crossplay (2026-12-22)
**Status:** accepted
**Context:** Stardew Valley has no crossplay between PC and Xbox. A normal Xbox can't load mods, and pretending to be Xbox Live would mean breaking Microsoft's sign-in.
**Decision:** The friend's copy runs on the host's PC, and the Xbox only shows the picture and sends the controller.
**Consequences:** Works on every Xbox, without a VPN there. The host's PC must be on, and the delay depends on both internet connections.

## D-002: Two copies, not the built-in split screen (2026-12-22)
**Status:** accepted
**Context:** Split screen is one window, so both would see half a screen and share settings, sound and focus.
**Decision:** Two processes on one PC, connected with the game's own co-op.
**Consequences:** Full screen, own menus and own sound for each player. FarmLink has to separate controllers, mouse, settings and focus itself.

## D-003: Tell controllers apart by their USB id (2026-12-22)
**Status:** accepted. A controller made by the real driver works like this (test group `gamepad`, 2026-12-23).
**Context:** Windows shows every controller to both copies.
**Decision:** Streaming programs create an Xbox 360 controller (045E:028E). That one belongs to the friend, all others to the host.
**Consequences:** Simple, and works for any order of plugging in. A host who uses a real Xbox 360 controller has to change `StreamControllerIds`.

## D-004: Read the controller again right before each update (2026-12-22)
**Status:** accepted
**Context:** The engine reads controllers and then waits for the next frame, and SMAPI hands on what was read one frame earlier.
**Decision:** The friend's copy reads everything again at the last moment (`FreshInput`).
**Consequences:** From a stick movement to the finished picture it takes 10 ms, slowest 18 ms. Without this it's 42 ms, slowest 50 ms (test group `lag`, 2026-12-22).

## D-005: The friend's copy runs without Steam (2026-12-22)
**Status:** accepted
**Context:** Both copies would use the host's Steam account, so the friend would unlock the host's achievements.
**Decision:** The friend's copy uses the game's own "no store" mode and joins over the PC's internal network address.
**Consequences:** No achievements for the friend. Nothing for Windows Firewall to ask.

## D-006: A small starter program instead of plain shortcuts (2026-12-22)
**Status:** accepted
**Context:** SMAPI always opens a black console window, and closing that one ends the game without saving. Two copies that start in the same moment crash (K-1). After a crash, SMAPI waits for a key press in the console before it starts again. The streaming program has to know when the friend stops playing.
**Decision:** `FarmLink.exe` starts both copies with a hidden console and takes care of all of this. It uses the .NET Framework that is part of Windows, so it's one small file.
**Consequences:** SMAPI's console commands can't be typed in these copies. Error messages are only in SMAPI's log files.

## D-007: The friend's farmer leaves when there is no controller (2026-12-22)
**Status:** accepted
**Context:** When a stream drops, the friend's copy keeps running. The game only ends a day when every farmer is in bed, so the host would be stuck.
**Decision:** After 2 minutes without a controller the farmer leaves the farm, and joins again when there is a controller. After 10 minutes the copy closes.
**Consequences:** The game puts a returning farmer back in the same place on the same day. Checked on 2026-12-23: this Sunshine keeps the controller plugged in as long as the game runs. So the starter follows Sunshine's log and tells the mod when nobody is connected.

## D-008: Sunshine with the ViGEmBus controller driver (2026-12-22)
**Status:** accepted, installed on 2026-12-23
**Context:** The stream will be reachable from the internet, so security fixes matter. Sunshine had critical ones in May and September 2026. Its fork Apollo brings its own virtual screen, but its last release is from July 2025. For controllers Sunshine now prefers its own driver, which needs a paid licence. It still supports ViGEmBus, which is free but no longer developed (last release November 2023).
**Decision:** Sunshine with ViGEmBus.
**Consequences:** No costs, and exactly the Xbox 360 controller that D-003 expects. If a future Windows stops loading ViGEmBus, the paid driver is the way out. Settings and traps are in `streaming.md`.

## D-009: The starter gives the host their sound output back (2026-12-23)
**Status:** accepted
**Context:** While it streams, Sunshine makes the output it records the Windows default. The host's music and voice chat would go silent and play for the friend. Sunshine keeps recording that output even when the default changes again.
**Decision:** `FarmLink.exe friend` remembers the host's three default outputs before Sunshine changes them, and sets them back every time they become the friend's output.
**Consequences:** The host hears nothing for 0.1 to 0.2 seconds when the friend starts. Windows has no official way to do this; the one used here is the same as in common sound switchers.

## D-010: The friend's screen only ever shows a cover or the game (2026-12-23)
**Status:** accepted
**Context:** The stream shows a whole screen. For about 10 seconds at the start and one at the end, the friend would see the host's desktop. Windows also opens the game behind the window that the host used last, so with that one on the same screen the friend would see it instead of the game.
**Decision:** Sunshine also starts `FarmLink.exe cover`, a plain full-screen window with "Starting Stardew Valley". It goes behind the game once the game shows something, and closes 3 seconds after it. From then on the game brings itself to the front of its screen every second, but never on the host's main screen.
**Consequences:** No desktop in the stream, and the friend knows that something is happening. Windows that the host opens on that screen are hidden behind the game. A message there can be visible for up to a second. The cover is a separate program for Sunshine (`detached`), because Sunshine closes everything that belongs to the game before the stream ends.

## D-011: An app that also sets up Sunshine (2026-12-23)
**Status:** accepted
**Context:** Setting up the stream took scripts, a settings page with a certificate warning, and an address that only works with `https`. That is too much for a player.
**Decision:** `FarmLink.exe` without anything behind it opens a window that shows what is ready, what is missing, and one button for the next step. It writes Sunshine's settings itself, with administrator rights, and opens Sunshine's page once that answers.
**Consequences:** The login and the PIN are still typed on Sunshine's own page, so FarmLink never sees the password. Settings that somebody had in Sunshine before are kept as `*.before-farmlink`. The program isn't signed, so Windows warns before the first start.

## D-012: Own pictures and an own font (2026-12-23)
**Status:** accepted
**Context:** The website and the app should feel like the game, but the game's pictures and its logo belong to ConcernedApe.
**Decision:** `tools/art.py` and `tools/font.py` draw everything. Only the way it looks is borrowed: wooden frames, warm paper, the ground seen from above, golden soil, dark brown outlines instead of black, a clock and a toolbar.
**Consequences:** Nothing has to be licensed, and every picture can be changed in one place. The website says that it isn't official.

## D-013: The game opens together with the app (2026-12-23)
**Status:** accepted
**Context:** After the setup, most people open FarmLink only to play, and still had to click Play.
**Decision:** The app starts the host's copy by itself, once for each time somebody opens the app. It doesn't while the streaming isn't set up or a game is already open. The tick at the bottom turns it off, by leaving `game-stays-closed.txt` next to the program. It also puts itself into the Start menu, because the search in the taskbar only finds programs there.
**Consequences:** One search and one Enter are enough to play. SMAPI's own settings file isn't used for the tick, because the mod rewrites that file.

## D-014: Touch controls in the phone's browser, not in Moonlight's app (2026-12-23)
**Status:** accepted
**Context:** On a phone, Moonlight's app only offers its own touch controls, which are made for no game in particular. They can't be replaced from outside. Drawing buttons in the game doesn't help either: the app turns all fingers into one mouse pointer, and Sunshine ignores the mouse so that nobody can move the host's.
**Decision:** The phone opens a page from Moonlight Web, a separate free program that streams from Sunshine to a browser. FarmLink adds its own start page and touch controls, which pretend to be a controller. FarmLink runs it, and everybody downloads it from its own page.
**Consequences:** No app on the phone, and D-003 stays true: a phone is just another streamed controller. The controls depend on one version of Moonlight Web, so FarmLink checks the file's fingerprint and accepts no other. The page has no encryption, so the firewall rule only lets in the home network. Playing from another house on a phone would need a certificate and more ports.
