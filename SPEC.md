# FarmLink brief (v1, 2026-12-22)

**One line:** Lets the host on PC and a friend on Xbox play Stardew Valley on the same farm, each in their own full screen.
**Core:** The friend picks "Stardew Valley" on the Xbox and stands in the farm, without installing or typing anything after the first setup.
**Platform:** Windows 11 PC (the host), Xbox with Moonlight from the Microsoft Store (the friend, another house).

## Must
- No split screen, no VPN, as little delay as possible.
- Each player's controller, mouse, menus, sound and settings only affect their own farmer.
- The friend joins as their own farmer without doing anything, also after a lost connection.
- The host's farm is only saved by the host's copy.

## Out of bounds
Joining from the Xbox version of the game, more than one streamed friend, Linux and Mac.

## Steps

| # | Result | Done when | Status |
|---|---|---|---|
| 1 | Two separated copies on one PC | `tools/test.py` passes, also in full screen | done 2026-12-22, installed in the game |
| 2 | The friend's copy is streamed inside the house | A Moonlight device in the house shows only the friend's copy, with only its sound, and its controller moves only the friend | both programs are set up by the app (2026-12-23). Next: the first stream ([streaming.md](docs/streaming.md)) |
| 3 | The friend plays from their own house | The Xbox joins over the internet with a password-protected PC, and an hour of play has no drop-outs | FarmLink opens the way by itself since 0.6.0 (D-015, D-016), and one link leads there since 0.11.0 (D-024). Next: a real device outside of the house |
| 4 | Others can use it too | A stranger gets it running with only the website | FarmLink installs everything itself since 0.11.0 (D-023), not tried by a stranger yet |

## Unknowns, in this order
1. How long the delay is with a real stream, and whether the controller disappears when the stream ends (D-007).
2. Whether the stream stays smooth between the two houses.
3. Whether the friend's copy gets a screen of its own without a second monitor (a virtual display). It's built (`ExtraScreen.cs`, D-026), but it was never tried with the real driver, so nobody gets the offer yet.

Answered:
- The controller driver makes the controller that was expected (045E:028E), and it only moves the friend (2026-12-23).
- The host's sound output can be put back while something else takes it (D-009). Still to be seen with a real stream.
- In Moonlight's source code, to be tried on the Xbox: it accepts a web address that follows the home's changing IP address, and it can start the game by itself.
