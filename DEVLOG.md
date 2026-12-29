# CrossCrease launcher devlog

## 2026-12-30 - Covers without the PlayStation bar

`CoverArt.ArtworkArea` finds the bar by its empty right half (PS4 blue or PS5
white, the same from edge to edge), the PlayStation mark on its left and its end
8 to 16 % down the image. An image that fails any of these stays whole. A rim
above the bar means a photographed case, whose sides and foot are cut too.
Checked with PS4 and PS5 box art for NHL 15 to 26 (12 of 12 bars found) and the
downloaded NHL 17, 20 and 27 covers, which have no bar and stay whole. Filled
cards keep every "NHL xx" title; on the NHL 23 PS4 cover the left edge of the EA
Sports badge is cut. Shortcut icons made by an earlier version are redrawn once.

## 2026-12-26 - Optional PC hardware reports

Use the Windows CPU model, the active primary display adapter and physically
installed system memory in MiB. The display adapter can differ from the GPU
running a game. No paths, logs or hardware identifiers are sent. The existing
CrossCrease ID request is sent only after opt-in and a successful process
start. The shortcut path never prompts while the launcher is hidden. A bounded request can finish after the launcher window
closes. The packaged Windows build started with an isolated profile. Its CPU,
GPU and RAM values reached the local test service for NHL 17, 20 and 27.
