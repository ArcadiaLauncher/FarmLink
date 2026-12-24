# Changelog
Format: Keep a Changelog 1.1.0. Versioning: Semantic Versioning.

## [Unreleased]
### Changed
- The website's directions for the Xbox name the buttons in Moonlight, say that the PC has to be chosen again after the number, and explain how to stop.

## [0.11.0] - 2026-12-24
### Added
- FarmLink puts itself into the game. Open `FarmLink.exe` right in the zip file and click "Install"; it finds Stardew Valley from Steam or GOG.
- One button installs SMAPI, Sunshine and ViGEmBus and sets them up. Windows asks once for permission.
- The PIN of an Xbox is typed in FarmLink, which connects as soon as all four digits are there. Sunshine's web page isn't needed any more, and nobody has to make up a login for it.
- A farm without a cabin: when you go outside, the game offers to put one near your house, free and at once.
- One link for your friend that never changes. It opens a page that shows the steps for a phone or an Xbox, with the current address, and takes the Xbox's number, so you don't have to type anything.
- "Wait for my friend" under "More": FarmLink starts with Windows and waits next to the clock, where nobody can play yet. Your friend can ask to play, and one click opens the farm.
- "Check" under "More" looks at the game, the second screen, the streaming, the graphics card, the controller, the sound, the network and the way in from outside, and says in plain words what to do.
### Changed
- A phone needs no PIN any more. The link or the code is enough.
- "Get it" at "On a phone" downloads and adds the phone part by itself.
- The setup has two steps instead of four, and the directions on the website are much shorter.

## [0.10.1] - 2026-12-24
### Fixed
- On an iPhone, the picture could slide up behind Safari's bar, so that half of the game was off the screen. The page now stays where it is.
- The picture is in the middle of the phone's screen. "Picture on the left" is still there behind the gear, for those who want more room for the buttons.

## [0.10.0] - 2026-12-24
### Changed
- FarmLink's window has more room and shows one thing at a time: the next step of the setup in plain words, with one button. When a step is done, the next one comes by itself. After the setup, it asks how your friend plays: on an Xbox, on a phone, or in another house.
- It leads you to SMAPI, Sunshine and ViGEmBus one after the other and says which file to take.
- What you rarely need is behind "More": this PC's address, the stream page, "Set up again", the desktop icon, "Remove", and the tick for opening the game.
- The windows for phones and invites have shorter directions. The website's directions are short single steps in larger, plain letters.
### Fixed
- The friend's game could ignore every button, on the Xbox and on a phone, after its window had lost the focus on your PC. It now goes on listening.
- On a phone, a tap on a text box, such as the name of a new farmer, opens the game's keyboard on the screen. Before, nothing could be typed.
- "OK" and "Back" stay on the phone's screen in menus, next to the picture where there is room. Before, nearly all buttons disappeared there, also on the screen where a new farmer is made.

## [0.9.0] - 2026-12-24
### Added
- On a phone, your friend can touch things directly: tap in menus, on the toolbar and on things next to the farmer, hold to drag, swipe to scroll, and tap with a second finger to take just one of a stack. In menus the joystick and most buttons make room. The PC's own mouse never moves.
- A button for the full screen on the phone. On an iPhone it explains how to get there, because Safari has no full screen for games.
### Fixed
- The sound of your friend's game goes back to its own output when that was switched off or changed during the game. Your friend hears it again, and you never do.
- FarmLink on an iPhone's Home Screen could say that you need an invite, if it was added after playing.
- Connecting a phone often ended at once with "The number didn't fit, or nobody typed it in time". That happened when the page was opened twice, for example by the camera app and then by the browser. It now shows the same number again. If the PC still waits for an older number, the page says so and gets a new one by itself.

## [0.8.0] - 2026-12-23
### Added
- FarmLink updates itself. It looks for a new version when it opens and every 10 minutes after that, and never changes while somebody is playing. Older versions need one last download by hand.
### Fixed
- If you closed FarmLink while the game was still open, the page for phones didn't start the next time you opened it.

## [0.7.1] - 2026-12-23
### Fixed
- Sometimes your friend's farmer didn't react to the controller or the phone after connecting, because the game saw one controller twice and listened to the one that never moved. It now follows the one that moves.

## [0.7.0] - 2026-12-23
### Added
- "Remove" takes FarmLink off the PC again, with its icons, its firewall rules and its settings in Sunshine. FarmLink is also in Windows' list of apps now. Your farms stay.

## [0.6.0] - 2026-12-23
### Added
- Your friend can play from another house, on an Xbox or on a phone. One click turns it on, and "Invite" copies what to send. FarmLink opens the way in the router by itself while it is open, and closes it again. Only if a router doesn't allow that, FarmLink shows the steps to do it by hand.
- An invite link for phones that works everywhere and doesn't contain your address. It needs one more free download, Cloudflare's tunnel program.
- Your address stays out of screenshots and streams: FarmLink hides it, and a window that shows it is left out of every recording.
### Changed
- A phone doesn't need a name and a password any more. The code or the link lets it in. A phone that was connected before needs the PIN once more.
- After the update, click "Allow" once more at "Play on a phone".
- On the website, the steps for the router moved to the end of the help.

## [0.5.0] - 2026-12-23
### Added
- Your friend can play on a phone, in its browser: a joystick where the thumb lands, big buttons for tools, talking, crafting and the menu, and aiming by dragging. Size, place and see-through can be changed.
- FarmLink helps to add it, shows a code for the phone's camera, and leads to the PIN. It works in your home network.
### Fixed
- When the friend's connection breaks off, their farmer now really leaves the farm after 2 minutes, so the host can go to bed. Sunshine keeps the controller plugged in, which looked as if the friend was still there.

## [0.4.0] - 2026-12-23
### Added
- The search in the taskbar finds FarmLink, also as "Farm Link".
- The game opens together with FarmLink once the streaming is set up. A tick at the bottom of the window turns that off.
- A button for the website. "Help" opens the answers to common problems there.
### Changed
- The app and the website show a farm seen from above, in the season and at the time of day that you have.
- On the website, a chicken shows the way, and you can tick off the steps.

## [0.3.1] - 2026-12-23
### Changed
- "Help" and "Show me how" open the website with the steps.

## [0.3.0] - 2026-12-23
### Added
- FarmLink has its own window: it shows what is ready, helps with what is missing, and opens the farm. Double-click `FarmLink.exe`, or put it on the desktop.
- It sets up the streaming program by itself and keeps a copy of older settings.
- It opens the stream's login page and PIN page in the browser once they answer.
- A picture for the game in Moonlight.
- A website with instructions for the PC and the Xbox.

## [0.2.0] - 2026-12-23
### Added
- The streaming program is set up for the friend's copy: only that screen, only that sound, only a controller.
- The host's music and voice chat stay on the host's own sound output while the friend plays.
- A cover on the friend's screen until the game is there and after it closes, so the friend never sees the host's desktop.
### Fixed
- The friend's game could open behind another window on the second monitor. It now stays in front there, and comes back when it gets minimized.

## [0.1.0] - 2026-12-22
### Added
- Host switch: opens the last co-op farm by itself.
- Friend switch: joins that farm by itself as the same farmer, and waits or reconnects when it's closed.
- The streamed controller only moves the friend; all other controllers only move the host.
- The friend's copy keeps running at full speed in the background and never takes the mouse, keyboard or focus.
- Faster controller response in the friend's copy.
- Bigger menus for the friend at the first start (125%), made for a TV across the room.
- Separate settings and an optional separate sound output for the friend.
- One panel tells the friend what is going on: waiting, joining, the farm is busy, connection lost, no free cabin.
- The friend's farmer leaves the farm after 2 minutes without a controller, so the host can go to bed, and returns by itself.
- `FarmLink.exe` and a desktop shortcut. It opens the game without a black window, never opens a farm twice, and also starts after a crash.
- Each copy needs about a third of a processor core. Without the fix for SMAPI's console it's more than one.
