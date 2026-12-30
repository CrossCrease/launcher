# CrossCrease Launcher: developer reference

Build, release and file formats. Players only need the [README](README.md).

### Optional session measurement

Existing profiles without `session_process` do nothing. For packaged profiles supply the runtime executable relative to the first package and the tokenized `session_pid` path to the wrapper's PID file. The monitor validates the running binary against that exact installed package. The optional startup fallback requires matching fresh process metadata and a child exit record. For partner profiles omit the PID file and supply the emulator filename. The watcher requires a versioned builds/rcN folder with matching build.json id and tag. New games must also be enabled in the service allowlist after checking these contracts.

The anonymous_sessions preference belongs to this Windows profile. Only an affirmative choice enables the helper. Its local generation invalidates active watchers when sharing stops. It is never part of a submission. The session-outbox retries on start and on completion for up to seven UTC dates. One receipt per completion makes retries idempotent. Nonzero exit codes without a known fatal status or fresh exception/assert marker are unclassified. Forced shutdown, unsupported builds and missing completions can bias the sample.

Test with `./build.ps1 -PrivateUpdateTest -Out artifacts/check` then `python tools/test_sessions.py artifacts/check/CrossCrease.exe`. The test build sends session counts only to loopback. Never distribute it.

## Game updates

The build embeds `game-updates.json`. Add one approved full update per game
and regional title ID. Verify its content ID, APP_VER, exact byte count and
SHA-256 against the original before building. Changing approved bytes requires
a rebuild. The optional catalog field `notice` adds a compatibility warning to the confirmation dialog. Rotating the delivery URL does not. Local package selection follows the released base and full-update installer.

For each catalog entry, verify all English `changes` entries in the matching
PS4 `changeinfo.xml`. Store the published notes in `patch_notes` as an object
mapping each `app_ver` (for example `01.08`) to an array of plain text lines.
Keep blank lines and omit unpublished versions. The prompt shows entries
above the installed version up to and including the target, newest first. Keep compatibility advice in `notice`. Check the prompt
at display scaling above 100% before shipping. The launcher builds the
ORBISPatches link from the regional title ID and version. No website
request is needed to display the notes. Game settings uses the same catalog
to show the history through the installed version, including earlier
patches. The update dialog and **Official patch notes** share `PatchNotesView`. Each window opens the latest relevant entry and remembers expanded versions until it closes. It matches the game, title ID and content ID independently of
download availability. A missing or mismatched installation has no page.

### Windows operator access

Run `./tools/gofile.ps1 -Setup` in PowerShell on a trusted Windows PC with
Python 3.10+ and GoFile Premium. Enter the token in the masked prompt.
After account verification, the script saves it using Windows DPAPI under
`%LOCALAPPDATA%\CrossCrease-Operator`. Processes running as the same
Windows user can access this credential. Keep this account private.

- Run `./tools/gofile.ps1` to search recursively for .pkg files and list their names, sizes in bytes and file UUIDs. No files are downloaded or published.
- Run `./tools/gofile.ps1 -Scan` to compare package metadata with the last successful scan. The first run records a baseline. Later runs report new file IDs and changes to name, size or creation time. The comparison file is `%LOCALAPPDATA%\CrossCrease-Operator\gofile-scan.json`. This is a local metadata snapshot, so an identical overwrite with unchanged metadata cannot be detected. Output excludes file IDs and links. Review filename guesses and split parts before approving anything. Scheduling is separate from the launcher and uses the same Windows account.
- The local Codex automation runs `-Scan` every six hours. Its `review` list compares changed candidates with the latest catalog version for the exact title ID. It omits likely base games and includes unchanged siblings of numbered `.pkg.001` parts. Check for duplicate names across folders and missing parts manually. The search cannot establish completeness or verify contents.
- Run `./tools/gofile.ps1 -Review` for all saved candidates without credentials or network access. Matching version and size alone do not verify a package. Profile name matches are hints only. Neither mode publishes, creates links or downloads packages.
- Use `./tools/gofile.ps1 -Title TITLE_ID -FileId FILE_UUID -OutputDirectory PRIVATE_OUTPUT_DIR` to create one expiring descriptor for an approved package.
- Run setup again to replace the credential. Use `-Forget` to remove the local copy. Revocation is separate in GoFile.

The launcher and server never read this Windows credential. The server
uses its own service credential. Package filenames alone cannot establish
compatibility or authorize a catalog entry.

For authorized packages, use a trusted operator machine with Python 3.10+
and a Premium account. Supply GOFILE_TOKEN through the operator environment
only. Run `python tools/gofile_link.py TITLE_ID FILE_UUID PRIVATE_OUTPUT_DIR`
using the individual file's UUID and an existing directory outside Git.
The [GoFile API](https://gofile.io/api) returns an expiring direct link.
The tool checks the file size and writes a descriptor named after the pinned
lowercase SHA-256. It does not publish it. Run `python -B tools/test_gofile_link.py`
to check the provider integration with simulated responses.

### Production endpoint

The public pilot serves only CUSA04326 01.08. The service and nginx each
restrict the list independently. Keep the approved source mapping outside
the repository. Never point it at a base game. Each direct link is usable by
anyone who receives it until it expires. Rate limiting the descriptor does
not limit GoFile traffic after a link has been issued.

Use the base unit and scripts below with the following production changes.
Keep private renewal tests on a different instance.

1. Provision the token via protected stdin as a root-owned 0600 file at
   `/etc/crosscrease/game-updates.token`. Keep the source mapping root-only too.
   Install `tools/deploy/production.conf` under
   `/etc/systemd/system/crosscrease-game-updates.service.d/`. Never set
   CROSSCREASE_TEST_RENEWAL in production.
2. Run `systemctl daemon-reload` then `systemctl enable --now crosscrease-game-updates`.
   Check for an active service and a 0770 socket accessible to www-data.
3. Install the two nginx files from `tools/deploy/`. Put the limit zone in
   `/etc/nginx/conf.d/` and the exact location in `/etc/nginx/snippets/`.
   Include the location once in the canonical HTTPS server. Run `nginx -t`
   before reloading. Check the allowed GET for 200 and a different title for
   404. Discard response bodies. HEAD is disabled.
4. To withdraw the route, remove the include and its snippet, test and reload
   nginx, then disable and stop the unit. Revoke active links separately if
   needed. Rotate the token by replacing the credential and restarting the unit.

### Private endpoint

The private systemd service serves `GET /game-updates/<sha256>.json` over a
Unix socket only. Its response contains directLink and expireTime (Unix seconds).
Anyone holding the link can download until expiry. Keep links out of logs and Git.
Unknown hashes return 404. Known entries with less than 15 minutes of validity
return 503. Each process creates one link per configured hash and renews it
through GoFile PUT when two hours remain. The default lifetime is 24 hours.
After a failure it retries in five minutes. A restart loses the memory cache
and creates a fresh link. Avoid repeated restarts against GoFile's link quota.

1. Copy the catalog and `tools/{gofile_link.py,update_service.py}` to
   `/opt/crosscrease/game-updates/` preserving the tools directory. Install
   `tools/crosscrease-game-updates.service` in `/etc/systemd/system/` and
   run `systemctl daemon-reload`. Requires Python 3.10+ and systemd credentials.
2. Provide `/etc/crosscrease/game-update-sources.json` as a root-only JSON
   object mapping approved SHA-256 values to the individual GoFile file UUIDs.
   Stage the token via protected stdin in `/run/crosscrease-update-test.token`
   on tmpfs with mode 0600. Keep it out of command arguments and shell history.
3. Start `crosscrease-game-updates.service` manually and remove the staged
   token once systemd loads it. For a renewal test set the unit environment
   `CROSSCREASE_TEST_RENEWAL=1` in a temporary drop-in before startup. It
   issues a one-hour link and renews it to three hours on the next poll.
4. Forward `127.0.0.1:18729` over authenticated SSH to
   `/run/crosscrease-game-updates/updates.sock`. Run
   `.\build.ps1 -PrivateUpdateTest -Out .\artifacts\private-test` and launch
   with an isolated CROSSCREASE_DATA_DIRECTORY and copy of the base game.
   The test switch changes only descriptor lookup. File downloads use HTTPS.
5. Close the tunnel, stop the service to release its credential, and remove
   any temporary drop-in. The normal launcher uses only
   `https://crosscrease.com/game-updates/<sha256>.json`. Public routing and
   permanent credential provisioning are outside this private deployment.

The launcher verifies the package before extraction, rechecks the staged SFO,
and preserves any replaced update in a sibling folder suffixed .previous-GUID.
Allow room for both the download and extracted files. A matching older -patch can be replaced just like -UPDATE. Two active
folders block launch and installation. Play and --play resume only for the same
game root after verification. Downloads remains install-only. The first
snapshot per local player lives under update-backups/<title>/<version>/<user>
and is separate from rotating runtime backups. Backup failure blocks launch.

## Build and release

```powershell
.\build.ps1      # dist\CrossCrease.exe plus profiles, README and CHANGELOG
.\package.ps1    # artifacts\<version>\: release ZIP, crosscrease-launcher-feed.json, SHA256SUMS.txt
```

Both use the .NET Framework 4 `csc.exe` that ships with Windows; nothing else needs to be installed. The version comes from `BuildInfo.Version` in `CrossCrease.cs` (keep [CHANGELOG.md](CHANGELOG.md) in sync). To publish, create GitHub release `v<version>` in `CrossCrease/launcher` and upload the three files from `artifacts\<version>\` unchanged. Mark prereleases as such on GitHub: `releases/latest` ignores them, so launcher testers can use a `feeds.json` entry instead.

For game runtimes, Game settings > Downloads loads all pages of published GitHub releases when Downloads opens. The dropdown lists prereleases with a matching feed asset that meet the profile minimum, including versions older than stable. Only the chosen feed is downloaded. For private testing, put a single-runtime prerelease feed next to its ZIP using the plain ZIP filename as the URL. Open the feed from Downloads. Publish a GitHub prerelease tagged v1.2.3-rc.1 with the usual feed asset, matching game ID, release and runtime version, and prerelease set to true. Use the same repository and tag for its ZIP. A custom feed override takes precedence.

Then run `.\publish_to_games.ps1`. It attaches the published launcher ZIP to the latest release of every CrossCrease game project named in `profiles\` (through a `package_feed` on `github.com/CrossCrease/`; partner repositories such as Faceoff's are skipped), also as `crosscrease-launcher-windows-x64.zip`. That fixed name makes `https://github.com/CrossCrease/<game>/releases/latest/download/crosscrease-launcher-windows-x64.zip` a download link that never changes. It replaces older launcher ZIPs there and their lines in that release's `SHA256SUMS.txt`, and leaves the game's own files alone. Game projects run it too, after each game release, so a new game release carries the launcher from the start.

## Data folder

Per Windows user, outside the launcher folder.

| Path under `%LOCALAPPDATA%\CrossCrease\` | Contents |
| --- | --- |
| `games\<id>\packages\<package>\<version>\` | Downloaded packages (replaced by updates). |
| `games\<id>\packages\installed.json` | Installed versions. |
| `games\<id>\user\` | The emulator's player data: saves, configuration, shader caches. Never touched by updates. |
| `games\<id>\logs\` | Launch logs. |
| `games\<id>\settings.json` | Values entered in **Game settings…** (for example your online ID). Passwords are stored encrypted for your Windows account. |
| `locations.json`, `covers\` | Located game folders and custom covers. |

To turn off cover downloads, create `launcher.json` there containing `{ "download_covers": false }`. The same file keeps the player's `close_to_tray` and `match_notices` choices, and `support_heart_shown` once the heart in the top bar has filled by itself (it does so once).

## Test overrides

Only one launcher of the same build runs at a time; starting it again brings the running one back. For tests, another build runs beside it, and so does the same build with its own `CROSSCREASE_DATA_DIRECTORY` or `CROSSCREASE_ID_FILE`.

| Setting | Effect |
| --- | --- |
| `%LOCALAPPDATA%\CrossCrease\feeds.json` | Points a game (or `"launcher"`) at another feed, for example `{ "nhl17": "file:///C:/path/to/crosscrease-nhl17-feed.json" }`. Delete the file to go back. |
| `CROSSCREASE_DATA_DIRECTORY` | Moves all launcher data to another folder. |
| `CROSSCREASE_SHORTCUT_DIRECTORY` | Puts game shortcuts in its `Desktop` and `Start Menu\CrossCrease` subfolders. |
| `CROSSCREASE_ID_FILE`, `CROSSCREASE_ID_URL` | Another CrossCreaseNet ID file and service (local addresses only). |
| `CROSSCREASE_WEB_API` | A local copy of the website for Online, Players and Leaderboards (local addresses only). |
| `CROSSCREASE_REPORT_URL` | Sends crash and problem reports elsewhere. |

`CrossCrease.exe --play <game id>` starts a game; `--page online|stats|leaderboards` opens the launcher on that page.

## Feed format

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

`changes` (optional) lists what the last releases changed, newest first, as `version`, a short player-facing `summary` and optionally `date` (`yyyy-MM-dd`). **Runtime notes** (**What’s new** for partner apps) lists them all; the update prompt shows the ones newer than the installed version. A runtime whose feed is not a CrossCrease feed (Faceoff) gets this list from its GitHub releases instead. Package `url`s may be relative to the feed's final address (after redirects). Package ids and versions may contain only letters, digits, `.`, `_` and `-`. Packages are ZIP files and are extracted as-is into their version folder.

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
- `changelog_url` (optional, https only) is the game's page in the public changelog, linked from the runtime release notes as
  **Server and launcher changes**.
- `runtime_name` (optional) is what the setup steps call the download. Default: "CrossCrease runtime".
- `app_install` (optional) is for a game that runs through a partner's own launcher (NHL 27: Faceoff by Puck Peak). `executable_relative` / `required_file_relative` then name the partner's program (`Faceoff.exe`) and the located folder is the app's folder. **Set up** asks whether the player has the app: **Install <name>** downloads the release named by `feed` (read like `package_feed`, with `feed_format`, for example `"faceoff_release"`), checks its SHA-256 and unpacks it unchanged into a `<name>` folder where the player chooses (`folder` is the suggestion; `free_space_mb` warns when the drive has less free space), then saves that location. **I have <name>: select …** locates an existing install. CrossCrease does not update the app afterwards: it updates itself. `{ "name": "Faceoff", "feed": "https://…/faceoff-release.json", "feed_format": "faceoff_release", "folder": "%USERPROFILE%\\Documents\\CrossCrease\\Faceoff", "description": "…", "free_space_mb": 2048 }`.
- `play_label` (optional) is the text of the main button and the right-click entry, for example "Open Faceoff". Default: "Play".
- `location_title` and `location_description` (optional) rename the **Game files** section of Game settings, for example to "Faceoff".
- `version_file` (optional) shows a version in the selection bar from a JSON file in the located folder: `{ "file": "faceoff.json", "key": "seen_version", "label": "Faceoff" }` shows "Faceoff 0.50.0". Without it, PS4/PS5 games show the title ID and version from `param.sfo`.
- `credits` (optional) names who makes the runtime or launcher and who runs the online service, when that is not (only) CrossCrease: `{ "logo": "nhl27\\crosscrease-x-puckpeak.png", "summary": "…", "lines": [ { "label": "Faceoff", "text": "…", "link": "Faceoff on GitHub", "url": "https://…" } ] }`. The `logo` (relative to the profile file) is drawn after the game's name in the selection bar, as tall as the title, when there is room. `badge` (optional, same rules) is a taller version, for example stacked, drawn in colour on a dark band at the foot of the cover (slightly dimmed while the game is not set up); without it the `logo` is used there. The `logo` also appears, large, with the `summary` and `lines` under **Runtime and online** in **Game settings**. Each line's `url` (https only) becomes a button labelled `link`. With credits, the downloads section is called **Downloads** instead of **CrossCrease downloads**.
- `cover_badge` (optional) is a logo drawn the same way at the foot of the cover for a profile without `credits`, for example the CrossCrease wordmark on NHL 17 (`"nhl17/crosscrease-wordmark.png"`, relative to the profile file).
- `package_install` (optional) lets players install the game from their own package files: `{ "format": "ps4_pkg", "title_ids": ["CUSA04326"], "folder": "%USERPROFILE%\\Documents\\CrossCrease\\NHL 17" }`. `title_ids` limits which games are accepted (empty accepts any); `title_pattern`, a case-insensitive regular expression on the package title (for example `"^NHL\\W*15\\b"`), does the same where the title IDs are not all known; and `folder` is the suggested install location (`{launcher}` and environment variables work). The game is unpacked into `<folder>\<title id>` and its update into `<folder>\<title id>-UPDATE`, and the game's location is saved for the profile.
- `crash_reports` (optional) enables crash reports for the game: `{ "crash_file": "{data}\\user\\log\\crash.txt", "log_files": ["{data}\\user\\log\\nhl17_log.txt"] }`. `crash_file` is where the game's runtime leaves a few `key=value` lines when it crashes (`kind`, `code`, `address`, `time`, `version`); after the player answered, CrossCrease renames it to `crash.previous.txt`. Set `newest_log_only` to true when `log_files` lists alternate filenames for the same log, newest format first. Older profiles keep all listed logs. The last 256 KB of `log_files` (shared between them) can go with a report. Without this field, **Report a problem…** still works, without a log.
- `minimum_versions` (optional) maps a package id to the oldest installed version the profile can start with. An older installed version counts as not installed, so the game shows **Set up** and offers the current download (saves and settings are kept). Use it when a profile starts relying on files that only newer packages contain.
- `launch_options` (optional) add buttons next to Play. Each may list its own `packages` and `settings`, and may override `executable`, `arguments_template` and `working_directory`.
- `settings` (optional) are values asked for once in a small dialog and saved per user. `play_settings` lists the ones **Play** asks for before the first launch; a launch option asks for its own `settings`. `pattern` is a regular expression the value must match; values can never contain quotes. `default` pre-fills the field. `"secret": true` masks the field and stores the value encrypted for the Windows user (DPAPI, `dpapi:` prefix in `settings.json`); a value that cannot be decrypted, for example after copying the file to another PC, counts as missing and is asked for again. A secret value is never put on a command line: `{setting:<id>}` expands to nothing for it, and the launched program receives it in the environment variable `CROSSCREASE_SETTING_<ID>` (the id in upper case, other characters than letters, digits and `_` replaced by `_`; `password` becomes `CROSSCREASE_SETTING_PASSWORD`). Environment variables in a template are expanded before setting values are inserted, so a value containing `%` is passed unchanged.
- `advanced` (optional, on a setting): `true` for a value players rarely change, such as a server address. Game settings shows it under **Advanced**, closed until the player opens it; it is still asked for normally when it is missing.
- `on_change` (optional, on a setting) runs a program when the player changes a saved value, for example to rename an online ID on the server. Saving then shows a dialog with `title`, a primary button `action_label` (with `action_note`) that runs the program, a button `skip_label` (with `skip_note`, default **Just save**) that only saves, and Cancel. Labels and notes may use `{previous}` and `{value}`. `executable` and `arguments_template` work like a launch's, also with `{previous}` and `{value}`; `{setting:<id>}` and secret environment variables see the values being saved. The program runs hidden for at most 60 seconds. Exit code 0 means success and saves; otherwise nothing is saved. Its last line of output is shown to the player either way. It is only offered when the earlier value was valid.
- `required_game_version` (optional) pins Play to a PS4 APP_VER. Set it alongside `package_install.title_ids`, omit the game update toggle and use a runtime that loads updates by default. Previous toggle preferences are ignored. NHL 17 US requires 01.08. Leave the pin unset for NHL 20 to preserve its existing launch choices. Update the profile and regional catalog entries together. Run `python tools/test_game_version.py dist` after building.
- `optional_update_regions` maps a supported title ID to its exact base content ID. With no mapping the version requirement is unchanged. For NHL 17 EU this allows a valid base or matching installed patch while no EU download exists. A mismatched or incomplete overlay still blocks launch. The optional_update_toggle field supplies the existing toggle only for an exact regional match. Remove both when a matching download has been verified.
- `toggles` (optional) are per-game on/off choices, shown in **Game settings** and the right-click menu. Each has an `id`, `label`, `description` and `default`. `revision` (optional, default 0) resets everyone's saved choice to `default` once: a saved value only counts if it was saved under the same revision, so raise it when changing a toggle's default for existing players. `arguments_on` / `arguments_off` are appended to the launch command. `launches` lists the launches it applies to (`"play"` is the main Play button; other values are `launch_options` ids). `"requires": "game_update"` only offers the toggle when an update folder (`<game folder>-UPDATE` or `-patch`) exists.
- `choices` (optional) are per-game choices between several values, shown as drop-down lists under **Game options** in **Game settings** and as submenus in the right-click menu. Each has an `id`, `label`, `description`, `default` (an option's `value`; the first option if missing) and `options`, a list of `{ "value": …, "label": …, "arguments": … }`, each with an optional `minimum_versions` of its own for an option added later (with an older package that option cannot be picked, is listed with a hint to update, and the default option is used instead); the chosen option's `arguments` are appended to the launch command (keep the default option's empty so older runtimes are not affected). `revision` and `launches` work as for toggles. `minimum_versions` (optional, like the profile's) names the oldest installed package versions that understand the arguments: with an older package the choice is shown disabled with a hint to update, and the default option is used. The choice is saved as `choice:<id>` in the game's `settings.json`. NHL 17 and NHL 20 use this for **Display mode** (borderless fullscreen by default, or windowed; needs runtime 0.4.26 and 0.2.20). NHL 17 uses it for **Render resolution** (720p, 900p, 1080p, 1440p; 720p needs runtime 0.4.11) and **Frame rate** (60, 120).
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
