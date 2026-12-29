# CrossCrease launcher devlog

## 2026-12-30 - Tray menu and one launcher per build

The tray menu was filled in its `Opening` event. WinForms cancels a menu that is
still empty when it opens, so the first right-click only filled it. It is now
filled in advance and the cancel is cleared.

`SingleInstance.cs`: a mutex and a named pipe, named after the build's module
version ID (new with every compile), the data folder, the CrossCreaseNet ID file,
the Windows user and the session. A second start hands over `open`, `play <id>` or
`page <name>` and ends. If the running launcher does not answer within 10 seconds,
the new one starts normally. After an update the old version called `Close()`,
which kept it in the tray; it now quits (not yet seen in a real update).

Checked by posting tray clicks to the old and the new build: menu on click 2
before, on click 1 now; second start, shortcut start, own data folder, another
build and a start after a killed launcher behave as described.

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
