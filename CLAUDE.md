# FarmLink: instructions for AI assistants

A SMAPI mod for Stardew Valley. Two copies of the game run on the host's PC, and one of them is streamed to a friend's Xbox. Read `SPEC.md` for the goal and what's next, and `docs/decisions.md` before changing how it works.

## Stack
Stardew Valley 1.6.15 (.NET 6, MonoGame DesktopGL, SDL 2.30.9), SMAPI 4.5.2, Harmony. C# 12, Python 3.10+ for the tools.

## Commands
- Build: `python tools/build.py`
- Test only the groups that a change touches, such as `python tools/test.py controllers lag`. Without names, everything runs: about 10 minutes, with two game windows.
- Sunshine's settings: change them in `src/FarmLink.Starter/Sunshine/`, install with `python tools/build.py --install`, then click "Set up again" in the app. Windows asks the user for permission.
- Pictures and font: `python tools/font.py` and `python tools/art.py`, which needs Pillow. `tools/scene.py` paints the farm in its four seasons. Never edit the files in `website/img`, `website/fonts`, `phone/img` and `src/FarmLink.Starter/Pictures` by hand.
- Phone: `phone/` is part of FarmLink.exe. The touch controls fit Moonlight Web 3.1.1 only; a new version needs a new fingerprint in `PhonePlay.cs` and `python tools/test.py phone`. `python tools/test.py pairing` checks how a new phone connects. It needs no game and runs next to an open FarmLink.
- Setup: `GameFolder.cs` (puts FarmLink into the game), `Installer.cs` (SMAPI, Sunshine, ViGEmBus; a new version needs a new address and fingerprint) and `StreamLogin.cs` (Sunshine's login and PINs) in the starter (D-023). `python tools/test.py install pin` checks them without a game and `cabin` with two. Never run Sunshine's or ViGEmBus's real installer in a test.
- Another house: `Outside.cs` (ports), `PhoneDoor.cs` (who gets in) and `Tunnel.cs` (link) in the starter. The tests use `tools/router.py`, never the real router. `python tools/test.py link` needs the internet and `downloads/cloudflared-windows-amd64.exe`. Never show or log an address or an invite link.
- One link for the friend: `Mailbox.cs` in the starter and `website/play.html` with `play.js` (D-024). ntfy.sh takes notes from programs only, so the page's own notes go to `/friend` in `PhoneDoor.cs`. Both sides have to agree, also with versions that are already out. `python tools/test.py friend pin` checks them with the pretend mailbox in `tools/mailbox.py`; never use the real ntfy.sh in a test. `Autostart.cs` is the waiting next to the clock (D-025).
- Extra screen: `ExtraScreen.cs` (D-026), test `onescreen` with a pretend driver. Set `wasTried` only after a real PC had it installed, used and removed.
- Website: change it in `website/`. Vercel runs `node tools/site.mjs`, which packs it into `site/`, and publishes that on every push to `main` that changes it. A new address on the site also has to be let in by the first rule in `vercel.json`; everything else is refused there before it counts as usage (D-018). Check the live site in a real browser: Vercel's bot protection stops curl and headless browsers.
- Release: `python tools/build.py --package`, commit `release/FarmLink.zip`, then push a tag such as `v0.3.0`. GitHub makes the release from it. The website links to that file name.
- Updates: every release reaches all users by itself within minutes (`Updater.cs`, D-020), so test everything that the change touches before pushing a tag. The zip needs exactly the three files, with the same version in both projects and `manifest.json`; `--package` checks that. Test with `python tools/test.py update`, which uses a pretend GitHub.
- Look around by hand: `python tools/game.py prepare`, then `start host`, `start friend`, `friend state`, `friend tap a`, `stop`.

## Rules
- Everything that FarmLink puts on a PC must go again: add new files, icons and settings to `Removal.cs` and to the test `remove`.
- One change to the game per file in `src/FarmLink/Patches/`, with the reason in its summary.
- FarmLink must do nothing when the game is started without its switches.
- The friend's copy closes if a patch fails. A half-separated copy could move the host's mouse.
- Never change the user's displays. Tests that stream run Sunshine from a copy in `test-run/` (`tools/stream.py`), because from its installed place it would undo the real one's screen settings.
- Test only on the farm in `test-run/`. Never open or write to the farms in `%APPDATA%\StardewValley`.
- Don't open game windows while a game with anti-cheat is open. `no_protected_game()` in `tools/common.py` checks for the common ones.
- The tools keep every process off the processors in `tools/machine.json`, because they calculate wrongly. Keep it that way.
- This repository is public: no names, addresses or paths of anybody's PC. They belong in `tools/machine.json`.
- Nothing from the game's own pictures, fonts or logo (D-012).
- Nothing personal in the manifest: SMAPI can send mod names to its update server.
- Building must not need downloads: reference the game's own files, no NuGet packages.
- Player-visible changes get a line in `CHANGELOG.md`.
