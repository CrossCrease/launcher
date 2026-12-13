<p align="center"><img src="assets/crosscrease-cc-logo.png" alt="CrossCrease" width="180"></p>

# CrossCrease Launcher

The CrossCrease launcher is a small Windows app that shows every CrossCrease game profile as a cover in one library. It downloads and updates the CrossCrease runtime each game needs, finds your own copy of the game, and starts it. Games that are ready appear in full colour. Games that still need a download or have not been found stay visible in greyscale. Games planned for a future release are not shown until CrossCrease supports them.

## Installing

Download `crosscrease-launcher-<version>-windows-x64.zip` from the [latest release](https://github.com/CrossCrease/launcher/releases/latest). Each game's latest release carries the same file, for example [NHL 17](https://github.com/CrossCrease/nhl17/releases/latest). Unzip it to a folder you own, for example `Documents\CrossCrease`, and start `CrossCrease.exe`. It needs Windows 10 or 11, and the .NET Framework 4.x that ships with Windows. From then on the launcher updates itself.

## Getting a game running

Supported games that are not ready yet show **Set up** on their cover. Select the cover; the bar above the library shows the two steps and the button for the next one.

1. **Your game files** come first. **Set up NHL 17** asks how you have the game:
   - **Install from .pkg files**: choose the game's `.pkg` file, and the update's `.pkg` as well if you have it (hold Ctrl to select both). CrossCrease checks them, shows how much space they need, and unpacks them into `Documents\CrossCrease\NHL 17\` or a folder you choose. The bar shows the progress and a **Cancel** button. Your `.pkg` files are not changed, and you can delete them afterwards.
   - **Select eboot.bin…**: the game is already unpacked into a folder.

   This step is skipped when CrossCrease already found the game.
2. **The CrossCrease runtime** downloads right after that (for NHL 17: the adjusted shadPS4 build, its default configuration, launch scripts and the online connection files). If your game was already found, the button reads **Download runtime (29.8 MB)**. Files are checked against a SHA-256 checksum before they are installed.
3. Then the game is **Ready to play**.

The base game is all you need, and it is what **Play** starts for NHL 17, even when an update (for example 1.08) is installed: most players have only the base game, and online you only meet players on the same version. To play with the update, turn on **Start with the game update** in **Game settings** or in the cover's right-click menu.

You can also choose your game files at any time in **Game settings**:
   - **Select eboot.bin…**: point directly at the game's `eboot.bin`. The folder that contains it becomes the game folder.
   - **Select game folder…**: choose the game folder, or a folder up to three levels above it (for example a "Games" folder). CrossCrease finds the game inside.

   The choice is saved per game. Change it later in **Game settings**. **Use automatic detection** forgets it again.

   Updates must sit next to the base game in a folder with the same name plus `-UPDATE` (or `-patch`), for example `CUSA04326` and `CUSA04326-UPDATE`. shadPS4 applies them from there. If you pick the update folder's `eboot.bin`, CrossCrease uses the base game next to it. The selection bar shows the detected title ID and version, for example "CUSA04326 · version 01.08 (update installed)".

   **Install from .pkg files…** is also in **Game settings** and in the cover's right-click menu (under **Game files**), for example to add an update later. It works with PS4 packages made for PC or homebrew use ("fake PKG" or fPKG). Packages bought from the PlayStation Store are encrypted for one console and can't be unpacked on a PC; CrossCrease says so instead of installing them. Add-on content (DLC) and partial (delta) updates are not supported.
4. **Play** starts the game. The first time, it asks once for any details the game needs (for NHL 17: your online ID, a password for it, and the server, which can stay `default`). The first time you play with an online ID, the server makes that password the ID's password, so nobody else can sign in as you. Change them later under **Player settings** in **Game settings**. A new password changes only what the launcher sends, not the password the server keeps (ask the server operator to reset a forgotten one). A new online ID asks whether to **rename** your account on the server, keeping your HUT team, stats, friends and password (once a week; the old ID stays reserved for you for 30 days), or to **just switch** to another online ID.

CrossCrease never downloads or distributes game files, firmware, keys or saves. You need your own copy of each game.

## Using the library

- **Play** (or double-click / press Enter on a cover) starts a ready game.
- **Game settings** sits next to Play in the selection bar for every game, and is the first entry when you right-click a cover. It has everything you can change for that game:
  - **Game files**: where your copy is, which version and update were detected, **Select eboot.bin…**, **Select folder…**, **Use automatic detection**, **Open folder**.
  - **CrossCrease downloads**: installed and available versions, **Download** / **Update**, **Check for updates**, **Remove downloads…**, **Open saves & data folder**.
  - **Player settings**: values such as your online ID, password and server, with **Save player settings**. Passwords are shown as dots.
  - **Cover**: **Choose image…** and **Reset cover**.
  - **Shortcut**: **Create shortcut…** (or **Update shortcut…**), see below.
  - **Report a problem**: **Report a problem…**, see below.
- **Right-click** a cover for quick actions: game settings, play, game files, start with the game update, open the game folder, check for updates, remove downloads, create a shortcut, report a problem, and the cover image.
- Arrow keys move through the library. **F5** (or **Reload games** in the profile menu, your name or **Join CrossCreaseNet** at the top right) rescans the profiles folder and checks for updates. The same menu has **Import game profile…** and **Open profiles folder**.

### Game shortcuts

A shortcut starts a game with one click, from the desktop or the Start menu (in a **CrossCrease** folder there, so Windows search finds it too). Its icon is the game's cover.

- When a game becomes ready to play (after **Install from .pkg files**, after you select its `eboot.bin` or folder, or when setup finishes downloading), CrossCrease asks whether to create one. Choose **On the desktop** and/or **In the Start menu**, then **Create shortcut**, or **Not now**.
- Any time later: right-click the cover and choose **Create shortcut…**, or use **Shortcut** in **Game settings**.
- The shortcut runs `CrossCrease.exe --play <game id>`. It starts the game exactly like **Play** (same settings and toggles) and CrossCrease closes again right away. If the game cannot start yet (for example, the runtime is missing), CrossCrease opens with that game selected instead.
- When the cover changes (your own image, a downloaded cover, or **Reset cover**), the shortcuts CrossCrease made get the new icon. The icons are kept in `%LOCALAPPDATA%\CrossCrease\shortcuts`, together with `shortcuts.json`, the list of shortcuts CrossCrease made.
- Shortcuts point at `CrossCrease.exe` where it is now. Launcher updates keep that path. If you move the launcher folder, create the shortcuts again.

### Crash and problem reports

- When a game crashes, its runtime leaves a crash file. The next time CrossCrease opens (or you come back to it, or press **Play**), it asks whether to send a crash report. Each crash is offered once; **Don't send** sends nothing.
- **Report a problem…** (right-click a cover, or **Game settings**) sends a report without a crash, with your description of what went wrong.
- A report contains your comment, the crash file, the end of the game log (you can leave it out), the launcher and runtime versions, your Windows version and graphics card, and your online ID only if you tick **Include my online ID**. **Show what will be sent** shows the whole report before you send it.
- CrossCrease removes passwords (including your saved one), tokens, tickets, e-mail addresses and your Windows user name from the report, and your online ID unless you share it.
- Reports go to `https://crosscrease.com/dashboard/api/public/report`. Only the CrossCrease team can read them, and the website deletes them after 90 days. For local website testing, the environment variable `CROSSCREASE_REPORT_URL` sends them elsewhere.

Cover states:

| State | Look | Meaning |
| --- | --- | --- |
| Ready to play | Colour, green dot | The game, its required files and its downloads are present. |
| Update required | Colour, blue dot | A newer runtime is out. **Update and play** installs it and starts the game. |
| Set up | Greyscale, blue dot | A supported game that still needs your game files and/or the CrossCrease runtime. |

### CrossCreaseNet (friends across games)

**Join CrossCreaseNet** (top right) creates your CrossCrease ID in one click (just a name; no password needed) or
signs this PC in to an ID you already have: with a **sign-in code** made on a PC that is signed in (here or under Your ID,
the person icon in any game's F3 panel; it works once, for 10 minutes), or with your name and password if the ID has
one. It is the same screen as the friends panel's in every CrossCrease game: one ID, one friends list, chat and where
your friends are playing, across NHL 17, NHL 20 and NHL 27. Once signed in, the button shows your name; its menu has **My stats** and **CrossCreaseNet account…**, where you make
a sign-in code for another PC, connect or disconnect Discord, add or change the password, or sign out on this PC. An ID
without a password or Discord lives on the PCs signed in to it: the dialog says so until one is added.

**Join with Discord / Sign in with Discord** opens Discord in your web browser. After you choose Authorize there, the
dialog continues on its own: a Discord account already connected to an ID signs this PC in to it; a new one chooses a
CrossCrease name (the Discord name is suggested). CrossCrease only reads your Discord user id and name, never your
email, servers or messages. **Connect Discord** in the signed-in view adds Discord to an ID that has none.

Names, passwords and codes go only to the CrossCrease ID service (`https://net.crosscrease.com/v1`) over HTTPS. The PC keeps the
ID and a secret for this PC (not the password) in `%APPDATA%\CrossCrease\crosscrease-id.json`, shared with every
CrossCrease game; a game links its account to that ID on its own the next time it runs. The file survives launcher
updates. For tests, `CROSSCREASE_ID_FILE` and `CROSSCREASE_ID_URL` (only `http://127.0.0.1`, `localhost` or `[::1]`) override file and
address. **Sign out on this PC** also revokes the PC's secret on the ID service.

**Friends list.** The right side of the window lists, in this order: your CrossCreaseNet friends who are online, everyone else online now, your friends who are offline, then every other player (on CrossCreaseNet first, then those not on it yet). Friends show the game, the
name they use there and where they are (for example "NHL 17 as IceQueen_17 · Online Versus · TOR 2-1 MTL"), or "In the
launcher". Friend requests show at the top with accept and decline; **Online now** lists everyone else who is in a
CrossCrease game or in the launcher, and **All players** every other registered player, 50 at a time. **+** sends a
friend request; **Add a friend by name** finds players by their CrossCrease name or a game name (Enter adds an exact
match). Click a friend to chat with them; click any other player, or right-click anyone, to open their stats in a game they play (**View NHL 27 stats**), remove a friend, cancel a
request or block. The people icon at the top right shows or hides the list (open at every start), counts open requests and unread messages, and shows how many friends are online. While the
launcher is open, friends see you as "In the launcher" (it tells the ID service every 15 seconds, and when it closes);
a running game's status wins. Resting the pointer on a player shows their profile card next to the list: the full
line of what they are doing, the name they use in each game with a short stat line from crosscrease.com (Versus rank,
rating and record, or online games), and whether you are friends. The list updates itself: every 5 seconds while it is on screen in the active window, otherwise every 15.
Friend challenges are sent from the games' F3 panel; answers to a match post (below) can be accepted in the launcher.

**Chat.** Clicking a friend (or **Send a message** on right-click) turns the list into your conversation with them; the
arrow at the top goes back, Esc too. Type in **Message …** at the bottom and press Enter (up to 240 characters, 20 a
minute). The messages are the same ones the F3 panel shows in every CrossCrease game, so you can chat from the
launcher with a friend who is in NHL 17, NHL 20 or NHL 27 (Faceoff), and the other way round. A friend who is offline
gets your messages the next time they are on CrossCreaseNet; messages are kept for 7 days. An open conversation updates
every 2 seconds. A friend with unread messages shows a blue count and their newest message in the list. A new message
you are not looking at shows a notice at the bottom of the window (click it to open the conversation); while the
launcher is minimised or behind another window, Windows shows a notification (unless Do Not Disturb is on) and the
taskbar button flashes. A message that could not be sent says why; click it to try again (it is never sent twice).

**Looking for a match** (Online Versus for now; CHEL and EASHL come later). **Look for a match** beside Play (or in the
friends list, or the tray menu) tells everyone who has that game that you want to play now; for NHL 20 and NHL 27 pick
any mode, Competitive or Casual. The post shows at the top of every friends list (launcher and the games' F3 panel) and
lasts while CrossCrease is open (it ends when you start a match, stop it, or have been offline for two minutes). Players
on another version of the game see it greyed. The round play button on someone's post asks them to play; they accept
or decline in their list (with the green tick or the cross). Once a match is on, the play button starts the game, and
the game server puts you two together in Online Versus. A new post in a game you have, someone answering yours, and an
accepted match each show a notice (or a Windows notification). **Match notices** in the menu under your name chooses
from everyone, friends only or off. The launcher tells CrossCreaseNet which games are installed on this PC and the
version each runs, so it can show you the posts you can answer.

**Closing to the tray.** The first time you close the window, CrossCrease asks whether to keep running in the tray
(you still get messages and match notices) or quit; change it later under **When I close the window** in the menu under
your name. In the tray, click the icon to open the window (right after a notification it opens what the notification
was about; Windows 11 does not tell the launcher when the notification itself is clicked); right-click it for Look for a
match, Do not disturb and Quit CrossCrease. Both choices are kept in `%LOCALAPPDATA%\CrossCrease\launcher.json`
(`close_to_tray`, `match_notices`). A game started from a desktop shortcut also sends the launcher to the tray when that
is chosen.

### Online and Players

The tabs in the middle of the top bar switch between **Library**, **Online**, **Players** and **Leaderboards**. Both pages read the same
public answers as crosscrease.com (`https://crosscrease.com/dashboard/api/public/`), so they always show what the
website shows; for tests, `CROSSCREASE_WEB_API` (only `http://127.0.0.1`, `localhost` or `[::1]`) points them at a local
copy of the website.

- **Online**: each game server's state, **Playing now** (every online game with teams, players and score),
  **Looking for a game** (players waiting in a lobby) and **Latest results**, for all games or one. A game whose
  runtime sends positions shows its **live rink** from above: skaters, the puck, period, clock, goals and team stats
  (shots, hits, blocked shots, faceoffs, passing, penalty minutes, power plays). **Watch live rink** (with the red
  live dot) opens it, **Hide rink** closes it; up to four at a time. The page updates every 10 seconds, an open rink
  twice a second, and nothing is fetched while the page is hidden.
- **Players**: opens on your own profile (the name your CrossCreaseNet ID, or the game's online ID, uses there), with
  you first in the list and then every other player of the game (online first, with search). The chosen player's stats: the Online Versus line
  where the server rates games (rank, all games and goals first; **More stats** opens the competitive record, shutouts, streak, and shots,
  hits, penalty minutes, power play, faceoffs and passing once games send team stats), otherwise the record of every
  online game; the club hockey and Online Team Play leaderboards (points, goals, assists, shots, hits, faceoffs,
  penalty minutes, takeaways, saves, ice time, rank tiers; one row first, the rest under **More stats**); and the latest
  games by opponent (the teams under it): five at first, **Show all N games** for every one, and a click on a game with
  an arrow opens its saved team stats (shots, hits, blocked shots, passing,
  faceoffs, time on attack, penalty minutes, power plays) and its goals. **My stats** opens your own name in
  each game (the names your CrossCreaseNet ID uses there); clicking a player anywhere in the launcher opens theirs.
  **crosscrease.com ↗** opens the same player on the website.
- **Leaderboards**, per game: what all finished online games added up to (goals a game, overtimes, shootouts, save
  percentage, hits, passes); the **rank leaderboard**, a table of the ranked players sorted by rating (rank, rating, best, games, record, goals, streak); leader cards (wins, goals, games, shutouts, win streak, highest rating, goal
  difference, goals and goals against per game, win percentage, and shots, hits, penalty minutes, power play and
  faceoffs once games send team stats); club hockey and Online Team Play leaders, season ranks and clubs; the most
  active, most recently seen and newest players; and full tables that sort by any column (points per game, shooting
  and save percentage, ice time per game and more). A game whose server rates no Versus games gets its leaders from
  each player's record of online games. Click any player for their stats.
- `CrossCrease.exe --page online`, `--page stats` or `--page leaderboards` opens the launcher on that page (for a
  desktop shortcut).

## Downloads and updates

Each game project publishes its packages as GitHub release assets together with a small **feed** file that lists them. Feeds use stable `releases/latest/download/...` addresses, so the launcher always sees the newest release.

- **At startup** (and on **F5**) the launcher reads the feed of every game that has one, plus the launcher's own feed. This happens in the background and never blocks the library. Without an internet connection the launcher works as before; affected games say that the download server could not be reached.
- **Updates** are offered on the game's cover and in the selection bar. When an update is available, the main button reads **Update and play** and installs it before the game starts (the prompt offers **Update and play** or **Cancel**) and lists what the newer releases fix (from the feed's `changes`). Without a connection, or with a launcher too old to install the update, the installed version still starts. Updating keeps the previous version on disk and removes anything older.
- **Roll back to x.y.z** (Game settings → CrossCrease downloads) switches to the kept version. The newer one stays on disk, and updating to it again needs no download.
- If a version folder is deleted by hand, the launcher repairs its records and uses the version that is still there. Normally you never need to touch the `packages` folder.
- **Launcher updates** show an **Update launcher to x.y.z** button in the top bar. It downloads the new release, checks its SHA-256, and replaces the launcher files. Profiles you imported are kept. Then it restarts. The previous version is kept as `CrossCrease.exe.old` until the next start. If the launcher sits in a folder it may not change (for example `Program Files`), the button opens the release page instead.
- A feed may require a minimum launcher version. Older launchers then ask you to update the launcher first.
- A game cannot be updated or have its files removed while it is running from those files.

Where things are stored (per Windows user, outside the launcher folder, so reinstalling or updating the launcher keeps them):

| Path under `%LOCALAPPDATA%\CrossCrease\` | Contents |
| --- | --- |
| `games\<id>\packages\<package>\<version>\` | Downloaded packages (replaced by updates). |
| `games\<id>\packages\installed.json` | Installed versions. |
| `games\<id>\user\` | The emulator's player data: saves, configuration, shader caches. Never touched by updates. |
| `games\<id>\logs\` | Launch logs. |
| `games\<id>\settings.json` | Values entered in **Game settings…** (for example your online ID). Passwords are stored encrypted for your Windows account. |
| `locations.json`, `covers\` | Located game folders and custom covers. |

**Remove downloaded files…** deletes only `packages\`. Saves and settings stay.

### Feed format

```json
{
  "schema_version": 1,
  "game": "nhl17",
  "release": "0.1.0",
  "prerelease": false,
  "notes_url": "https://github.com/CrossCrease/nhl17/releases/tag/v0.1.0",
  "minimum_launcher": "0.4.0",
  "changes": [ { "version": "0.1.0", "summary": "First release" } ],
  "packages": [
    {
      "id": "runtime",
      "name": "NHL 17 runtime",
      "version": "0.1.0",
      "url": "crosscrease-nhl17-runtime-0.1.0-windows-x64.zip",
      "size": 31299578,
      "sha256": "…64 hex characters…"
    }
  ]
}
```

`changes` (optional) lists what the last releases changed, newest first, as `version` and a short player-facing `summary`; the update prompt shows the entries newer than the installed version. Package `url`s may be relative to the feed's final address (after redirects). Package ids and versions may contain only letters, digits, `.`, `_` and `-`. Packages are ZIP files and are extracted as-is into their version folder.

### Testing with a local feed

Until a release is published, or to test a new build, point a game (or `"launcher"`) at another feed in `%LOCALAPPDATA%\CrossCrease\feeds.json`:

```json
{ "nhl17": "file:///C:/path/to/nhl17/artifacts/release/0.1.0/crosscrease-nhl17-feed.json" }
```

Delete the file to go back to the published feeds. For automated tests, the environment variable `CROSSCREASE_DATA_DIRECTORY` moves all launcher data to another folder, and `CROSSCREASE_SHORTCUT_DIRECTORY` puts game shortcuts in its `Desktop` and `Start Menu\CrossCrease` subfolders instead of the real ones. Normal users never need any of these.

## Included profiles

- NHL 17: supported. Downloads the CrossCrease NHL 17 runtime 0.4.6 or newer, which includes the online connection files and `tools\crosscrease-nhl17.exe`, the program **Play** and online ID renames run (no PowerShell needed, so it also works under Wine/Proton). **Play** connects to the CrossCrease server with the base game (1.00) by default, and with the game update (1.08) when **Start with the game update** is turned on; players only meet others with the same version.
- NHL 27: supported through **Faceoff**, the NHL 27 launcher by [Puck Peak](https://github.com/MatusRiedl/nhl27-pc-faceoff), with online play on the CrossCrease server. See [NHL 27 (Faceoff by Puck Peak)](#nhl-27-faceoff-by-puck-peak).
- NHL 20: early support. **Set up** installs the game from your own PS4 .pkg files (any package titled NHL 20, checked with `title_pattern`) into `Documents\CrossCrease\NHL 20\<title id>`. **Play** starts it offline in the CrossCrease runtime (the `runtime\shadPS4.exe` the NHL 17 runtime package ships), with its saves and settings in its own launcher data folder. NHL 20 may not run properly yet and has no online play.
- NHL 15, 16, 18, 19, 21–26: planned (`"status": "planned"`), not shown in the library until they are supported.

### NHL 27 (Faceoff by Puck Peak)

NHL 27 runs through **Faceoff**, Puck Peak's own NHL 27 launcher and emulator. CrossCrease does not replace it: the NHL 27 cover finds your Faceoff, or installs it for you, and **Open Faceoff** starts it exactly as Puck Peak ships it. Faceoff's Multiplayer tab plays online on the CrossCrease server (`nhl27.crosscrease.com`), which CrossCrease built together with Puck Peak. The cover, the selection bar and **Game settings → Runtime and online** show the CrossCrease × Puck Peak logo, with links to Faceoff on GitHub, crosscrease.com and the Puck Peak Discord.

- **Found automatically** in `Documents\CrossCrease\Faceoff`, `Documents\Faceoff`, `Desktop\Faceoff`, `Downloads\Faceoff`, `Games\Faceoff` and `C:\Games\Faceoff`. Anywhere else: **Set up NHL 27 → I have Faceoff: select Faceoff.exe…** (or **Select Faceoff folder…** in Game settings, which also looks up to three folders deep).
- **Install Faceoff** downloads the latest official release (`Faceoff-v<version>.zip`) from Puck Peak's GitHub releases, checks it against the SHA-256 Faceoff publishes in `faceoff-release.json`, and unpacks it unchanged into a `Faceoff` folder where you choose (suggested: `Documents\CrossCrease\Faceoff`; it warns with less than 2 GB free). The download happens once: after that Faceoff is yours and updates itself.
- Faceoff keeps NHL 27's game folder, saves, shader cache, graphics settings and your online ID file next to `Faceoff.exe`. CrossCrease never changes them, and **Remove downloads** does not touch them. The selection bar shows the Faceoff version from Faceoff's `faceoff.json`.
- A desktop or Start menu shortcut made by CrossCrease opens Faceoff too.
- Help with Faceoff, performance or graphics: the [Puck Peak Discord](https://gg.puckpeak.com). Problems with online play: **Report a problem**.
## Cover art

The launcher's colours follow the selected cover. CrossCrease finds the main colour of the full-colour cover art: it detects and skips the PS4/PS5 platform banner and the rating strip, and gives the most weight to saturated colours near the centre, which is usually the jersey. The top bar, selection bar, library background, logo, Play button and selection ring are all tinted with that colour. This applies to every game, including greyed-out ones. Hovering a cover lifts it with a soft glow in its own colour. Profiles without a cover image use their `accent` colour. The white CrossCrease wordmark sits in the top bar.

### Official covers

Profiles can name where the game's official cover is published (`cover_download`). The launcher then downloads it **on your PC** at startup and keeps it in `%LOCALAPPDATA%\CrossCrease\covers\downloaded\`. No publisher artwork is part of the source code or any CrossCrease release.

- The included NHL profiles use the cover image from each game's English Wikipedia article. Downloads are spaced out to respect Wikimedia's rate limits, and each file is checked against the SHA-1 checksum Wikipedia publishes for it.
- The launcher checks for changed covers at most once a day, and immediately when a cover is missing.
- A cover you chose yourself always takes priority over a downloaded one. **Reset cover** switches back to the downloaded cover.
- To turn the downloads off, create `%LOCALAPPDATA%\CrossCrease\launcher.json` containing `{ "download_covers": false }`.
- Wikipedia's covers are the standard key art, at about 270×370 pixels. Some show a different edition than your PS4/PS5 box. Choose your own image for a sharper or platform-specific cover.

Without any cover, CrossCrease generates a branded one from the game name, platform, and `accent` colour.

To use your own image, right-click a cover and choose **Choose cover image…**. The image is copied to `%LOCALAPPDATA%\CrossCrease\covers\<profile id>.<ext>`, so it survives launcher updates. **Reset cover image** removes it. A profile can also point to a bundled image with the `cover` field. Portrait images look best. Box art that is wider than the 2:3 card (most console case scans) is fitted to the card width rather than cropped, and the strip below it is filled with a blurred extension of the cover.

Official publisher box art may be used this way as local user data on your own PC, but it must never be committed to the repository or included in a release.

## Build and release

```powershell
.\build.ps1      # dist\CrossCrease.exe plus profiles, README and CHANGELOG
.\package.ps1    # artifacts\<version>\: release ZIP, crosscrease-launcher-feed.json, SHA256SUMS.txt
```

Both use the .NET Framework 4 `csc.exe` that ships with Windows; nothing else needs to be installed. The version comes from `BuildInfo.Version` in `CrossCrease.cs` (keep [CHANGELOG.md](CHANGELOG.md) in sync). To publish, create GitHub release `v<version>` in `CrossCrease/launcher` and upload the three files from `artifacts\<version>\` unchanged. Mark prereleases as such on GitHub: `releases/latest` ignores them, so testers can use a `feeds.json` entry instead.

Then run `.\publish_to_games.ps1`. It attaches the published launcher ZIP to the latest release of every CrossCrease game project named in `profiles\` (through a `package_feed` on `github.com/CrossCrease/`; partner repositories such as Faceoff's are skipped), also as `crosscrease-launcher-windows-x64.zip`. That fixed name makes `https://github.com/CrossCrease/<game>/releases/latest/download/crosscrease-launcher-windows-x64.zip` a download link that never changes. It replaces older launcher ZIPs there and their lines in that release's `SHA256SUMS.txt`, and leaves the game's own files alone. Game projects run it too, after each game release, so a new game release carries the launcher from the start.

## Profile format

```json
{
  "id": "example",
  "name": "Example Game",
  "system": "PlayStation 4",
  "status": "supported",
  "description": "Short profile description.",
  "package_feed": "https://github.com/CrossCrease/example/releases/latest/download/crosscrease-example-feed.json",
  "packages": ["runtime"],
  "executable": "{package:runtime}\\bin\\emulator.exe",
  "arguments_template": "--game \"{required_file}\"",
  "working_directory": "{data}",
  "required_file_relative": "eboot.bin",
  "search_roots": ["%USERPROFILE%\\Documents\\CrossCrease\\Example", "{launcher}\\games\\example"],
  "minimum_versions": { "runtime": "1.0.0" },
  "settings": [
    { "id": "online_id", "label": "Online ID", "description": "3 to 16 characters.", "pattern": "^[a-zA-Z0-9_-]{3,16}$" }
  ],
  "play_settings": ["online_id"],
  "launch_options": [
    {
      "id": "safe", "label": "Safe mode",
      "arguments_template": "--game \"{required_file}\" --safe"
    }
  ],
  "cover": "covers\\example.png",
  "accent": "#27C9B3"
}
```

- `id` must stay stable. Saved locations, custom covers, downloads, saves and settings are keyed by it.
- `status` is optional. Omit it or use `"supported"` for a launchable profile. `"planned"` keeps the profile (and its `id`, so saved locations and covers carry over) but leaves it out of the library until it becomes supported; then only `id`, `name`, `system`, `description`, and `accent` are needed.
- `system` is shown above the title and sets the platform badge on the generated cover (`PS4`, `PS5`, `PC`, and so on).
- `executable` / `executable_relative`, `required_file` / `required_file_relative` and `working_directory` / `working_directory_relative` describe how to validate and start the game. The `_relative` forms are relative to the game folder (the found or located root).
- `search_roots` are tried automatically, then the user's saved **Locate game** choice. A saved choice that no longer matches the profile is ignored, so changing a profile's layout falls back to discovery.
- `package_feed` (optional) is the feed URL. `packages` lists the package ids that must be installed before **Play** is offered.
- `package_feed_format` (optional) says what `package_feed` points at. Omit it for a CrossCrease feed. `"faceoff_release"` reads a Faceoff `faceoff-release.json` (`tag`, `faceoff_version`, `files` with SHA-256 checksums): it becomes one package with the id `faceoff`, the release ZIP next to that file, installed unchanged. Its size comes from the server, and the release page is the GitHub release of that tag. A launcher that does not know a format says so instead of guessing.
- `runtime_name` (optional) is what the setup steps call the download. Default: "CrossCrease runtime".
- `app_install` (optional) is for a game that runs through a partner's own launcher (NHL 27: Faceoff by Puck Peak). `executable_relative` / `required_file_relative` then name the partner's program (`Faceoff.exe`) and the located folder is the app's folder. **Set up** asks whether the player has the app: **Install <name>** downloads the release named by `feed` (read like `package_feed`, with `feed_format`, for example `"faceoff_release"`), checks its SHA-256 and unpacks it unchanged into a `<name>` folder where the player chooses (`folder` is the suggestion; `free_space_mb` warns when the drive has less free space), then saves that location. **I have <name>: select …** locates an existing install. CrossCrease does not update the app afterwards: it updates itself. `{ "name": "Faceoff", "feed": "https://…/faceoff-release.json", "feed_format": "faceoff_release", "folder": "%USERPROFILE%\\Documents\\CrossCrease\\Faceoff", "description": "…", "free_space_mb": 2048 }`.
- `play_label` (optional) is the text of the main button and the right-click entry, for example "Open Faceoff". Default: "Play".
- `location_title` and `location_description` (optional) rename the **Game files** section of Game settings, for example to "Faceoff".
- `version_file` (optional) shows a version in the selection bar from a JSON file in the located folder: `{ "file": "faceoff.json", "key": "seen_version", "label": "Faceoff" }` shows "Faceoff 0.50.0". Without it, PS4/PS5 games show the title ID and version from `param.sfo`.
- `credits` (optional) names who makes the runtime or launcher and who runs the online service, when that is not (only) CrossCrease: `{ "logo": "nhl27\\crosscrease-x-puckpeak.png", "summary": "…", "lines": [ { "label": "Faceoff", "text": "…", "link": "Faceoff on GitHub", "url": "https://…" } ] }`. The `logo` (relative to the profile file) is drawn after the game's name in the selection bar, as tall as the title, when there is room. `badge` (optional, same rules) is a taller version, for example stacked, drawn in colour on a dark band at the foot of the cover (slightly dimmed while the game is not set up); without it the `logo` is used there. The `logo` also appears, large, with the `summary` and `lines` under **Runtime and online** in **Game settings**. Each line's `url` (https only) becomes a button labelled `link`. With credits, the downloads section is called **Downloads** instead of **CrossCrease downloads**.
- `cover_badge` (optional) is a logo drawn the same way at the foot of the cover for a profile without `credits`, for example the CrossCrease wordmark on NHL 17 (`"nhl17/crosscrease-wordmark.png"`, relative to the profile file).
- `package_install` (optional) lets players install the game from their own package files: `{ "format": "ps4_pkg", "title_ids": ["CUSA04326"], "folder": "%USERPROFILE%\\Documents\\CrossCrease\\NHL 17" }`. `title_ids` limits which games are accepted (empty accepts any); `title_pattern`, a case-insensitive regular expression on the package title (for example `"^NHL\\W*15\\b"`), does the same where the title IDs are not all known; and `folder` is the suggested install location (`{launcher}` and environment variables work). The game is unpacked into `<folder>\<title id>` and its update into `<folder>\<title id>-UPDATE`, and the game's location is saved for the profile.
- `crash_reports` (optional) enables crash reports for the game: `{ "crash_file": "{data}\\user\\log\\crash.txt", "log_files": ["{data}\\user\\log\\shad_log.txt"] }`. `crash_file` is where the game's runtime leaves a few `key=value` lines when it crashes (`kind`, `code`, `address`, `time`, `version`); after the player answered, CrossCrease renames it to `crash.previous.txt`. The last 256 KB of `log_files` (shared between them) can go with a report. Without this field, **Report a problem…** still works, without a log.
- `minimum_versions` (optional) maps a package id to the oldest installed version the profile can start with. An older installed version counts as not installed, so the game shows **Set up** and offers the current download (saves and settings are kept). Use it when a profile starts relying on files that only newer packages contain.
- `launch_options` (optional) add buttons next to Play. Each may list its own `packages` and `settings`, and may override `executable`, `arguments_template` and `working_directory`.
- `settings` (optional) are values asked for once in a small dialog and saved per user. `play_settings` lists the ones **Play** asks for before the first launch; a launch option asks for its own `settings`. `pattern` is a regular expression the value must match; values can never contain quotes. `default` pre-fills the field. `"secret": true` masks the field and stores the value encrypted for the Windows user (DPAPI, `dpapi:` prefix in `settings.json`); a value that cannot be decrypted, for example after copying the file to another PC, counts as missing and is asked for again. A secret value is never put on a command line: `{setting:<id>}` expands to nothing for it, and the launched program receives it in the environment variable `CROSSCREASE_SETTING_<ID>` (the id in upper case, other characters than letters, digits and `_` replaced by `_`; `password` becomes `CROSSCREASE_SETTING_PASSWORD`). Environment variables in a template are expanded before setting values are inserted, so a value containing `%` is passed unchanged.
- `advanced` (optional, on a setting): `true` for a value players rarely change, such as a server address. Game settings shows it under **Advanced**, closed until the player opens it; it is still asked for normally when it is missing.
- `on_change` (optional, on a setting) runs a program when the player changes a saved value, for example to rename an online ID on the server. Saving then shows a dialog with `title`, a primary button `action_label` (with `action_note`) that runs the program, a button `skip_label` (with `skip_note`, default **Just save**) that only saves, and Cancel. Labels and notes may use `{previous}` and `{value}`. `executable` and `arguments_template` work like a launch's, also with `{previous}` and `{value}`; `{setting:<id>}` and secret environment variables see the values being saved. The program runs hidden for at most 60 seconds. Exit code 0 means success and saves; otherwise nothing is saved. Its last line of output is shown to the player either way. It is only offered when the earlier value was valid.
- `toggles` (optional) are per-game on/off choices, shown in **Game settings** and the right-click menu. Each has an `id`, `label`, `description` and `default`. `revision` (optional, default 0) resets everyone's saved choice to `default` once: a saved value only counts if it was saved under the same revision, so raise it when changing a toggle's default for existing players. `arguments_on` / `arguments_off` are appended to the launch command. `launches` lists the launches it applies to (`"play"` is the main Play button; other values are `launch_options` ids). `"requires": "game_update"` only offers the toggle when an update folder (`<game folder>-UPDATE` or `-patch`) exists. NHL 17 uses this for **Start with the game update** (off adds `-BaseOnly`).
- `choices` (optional) are per-game choices between several values, shown as drop-down lists under **Game options** in **Game settings** and as submenus in the right-click menu. Each has an `id`, `label`, `description`, `default` (an option's `value`; the first option if missing) and `options`, a list of `{ "value": …, "label": …, "arguments": … }`, each with an optional `minimum_versions` of its own for an option added later (with an older package that option cannot be picked, is listed with a hint to update, and the default option is used instead); the chosen option's `arguments` are appended to the launch command (keep the default option's empty so older runtimes are not affected). `revision` and `launches` work as for toggles. `minimum_versions` (optional, like the profile's) names the oldest installed package versions that understand the arguments: with an older package the choice is shown disabled with a hint to update, and the default option is used. The choice is saved as `choice:<id>` in the game's `settings.json`. NHL 17 uses this for **Render resolution** (720p, 900p, 1080p, 1440p; 720p needs runtime 0.4.11) and **Frame rate** (60, 120).
- Paths and argument templates support Windows environment variables and these tokens:
  - `{launcher}`: the launcher folder.
  - `{profile}`: the folder of the profile file, for files that come with the profile, such as a start script.
  - `{data}`: the game's per-user data folder.
  - `{package:<id>}`: an installed package's folder. A path that uses a missing package counts as not found.
  - `{setting:<id>}`: a saved setting.
  - In arguments only: `{root}`, `{required_file}` and `{executable_dir}`.
- `cover` is optional and is resolved relative to the profile file. It may also use environment variables or `{launcher}`.
- `cover_download` (optional) names the official cover to download on the player's PC:
  - `{ "source": "wikipedia", "file": "NHL 17 cover art.jpg" }` for an English Wikipedia file
  - `{ "source": "url", "url": "https://…" }` for a direct HTTPS image address

  Cover priority is: the player's own cover, then the downloaded cover, then `cover`, then the generated cover.
- `wallpaper_relative` (optional) lists the game's own wide wallpaper inside the game's folder, relative to its root;
  the first file found is shown large on the right of the spotlight at the top of the library. PS4 profiles use
  `["sce_sys/pic1.png", "sce_sys/pic0.png"]` (the picture the console's home screen shows); NHL 27 uses the game folder
  Faceoff keeps next to `Faceoff.exe` (`PPSA34063-app0/sce_sys/pic1.png`). It is read from the player's own installed
  copy, never downloaded or shipped. Without one (or while the game is not found) the spotlight shows only its colour.
- Covers are sorted by name in natural order (NHL 15, NHL 16, … NHL 27).

Use **Import game profile…** (profile menu at the top right) to copy another JSON profile into the launcher, or place JSON files directly in the `profiles` folder and press **F5**.

## Troubleshooting

- **"This package is encrypted for a PlayStation 4 console":** the `.pkg` comes from the PlayStation Store and only works on the console it was bought for. Use a package made from your own game for PC or homebrew use.
- **"Not enough space" when installing from .pkg:** the unpacked game needs about as much space as the `.pkg` files. Choose a folder on another drive, or free up space.
- **"No download has been published for this game yet":** the game project has no release with a feed yet. Developers can test with a local feed (see above).
- **"Could not reach the download server":** check your internet connection, then press **F5**. Already-installed games still start.
- **"Failed its integrity check":** the download was damaged or changed. Nothing was installed; try again.
- **A game still says Set up:** select it and press the button in the bar. It names the step that is missing (your game files or the runtime download).
- **The game starts without its update:** the update must sit next to the base game folder, with the same name plus `-UPDATE`, and **Start with the game update** must be on in **Game settings** (NHL 17 starts the base game by default).
- **NHL 17 does not start, or a window flashes and nothing happens:** every **Play** writes `%LOCALAPPDATA%\CrossCrease\games\nhl17\logs\online-<date-time>\launch.log`, and a start that fails also shows a message. If no new `online-…` folder appears, the start program did not run: update the launcher and press **Set up** to get the current runtime. The emulator's own log is `games\nhl17\user\log\shad_log.txt`. Under Linux with Proton or Wine these folders are inside the prefix, for example `…/pfx/drive_c/users/steamuser/AppData/Local/CrossCrease/`; for Proton's own log, set the launch option `PROTON_LOG=1 %command%` (it writes `~/steam-<appid>.log`).
- **A custom cover does not appear:** make sure it is a PNG, JPG, or BMP file, then press **F5**.
- **No covers appear:** check that `profiles\*.json` sits next to `CrossCrease.exe` and contains valid JSON.

## Attribution

Installing from `.pkg` files uses CrossCrease's own C# reader for the PS4 package (PKG) and PlayStation file system (PFS/PFSC) formats. It follows the publicly documented formats and the behaviour of earlier shadPS4 releases (GPL-2.0-or-later). The two RSA keysets in `Ps4Package.cs` are the publicly known "fake PKG" keysets that open-source PS4 tools such as LibOrbisPkg and shadPS4 (up to 0.6.0) also publish. They only open packages built with them. CrossCrease contains no console keys or game keys.
