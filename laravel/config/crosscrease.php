<?php

// Where the web launcher finds its data. Everything has a working default; the environment
// variables are for testing and for unusual setups (see README.md, "Settings").

$local = getenv('LOCALAPPDATA') ?: sys_get_temp_dir();
$roaming = getenv('APPDATA') ?: $local;

// Test overrides that send requests elsewhere are accepted only for this PC (as in the
// desktop launcher), so a changed environment cannot send a player's data to another host.
$localOnly = function (?string $value, string $default): string {
    $value = (string) $value;
    return preg_match('#^http://(127\.0\.0\.1|localhost|\[::1\])(:[0-9]{1,5})?(/[A-Za-z0-9/_.-]*)?$#', $value) ? $value : $default;
};

return [
    // The website's public answers (stats, players, matches, live): the same as crosscrease.com uses.
    'web_api' => rtrim($localOnly(env('CROSSCREASE_WEB_API'), 'https://crosscrease.com/dashboard/api/public/'), '/').'/',

    // Each game's name, modes and what works, as crosscrease.com shows them.
    'games_list' => 'https://crosscrease.com/assets/games.json',

    // The CrossCrease ID service (CrossCreaseNet: friends and where they are).
    'id_url' => $localOnly(env('CROSSCREASE_ID_URL'), 'https://net.crosscrease.com/v1'),

    // This PC's CrossCrease ID, shared by the desktop launcher and every game.
    'id_file' => env('CROSSCREASE_ID_FILE') ?: $roaming.DIRECTORY_SEPARATOR.'CrossCrease'.DIRECTORY_SEPARATOR.'crosscrease-id.json',

    // The desktop launcher's data folder: saved game locations, covers, downloaded packages.
    'data_dir' => env('CROSSCREASE_DATA_DIRECTORY') ?: $local.DIRECTORY_SEPARATOR.'CrossCrease',

    // The game profiles. They sit next to this app in the launcher repository.
    'profiles' => env('CROSSCREASE_PROFILES') ?: dirname(base_path()).DIRECTORY_SEPARATOR.'profiles',

    // The launcher repository's brand images (logo, wordmark).
    'assets' => dirname(base_path()).DIRECTORY_SEPARATOR.'assets',

    // CrossCrease.exe, the desktop launcher: Play hands the game to it ("--play <game id>"),
    // so a game starts exactly as it does from the desktop launcher. Found by itself when empty.
    'launcher' => env('CROSSCREASE_LAUNCHER', ''),

    // The desktop window's secret for this session (set by CrossCreaseApp.exe). When set, every request must carry it.
    'app_token' => (string) env('CROSSCREASE_APP_TOKEN', ''),

    // How long answers from crosscrease.com are kept, in seconds.
    'cache' => [
        'live' => 8,
        'stats' => 30,
        'players' => 60,
        'player' => 120,
        'games' => 3600,
    ],
];
