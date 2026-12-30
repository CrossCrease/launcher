<p align="center"><img src="assets/crosscrease-cc-logo.png" alt="CrossCrease" width="180"></p>

# CrossCrease Launcher

All-time Games played counts starts across modes. Finished games counts final reports. The Online Versus Games played board counts completed games per player and shows wins, regulation losses and overtime losses underneath.

When the website supplies Online Versus records, choose All modes, Online Versus, EASHL or Online Team Play on Leaderboards. Versus uses the website order by wins, goal difference and goals scored. Click a player to see their mode stats. Click a header to sort, or use More columns below a narrow table to see the remaining stats.

The Leaderboards page reads optional league rules, player tiers, current club and club standings from the same public stats feed as crosscrease.com. Select a player to see their stats. Club rows have no player links. The feed supplies up to 100 entries per board. Goals against average uses reported goalie time and stays blank when time is unavailable.

A Windows launcher for CrossCrease's NHL games. It downloads and updates what each game needs, finds your copy of the game and starts it.

| Game | Support |
| --- | --- |
| NHL 17 (PS4) | Supported, with online play |
| NHL 20 (PS4) | Early: may not run properly yet; online play on the base game |
| NHL 27 | Through [Faceoff](https://github.com/MatusRiedl/nhl27-pc-faceoff) by [Puck Peak](https://gg.puckpeak.com), with online play |

**You need your own copy of each base game.** CrossCrease does not provide base games, firmware, console keys or saves.

## Install

1. Download `crosscrease-launcher-<version>-windows-x64.zip` from the [latest release](https://github.com/CrossCrease/launcher/releases/latest).
2. Unzip it into a folder you own, such as `Documents\CrossCrease`.
3. Start `CrossCrease.exe`.

Needs Windows 10 or 11. The launcher updates itself.

## Set up a game

**NHL 17 and NHL 20:** select the cover, then **Set up**.

1. Add your game: **Install from .pkg files** (select the update's `.pkg` too, if you have it) or select an unpacked `eboot.bin`. Only PC/homebrew packages (fPKG) work, not PlayStation Store packages; DLC and delta updates are not supported.
2. The CrossCrease runtime downloads.
3. Press **Play**. The first time, choose an online ID and password, and leave the server at `default`.

When a runtime update is available, select **Update…**. Choose **Update only** to install it. The game stays closed until you select **Play** or use the shortcut again.

**NHL 17 US (CUSA04326)** uses 01.08. Select **Update and play** or use an existing shortcut. CrossCrease downloads about 5.12 GB once, verifies the files, installs beside the base game and continues into Play. Allow about 11 GB free on the game drive. If you already have 01.08, the launcher uses it even if the old update switch was off. To install without playing, use **Game settings → Downloads**.

Before the first updated launch, CrossCrease copies existing saves for each local player to `update-backups/CUSA04326/01.08` in the game's data folder. Use **Game settings → Downloads → Open saves & data folder** to find them. Keep these copies if you ever go back to 1.00. The base game may reject profiles saved with a newer version.

**NHL 17 EU (CUSA04330)** keeps its **Start with the game update** setting. Use only a matching European update. **NHL 20** still defaults to the base game for online play.

## Features

- **Test a runtime:** Open **Game settings > Downloads > Runtime prereleases**. Choose a version from the dropdown and click **Install selected**. The list loads automatically. Use **Refresh list** to check again. Older builds may lack recent fixes. For an unpublished build from a trusted source, choose **Open local feed** and select its feed JSON with the ZIP beside it. Confirm the version to install it for that game. Use **Return to stable** on the same page to switch back. Saves and settings stay in place.
- **Game settings:** game files, downloads, updates and rollback, player details, display mode and resolution (NHL 17 and 20), frame rate (NHL 17), cover image, shortcuts.
- **Game settings → Official patch notes** shows the official PS4 game changes through your installed version, even offline. The newest entry starts open. Select any version to expand or collapse its notes.
- **Game settings → Runtime notes** lists CrossCrease runtime releases separately. Partner apps keep their **What’s new** page.
- **CrossCreaseNet:** one ID and friends list for all games. Join with a name or Discord; **F3** opens the friends panel in game.
- **Friends list and chat:** see where friends are and message them, in the launcher or in game. Players who are not
  your friends can message you too, unless you turn that off in the CrossCreaseNet window.
- **Look for a match:** post that you want to play Online Versus, or answer someone else's post.
- **Tray:** keep the launcher running to get messages and match notices.
- **Online, Players, Leaderboards:** live matches, replays of finished games, player stats and rankings from [crosscrease.com](https://crosscrease.com).
  New goal videos can play muted beside or below an open live rink. Close the clip, replay the latest goal or turn off auto-play without pausing the rink.
  Open Game stats and choose a player for skater or goalie details. Under Watch replay choose the goal time to jump to
  the lead-up on the rink. Where a reviewed clip is available, Video opens that goal in
  a separate CrossCrease window. Video uses Windows media playback support for H.264.
- **Share anonymous play statistics** is optional and separate from hardware sharing and crash reports. The first regular Play or Open Faceoff asks once per Windows profile. Shortcuts respect your choice and skip the question. Use the profile menu to change it. After a measured game closes, CrossCrease sends the game, runtime build, UTC end date, seconds open (including menus and pauses), outcome and a random single-use receipt for retries. No CrossCrease ID, device identifier, hardware or log accompanies these statistics. The service counts daily totals by game and build. The launcher retries offline submissions for up to seven UTC dates. Turning sharing off clears pending submissions and stops measurement. Previously counted totals cannot be traced back to you.
- **Share PC hardware** is optional. When signed in to CrossCreaseNet, choose whether this PC shares your CPU model, primary display GPU and installed RAM when you launch a game. The GPU running the game can differ. The latest report for each linked game account is visible to CrossCrease administrators for diagnostics and hardware charts for up to 30 days. Turn sharing off in the profile menu to stop sending from this PC and request deletion of this ID’s reports. Each PC has its own setting. No hardware serial numbers or logs are included.
- **Reports:** send a crash or problem report. Nothing is sent without your confirmation, and you can read it first.
- **Covers:** downloaded from Wikipedia to your PC, or choose your own (right-click a cover).

Saves and settings are kept in `%LOCALAPPDATA%\CrossCrease` and survive updates.

### CrossCrease NHL 17 graphics and controls

With runtime 0.4.20 or newer, try **120 fps + recovery** for offline frame drops. Keep the standard frame rate for online play while recovery is experimental. At 900p, **FSR 1 + sharpening** sharpens the finished picture on a 1080p display and also upscales on larger displays. **Low latency** under Frame delivery can make the controls feel quicker at the cost of less even movement. Enable Performance log only while diagnosing a problem.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| Cover still says **Set up** | Select it; the bar above the library names the missing step. |
| Local package rejected | Select a supported base fPKG and, optionally, a matching full update. Retail packages, DLC and delta updates are unsupported. |
| Not enough space | Free up space (about the size of the `.pkg` files) or choose another drive. |
| Cannot reach the download server | Check your connection and press **F5**. An installed matching game update works offline. A missing required update needs a connection. |
| Failed integrity check | Nothing was installed. Try again. |
| Update is ignored | Its folder must sit next to the game, named `<game folder>-UPDATE` (or `-patch`), with matching game and region. Keep only one active update folder. |
| NHL 17 does not start | Right-click the cover and choose **Report a problem…**. Logs are in `%LOCALAPPDATA%\CrossCrease\games\nhl17`. |

## Developers

```powershell
.\build.ps1
```

This builds `dist\CrossCrease.exe` with the compiler that ships with Windows. Releasing, profiles, feeds and test settings are in [DEVELOPERS.md](DEVELOPERS.md). Changes are listed in [CHANGELOG.md](CHANGELOG.md).

## Attribution

The `.pkg` installer is CrossCrease's own C# reader for the PS4 PKG and PFS formats, following the publicly documented formats and the behaviour of earlier shadPS4 releases (GPL-2.0-or-later). The two RSA keysets in `Ps4Package.cs` are the publicly known "fake PKG" keysets that tools such as LibOrbisPkg and shadPS4 (up to 0.6.0) also publish. CrossCrease contains no console keys or game keys.
