# How the stream works

The steps for players are on [the website](https://farmlinkstardew.vercel.app). This is what happens behind them.

## Programs

| What | Tested version | From | What it does |
|---|---|---|---|
| Sunshine, on the PC | 2026.914.233613 | GitHub `LizardByte/Sunshine` | Sends picture and sound, receives the controller. Starts with Windows. |
| ViGEmBus, on the PC | 1.22.0 | GitHub `nefarius/ViGEmBus` | The driver that creates the friend's controller |
| Moonlight UWP, on the Xbox | 1.19.0 | Microsoft Store, `9MW1BS08ZBTH` | Works on a normal Xbox, no developer mode |

Why these and not others: D-008.

## What happens when the friend picks "Stardew Valley"

1. Sunshine starts `FarmLink.exe cover`, which fills the friend's screen. The friend never sees what else is open there (D-010).
2. Sunshine starts `FarmLink.exe friend`, which opens the game. About 10 seconds later the friend is in the farm or sees "Waiting for the farm".
3. Sunshine makes the friend's sound output the Windows default. `FarmLink.exe friend` gives the host their own output back within 0.2 s (D-009).
4. When the friend quits, in the game or in Moonlight, the game closes and the stream ends. The cover goes away 3 seconds later.

## Settings

They are in `src/FarmLink.Starter/Sunshine/`, and "Set up" in the app writes them. Anything changed on Sunshine's own settings page is lost the next time.

| Setting | Value | Why |
|---|---|---|
| `output_name` | the first screen that isn't the main one | The friend never sees the host's screen. The setup finds its id in Sunshine's log. After a monitor is connected to another socket it has a new id, so set up again. |
| `keyboard`, `mouse` | `disabled` | The Xbox app has a mouse mode, which would move the host's pointer |
| `gamepad`, `gamepad_driver` | `x360`, `vigembus` | The controller FarmLink expects (045E:028E), and no reminders to buy the other driver |
| `audio_sink` | `Steam Streaming Speakers` | An output that nobody hears on the PC. The setup gives the mod the same one (`FriendSoundOutput`). |
| `virtual_sink`, `install_steam_audio_drivers` | `none`, `disabled` | Otherwise "Play Audio on Host PC" on the Xbox decides which output is used. A PC without that output gets `enabled` first (K-4). |
| `dd_configuration_option` | `verify_only` | Never turn the host's screens on or off |
| `dd_refresh_rate_option`, `dd_manual_refresh_rate` | `manual`, `120` | The friend's screen shows a finished picture sooner. Sunshine changes it back afterwards. |
| `origin_web_ui_allowed` | `pc` | The settings page only opens on this PC |
| `wan_encryption_mode` | `1` (default) | The Xbox app only encrypts sound. With `2` it would be refused. |

## To check with the first real stream

- [ ] The device only ever shows the cover and the friend's game, also at the start and the end
- [ ] It plays only the friend's game, and the host's music stays on the host's output
- [ ] The controller only moves the friend. When the connection breaks off, their farmer leaves after 2 minutes (D-007)
- [ ] The friend's screen goes to 120 Hz and back
- [ ] The delay in Moonlight's statistics
- [ ] The names of the Xbox app's settings on the website, which were read in its source code

A phone works for this too: turn on Moonlight's on-screen controls or connect a controller, because touch alone does nothing.

## Traps

1. **Second monitor:** a message that comes up there can be visible to the friend for up to a second, until the game is in front again (D-010). A window that is "always on top" and was the last one the host clicked stays in front until the host clicks something else.
2. **Monitor switched off:** the second monitor has to be on. Some disappear for Windows when they're switched off, and then there is nothing to stream.
3. **Two graphics chips:** a monitor that is connected to the motherboard is streamed by the processor's graphics. Connected to the graphics card, that card does all the work.
4. **Steam:** "Steam Input for Xbox controllers" can turn a controller into mouse movements on the desktop. With Steam open it didn't happen with this driver (test group `gamepad`). If it ever does, turn it off in Steam's controller settings, together with "Guide button focuses Steam".
5. **Anti-cheat:** no report was found that ViGEmBus is a problem for games with BattlEye, and no official approval either. EA is said to refuse it in Battlefield. It can be uninstalled in Windows' app list.

## Ports for another house

FarmLink opens them in the router while it is open (D-015). By hand it's the first two lines:

| What | Protocol | Ports |
|---|---|---|
| Sunshine | TCP | 47984, 47989, 48010 |
| Sunshine | UDP | 47998, 47999, 48000 |
| The picture for phones (D-016) | UDP | 48110 to 48112 |

Never forward 47990, Sunshine's settings page, or 8087 and 8088, the phone's page.
