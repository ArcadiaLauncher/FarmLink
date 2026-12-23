# Known issues
| ID | Severity | Issue | Workaround | Found | Status |
|----|----------|-------|------------|-------|--------|
| K-1 | Medium | Two copies started within the same moment: one closes right away, because SMAPI lets both pick the same log file. It happens before mods load, so FarmLink can't prevent it. | Start both with `FarmLink.exe`, which lets the second one wait. | 2026-12-22 | solved for the shortcut and the friend, open for other ways to start |
| K-3 | Low | The host's copy paused once for 0.66 seconds in a full-screen test with Steam on. It didn't come back in three repeats and 90 more seconds. | None. If it happens in a test again, the result names the part that was slow. | 2026-12-23 | cause unknown |
| K-5 | Low | The page for phones was only tested with a simulated phone on the PC, with several fingers and the real game. Delay over Wi-Fi, sound and vibration on a real phone are unknown. | None | 2026-12-23 | to be tried |
| K-4 | Low | On a PC without Steam's silent sound output, Sunshine adds it when the first stream starts, and until then the friend's sound also plays on the PC. | After the first stream, click "Set up again" in FarmLink. | 2026-12-23 | not tried yet, read in Sunshine's source |
