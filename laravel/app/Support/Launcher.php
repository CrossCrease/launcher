<?php

namespace App\Support;

/**
 * The desktop launcher (CrossCrease.exe) and this app's own settings.
 *
 * Play never starts a game itself: it runs "CrossCrease.exe --play <game id>", the same command a
 * desktop shortcut runs. The desktop launcher then starts the game exactly like its Play button
 * (settings, toggles, updates), or opens with that game selected when it still needs setting up.
 */
class Launcher
{
    public const VERSION = '0.1.0';

    /** This app's settings, kept with the desktop launcher's data (never in the repository). */
    public static function settingsFile(): string
    {
        return config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'web-launcher.json';
    }

    public static function settings(): array
    {
        $file = self::settingsFile();
        if (! is_file($file)) return [];
        $data = json_decode((string) @file_get_contents($file), true);
        return is_array($data) ? $data : [];
    }

    public static function saveSetting(string $key, mixed $value): void
    {
        $settings = self::settings();
        if ($value === null || $value === '') unset($settings[$key]);
        else $settings[$key] = $value;
        $file = self::settingsFile();
        @mkdir(dirname($file), 0777, true);
        $temporary = $file.'.'.bin2hex(random_bytes(6)).'.tmp';
        file_put_contents($temporary, json_encode($settings, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES)."\n");
        rename($temporary, $file);
    }

    /** A usable CrossCrease.exe path, or null. */
    public static function valid(?string $path): ?string
    {
        if (! $path) return null;
        $path = trim($path, " \t\"");
        if (str_contains($path, '"') || strcasecmp(basename($path), 'CrossCrease.exe') !== 0) return null;
        return is_file($path) ? realpath($path) : null;
    }

    /**
     * Where CrossCrease.exe is: the configured path, the one chosen in Settings, the repository's
     * build, or a search of Documents\CrossCrease (up to three folders deep).
     *
     * @return array{path: ?string, source: string}
     */
    public static function find(): array
    {
        if ($path = self::valid(config('crosscrease.launcher'))) return ['path' => $path, 'source' => 'CROSSCREASE_LAUNCHER'];
        if ($path = self::valid(self::settings()['launcher'] ?? null)) return ['path' => $path, 'source' => 'Settings'];
        if ($path = self::valid(dirname(base_path()).'\\dist\\CrossCrease.exe')) return ['path' => $path, 'source' => 'This repository\'s build'];
        $home = getenv('USERPROFILE');
        if ($home) {
            foreach ([$home.'\\Documents\\CrossCrease', $home.'\\Desktop\\CrossCrease', $home.'\\Downloads\\CrossCrease'] as $root) {
                if ($path = self::search($root, 3)) return ['path' => $path, 'source' => 'Found in '.$root];
            }
        }
        return ['path' => null, 'source' => ''];
    }

    private static function search(string $folder, int $depth): ?string
    {
        if (! is_dir($folder)) return null;
        if ($path = self::valid($folder.'\\CrossCrease.exe')) return $path;
        if ($depth <= 0) return null;
        foreach (@scandir($folder) ?: [] as $entry) {
            if ($entry[0] === '.' || ! is_dir($folder.'\\'.$entry)) continue;
            // Game folders are large and never hold the launcher.
            if (preg_match('/^(CUSA\d+|PPSA\d+|packages|games|covers|logs)/i', $entry)) continue;
            if ($path = self::search($folder.'\\'.$entry, $depth - 1)) return $path;
        }
        return null;
    }

    /**
     * Hands a game to the desktop launcher (null: just opens it). Returns null when it started,
     * or a message for the player.
     */
    public static function open(?string $gameId = null): ?string
    {
        $exe = self::find()['path'];
        if (! $exe) return 'CrossCrease.exe was not found. Choose it in Settings.';
        if ($gameId !== null && ! preg_match('/^[a-z0-9_-]{1,40}$/', $gameId)) return 'Unknown game.';
        if (PHP_OS_FAMILY !== 'Windows') return 'The desktop launcher runs on Windows.';
        // Started directly (no shell, the arguments as a list) with nothing connected back to this
        // request, so the page answers at once while CrossCrease and the game keep running.
        $command = [$exe];
        if ($gameId) array_push($command, '--play', $gameId);
        $null = ['file', 'NUL', 'r'];
        $process = @proc_open($command, [$null, ['file', 'NUL', 'w'], ['file', 'NUL', 'w']], $pipes, dirname($exe), null, ['bypass_shell' => true]);
        if (! is_resource($process)) return 'CrossCrease.exe could not be started.';
        // No proc_close(): that would wait for the launcher to exit.
        return null;
    }
}
