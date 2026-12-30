# CrossCrease launcher development log

## 2026-12-30 UTC — Opt-in runtime statistics

Based on main bd54d44. Checked both packaged games' startup programs at
Process.Start, online.pid, online.run.json and the explicit child exit line.
Both can mask a failed runtime with a successful wrapper exit. Verified the
exception and assert markers in each game's signals.cpp and assert.cpp.
Faceoff can run an older build. Checked the local build folders and their
build.json id/tag fields, including rc16. Count only the emulator under the
chosen installation, never a visit to Faceoff. No runtime patch required.

The private loopback test uses synthetic Windows processes. Checked no consent,
normal and fatal exits, an assertion, an unclassified exit, consent revocation,
offline resubmission, early crash evidence and partner build selection. Runtime
lifetime includes menus. OS shutdown, missed short processes, unrecognized
builds, starts outside this launcher and offline expiry can leave gaps.
Ran both packaged profiles with two-second synthetic processes through
PrepareSession and the background sender against an isolated website service.
Each game produced one completion at the selected version with two seconds.
No actual game or player was used for these tests.

## 2026-12-29 UTC — NHL 17 US 01.08 migration

Integrated main 887112e into game-updates. The pilot also required NHL 20
01.20. Restored the released NHL 20 profile and local package selection.
Only a profile with a matching version pin and catalog entry can download.
US Play and shortcuts continue automatically after staging and verification.
EU retains its previous toggle and revision. Both folder conventions are
recognized. A duplicate overlay blocks launch, and a matching update without
its executable can be repaired. Keep each user's initial save snapshot outside
the runtime's rotating backups. Never restore an old snapshot automatically.

On Windows, a muted isolated launcher shortcut using runtime 0.4.24, a local
test address and an offline runtime feed downloaded the full update from the
production descriptor. Compared all 49 base and 41 installed update files
with local SHA-256 references. All matched. All ten copied Profile0 and
RosterOnline0 files matched the migration backup. The December 16 test
client launch record confirmed the source session ignored the game patch.
The profile loaded on 01.08 without a damage warning. A separate copy saved
a different favorite team on 01.08 and retained it after a restart and in
the released 0.4.26 runtime. An empty home on 0.4.26 reached first-run terms
with the old update preference set to false. No terms accepted. No online
match, long-running career or real EU profile was tested.

Run tools/test_game_version.py against a build for synthetic regional,
overlay and two-user backup checks. The GoFile suite covers discovery and
link renewal. The endpoint returned a valid renewed link on December 29.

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

## 2026-12-17 - Website standings by mode

The launcher previously fetched each player's aggregate record when a server had no rating ladder. A server with versusRecords already supplies a ranked, mode-specific board. Prefer those rows and preserve their rank for ties. Keep native ladders and the older fallback available.

Compared the compiled launcher against the public stats API. All four blocks matched (versusRecords, chel, otp and totals). Verified 52 finals, 13 players and 222 goals. Exercised all mode filters, row links in rank order, both goal sorts, name order, narrow column paging and a player profile in the offscreen Windows controls. Checked a 125 percent layout, the empty production team boards, the saved four-client Drop-In board and a native ladder. No public release.

## 2026-12-17 - Games played and additional stats

The NHL 17 feed counts starts in gamesPlayed and completed reports in totals.gamesReported. Verified 72 starts and 52 finals. Online Versus player GP counts completed games. The 13 player records added up to 104 appearances. Checked all row links in GP order, the other stat cards, the expanded profile and mode switching using the compiled launcher at normal and 125 percent scale.

## 2026-12-26 · US 01.08 production delivery pilot

Integrated main at 099ba60. Enabled systemd startup and automatic renewal
with a permanent root-only credential. Verified a new 24-hour link through
the socket. External GET returned 200 for NHL 17 US and 404 for NHL 20.
Only the US catalog hash is public. Production renewal at expiry has not
yet been observed. The earlier accelerated renewal test used the private unit.

Selected Update only in the normal launcher with isolated CUSA04326 01.00
and runtime 0.4.24. The dialog exposed all eight versions. All 49 base files
and 41 installed update files matched their respective references by SHA-256.
The reference also has six internal package metadata entries excluded by
the installer. After restoring the original profile description, launched
twice through the launcher shortcut with muted audio and loopback server.
Both showed 01.08. The performance log recorded 21 frame samples by the
last live check, around 30 FPS at startup. No online or match testing.

Verified the optional region mapping with synthetic EU base, old and current
updates, wrong region, invalid content and missing executable. No actual EU
files were available. No launcher release.

## 2026-12-26 · Simulated EU installation with US 01.08

Tested installed-version detection and runtime identity using isolated
copies of US NHL 17 game data. Simulated CUSA04330 on the base with the
regional SFO fields from the retail metadata comparison. Used the 0.4.24
runtime through run_nhl17.ps1 with fresh profiles, zero volume, dummy
audio and networking disabled. Each run showed 01.08 and presented frames
at about 30 FPS during startup.

- Unchanged US overlay selected CUSA04326 in the loader, cache and NP call.
- With EU IDs, title strings and parental level in the copied overlay SFO,
  the launcher's Required check returned false. The window and cache used
  CUSA04330, but the game passed CUSA04326_00 to sceNpSetNpTitleId.
- With the copied titleinfo.ini North American title, service and SKU
  fields set together to their EU counterparts, that call received
  CUSA04330_00 too. The update executable SHA-256 still matched the US
  original. This did not isolate which individual fields are necessary.

Evidence came from window titles, title-specific directories and runtime
logs. The NP function in np_manager.cpp logs its argument and returns
success without implementing network registration. No real EU base,
install through Downloads, gameplay, saves or online play were verified.
Keep catalog region validation unchanged.

## 2026-12-26 · NHL 17 region comparison

Checked the US CUSA04326 01.08 overlay against its base for launcher
96406a6. The update's titleinfo.ini lists both CUSA04326 and CUSA04330.
This does not establish EU compatibility. In NHL 17 fe834b15, core/file_sys/fs.cpp
prefers updated files for ordinary app0 reads and emulator.cpp derives the
game ID from the mounted param.sfo content ID. A US overlay could therefore
select a US identity on EU data. Keep exact regional checks.

An offline SHA-256 comparison of base paths absent from the US overlay,
excluding sce_sys, covered 12 files (20,711,998,386 bytes). The US control
matched all 12 with no extra files. A synthetic EU fixture detected missing,
resized, same-size modified and extra files. No EU game was available.
Even matching data would leave metadata, direct base reads, save identity,
localization and online play to check on a real EU installation.

## 2026-12-23 · Automatic GoFile review

From d9cd764, checked the active six-hour local Codex schedule and extended
its existing -Scan command. Compare by title ID before using profile name
hints. A changed part brings its siblings into the review. Compute the
report before replacing the snapshot so comparison failures can retry.
Added -Review for offline inspection. Live repeat scans saw five files and
zero changes. Two matched catalog versions and sizes, two were uncataloged
and one lacked a clear version. No package contents were checked.
Passed 12 GoFile tests, the launcher build and game version checks.

## 2026-12-23 · GoFile change detection

From 0edac57, added a metadata comparison to the operator inventory.
An initial live scan recorded five files, including four likely updates
and one unclassified file. The next live check returned no changes.
Tested replacement IDs, changed creation times, split names, base version
classification and failed lookups. A local scheduled check runs every
six hours. No link generation, game downloads or catalog edits.

## 2026-12-23 · Expandable notes before downloading

From dadd1ec, moved the settings version rows into PatchNotesView and
reused them in a bounded scrolling panel in the game update dialog.
Kept the runtime release summary separate. Tested compiled dialogs
offscreen at 150% layout scale for NHL 17 and NHL 20 with simulated
01.00 and 01.04 starting versions. Checked row counts, newest open,
independent expansion, collapsing all, focus and fixed action positions.
NHL 17 01.02 scrolled inside the panel. No package transfer or install.

## 2026-12-23 · Expandable official patch notes

From 4e23b25, separated the Official patch notes and Runtime notes labels.
Game settings opens the newest installed entry by default. Verified with
isolated NHL 17 and NHL 20 fixtures at 150% layout scale that all version
headers fit the tested windows, individual rows can open together or close
independently, and focus returns to the selected row. Switching to runtime
notes and back preserved the selection. Normal and private builds passed
the version checks. No change to package delivery or runtime behavior.

## 2026-12-23 · Installed game patch notes

From f2c0d94, separated the installed-version lookup from download
eligibility. Matching game and regional metadata now select the bundled
history up to the installed version, independently of runtime news.
Tested synthetic base, intermediate, current, newer, missing executable,
mismatched and legacy folder cases for NHL 17 and NHL 20. Rendered both
settings pages offline at 150% layout scale. The eighth row initially
hid Help on short displays. Reduced menu spacing and dropped subtitles
when needed. Verified all eight rows fit and the last note was reachable.

## 2026-12-23 · Patch history since the installed version

From fbe89e9, compared the English release notes in the approved CUSA04326
update with the retail metadata. All eight entries from 01.01 to 01.08
matched, including 01.06. CUSA15447 lists only 01.01 and 01.20. The
catalog stores the notes by version. The dialog uses the same base or
overlay version as the install eligibility check. Tested both games with
synthetic base and intermediate installations, plus version range tests
including already current and newer versions. Reviewed the compiled dialogs
in a standalone preview at 150% layout scale. Scrolled NHL 17 to the last
entry and back with the actions fixed. NHL 20 fit without scrolling.
No new package transfer or game launch was needed.

## 2026-12-23 · PS4 patch notes before installation

From 5394213, checked the ORBISPatches title pages and version selectors
for CUSA04326 01.08 and CUSA15447 01.20. The initial HTML did not contain
the dynamic changelog. Matched each target version in the readable English
changeinfo XML of the approved packages. Both have the same brief note.
The US NHL 17 retail first part and installed XML also agreed. No independent
retail XML check for NHL 20. Embedded the two target entries for offline
display, with a separate optional ORBISPatches link. Checked both prompts
in offscreen WinForms renders at 150% and tested the catalog text and URLs.

## 2026-12-23 · NHL 20 launcher UI test

Built 1d9b823 with PrivateUpdateTest. Used an isolated CUSA15447 01.00
copy with runtime 0.2.5. Downloads listed the runtime 0.2.17 update and
the separate 01.00 to 01.20 game update. Selected Update game and Update
only. A single-use loopback endpoint issued the GoFile descriptor, then
closed. The UI showed download and install percentages, confirmed automatic
activation and removed the game update offer. Compared all 41 update files
by SHA-256 to a separate extraction of the pinned local package. All matched,
as did all 43 base files against the original. No game launched.

The website about text still instructed players to use 1.00. Prefer the
profile description for games requiring a specific version. Rebuilt and
checked the library with a second isolated profile, the same updated copy
and a locally staged runtime 0.2.17 checked against its release feed.
Observed Ready to play, 01.20, Play and the correct online limitation.
Runtime installation through the UI and public delivery were outside this test.

## 2026-12-23 · NHL 20 required 01.20

From 4a9ceeb, checked CUSA15447 01.00 metadata and both local 01.20
packages. The standard and backport files have the same size but different
hashes. The embedded catalog pins only the standard package. A temporary
loopback descriptor handler used the shared GoFile provider and a one-hour
link. Invoked the private launcher assembly's Install method against an
isolated copy. The 3,265,200,128 downloaded bytes passed SHA-256, content
ID and patch checks. The installer produced 41 files and no duplicate
offer. The temporary Python server thread raised an exception on teardown
after installation. Verified the listener closed. All 43 base files still
matched the original by SHA-256. Checked the resulting gp 01.20 metadata,
updated executable and launch gate. The muted standalone runtime 0.2.5
reported CUSA15447 NHL™ 20 <01.20> and presented frames during a 30-second
startup check. Removed the isolated game copies.

Checked the NHL 20 starter and fs.cpp overlay order. The launcher omits
BaseOnly. Resolution patches explicitly target 01.00, so hide these choices
without editing saved preferences. Checked the warning offscreen at 150%
and tested both profiles in normal and private builds, including mismatched
versions. Validated both private source mappings without deploying. No
full UI click-through, online session, gameplay or public route tested.

## 2026-12-23 · Operator inventory

From 8f13eb7, added Windows DPAPI storage for the operator credential.
The GoFile account lookup supplies the root folder for recursive .pkg
search. Seven simulated provider checks passed, including output filtering
and verification without enumeration. With a disposable credential and
mock Python command, tested decryption, environment restoration and local
removal. Neither operator scripts nor credentials ship in the build.
Corrected the resolution example in the profile reference back to NHL 17.

## 2026-12-23 · Required game version

From eecf54a, checked the NHL 17 starter's BaseOnly switch and runtime
overlay lookup in fs.cpp. The launcher now omits that toggle for NHL 17
and checks metadata before launch. The local US base 01.00 and sibling
01.08 passed the built assembly check. Synthetic fixtures covered missing,
older, newer, wrong-region and incomplete overlays, the legacy suffix,
a matching EU pair and unchanged NHL 20 behavior. Reviewed the required
prompt at 150% scale. No gameplay or EU download tested.

## 2026-12-23 · Private endpoint and actual launcher

From 97dc105, installed the private Unix socket service with a temporary
systemd credential. The GoFile contents API confirmed the individual US
package size. The accelerated renewal test created a one-hour link, extended
the same link to three hours and served two descriptor requests without a
second creation. The first request was a connection check, the second came
from the launcher. An unknown descriptor returned 404. Five provider tests
covered source checks, URL validation, creation, reuse, renewal, expiry and
retry delay. Stopped the test service, removed the staging credential and
test override, checked credential and socket removal, and closed the tunnel.
No public route was added.

On Windows, used a complete isolated copy of US CUSA04326 01.00 and a
separate launcher data directory. The private test executable showed the
optional update beside the runtime download and under Downloads. Selecting
Update only fetched the descriptor via SSH and the pinned package directly
from GoFile. The UI showed download and install progress, confirmed 01.08
and removed the update action. All 41 extracted files matched the reference
update by SHA-256. All 49 base files still matched the original by SHA-256.
No game launched. The final progress label change to
percentages was built after the live run. Checked the shared confirmation
dialog offscreen at 1.5x layout scale. No public or EU delivery test.

Compared the 41 US update files to base 01.00 by path, size and SHA-256.
13 identical files accounted for 6,812,575 bytes. The 19 new files alone
accounted for 5,056,862,697 bytes. Comparing file-aligned 64 KiB SHA-256
blocks across the base and update found 66,005,847 reusable bytes plus
3,159,653 repeated bytes in the update. Remaining uncompressed data was
5,115,946,028 bytes, close to the 5,115,346,944-byte package. This is
specific to this version pair and is not a compressed delta benchmark.

## 2026-12-23 · Live GoFile download verified for NHL 17 US

Tested the build.ps1 launcher assembly at d8dd1bc with the owner's temporary
Premium direct file link. The test supplied only the unpublished CrossCrease
descriptor in memory. GameUpdate.Install fetched the actual GoFile response
over HTTPS without browser cookies or an account token. All 5,115,346,944
bytes passed the embedded catalog SHA-256 check for CUSA04326 01.08.

The isolated base used the US 01.00 SFO and an empty eboot marker. All
41 extracted files matched their installed 01.08 counterparts by SHA-256.
The same six extra package metadata files noted below were absent. Base
metadata was unchanged, no partial directory remained and the launcher
stopped offering the update. No game was launched. Production descriptor
hosting, API link renewal and the interactive download remain untested.

## 2026-12-23 · GoFile game update preview

Based on 9fd56e2. The supplied GoFile API content request returned error-token.
Without cookies the web URL redirected to 3,407 bytes of HTML. The official
API requires Premium for file metadata and direct links. No account token
or link was put in the client. This first test used a local copy.

Orbis info on the local US full fPKG reported cumulative patch, CUSA04326,
gp and APP_VER 01.08. Catalog size and SHA-256 came from that local file.
Ran build.ps1 and exercised the built assembly with local HTTP substitutes
for the descriptor and file requests, a copy of the real 01.00 SFO and an
empty eboot marker. Both runs transferred 5,115,346,944 bytes and installed
01.08. Eligibility changed from true to false. All 41 extracted files
matched the existing update by SHA-256. The reference has six additional
sce_sys package metadata files skipped by ExtractSystemFiles.

Rechecked the second transfer with an exclusive writer held through extraction.
Simulated web links, cross-host redirects outside GoFile, HTML, truncation
and bad hashes failed without leaving a staged update. Local inspection
accepted the real base fPKG and blocked the full patch. Reviewed the game
update button at 2x offscreen. No game launched. Live delivery, EU packages,
older-update replacement and interactive high-DPI testing remain unverified.

## 2026-12-20 · Reserve package updates for CrossCrease

On game-updates from b252385, removed the local update and combined
install paths. Require base-game CATEGORY gd during inspection and again
on the file opened for extraction. Both saved US NHL 17 deltas were
rejected by both entry points before any destination was created.
The installed base SFO reports gd and the installed update reports gp.
Synthetic headers with gp, patch flags or DLC were rejected. A synthetic
gd header reached the existing package validity checks. No complete
base fPKG was available for an end-to-end install. Built with build.ps1
and reviewed a 2x offscreen rendering of the setup controls.

Existing unpacked game and update folder discovery is unchanged. GoFile
delivery and catalog verification are pending. Keep this on the feature
branch until CrossCrease downloads are available and tested.

## 2026-12-20 · NHL 17 US delta history and installed versions

The [US 01.07 listing](https://orbispatches.com/CUSA04326?v=01.07) linked
a 7,760,768-byte Delta PKG over HTTP. Local SHA-256 for reproducibility
`61ee66cd95b4088d29de3f149ee3d82407a6c99594a02264c6a1cec31886ab4d`
(no independent digest verified). Orbis aab56fe info --sfo and --json
showed TARGET_APP_VER 01.06 and APP_VER 01.07. Both US deltas matched
the installed CUSA04326 content ID. Requesting 01.06 returned only the
01.07 and 01.08 listings. No earlier US dependency was established.

A read-only route check using those two metadata records for starting
versions 01.00 through 01.08 reached 01.08 from 01.06 via 01.07, or from
01.07 directly. No path from 01.00 through 01.05 was available. These
are metadata matches only. No delta installation or EU testing took place.

ReadParamSfo and GameUpdateVersion returned base 01.00 and installed
update 01.08 on the test machine. Track the selected launch version
separately. Turning an update off should not trigger a repeat download.
For future updates validate title and content IDs and installed files,
require a complete supported route to the recommended version before
downloading, and recheck APP_VER after each step. If a link is missing,
offer a compatible full update when available or leave the game untouched.

## 2026-12-20 · NHL 17 US delta targets 01.07

Rechecked the SHA-256 recorded below. Built [Orbis](https://github.com/Antti/orbis/tree/aab56fe)
at aab56fe with the locked CLI dependencies. Both `orbis info <delta.pkg> --sfo`
and `--json` reported TARGET_APP_VER 01.07, APP_VER 01.08 and VERSION 01.00
for the CUSA04326 delta. CrossCrease ReadParamSfo on the installed base
and separate update showed APP_VER 01.00 and 01.08 respectively, both with
VERSION 01.00. Treat this delta as 01.07 to 01.08 only. The 01.00 base
does not match. This resolves the earlier metadata question below.
No installation attempted. Application on 01.07 and EU metadata remain untested.

## 2026-12-20 · NHL 17 US 01.08 Delta PKG

Tested the separate A0108-V0100-DP.pkg linked by the
[US listing](https://orbispatches.com/CUSA04326?v=01.08) on the PlayStation
host. HTTP download size matched Content-Length (9,070,928 bytes). No
independent digest was verified. Local SHA-256 for reproducibility
`a61c06c0281c3bf1001826c3cc469f6e26fda0bc28f00bad90def623e32283e8`.

The public header content ID matched the base game's param.sfo
(CUSA04326 01.00). With builds 7d999d1 and 2bce30c, Ps4Package.Inspect
and MainForm.PackageProblem with the NHL 17 profile returned
"This package does not contain game files CrossCrease can install."
ReadHeader rejects the package before the delta flag is assigned.
The launcher never evaluates the required starting version. Whether
this file alone supports 01.00 to 01.08 remains unknown. No game files
were written and no downloaded code ran.

## 2026-12-20 · NHL 17 US update package check

Built launcher revisions 7d999d1 and 4016428 with build.ps1 and called
Ps4Package.Inspect, the first check in PkgInstall.cs. The installed base
param.sfo identified CUSA04326 01.00. The existing 01.08 folder was untouched.

The [US listing](https://orbispatches.com/CUSA04326?v=01.08) linked two
PlayStation pieces for the full patch. The host failed HTTPS hostname
validation. For this isolated read-only check both HTTP downloads matched
the SHA-1 values on the HTTPS listing. No downloaded code ran.

Both builds reported piece 0 as incomplete and piece 1 as lacking a PKG
header. Joined in order, the 5,188,222,976-byte file reported CUSA04326,
01.08, category gp, IsUpdate true and IsDeltaUpdate false. Both returned
"This package uses protection CrossCrease can't unpack." before extraction.
Joining solves the split file issue only. Keep the existing compatible
package requirement. EU and delta packages were not tested.
