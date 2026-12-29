# Changelog

All notable changes to the CrossCrease launcher are documented here. The launcher uses [semantic versioning](https://semver.org/). The version source of truth is `BuildInfo.Version` in `CrossCrease.cs`.

## Unreleased

- Shortened the confirmation after installing an automatically enabled game update.

- NHL 17 US 01.08 can be downloaded from the launcher. EU players can keep their existing game version without installing the US patch.

- Recorded the NHL 17 simulated EU startup checks and the separate title ID the game supplies to network services.

- Documented how to compare NHL 17 base data across regions and why the launcher still requires matching regional updates.

- Automatic GoFile checks now compare changes with the regional game catalog and group numbered package parts. Operators can review the saved inventory offline.

- Added a read-only GoFile scan for operators to find new and changed package files between checks.

- Expand or collapse each official game patch in the update dialog. The newest upcoming version opens first, and the update buttons stay visible while you scroll.

- Expand individual versions under Official patch notes in Game settings. The newest installed entry opens automatically. CrossCrease changes are listed separately under Runtime notes.

- Reread installed game updates under Game settings → Official patch notes. The settings menu adapts to shorter windows so every page stays accessible.

- Game updates now show a scrollable history of all available PS4 patch notes since your installed version, newest first.

- NHL 17 and NHL 20 show PS4 patch notes and a link to the matching ORBISPatches page before the download begins.

- The library now shows the required game version from the launcher profile even when the website describes an older release.

- NHL 20 (CUSA15447) requires 01.20 and enables it automatically. The launcher warns that online play is unsupported and hides resolution options that only work on 01.00.

- Added reusable encrypted GoFile credentials and a read-only package inventory for Windows operators.

- NHL 17 requires 01.08 and uses it automatically on Play and shortcuts, including for players who previously disabled updates.

- Added a private game update endpoint with automatic GoFile link generation and renewal, plus an isolated launcher build for testing it over SSH.
- Optional game updates appear in the library and Downloads alongside runtime updates, with the same Update only dialog and progress display.

- Added an in-launcher game update preview for NHL 17 US 01.08 with download progress, cancellation and package verification. The live GoFile transfer passed an isolated installation test. Public delivery is pending.

- Local .pkg installation now accepts only the base game. Existing update folders remain available. CrossCrease game update downloads are still in development.

- Documented the available NHL 17 US delta sequence from 01.06 to 01.08 and the missing route from the base game.

- Confirmed from NHL 17 US package metadata that the 01.08 delta targets 01.07, excluding a direct upgrade from 01.00.

- Recorded the separate NHL 17 US 01.08 Delta PKG test and the launcher's rejection before base version checks.

- Documented why the official NHL 17 US 01.08 update fails the launcher’s package check even after both pieces are joined.

- The tray icon's menu opens with the first right-click.

- Starting CrossCrease while it is already running, also in the tray, brings the open launcher back instead of starting a second one. Game shortcuts use the running launcher too.

- After a launcher update the old version really quits instead of staying in the tray.

## 0.23.0 - Display mode and voice chat choice

- NHL 17 and NHL 20 start in borderless fullscreen. **Display mode** under Game options also offers a window. It needs NHL 17 runtime 0.4.26 or NHL 20 runtime 0.2.20.

- NHL 17 has a **Voice chat** choice under Game options: hear others with your microphone off (default), hear and talk, or off. It needs NHL 17 runtime 0.4.23.

Prepared for later. These appear once crosscrease.com provides the videos and player stats:

- Play newly delivered live goal videos even when rendering took longer than a minute.

- Play newly available goal clips beside or below the live rink, with muted auto-play, early close and replay controls.

- Expand a player in Game stats for individual skater and goalie totals, including shots, plus/minus and saves.

- Watch available goal videos from the replay controls in the launcher.

- Game stats lists goals, assists and points for players who scored or assisted when the game reported them.

## 0.22.0 - Optional PC hardware reports

- You can now share your CPU model, primary display GPU and installed RAM to help diagnose issues. Choose **Share PC hardware** in the profile menu to change your decision.

## 0.21.1 - Second .pkg install fix, support button

- A heart in the top bar opens the CrossCrease donation page in your browser. Point at it to see what donations pay for.

- Fixed an error ("Cannot access a disposed object: FlatButton") when installing from `.pkg` files a second time without restarting the launcher, for example when adding the game update after the game.

## 0.21.0 - Crash report logs, NHL 17 options, two games at once

- NHL 17 and NHL 20 can run at the same time. Starting the same runtime twice is still blocked.

- Runtime updates leave the game closed, even when requested through a desktop shortcut. Select **Play** when ready.

- Reports filter personal filesystem paths from attached logs, including logs from older runtimes.

- Reports for NHL 17 and NHL 20 use the most recent runtime log, including older installations, and keep the CPU and GPU header when trimming long logs.

- NHL 17 game settings now offer experimental 120 fps late frame recovery, image filtering, low-latency frame delivery and a local timing log with runtime 0.4.20 or newer.

## 0.20.2 - Runtime prerelease selector

- In Game settings > Downloads, choose a runtime prerelease from the dropdown and select **Install selected**. You can switch between test builds, refresh the list or return to stable.
- Open a local runtime feed from a trusted source to try an unpublished build. Normal update checks continue to follow stable releases.

## 0.20.1 - Frame rate setting for NHL 20

- Choose 60 or 120 fps in NHL 20 game settings with runtime 0.2.3 or newer. The default is 60 fps. Try 120 fps offline on a fast PC with a 120 Hz or faster display.

## 0.20.0 - Runtime prereleases, replays and friends list improvements

- Try a newer runtime prerelease from Game settings > Downloads and switch back to stable for that game. Stable remains the default.

- Live games and replays share the white ice and faceoff markings from CrossCrease Matches.

- **The window can no longer get so narrow that buttons disappear.** Its smallest width now follows what the game's
  buttons (Play or Update and play, Look for a match, Game settings) and the top bar's tabs need, plus the friends list
  when it is open; opening the friends list in a narrow window widens it as far as needed (never past the screen).
- **Friends list order:** Looking for a match, Friend requests, Friends online, Online now (the
  other players online), then Offline, in
  alphabetical order with friends sorted in and the friends icon after their names. The separate Friends offline and All players groups are
  gone. Not on CrossCreaseNet yet comes next, then Requests sent.
- **Last seen in the whole friends list:** every offline player shows when they were last on and their last game
  ("NHL 17 · last on 2 h ago"), as players who are not on CrossCreaseNet yet already did; also in requests, search
  results, the chat's title and the profile card. Times come from the game servers' player lists; with an ID service
  that sends `lastSeen`, time spent only in the launcher counts too.
- **Watch replays of finished games.** Results on the Online page whose game has a saved rink get a Watch replay
  button, as on crosscrease.com: the whole game from above with score, clock, goals and team stats as they were at
  that moment, play and pause, speed 1x to 8x, a position bar to drag, and a button per goal that starts just
  before it. The replay (about 150 KB a game) is downloaded when it is opened.

## 0.19.0 — Chat, looking for a match and the tray

- **Chat with players who are not friends.** Click anyone on CrossCreaseNet in the friends list (or choose Send a
  message in their menu) to write to them; chats with players who are not friends appear under Messages near the top,
  with unread counts and notices like friends' messages. New setting in the CrossCreaseNet window: "Players who are not
  my friends can message me" (on by default; off, only friends and players you wrote to first can). A player who has
  it off shows "only takes messages from friends" and the message box stays locked. Needs the ID service with
  `chat_settings` (crosscrease-id, CHAT.md); with an older service chat stays friends only.
- **What's new, per game:** a new page in Game settings lists what each release of the game's runtime changed, with
  the installed version marked; open it from the link beside the version under the game's title or from the
  right-click menu. NHL 17 and NHL 20 use the notes in their download feeds; NHL 27 reads Faceoff's GitHub releases.
  New profile field `changelog_url`.
- **Looking for a match** (Online Versus): Look for a match beside Play, in the friends list and in the tray menu; posts
  of players who have the same game at the top of the friends list with a play button to ask them; accept or decline
  answers in the list; a started match offers to start the game. Notices for new posts (from everyone, friends only or
  off), answers and accepted matches. The launcher tells CrossCreaseNet which games it has installed and their versions.
  Needs the CrossCrease ID service with `look` (crosscrease-id, LOOKING-FOR-MATCH.md).
- **Keep running in the tray.** The first close asks: keep CrossCrease in the tray (messages and match notices keep
  coming) or quit; changeable under When I close the window in the menu under your name. Tray menu: Open, Look for a
  match, Do not disturb, Quit. Chat notifications now go through the same tray icon.
- **Chat with friends in the launcher.** Click a friend in the friends list to open your conversation: send and read
  messages from the launcher to a friend in the launcher or in any CrossCrease game (the games' F3 panel shows the same
  messages), and the other way round. Unread counts on each friend and on the friends button, a notice in the window
  for new messages, and a Windows notification with a flashing taskbar button while the launcher is minimised or behind
  another window. Uses the ID service's existing `send` and `state` (no server change). Design:
  `crosscrease-id/CHAT.md`, phase 1.
- **Friends list order:** friends online first, then everyone else who is online, then friends who are offline, then
  the other players (on CrossCreaseNet first, then those not on it yet). "Offline" is now called "Friends offline".
- **Each game's own wallpaper in the spotlight.** The art on the right of the spotlight at the top of the library is
  now the game's own wide wallpaper (the picture the PlayStation home screen shows, `sce_sys/pic1.png`), read from
  your installed copy, instead of the cover a second time. New profile field `wallpaper_relative`; NHL 17, NHL 20
  and NHL 27 (the game folder Faceoff keeps) have it. A game that is not found shows only its colour. The picture
  covers at least 62 % of the spotlight's width, also when the spotlight is short (no results under the title).
- **Fixed:** clicking a game in the library (for example one under Set up to play) no longer scrolls the page down;
  the page stays where it is. The arrow keys still scroll to the selected game.
- **Fixed:** making the window wider left a black block at the top of the library (the spotlight kept its picture
  from the old width).

## 0.18.3 — NHL 20 on the Online, Players and Leaderboards pages

- **NHL 20 online, in the launcher:** the Online page shows the NHL 20 server, its games and the players looking
  for a game, with **Watch live rink** for NHL 20 matches: the puck, both goalies and the skaters, the clock and
  the team stats the game reports (shots, hits, blocked shots, faceoffs). The Players page has NHL 20 player
  profiles, and Leaderboards shows NHL 20's totals and its Online Versus rating leaderboard and top lists.
- **Online Versus rating without ranks:** NHL 20 rates Online Versus games but has no rank ladder. Its
  leaderboard is a **Rating leaderboard** (no Rank column, sorted by rating), with a short note on how the rating
  works; a player's profile shows a **Rating** tile (with their best) instead of a rank, and player lists and the
  friends hover card show "rating 1016". For a game with a rank ladder the points a win is worth now come from that
  game's own ladder.
- Games are listed in name order, numbers compared as numbers (NHL 17, NHL 20, NHL 27), on the Online, Players and
  Leaderboards pages, in the friends hover card and in a friend's menu, whatever order the website sends.
- Much shorter README. Build, release, profile and feed format reference moved to `DEVELOPERS.md`, which the
  package now includes.

## 0.18.2 — NHL 20 resolution choice

- **NHL 20: Render resolution** in Game settings: 720p for slower graphics cards, 900p (the game's own), 1080p
  or 1440p. Needs NHL 20 runtime 0.1.1; with 0.1.0 the choice is shown disabled with a hint to update.
  NHL 20 has no frame rate choice: at 120 fps its game clock runs too slow.

## 0.18.1 — NHL 20 online play

- **NHL 20 gets its own runtime and online play.** The NHL 20 profile now installs the CrossCrease NHL 20 runtime
  from `CrossCrease/nhl20` (package `nhl20-runtime`, needs 0.1.0) instead of the NHL 17 runtime, and **Play** starts
  the base game (1.00) on the CrossCrease NHL 20 server through `tools\crosscrease-nhl20.exe`, with Online ID,
  Password and Server settings like NHL 17 and "Start with the game update" (off by default; online needs 1.00).
  The package has its own id because the NHL 17 runtime (0.4.x) that NHL 20 used until now would count as newer
  than NHL 20's 0.1.0; that old download is no longer used for NHL 20. Tested with a local feed: Download runtime
  installed 0.1.0 next to an old 0.4.17, and Play signed in to a local NHL 20 server.

## 0.18.0 — Friends, Players and Leaderboards

The friends list moves into the launcher, beside new Online, Players and Leaderboards pages and a calmer library.

- **Smoother everywhere:** animations (library scrolling, the lift of a cover, the colour change between games) now
  run in step with the display, one step per screen refresh, instead of on a timer that ran out of step with it.
  The Online, Players and Leaderboards pages scroll smoothly (wheel, Page Up/Down, arrows, Home/End): a page keeps
  its picture and, while scrolling, draws only the strip that comes into view (1–2 ms a frame instead of 10–17 ms).
  Switching games no longer redraws the whole spotlight: each game's blurred backdrop, art and cover are made once
  (ahead of time, shortly after start) and reused, and hovering a scoreboard row only draws its highlight. Pages
  share their fonts and keep parsed times, and player avatars are drawn once. The pages glide exactly like the library
  (same spring, same distance per wheel notch), and the Online page's live dots and rinks wait while it glides, so
  they no longer make a scroll frame redraw the whole page. Pages no longer flash dark for a frame while scrolling, and
  switching tabs shows the new page in one piece instead of a dark frame first.
- Switching between a game with an online server and one without no longer jumps: the spotlight's height
  glides to the new game's, and the covers below move with it. The first row of covers always stays in view:
  the "On the server" scoreboard shows only as many rows as fit, and when none fit, one line under the
  description shows the players online and the latest game.
- The friends list also shows the players of the CrossCrease game servers who have not joined CrossCreaseNet
  yet ("Not on CrossCreaseNet yet"): online first, with their game and when they were last on. Their stats open
  from the list; they can be added as friends once they join. Only accounts linked to a CrossCreaseNet ID count as
  joined (the ID service lists them all), never a matching name.
- **Full description in the spotlight:** the game's description is never cut short; the spotlight grows to fit it.
  No more hover tooltips on the description or on the scoreboard rows.
- **Library scrolls as one page:** the selected game's spotlight and its scoreboard scroll together with the covers,
  with one scrollbar from the top.
- **Game stats on the Online page:** every finished game with saved stats has a **Game stats** button under
  Latest results that opens its team stats and goals, as on crosscrease.com; the Players page's games have the same
  button instead of a small arrow.
- **Rank leaderboard:** the rank bar on the Leaderboards page is now a regular table of every player who has played a
  Competitive game, highest rating first (rank, rating, best, games, record, goals, streak; any column sorts);
  players still in their placement games show "Unranked".
- **Players page (was Stats), calmer:** the tabs sit in the middle of the top bar and Stats is now called
  **Players**. Each stats section shows one row of tiles with the rest under **More stats**; the latest games show
  the opponent's name with the two teams under it, five at first, and a click on the row opens its team stats (no
  more **All stats** buttons). The player list no longer says "0 games".
- **Library spotlight:** the selected game fills the top of the library: a large cover, system and season, the
  website's word for how far it is ("Playable"), its state and version, a larger Play button and Game settings,
  and the website's description, with the game's art soft on the right. Games with a CrossCrease server show a
  short scoreboard under it, **On the server**: how many players are online, then one line a game, live games first
  and then the latest results, with the players either side of the score (the teams they play as on hover), mode
  and time; a click opens the Online page.
- **Library shelves:** covers sit on two shelves, Ready to play and Set up to play. A filter (All, Ready to play,
  Needs setup) appears once the library has more than six games.
- **Friends online count:** when friends are online, the friends button shows a green dot and how many.
- **Friends list open at every start:** closing it lasts until the launcher closes.
- **Game settings, calmer:** the long single page is now short pages with a menu on the left (Play, Player, Game files,
  Downloads, Cover & shortcut, Help). Each menu entry shows where things stand ("900p · 60 fps", "Up to date") with an
  amber dot when something needs you, and the window opens on that page (game not found, download needed) or else on
  Play. Options sit on one row each; their explanations open from a small ⓘ. A setting a game marks `advanced` (NHL 17's
  server address) sits under **Advanced**. A settings button now appears on a cover when you point at it.
- **Friends list** on the right of the window: your CrossCreaseNet friends with the game and place each one is in (or
  "In the launcher"), friend requests with accept and decline, **Online now** (everyone else in a game or the launcher)
  and **All players** (every registered player), each with one click to add. Add a friend by name; right-click to remove,
  cancel or block. **Friends** in the top bar shows or hides it and counts open requests. Friends see you as "In the
  launcher" while it is open.
- **Cleaner top bar**: **Library**, **Online** and **Stats** tabs next to the logo; your name (or **Join
  CrossCreaseNet**) and the friends icon on the right, with a badge for open friend requests. Import profile, Refresh
  and Profiles folder moved into the profile menu (**Reload games** is still F5).
- **Online page**: game servers, games being played, players looking for a game and the latest results, live from
  crosscrease.com, with the **live rink** (skaters, puck, clock, goals, team stats) for games that send positions.
- **Leaderboards page** per game: all-time totals, the Online Versus rank leaderboard (ranked players by rating),
  leader cards, club hockey and Online Team Play leaders, most active and newest players, and full tables that sort by
  any column. Synced with crosscrease.com's Leaderboards page; a click on a player opens their stats.
- **Profile cards** in the friends list: rest the pointer on a player to see the full status line, their name and
  short stats in each game, and whether you are friends.
- **Stats** opens on your own profile, with you first in the player list. **Latest games** shows every game
  (**Show all N games**), and **All stats** on a game opens its team stats and goals as on crosscrease.com.
- The **Join CrossCreaseNet** button no longer draws its CC mark over the first letter.
- **Watch live rink** opens a game's rink on the Online page (with a red live dot); the rink no longer opens by itself.
- **Stats page**: every player's stats per game, synced with crosscrease.com's Players page: Online Versus rank and
  record, goals, shutouts, streak and team stats, club hockey and Online Team Play leaderboards, latest games. **My
  stats** in the profile menu, **View … stats** on any friend or player.

## 0.17.0 — CrossCreaseNet

The first full release since 0.14.0: it also brings everything from the 0.15.0 to 0.16.0 pre-releases below,
including NHL 20 early support.

- **Join CrossCreaseNet** in the top bar: one CrossCrease ID for friends, chat and where friends are playing in NHL 17,
  NHL 20 and NHL 27, the same as in every game's friends panel (F3). Games on this PC use the ID on their own.
  - **Join** in one click: choose a CrossCrease name (3 to 16 letters, numbers, - or _, starting with a letter), no
    password. Or **Join with Discord**: the browser does the Discord part, then you choose your name.
  - **Sign in** on another PC with a one-time sign-in code, with **Sign in with Discord**, or with name and password.
  - The signed-in view makes sign-in codes, adds or changes the password, and connects or disconnects Discord.
    Signing out removes this PC's sign-in from the service.
  - Talks only to the CrossCrease ID service at `https://net.crosscrease.com/v1`, over HTTPS; every signed request
    carries a random request id, so a copied request is refused.
  - Sign-in buttons carry the CrossCrease CC mark, the Discord buttons Discord's logo, drawn as vectors so they stay
    sharp at every display scale.

## 0.16.0 — NHL 20 early support (pre-release)

- **NHL 20 replaces NHL 15 as the next game in the library, with early support:** its cover carries the CrossCrease logo, **Set up** installs NHL 20 from your own PS4 .pkg files, and **Play** starts it offline in the CrossCrease runtime. NHL 20 is new to CrossCrease and may not run properly yet.
- NHL 15 is hidden again ("planned"), like the other games that are not supported yet. Its saved location stays, so it carries over when it returns.

## 0.15.1 — NHL 15 Play fix (pre-release)

- NHL 15: **Play** now finds the emulator inside the CrossCrease runtime (`runtime\shadPS4.exe`). In 0.15.0 it looked in the wrong folder and could not start the game.

## 0.15.0 — NHL 15 early support (pre-release)

- **NHL 15 is back in the library, with early support:** its cover carries the CrossCrease logo, **Set up** installs NHL 15 from your own PS4 .pkg files, and **Play** starts it offline in the CrossCrease runtime. NHL 15 is new to CrossCrease and may not run properly yet. Profiles: `package_install.title_pattern` accepts packages by their title.
- The library shows only games you can play with CrossCrease (or set up for it). The greyed-out "Coming soon" covers for NHL 16 and 18–26 are hidden until those games are supported; their profiles stay in place, so saved locations and covers carry over when they return.
- A more compact window: the launcher opens only as large as the library needs (with two games, about 1100×565 instead of 1240×820, so status lines such as an update still fit; it can still be resized), with tighter spacing in the top bar, selection bar and library.
- In a narrow window the top bar hides **Profiles folder**, then **Import profile**, instead of drawing its buttons over the CrossCrease logo.
- The NHL 17 cover shows the CrossCrease logo at its foot, like the CrossCrease × Puck Peak logo on NHL 27. Profiles: new optional `cover_badge`.

## 0.14.0 — NHL 27 through Faceoff

- **NHL 27 through Faceoff**, Puck Peak's NHL 27 launcher, whose Multiplayer tab plays online on the CrossCrease server. The NHL 27 cover finds an existing Faceoff, or **Set up** installs the latest official release unchanged from Puck Peak's GitHub releases (checked against its SHA-256) into a folder the player chooses. **Open Faceoff** starts Faceoff exactly as Puck Peak ships it; Faceoff then updates itself and keeps its own saves, settings and online ID. The selection bar shows the Faceoff version.
- A prominent CrossCrease × Puck Peak logo: stacked, in colour, at the foot of the NHL 27 cover (profile `credits.badge`), title-sized in the selection bar, and a new **Runtime and online** section in Game settings, show who makes what: Faceoff is Puck Peak's, the online service is CrossCrease's, built together.
- Profiles: `app_install` (a partner's app downloaded once, then self-updating), `play_label`, `location_title` / `location_description`, `version_file`, `credits` (logo, summary, lines with links), `package_feed_format` (`"faceoff_release"` reads Faceoff's `faceoff-release.json`), `runtime_name` and the `{profile}` path token.
- Game settings: the note that the base game is enough to play now appears only for games where the update is optional.
- Release tooling: `publish_to_games.ps1` only uploads to CrossCrease repositories, never to a partner's.

## 0.13.1 — Update and play button

- **Update and play:** when an update is out, the main button now reads **Update and play (size)** instead of **Play**, the separate **Update** button is gone, and covers say **Update required**. 0.13.0 already required the update when Play was pressed, but the screen still looked as if the old version could be played. The right-click menu says **Update and play** too. Without a connection, or with a launcher too old for the release, the button stays **Play** as before.

## 0.13.0 — Update required to play

- **Update required to play:** when a game's files have a newer release, **Play** (and a desktop shortcut) now requires the update: the prompt offers **Update and play** or **Cancel**; **Play without updating** is gone. Crash reports from outdated runtimes kept repeating problems that newer releases already fix. When the update check cannot run (no connection, feed unavailable), or the launcher is too old to install the update, the game still starts as before.

## 0.12.0 — Update before playing

- **Update before playing:** when a game's files have a newer release, **Play** (and a desktop shortcut) first asks whether to update. The prompt shows what the newer releases fix and add (from the feed's new `changes` list; older feeds show a link to the release notes). **Update and play** installs the update and starts the game; **Play without updating** starts the installed version and is not asked again until the launcher restarts. A shortcut waits up to 6 seconds for the update check, then starts the game as before.
- Release tooling: `publish_to_games.ps1` attaches the published launcher ZIP to the latest release of every game project in `profiles\` (also under the fixed name `crosscrease-launcher-windows-x64.zip`), so players can get the launcher from a game's release page.

## 0.11.0 — 720p render resolution

### Added
- NHL 17: **Render resolution** now offers **720p** (1280x720) for slower graphics cards: about a third fewer pixels to draw than the game's own 900p. It needs NHL 17 runtime 0.4.11 or newer; with an older runtime it is listed with a hint to update and cannot be picked.
- Profiles: a choice's options can name their own `minimum_versions`, so an option can be added later without disabling the whole choice for players with an older package. If the saved option needs a newer package than the one installed, the default option is used.

## 0.10.0 — Resolution and frame rate options

### Added
- Game options: profiles can offer choices between several values (`choices`), shown as drop-down lists under **Game options** in **Game settings** and in the right-click menu. NHL 17 offers **Render resolution** (900p original, 1080p, 1440p) and **Frame rate** (60 original, 120; offline games only, online matches stay near 60). Both need NHL 17 runtime 0.4.9 or newer; with an older runtime they are shown disabled and the game starts as before.

### Fixed
- Game settings keeps its scroll position when a setting changes; before, it could jump back to the top.

## 0.9.1 — NHL 17 on Linux (Proton/Wine)

### Fixed
- NHL 17 under Linux (Proton or Wine): **Play** and renaming an online ID ran Windows PowerShell, which Proton and Wine do not provide, so a window flashed and the game never started. The NHL 17 profile now runs the runtime's own `tools\crosscrease-nhl17.exe` and needs NHL 17 runtime 0.4.6 or newer; older runtimes show **Set up** and offer the download.

### Changed
- NHL 17: a start that fails shows a message naming its `launch.log` (before, the hidden PowerShell window swallowed it). The README's troubleshooting lists where the launch and emulator logs are, also inside a Proton prefix.
- Repository: the CrossCrease CC logo heads the README (`assets/crosscrease-cc-logo.png`), and `assets/social-preview.png` (1280 × 640) is the repository's social preview image. Neither is part of the release package.

## 0.9.0 — Crash and problem reports

### Added
- Crash reports: when a game crashed, CrossCrease offers to send a crash report the next time it opens, when you come back to it, or before the next **Play**. You can add what you were doing, leave out the game log, share your online ID or not, and see the whole report with **Show what will be sent**. Nothing is sent unless you choose **Send report**.
- **Report a problem…** in the cover's right-click menu and in **Game settings** sends a short report with your description.
- Reports go to the CrossCrease website (crosscrease.com), where only the CrossCrease team reads them; they are deleted after 90 days. Passwords, tokens, e-mail addresses, your Windows user name and (unless you share it) your online ID are removed before sending.
- Profile field `crash_reports` (`crash_file`, `log_files`). NHL 17 uses it; it needs NHL 17 runtime 0.4.4 or newer for crashes the emulator catches itself.

## 0.8.0 — NHL 17 starts the base game

### Changed
- NHL 17: **Play** starts the base game (1.00) by default, even when an update is installed, so players meet each other online regardless of whether they have update 1.08. Everyone is switched once, including players who chose the update before; turn **Start with the game update** back on in **Game settings** to keep playing 1.08 (update players only meet other update players). CrossCrease keeps a copy of your saves before it starts the base game.

### Added
- Game shortcuts with the game's cover as their icon, on the desktop and/or in the Start menu (`Start Menu\Programs\CrossCrease`). CrossCrease offers one when a game becomes ready to play: after installing it from .pkg files, after selecting its `eboot.bin` or folder, or when setup finishes downloading. **Create shortcut…** in the cover's right-click menu and in **Game settings** makes or updates one at any time. A shortcut runs `CrossCrease.exe --play <game id>`, which starts the game like **Play** and closes CrossCrease again; if the game cannot start yet, CrossCrease opens with that game selected. When the cover changes, the shortcuts CrossCrease made get the new icon.
- Profile toggle field `revision`: raising it resets every player's saved choice for that toggle to its `default` once.

## 0.7.2 — CrossCrease logo

### Changed
- New launcher icon: the CrossCrease "CC" logo (`assets/crosscrease.ico`, 16–256 px), trimmed so the letters fill the icon from edge to edge. `CrossCrease.exe`, the main window, the taskbar and the launcher's dialogs all use it.
- The top bar shows the white CrossCrease wordmark, the same one as on crosscrease.com, embedded in `CrossCrease.exe` (source: `assets/crosscrease-wordmark.png`). The colours still follow the selected cover.

## 0.7.1 — NHL 17 base game online

### Changed
- NHL 17: the base game (1.00, **Start with the game update** turned off) now plays online instead of offline. Base-game players are matched only with other base-game players. Before starting the base game, CrossCrease keeps a copy of your saves, because the base game cannot load a profile saved with the update. The profile requires NHL 17 runtime 0.4.0, which the launcher installs before the next **Play**.

## 0.7.0 — Online passwords

### Added
- NHL 17 asks for a **Password** together with your online ID. The CrossCrease server makes it your online ID's password the first time you sign in with it, so nobody else can play under your name or use your HUT team and stats. **Player settings** changes only what the launcher sends; the server keeps the first password. If you forget it, ask the server operator to reset it.
- Profile setting field `secret`: masked input, stored encrypted for the Windows user (DPAPI) in the game's `settings.json`, and passed to the game in the environment variable `CROSSCREASE_SETTING_<ID>`, never on its command line. Settings boxes carry their label as accessible name, so accessibility tools no longer read a masked box's contents as its name.
- Changing your online ID in **Player settings** asks whether to **rename** your account on the server (HUT team, stats, friends and password are kept; once a week) or to **just switch** to another online ID. Needs NHL 17 runtime 0.3.0 and a CrossCrease server with renaming.
- Profile setting field `on_change`: a program the launcher runs, after asking, when a saved value changes. Its result decides whether the value is saved.

### Changed
- NHL 17 needs runtime 0.3.0 or newer, which passes the password to the server.
- Environment variables in a profile's `arguments_template` are expanded before setting values are inserted. A setting value containing `%` is no longer changed.

## 0.6.0 — One Play button, install from .pkg

### Changed
- NHL 17 has a single **Play** button. It connects to the CrossCrease server and asks once for your online ID (and server, which can stay `default`). **Play online** is gone. With **Start with the game update** turned off, the base game starts offline.
- NHL 17 needs runtime 0.2.0 or newer, which includes the online connection files. Older runtimes show **Set up** with a runtime download; saves and settings are kept. A previously downloaded separate online package is no longer used and is removed with **Remove downloaded files…**.

### Added
- **Install from .pkg files**: Set up asks how you have the game. Choose the game's PS4 `.pkg` (and the update's, if you have it), and CrossCrease checks it, shows the space needed and free, and unpacks it into `Documents\CrossCrease\<game>\` or a folder you choose, with progress and **Cancel**. Also in Game settings and the right-click menu, for example to add an update later. Works with PC/homebrew ("fake") packages; Store packages, add-ons and delta updates are explained and refused. The `.pkg` files are never changed.
- Profile field `package_install` (`format`, `title_ids`, `folder`). NHL 17 accepts CUSA04326 and CUSA04330.
- Profile field `play_settings`: settings **Play** asks for once before the first launch.
- Profile field `minimum_versions`: the oldest installed package version a profile can start with. Older versions count as not installed, and rollback is not offered to them.

## 0.5.1

### Added
- **Roll back to x.y.z** in Game settings → CrossCrease downloads switches a package back to the version kept on disk. The newer version stays installed, so the update offered afterwards is applied instantly, without downloading again.

### Fixed
- The launcher repairs `installed.json` when it no longer matches the version folders (for example after a folder was deleted by hand). It falls back to the kept previous version or the newest remaining one, instead of asking to set the game up again.
- Install-state changes from download threads and the window can no longer interleave.

## 0.5.0 — Game-first setup

### Added
- **Set up** state for supported games that are not ready yet. It replaces "Download needed" and "Not found". The selection bar lists the two steps (your game files, then the CrossCrease runtime). **Set up NHL 17** asks for `eboot.bin` and then downloads the runtime straight away; a step that is already done is skipped.
- Per-game toggles (`toggles` in profiles). NHL 17's **Start with the game update** chooses between the update and the base game for Play. It is in Game settings and the right-click menu, and is only offered when an update is present.

### Changed
- Game updates are optional and shown as information: "version 01.08 (update)", "base game 01.00", or "base game 01.00 (update 01.08 turned off)". A missing update is no longer highlighted as a problem.

## 0.4.1

### Changed
- NHL 24 now shows as "Coming soon". Its old profile expected a self-built NHL 24 setup that is not available to players, so it always showed "Not found". It returns as a supported game once an NHL 24 runtime is published. The profile id is unchanged, so saved locations, covers and settings carry over.

## 0.4.0 — Downloads and updates

### Added
- In-launcher downloads: games whose profile has a `package_feed` show **Download** with the size. Packages are verified with SHA-256, installed per user under `%LOCALAPPDATA%\CrossCrease\games\<id>\packages\`, and kept separate from saves and settings.
- Launcher self-update: **Update launcher to x.y.z** downloads the release, verifies it, swaps it in (imported profiles are kept), and restarts.
- Update checks at startup and on Refresh for every game feed and for the launcher itself. Covers show "Update available", the selection bar offers **Update**, and the top bar offers a newer launcher. The previous package version is kept for rollback.
- Extra launch options (for example **Play online**) with their own packages, plus per-game settings asked for once in a small dialog (**Game settings…** in the right-click menu).
- Right-click actions: Check for updates, Open data folder, Remove downloaded files (keeps saves).
- New profile fields `package_feed`, `packages`, `launch_options`, `settings`, and path tokens `{data}`, `{package:<id>}`, `{setting:<id>}`.
- `package.ps1` builds the launcher release ZIP, its feed and checksums.
- `feeds.json` override for testing local feeds; `CROSSCREASE_DATA_DIRECTORY` for automated tests.
- Automatic official covers: profiles name a cover source (`cover_download`), and the launcher downloads it on the player's PC into `%LOCALAPPDATA%\CrossCrease\covers\downloaded\`. Downloads are rate-limited and checked against a SHA-1 checksum, and covers are checked at most daily. The player's own cover always wins. All NHL profiles use their Wikipedia article's cover. Turn it off with `"download_covers": false` in `launcher.json`.
- **Game settings** window per game, opened from a button that is always next to Play and from the top of the right-click menu. It brings together game files, CrossCrease downloads and updates, player settings (online ID, server) and the cover.
- Per-game **Game files** choice: select the game's `eboot.bin` directly or a game folder (searched up to three levels deep), or go back to automatic detection. Picking an update folder resolves to the base game next to it.
- The selection bar shows the detected PS4 title ID and version from `param.sfo`, and whether an update (`<game folder>-UPDATE` / `-patch`) was found.

### Changed
- The NHL 17 profile now uses the downloadable CrossCrease NHL 17 runtime and your own game folder (the folder with `eboot.bin`) instead of the developer workspace layout. It adds **Play online**.
- A saved game location is used only while it still matches the profile.

### Compatibility
- Profiles without the new fields behave as before.
- NHL 17 saves from the developer workspace (`nhl17\runtime\user`) are not moved automatically. Copy its `home\` folder into `%LOCALAPPDATA%\CrossCrease\games\nhl17\user\` to keep them.

## 0.3.0 — Fluid library

### Added
- Planned profile for NHL 27 (PlayStation 5).
- Hovered covers lift with a soft drop shadow and a glow in the cover's own colour.
- Smooth, eased mouse-wheel and keyboard scrolling in the library.

### Changed
- Hover, scroll and theme animations are time-based and run at a steady high frame rate. Springs keep their momentum when the pointer moves between covers, so animations never jump.
- Library repaints only the cards that change. Card artwork is composited once and cached, and per-frame paint time drops from about 50 ms to about 1–2 ms.
- The theme colour now always comes from the full-colour cover, including for games that are not ready, and tints the window much more strongly.
- Dominant-colour detection skips the detected PS4/PS5 platform banner and the rating strip, and weights saturated colours near the centre of the cover.

### Compatibility
- Profiles, saved locations and custom covers are unchanged.

## 0.2.0 — Library redesign

### Added
- Library view: every profile appears as a poster cover in a responsive grid. Ready games are in colour, unavailable and planned games are in greyscale.
- Slim selection bar for the selected game with a cover thumbnail, platform, status, and context-aware actions (Play / Locate game / Coming soon), so the library gets most of the window.
- Generated CrossCrease cover art per profile (name, platform badge, accent colour). No publisher artwork is included.
- Custom cover images per profile, stored in `%LOCALAPPDATA%\CrossCrease\covers`, plus an optional `cover` profile field. Wide box-art scans are fitted to the card width instead of being cropped.
- `"status": "planned"` profile field for roadmap titles that are not launchable yet.
- Planned profiles for NHL 15, 16, 18–23, 25, and 26.
- Cover-driven theme: the launcher picks the dominant colour of each cover and smoothly tints the top bar, selection bar, library background, logo, Play button and selection ring to match the selected game (muted for games that are not ready).
- Right-click menu, keyboard navigation (arrows, Enter, F5), double-click to play, and hover animation.
- High-DPI awareness and a dark title bar on Windows 10/11.
- Assembly version metadata.

### Changed
- `system` for NHL 17 and NHL 24 is now `PlayStation 4`.
- Profiles are sorted in natural order (NHL 9 before NHL 10).

### Compatibility
- Existing profiles and saved locations (`%LOCALAPPDATA%\CrossCrease\locations.json`) work unchanged. Launch behaviour is the same as before.

## 0.1.0

- First launcher with a sidebar profile list, automatic game discovery, Locate game, and profile import.
