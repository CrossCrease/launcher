# CrossCrease launcher devlog

## 2026-12-30 - Covers without the PlayStation bar: tried and dropped

Commit 36e370d trimmed the PS4/PS5 bar and filled the card with the artwork
(NHL 24 to 26 fitted above a blurred strip). The owner did not like the filled
covers, so it was reverted before any release. Covers are drawn as before.

## 2026-12-26 - Optional PC hardware reports

Use the Windows CPU model, the active primary display adapter and physically
installed system memory in MiB. The display adapter can differ from the GPU
running a game. No paths, logs or hardware identifiers are sent. The existing
CrossCrease ID request is sent only after opt-in and a successful process
start. The shortcut path never prompts while the launcher is hidden. A bounded request can finish after the launcher window
closes. The packaged Windows build started with an isolated profile. Its CPU,
GPU and RAM values reached the local test service for NHL 17, 20 and 27.
