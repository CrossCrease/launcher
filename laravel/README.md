# CrossCrease, web edition

The CrossCrease launcher in the browser: every CrossCrease NHL game in one library, what works in each, who is online, running games and lobbies, player stats and leaderboards. It is built on the same stack as the UNIT3D tracker software, and looks like the desktop launcher.

It is an **experiment on the `laravel-launcher` branch**, not a release. The desktop launcher (`CrossCrease.exe`, the rest of this repository) stays the way to set up and play games: the web edition hands every game to it.

## Stack

Taken from UNIT3D (github.com/HDInnovations/UNIT3D), checked against its `composer.json` and `package.json` on 2026-12-11:

| | UNIT3D | Web edition |
| --- | --- | --- |
| PHP | 8.4 or newer | 8.4 or newer |
| Framework | Laravel ^12.40 | Laravel ^12.40 (12.77 installed) |
| Pages | Blade, server-rendered, with Livewire ^3.6 components | the same (Livewire 3.8 installed) |
| Client side | Alpine.js 3, imported with Livewire from `livewire.esm` and started in `app.js` | the same |
| Styles | Sass partials in `resources/sass` (base, layout, components, pages); no Tailwind | the same |
| Build | Vite ^6 with laravel-vite-plugin ^1.1 | the same |
| Tests | Pest 4 | Pest 4 |
| Database, cache | MySQL/MariaDB, Redis | none, file cache |
| Live updates | Laravel Echo with a socket.io server | Livewire polling of crosscrease.com |
| Sign-in | Laravel Fortify | none |

The last three are left out on purpose. The web edition is a single-user app on the player's own PC with no data of its own: everything comes from crosscrease.com, the CrossCrease ID file and the desktop launcher's files. A database server, Redis, an Echo/socket.io server or a sign-in would be extra programs for every player to install and run, against the rule that a player should not need to set anything up. Your CrossCrease ID is the sign-in. If the web edition is ever hosted for many players, those parts belong in it then.

## What it shows

- **Library**
  - **Spotlight** for the chosen game: its cover (it leans toward the pointer), whether it is ready on this PC, and a Play button. The button reads **Update and play** or **Set up in CrossCrease** when the game still needs that. Also shown:
    - what works in each mode (from crosscrease.com's games list, with a note per mode);
    - live numbers: online now, games on, games played, players, most at once, ranked players;
    - a chart of players online over the last 7 days, with the busiest hour in your time;
    - a "right now" row: your own record in the game, running games, open lobbies, friends who are playing, and the latest results.
  - **Organising the collection:**
    - search, with `/` to jump to it;
    - filters with counts: All games, Ready to play, Needs setup, Online play, Coming later;
    - sort by newest, name, or most active online;
    - three layouts: **shelves** (Ready to play, Set up to play, Coming to CrossCrease), **grid** and **timeline** (each game at the year it came out).
  - **Each cover card** shows its state, players online and a bar of how many modes work. Games that are not ready are desaturated.
  - **Keyboard:** arrow keys move between covers, Enter selects, and a double-click plays.
  - **The family strip** shows how many games, ready on this PC, with a server, online now, games played and players.
- **Online**: every game server's state, the games playing now (with **Watch live rink** on crosscrease.com, with a red live dot), players looking for a game, and every result, page by page.
- **Stats**: opens on your own profile (the name your CrossCrease ID, or the game's online ID, uses there), with you first in the list. It shows the Online Versus rank and record, or the record of online games. Latest games are listed with **All stats** (team stats and goals) and **Show more games**.
- **Leaderboards**, per game:
  - all-time totals;
  - the Online Versus rank ladder with every ranked player on it;
  - leader cards with medals;
  - a table of every player that sorts by any column;
  - club hockey and Online Team Play leaders;
  - the most active, latest seen and newest players.
- **Friends** (the panel on the right, **F** to show or hide): your CrossCreaseNet friends, read only, with where each one is. Rest the pointer on a friend for their profile card. Adding friends and answering requests stay in the desktop launcher and in every game's F3 panel.
- **Ctrl K**: find any game, player or page.

Everything comes from the same places the desktop launcher reads:

- the game profiles in `..\profiles`;
- the desktop launcher's data in `%LOCALAPPDATA%\CrossCrease`: saved game locations, downloaded packages and covers, read only;
- this PC's CrossCrease ID, `%APPDATA%\CrossCrease\crosscrease-id.json`;
- crosscrease.com's public answers, the same ones its Stats pages use.

## Play goes through the desktop launcher

**Play** runs `CrossCrease.exe --play <game id>`, the same command as a desktop shortcut. The game starts exactly as it does from the desktop launcher, with its settings, toggles, updates and online ID. When a game still needs setting up, the desktop launcher opens with it selected.

CrossCrease.exe is found by itself in this repository's `dist\` and in `Documents\CrossCrease`, `Desktop\CrossCrease` and `Downloads\CrossCrease` (up to three folders deep). Otherwise, enter it once in **Settings**. The choice is kept in `%LOCALAPPDATA%\CrossCrease\web-launcher.json`.

## Run it

It needs PHP 8.4 or newer and Composer, plus Node.js for the first build. PHP needs the `curl`, `fileinfo`, `mbstring`, `openssl` and `zip` extensions on. On Windows, PHP 8.5 from winget (`winget install PHP.PHP.NTS.8.5`) works once these are enabled in its `php.ini`.

```powershell
cd laravel
composer setup        # installs everything, makes .env and its key, builds the CSS and JS
composer serve        # http://127.0.0.1:8730
```

Or double-click `start.cmd`: it opens the browser and serves the app.

The app answers only this PC. Requests must come from 127.0.0.1 or ::1 and name 127.0.0.1 or localhost (`app/Http/Middleware/LocalOnly.php`), because Play starts programs. PHP on Windows ships without trusted certificates, so the app uses Windows' own certificate store for HTTPS unless `php.ini` names a certificate file.

## Settings for testing

| Variable | What it changes |
| --- | --- |
| `CROSSCREASE_LAUNCHER` | Path of CrossCrease.exe. |
| `CROSSCREASE_PROFILES` | The profiles folder (default: `..\profiles`). |
| `CROSSCREASE_DATA_DIRECTORY` | The desktop launcher's data folder. |
| `CROSSCREASE_ID_FILE` | The CrossCrease ID file. |
| `CROSSCREASE_WEB_API`, `CROSSCREASE_ID_URL` | A local test server instead of crosscrease.com / net.crosscrease.com. Only `http://127.0.0.1`, `localhost` or `[::1]` addresses are accepted, as in the desktop launcher. |

## Where the code is

- `app/Support/`:
  - `Library.php`: profiles and whether each game is ready;
  - `Hub.php`: live numbers per game;
  - `WebApi.php`: crosscrease.com, cached for a few seconds;
  - `CrossCreaseNet.php`: friends, with signed requests like the desktop launcher's;
  - `Launcher.php`: finding and starting CrossCrease.exe;
  - `Fmt.php`: numbers, times and game words.
- `app/Livewire/`: one component per page, plus the friends panel and the search palette. Their views are in `resources/views/livewire/`.
- `resources/js/app.js`: the Alpine pieces (keyboard, tilt, week chart, hover card, palette, sortable table).
- `resources/sass/`: all styles; `main.scss` lists the partials.

```powershell
composer test         # Pest: local-only guard, pages, covers, formatting
npm run build         # after changing CSS or JS
```
