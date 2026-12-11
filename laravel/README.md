# CrossCrease launcher, Laravel edition

A lightweight desktop app that does what the CrossCrease launcher does: every CrossCrease NHL game in one library, what works in each, game settings, who is online, running games and lobbies, player stats, leaderboards and friends. It is built on the stack of the UNIT3D tracker software (Laravel, Livewire, Alpine, Sass, Vite) and looks like the desktop launcher.

It runs in its own window, `CrossCreaseApp.exe`: a small Windows program that starts PHP's built-in web server on this PC only and shows the app with WebView2, the browser engine that comes with Windows. There is no address bar or browser around it, and PHP stops when the window closes.

It lives on the **`laravel-launcher` branch** and is not part of a release. Setting up games, downloads, covers, shortcuts and adding friends stay in the desktop launcher (`CrossCrease.exe`, the rest of this repository); **Play** hands every game to it.

## Stack

Taken from UNIT3D (github.com/HDInnovations/UNIT3D), checked against its `composer.json` and `package.json` on 2026-12-11:

| | UNIT3D | This app |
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

The last three are left out on purpose. The launcher is a single-user app on the player's own PC with no data of its own: everything comes from crosscrease.com, the CrossCrease ID file and the desktop launcher's files. A database server, Redis, an Echo/socket.io server or a sign-in would be extra programs for every player to install and run, against the rule that a player should not need to set anything up. Your CrossCrease ID is the sign-in. If it is ever hosted for many players, those parts belong in it then.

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
- **Game settings** (the button beside Play): the same pages as the desktop launcher's Game settings window, opening on the one that needs attention:
  - **Play**: render resolution, frame rate and the other choices and toggles of the game's profile;
  - **Player**: the online ID and server (changing an online ID that is set asks first, as in the desktop launcher; renaming it on the server and the password stay in CrossCrease.exe, which keeps the password encrypted);
  - **Game files** and **Downloads**: where the game is and which CrossCrease downloads are installed, with **Set up** or **Download in CrossCrease** when something is missing.

  They are saved in the desktop launcher's own file (`%LOCALAPPDATA%\CrossCrease\games\<game>\settings.json`, same keys), so Play from either launcher uses them.
- **Friends** (the panel on the right, **F** to show or hide): your CrossCreaseNet friends, read only, with where each one is. Rest the pointer on a friend for their profile card. Adding friends and answering requests stay in the desktop launcher and in every game's F3 panel.
- **Ctrl K**: find any game, player or page.

Everything comes from the same places the desktop launcher reads:

- the game profiles in `..\profiles`;
- the desktop launcher's data in `%LOCALAPPDATA%\CrossCrease`: saved game locations, downloaded packages and covers, read only, and each game's `settings.json`, which **Game settings** changes;
- this PC's CrossCrease ID, `%APPDATA%\CrossCrease\crosscrease-id.json`;
- crosscrease.com's public answers, the same ones its Stats pages use.

## Play goes through the desktop launcher

**Play** runs `CrossCrease.exe --play <game id>`, the same command as a desktop shortcut. The game starts exactly as it does from the desktop launcher, with its settings, toggles, updates and online ID. When a game still needs setting up, the desktop launcher opens with it selected.

CrossCrease.exe is found by itself in this repository's `dist\` and in `Documents\CrossCrease`, `Desktop\CrossCrease` and `Downloads\CrossCrease` (up to three folders deep). Otherwise, enter it once in **Settings**. The choice is kept in `%LOCALAPPDATA%\CrossCrease\web-launcher.json`.

## Set up

Needed on the development PC:

- PHP 8.4 or newer (NTS x64) with the `curl`, `fileinfo`, `mbstring` and `openssl` extensions on. With winget: `winget install PHP.PHP.NTS.8.5`, then copy `php.ini-development` to `php.ini` in its folder and enable those extensions and `extension_dir = "ext"`.
- Composer, and Node.js for the CSS and JS build.
- Windows 10 or 11 with the WebView2 runtime (part of Windows 11 and current Windows 10) for the window.

```powershell
cd laravel
composer setup        # composer install, .env and its key, npm install, npm run build
```

## Run

In its window, from the repository:

```powershell
cd laravel
.\desktop\build.ps1         # builds desktop\bin\CrossCreaseApp.exe (the C# compiler that comes with Windows)
.\desktop\bin\CrossCreaseApp.exe
```

`start.cmd` does the same with a double-click. It uses the `php.exe` on PATH, or the one named in `CROSSCREASE_PHP`. Set `CROSSCREASE_APP_DEV=1` for developer tools and the right-click menu.

In a browser while working on the pages (Vite reloads the CSS and JS):

```powershell
composer dev          # http://127.0.0.1:8730 and the Vite dev server
```

## Build a folder that runs on its own

```powershell
cd laravel
.\desktop\package.ps1       # writes desktop\dist\CrossCrease (about 65 MB)
```

The folder holds `CrossCreaseApp.exe` with the WebView2 libraries, `php\` (PHP with only the files and extensions the app loads, and its own `php.ini`), `app\` (the Laravel app without development packages) and `profiles\` and `assets\`. Copy it anywhere and start `CrossCreaseApp.exe`; nothing else needs installing. The script builds the folder only: it installs and publishes nothing.

## How the window keeps it private

- PHP listens on `127.0.0.1` and a free port chosen at each start, never on the network.
- The window makes a new random secret at each start and adds it to every request it sends (`X-CrossCrease-App`). Laravel refuses any request without it (`app/Http/Middleware/LocalOnly.php`), so a browser or another program on the PC cannot use the app, even though Play starts programs. Requests must also come from 127.0.0.1 or ::1 and name 127.0.0.1 or localhost.
- PHP runs in a Windows job object: it stops when the window closes or the window's process ends. CrossCrease.exe and games started by Play leave the job and keep running.
- Links to anything else open in the player's own browser.
- The app's data (its key, sessions, logs, compiled views, the WebView2 profile, window size) is kept in `%LOCALAPPDATA%\CrossCrease\app`, so the app folder can be read only.

PHP on Windows ships without trusted certificates, so the app uses Windows' own certificate store for HTTPS unless `php.ini` names a certificate file.

## Settings for testing

| Variable | What it changes |
| --- | --- |
| `CROSSCREASE_LAUNCHER` | Path of CrossCrease.exe. |
| `CROSSCREASE_PROFILES` | The profiles folder (default: `..\profiles`). |
| `CROSSCREASE_DATA_DIRECTORY` | The desktop launcher's data folder. |
| `CROSSCREASE_ID_FILE` | The CrossCrease ID file. |
| `CROSSCREASE_WEB_API`, `CROSSCREASE_ID_URL` | A local test server instead of crosscrease.com / net.crosscrease.com. Only `http://127.0.0.1`, `localhost` or `[::1]` addresses are accepted, as in the desktop launcher. |
| `CROSSCREASE_PHP` | The `php.exe` the window starts when it has no `php\` folder beside it. |

## Where the code is

- `app/Support/`:
  - `Library.php`: profiles and whether each game is ready;
  - `Hub.php`: live numbers per game;
  - `WebApi.php`: crosscrease.com, cached for a few seconds;
  - `CrossCreaseNet.php`: friends, with signed requests like the desktop launcher's;
  - `Launcher.php`: finding and starting CrossCrease.exe;
  - `GameSettings.php`: a game's settings, in the desktop launcher's file;
  - `Fmt.php`: numbers, times and game words.
- `app/Livewire/`: one component per page, plus the game settings dialog, the friends panel and the search palette. Their views are in `resources/views/livewire/`.
- `resources/js/app.js`: the Alpine pieces (keyboard, tilt, week chart, hover card, palette, sortable table).
- `resources/sass/`: all styles; `main.scss` lists the partials.
- `desktop/`: the window (`App.cs`), its build (`build.ps1`) and the package script (`package.ps1`).

```powershell
composer test         # Pest: local-only and window-secret guards, pages, covers, game settings, formatting
npm run build         # after changing CSS or JS
```
