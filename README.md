![FarmLink](website/img/share.png)

# FarmLink

Play Stardew Valley co-op with a friend on Xbox. A second copy of the game runs on your PC, and only that copy is streamed to your friend's Xbox. FarmLink keeps the two copies apart and takes your friend straight into the farm.

**[Download](https://github.com/ArcadiaLauncher/FarmLink/releases/latest/download/FarmLink.zip)**: open `FarmLink.exe` in the zip file. It puts itself into the game and gets everything else that it needs. **[The website](https://farmlinkstardew.vercel.app)** has the steps for the PC and for the Xbox.

**Status:** 0.11.0, an early version. Two players on one farm are tested on one PC. Playing from a real Xbox is still being tested.
**Needs:** Windows, Stardew Valley 1.6.15, a second monitor.
**It installs:** [SMAPI](https://smapi.io/) 4.5.2, [Sunshine](https://github.com/LizardByte/Sunshine) 2026.914.233613 and [ViGEmBus](https://github.com/nefarius/ViGEmBus) 1.22.0, each from its own release page and only with the fingerprint it was tested with. If you already have one, FarmLink uses yours (SMAPI 4.1 or newer).

FarmLink is made by fans. It isn't made or approved by ConcernedApe or Microsoft.

## Play

| Who | Start | What happens |
|---|---|---|
| Host | FarmLink, then "Play" | Your last co-op farm opens. The first time you choose one. |
| Friend | "Stardew Valley" in Moonlight on the Xbox | Joins the open farm, or waits until there is one. |

A friend can also play on a phone, in its browser, with touch controls made for this game: see [Play on a phone](#play-on-a-phone).

Always start with FarmLink when your friend plays too. Opened any other way, the mod does nothing, so your normal game stays the same.

Your friend's game fills your second monitor and stays in front there, so your friend never sees your other windows. A window that you open on that monitor is hidden behind the game; Windows+Shift+Left or Right moves it to your main monitor.

The friend needs an empty cabin. A new farm made with "Host New Farm" already has one. On a farm without one, the game asks you when you go outside, and puts one near your house for free.

If the friend's controller is gone for 2 minutes, because the connection dropped or its battery is empty, their farmer leaves the farm so that you can go to bed. It comes back to the same place by itself once the controller is back. After 10 minutes the friend's copy closes.

### If something goes wrong

- **Your friend's controller also moves you:** the game wasn't opened with FarmLink. Close it and start it there.
- **The game doesn't open or disappears:** the reason is in the newest `SMAPI` file in `%APPDATA%\StardewValley\ErrorLogs`. The farm is as it was at the last night's save.
- **The friend can't join:** there has to be an empty cabin, and nobody can join during a night, a festival or a wedding.

## Play on a phone

"Get it" at "On a phone" in FarmLink adds [Moonlight Web](https://github.com/MrCreativ3001/moonlight-web-stream) 3.1.1 (GPL-3.0, by MrCreativ3001 and others; FarmLink downloads it from its own page after asking you) and puts FarmLink's start page and touch controls into it. It runs as long as FarmLink is open, in `Mods/FarmLink/phone`, and needs no app on the phone.

- At home, the phone's camera opens the page with "Show code". "Get it" also opens Windows' firewall for the page to devices in your home network only. The page has no encryption there, so never forward its port (8087) in your router.
- The code and the invite link contain a secret key. Without it, the page shows nothing. "New link" makes a new key.
- The touch controls act as a controller. In menus, and on things in the game, a finger works directly: tap to click, hold and drag, swipe to scroll, and tap with a second finger for a right click, for example to take just one of a stack. A tap on a text box, such as the farmer's name, opens the game's own keyboard. That moves a pointer that only exists inside the friend's game. The mouse and the keyboard of the PC stay closed for the phone.
- The button with the four corners switches the full screen on and off. On an iPhone, Safari can't do that, so the button explains the way over the Home Screen.
- The friend's game plays its sound on an output that nobody hears in your room, and the stream takes it from there. The sound on the phone starts with the first touch.
- They hide while a real controller is used on the phone.

## A friend in another house

"In another house" in FarmLink is off until you turn it on. Then, while FarmLink is open:

- **Xbox:** FarmLink asks your router to lead Sunshine's six ports to this PC (UPnP), for 10 minutes at a time. They close when you close FarmLink, or by themselves after a crash. Your friend's page shows the address for Moonlight.
- **Phone:** your friend's page opens an encrypted link (https) that doesn't contain your address. It's made by [cloudflared](https://github.com/cloudflare/cloudflared) 2026.12.2 (Apache-2.0, by Cloudflare), which FarmLink downloads after asking you. [Cloudflare's terms](https://www.cloudflare.com/website-terms/) apply. The page travels through Cloudflare; the picture goes straight from your PC to the phone, and through Cloudflare only if nothing else works. The link is new each time FarmLink is opened, and Cloudflare promises no uptime for such links.
- **One link:** "Copy link" under "Invite" copies a link that never changes. It opens a page on FarmLink's website, which shows your friend the steps for a phone or an Xbox. Because the two ways above change, FarmLink leaves a note at [ntfy.sh](https://ntfy.sh), a free mailbox ([its terms](https://ntfy.sh/docs/terms/)): when it opens, closes or something changes, and every 30 minutes in between. The note is encrypted and signed with the key in the link, which stands behind the `#`, so it reaches neither ntfy.sh nor the website. What your friend types on the page goes to FarmLink over Cloudflare's link, encrypted in the same way. ntfy.sh sees your internet address, like every server that you talk to. Without a link, nothing is sent. "New link" makes the old one useless.
- **Ask to play:** with the tick "Wait for my friend" under "More", FarmLink starts with Windows and waits next to the clock. Nobody can play then: the router's ports are closed, and the link takes nothing but your friend's question. Your friend's page has a button to ask, and you open the farm with one click. This needs cloudflared.

A new Xbox also needs a PIN, which your friend types on their page (with cloudflared) or you type in FarmLink. A phone doesn't: the secret key in its link or code lets it in, so only send that to your friend. For this, FarmLink gives Sunshine a login of its own, with a random password that Windows encrypts for you. If you already made a login, FarmLink asks before changing it, and without that a phone needs a PIN too. FarmLink never shows your internet address, and windows with your home address are left out of screenshots and streams (Windows 10 version 2004 or newer). To make the connection, your friend's device does learn your address, as with most games without a server of their own.

## Updates

FarmLink updates itself. When it opens, and every 10 minutes while it's open, it asks GitHub for the newest release of this repository, checks the download's fingerprint, replaces its own three files and opens again. It waits while a game is open, while your friend plays, and after you made an invite, because the link would end. Nothing about you or your PC is sent, but GitHub sees your internet address, as with any website. To switch it off, put an empty file named `no-updates.txt` next to `FarmLink.exe`.

Versions before 0.8.0 don't have this yet: download FarmLink once more and replace the old files.

## Remove it

Click "More" in FarmLink, then "Remove", or choose FarmLink in Windows' list of apps. It takes away the mod, the app, its icons, the phone part, its firewall rules and the settings of your friend's game, and gives Sunshine back the settings from before. Your farms stay, and so does every file that isn't FarmLink's. Sunshine and ViGEmBus are programs of their own; a tick in the window opens Windows' list, where you can remove them too.

## Settings

`config.json` appears in the mod's folder after the first start.

| Setting | Default | Meaning |
|---|---|---|
| `OnlyThisPc` | `true` | Only copies on this PC can join by IP address. Invites through Steam keep working. |
| `StreamControllerIds` | `["045E:028E"]` | Which controllers belong to the friend: the kind the streaming program creates. The SMAPI log lists every controller it finds. |
| `FriendSoundOutput` | empty | Part of the name of the friend's sound output. Empty is the Windows default. "Set up" in the app sets it to the output that gets streamed. |
| `FriendDisplay` | `-1` | The screen for the friend's copy, counted from 0. `-1` is the first one that isn't your main screen. |
| `FriendMenuSize` | `125` | Menu size in percent for the friend's first start. After that they change it in the game. |
| `SkipProcessors` | empty | Processors that both copies stay off, for example `[2, 3]`. Only for a PC with a faulty processor core. |

The friend's own settings are kept in `%APPDATA%\StardewValley\FarmLink\friend`. The farm itself is only saved by the host's copy, in the usual place.

## Build and test

Make `tools/machine.json` with the paths of your PC. `skipProcessors` can stay empty; `backup` is a folder with a copy of your saves, which the tests compare with.

```json
{ "gamePath": "C:\\...\\Stardew Valley", "dotnet": "C:\\Program Files\\dotnet\\dotnet.exe", "skipProcessors": [], "backup": "C:\\...\\Backups" }
```

```
python tools/build.py             build
python tools/build.py --install   build, copy into the game's Mods folder and put FarmLink on the desktop and into the Start menu
python tools/build.py --package   build the file that people download
python tools/test.py              start two real copies on a throwaway farm and check everything
```

The group `phone` needs Sunshine, Microsoft Edge and Moonlight Web's zip file in `downloads/`. Without them it's left out.

Building uses the files that come with the game and with Windows, and downloads nothing.

## Where things live

- `src/FarmLink/` the mod. `ModEntry.cs` shows what each copy gets. `Patches/` holds the changes to the game, one per file.
- `src/FarmLink.Starter/` the app. It also starts the copies without SMAPI's black window, sets up Sunshine, keeps the host's sound output, and covers the friend's screen until the game is there.
- `src/FarmLink.TestDriver/` a second mod that lets the tests control a copy. Never install it.
- `phone/` the start page and the touch controls for a phone's browser. The app contains them.
- `website/` the website. `node tools/site.mjs` packs it into a few files, and Vercel publishes those
- `tools/` build and test scripts, and the scripts that draw the pictures and the font
- `docs/decisions.md` why it works this way, `docs/known-issues.md` what doesn't yet, `docs/streaming.md` how the stream works
