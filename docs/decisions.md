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
**Consequences:** No app on the phone, and D-003 stays true: a phone is just another streamed controller. The controls depend on one version of Moonlight Web, so FarmLink checks the file's fingerprint and accepts no other. The page has no encryption, so the firewall rule only lets in the home network. D-016 is the way for everywhere else.

## D-015: FarmLink opens the router's ports itself (2026-12-23)
**Status:** accepted
**Context:** Forwarding ports by hand was the hardest step of all. Sunshine can ask the router too (`upnp`), but then the ports are open whenever the PC is on, and nobody notices when it fails.
**Decision:** The app asks the router over UPnP, only after "Turn on" and only while it is open, for 10 minutes at a time. Looking at the router changes nothing, and the app only mentions it if it doesn't help. A port that belongs to another device or that somebody opened by hand stays as it is.
**Consequences:** No router page for most homes. It can't work with a second router or an address that the provider shares between homes; then the app leads to the steps on the website. A real router refused `DeletePortMapping`, so there are three ways to close a port (`Router.cs`), and `tools/router.py` behaves like that one.

## D-016: An invite link through Cloudflare, with a guard in front of the page (2026-12-23)
**Status:** accepted
**Context:** A phone's browser needs https for a page on the internet. A certificate for a home address would put that address into public lists, and the link would show it.
**Decision:** `cloudflared` makes a "quick tunnel" without an account. `PhoneDoor` listens in front of Moonlight Web, which only answers this PC now. It lets in whoever has the key from the link, and only to what playing needs. Moonlight Web gets everybody as the user "friend", so there is no password.
**Consequences:** The link is new each time, and Cloudflare promises no uptime for it. WebRTC uses the ports 48110 to 48112 with the outside address, and Moonlight Web's own way over the page (slower) if that fails. FarmLink checks the program's fingerprint, so a new version of it needs a new release.

## D-017: Addresses are copied, not shown (2026-12-23)
**Status:** accepted
**Context:** People stream or share their screen while they set this up. A switch for a streamer mode is easily forgotten.
**Decision:** There is no switch. The internet address is never on the screen, only in the clipboard. Windows with the home address or the phone's code are left out of every screenshot and recording (`WDA_EXCLUDEFROMCAPTURE`).
**Consequences:** On Windows before version 2004 this doesn't work, so the app asks first. Whoever helps over a shared screen can't see these windows either.

## D-018: The website costs as little as possible (2026-12-23)
**Status:** accepted
**Context:** Vercel's free plan pauses a website that goes over its limits, 1,000,000 requests or 100 GB in a month. A first visit took about 50 requests, nearly all for tiny pictures.
**Decision:** A small script without dependencies packs the website: about 5 requests and 60 KB for a first visit, and browsers keep the files for a year. The rules in `vercel.json` refuse unknown addresses, known scrapers and attack tools, other methods than GET and HEAD, and other websites that embed our files. Vercel doesn't count refused requests.
**Consequences:** A program that pretends to be a browser still gets in. Against that, two switches in Vercel's dashboard are on since 2026-12-23: bot protection ("Challenge"), and 60 requests in 60 seconds for each IP address. They can't be set from the repository. Attack mode is there for an emergency. A change to the page reaches a returning visitor after up to 10 minutes.

## D-019: FarmLink removes itself, file by file (2026-12-23)
**Status:** accepted
**Context:** Deleting the folder left icons, firewall rules and Sunshine's settings behind. Without FarmLink, Sunshine then offered a game that couldn't start.
**Decision:** `Removal.cs` does it, from the app's window or from Windows' list of apps (`uninstall`, written at every start for this user only). What needs Windows' permission comes first, so a "No" changes nothing. It only deletes files that it knows by name, because `FarmLink.exe` may be in a folder with other things, such as Downloads. Sunshine gets its old settings back, together with games and settings that were added later. Sunshine and ViGEmBus stay, because other programs may use them; the window can open Windows' list for them.
**Consequences:** A new file that FarmLink writes must be added to `Removal.cs` and to the test `remove`. Whoever only deletes the folder still leaves the rest behind.

## D-020: FarmLink updates itself from GitHub's releases (2026-12-23)
**Status:** accepted
**Context:** People don't look for new versions. 0.7.1 fixed a controller that sometimes did nothing, which a player only notices in the middle of an evening.
**Decision:** The app asks GitHub for the newest release when it opens and every 10 minutes. It takes a release only from this repository, with the fingerprint that GitHub names, and only if the files inside have the version that the release is called. All three files are replaced or none. At the start this comes before the game, for 6 seconds at most. Later it waits until no copy of the game is open, no friend plays, no question is open and no invite was made since the app opened. `no-updates.txt` switches it off.
**Consequences:** Whoever can publish a release in this repository can run a program on every user's PC. The fingerprint only protects against damaged downloads, not against a stolen GitHub account, so that account needs two-factor sign-in. Signing releases with a key that isn't on GitHub would close this gap; then the key must never get lost. A bad release spreads within minutes and can only be repaired with a newer one, because FarmLink never goes back to an older version.

## D-021: Fingers reach the friend's game past the stream (2026-12-23)
**Status:** accepted
**Context:** On a phone, menus could only be used with the joystick. The stream can carry touches, but Sunshine would turn them into the host's own mouse, and that's why its mouse and keyboard are off.
**Decision:** The phone's page sends the touched place over a line of its own (`/touch`) to FarmLink's app, which hands it to the friend's copy through a pipe of this Windows user. The friend's copy uses it as a mouse that only exists there (`TouchInput.cs`). The same line tells the phone whether a menu is open. Only short messages of one shape get through, and only with the invite. In the game's world, a tap only does something on a thing that can be used, because a click elsewhere would use or eat what the farmer holds.
**Consequences:** It only works while FarmLink's app is open, which the phone needs anyway, and not in the Moonlight app or on an Xbox. The place is measured on the whole picture, so the friend's game has to fill its screen, as it does.

## D-022: FarmLink's window shows one thing at a time (2026-12-24)
**Status:** accepted
**Context:** The window listed seven rows, up to seven row buttons and seven more below them. Everything had to fit into short words, and it wasn't clear what to click next.
**Decision:** Until the setup is done, the window shows only its next step, with one button that also has the focus. After that it shows the three ways in which a friend can join. What is needed rarely is behind "More".
**Consequences:** If something breaks later, such as an unplugged second monitor, its step takes the place of the ways to join until it's fixed. A new option needs a place in one of the three pages, not another button at the bottom.

## D-023: FarmLink installs everything itself and owns Sunshine's login (2026-12-24)
**Status:** accepted
**Context:** The setup had four programs from four pages, a zip file that had to go into the right folder, a login to make up, a browser warning, and a PIN on Sunshine's page. Each of these is a place to give up.
**Decision:** The app contains the mod's two other files, so `FarmLink.exe` alone can put itself into the game (`GameFolder.cs`). `Installer.cs` downloads SMAPI, Sunshine and ViGEmBus from their own release pages, only in the version that was tested and only with its fingerprint, and runs their own installers without questions. Sunshine, ViGEmBus and the setup share one process with administrator rights. `StreamLogin.cs` gives Sunshine a login with a random password, encrypted by Windows for this user, and uses Sunshine's own interface to pass on PINs. A login that somebody made before is only replaced after a question.
A phone's PIN is typed by the app, because the page only opens with the secret key of the invite. An Xbox still needs its PIN: anybody who reaches Sunshine's ports can ask for one.
**Consequences:** A new version of one of the three needs a new address and fingerprint in `Installer.cs`. The installers of Sunshine and ViGEmBus were never run by the tests, only their command lines are checked. Whoever has the invite link can connect a phone without the host noticing, so the link is as good as a key; "New link" makes a new one. Programs of the same Windows user can read the password, as they could already read everything else of that user.

## D-024: The friend gets one link that never changes, through a public mailbox (2026-12-24)
**Status:** accepted
**Context:** The phone's link was new at every start and the home's address changes, so the host had to send something every time. A fixed name costs money or needs an account for every host.
**Decision:** The link opens `play.html` on the website, with a random key behind the `#`. FarmLink writes its state (open, waiting, the phone's link, the address for an Xbox) to ntfy.sh, and the page listens there. Topic, encryption key and signing key all come from the link's key by HMAC; notes are AES-CBC with HMAC-SHA256, because the .NET Framework has no AES-GCM and browsers have both. In the other direction the page can only send two things: "I want to play" and the four digits of an Xbox. ntfy.sh takes no notes from web pages, on purpose, so these two go through the Cloudflare tunnel to `/friend` at the phone's door (`PhoneDoor.cs`), locked in the same way. The tunnel's address is in FarmLink's note. Without cloudflared the page still shows the steps and the address, and the number is typed at the PC. Notes older than 10 minutes, repeated ones and wrong signatures are ignored. FarmLink writes at most every 4 seconds, and every 30 minutes without news, far below ntfy.sh's limits; after a refusal it waits 15 minutes. It sends nothing before somebody makes a link, and says before that where the notes go.
**Consequences:** Whoever has the link can join and can connect an Xbox without the host doing anything, so it's as good as a key; "New link" makes a new one. If ntfy.sh is down, "Copy link" copies the phone's direct link as before. After a crash of the PC, the page believes for up to 65 minutes that the farm is open. The website must keep the address `/play`, and its script must understand the notes of older versions. The tests use `tools/mailbox.py`, never the real ntfy.sh.

## D-025: FarmLink can wait next to the clock, with the game's ways in closed (2026-12-24)
**Status:** accepted
**Context:** A friend could only play when the host had thought of opening FarmLink first.
**Decision:** With the tick "Wait for my friend", Windows starts FarmLink without a window (`--wait`), and closing the window sends it there too. While it waits (`Mailbox.IsAsleep`), the router's ports are closed. The tunnel stays, because the friend's question comes through it, but the door then answers nothing except `/friend`, not even with an invite. A question from the friend opens a small window that doesn't take the focus; while a game fills the screen it's a message of Windows, and the window follows afterwards. The farm never opens without the host's click.
**Consequences:** It's off until somebody ticks it, and it needs a link and cloudflared. The entry in Windows' list of programs that start is in `Autostart.cs` and goes with `Removal.cs`. Updates go on while it waits.

## D-026: A screen that isn't there, for hosts with one monitor (2026-12-24)
**Status:** built, not offered yet
**Context:** The second monitor is the only thing that FarmLink can't get for the host.
**Decision:** `ExtraScreen.cs` installs the Virtual Display Driver 26.12.3 (MIT) from its own release, with a fingerprint, into a folder that only administrators can change. The driver can't switch its screen off by itself (it turns 0 screens into 1), and Windows needs administrator rights for it. So two tasks run Windows' own `pnputil` to switch the device on when FarmLink's window opens and off when it closes. They don't run FarmLink.exe, because every program of the user could replace that file and would then get administrator rights.
**Consequences:** The tests only use a pretend driver. `wasTried` stays false, and nobody sees the offer, until it was installed, used and removed on a real PC.
