<?php

namespace App\Support;

/**
 * The CrossCrease library: every game profile, and whether it is ready on this PC. It reads what
 * the desktop launcher keeps (saved game locations, downloaded packages, covers) and never
 * changes any of it.
 */
class Library
{
    public const READY = 'ready';
    public const DOWNLOAD = 'download';   // the game is found; CrossCrease still downloads its runtime
    public const SETUP = 'setup';         // the game is not found yet
    public const PLANNED = 'planned';     // coming to CrossCrease later

    public const STATE_LABELS = [
        self::READY => 'Ready to play',
        self::DOWNLOAD => 'Set up',
        self::SETUP => 'Set up',
        self::PLANNED => 'Coming later',
    ];

    /** @var array<string, array>|null */
    private static ?array $games = null;

    /** @return array<string, array> every game, by id, oldest first */
    public static function games(): array
    {
        if (self::$games !== null) return self::$games;
        $folder = config('crosscrease.profiles');
        $locations = self::json(config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'locations.json');
        $games = [];
        foreach (glob($folder.DIRECTORY_SEPARATOR.'*.json') ?: [] as $file) {
            $profile = self::json($file);
            $id = $profile['id'] ?? '';
            if (! preg_match('/^[a-z0-9_-]{1,40}$/', $id)) continue;
            $games[$id] = self::entry($profile, $locations[$id] ?? null);
        }
        uasort($games, fn ($a, $b) => [$a['year'], $a['name']] <=> [$b['year'], $b['name']]);
        return self::$games = $games;
    }

    /** Reads the profiles and the launcher's data again on the next call (tests, a changed folder). */
    public static function forget(): void
    {
        self::$games = null;
    }

    public static function game(?string $id): ?array
    {
        return $id !== null ? (self::games()[$id] ?? null) : null;
    }

    private static function entry(array $profile, ?string $saved): array
    {
        $id = $profile['id'];
        $planned = strcasecmp($profile['status'] ?? '', 'planned') === 0;
        $location = null;
        $state = self::PLANNED;
        $missing = [];
        if (! $planned) {
            $location = self::locate($profile, $saved);
            $missing = $location ? self::missingPackages($id, $profile['packages'] ?? [], $profile['minimum_versions'] ?? []) : [];
            $state = ! $location ? self::SETUP : ($missing ? self::DOWNLOAD : self::READY);
        }
        // "NHL 17" came out in 2016: the year a game is named after is the season it ends.
        $number = preg_match('/(\d{2})\s*$/', $profile['name'] ?? '', $m) ? (int) $m[1] : 0;
        $credits = $profile['credits'] ?? [];
        return [
            'id' => $id,
            'name' => $profile['name'] ?? $id,
            'system' => $profile['system'] ?? '',
            'description' => $profile['description'] ?? '',
            'accent' => preg_match('/^#[0-9a-fA-F]{6}$/', $profile['accent'] ?? '') ? $profile['accent'] : '#27C9B3',
            'year' => $number ? 2000 + $number - 1 : 0,
            'season' => $number ? sprintf('20%02d–%02d', $number - 1, $number) : '',
            'state' => $state,
            'stateLabel' => self::STATE_LABELS[$state],
            'location' => $location,
            'missing' => $missing,
            'playLabel' => $profile['play_label'] ?? 'Play',
            'runtimeName' => $profile['runtime_name'] ?? null,
            'partner' => $credits['summary'] ?? null,
            'creditLines' => $credits['lines'] ?? [],
            'badge' => self::asset($id, $credits['badge'] ?? $profile['cover_badge'] ?? null),
            'logo' => self::asset($id, $credits['logo'] ?? null),
            'online' => ! empty($profile['play_settings']) || isset($profile['app_install']),
            'early' => ! $planned && empty($profile['play_settings']) && ! isset($profile['app_install']),
        ];
    }

    /** A profile image (cover badge, partner logo) as "<game>/<file>", if it exists. */
    private static function asset(string $id, ?string $relative): ?string
    {
        if (! $relative) return null;
        $relative = str_replace('/', '\\', $relative);
        $file = basename($relative);
        $path = config('crosscrease.profiles').DIRECTORY_SEPARATOR.$id.DIRECTORY_SEPARATOR.$file;
        return is_file($path) && preg_match('/^[A-Za-z0-9._-]+\.png$/', $file) ? $id.'/'.$file : null;
    }

    /** The game's folder: the one saved in the desktop launcher, or one of the profile's search roots. */
    private static function locate(array $profile, ?string $saved): ?string
    {
        $required = $profile['required_file_relative'] ?? null;
        $candidates = [];
        if ($saved) $candidates[] = $saved;
        foreach ($profile['search_roots'] ?? [] as $root) $candidates[] = self::expand($root);
        foreach ($candidates as $folder) {
            if (! $folder) continue;
            if (is_file($folder) && $required && strcasecmp(basename($folder), basename($required)) === 0) return dirname($folder);
            if (is_dir($folder) && (! $required || is_file($folder.DIRECTORY_SEPARATOR.$required))) return realpath($folder) ?: $folder;
        }
        return null;
    }

    /** %VAR% and {launcher} in a profile path. */
    private static function expand(string $path): ?string
    {
        $exe = Launcher::find()['path'];
        if (str_contains($path, '{launcher}')) {
            if (! $exe) return null;
            $path = str_replace('{launcher}', dirname($exe), $path);
        }
        return preg_replace_callback('/%([A-Za-z0-9_]+)%/', fn ($m) => getenv($m[1]) ?: $m[0], $path);
    }

    /**
     * The profile's packages (the runtime) that the desktop launcher still has to download: not
     * installed, or older than the profile's minimum_versions. Returns "runtime" or "runtime 0.1.0 → 0.4.6".
     */
    private static function missingPackages(string $id, array $packages, array $minimum): array
    {
        if (! $packages) return [];
        $folder = config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'games'.DIRECTORY_SEPARATOR.$id.DIRECTORY_SEPARATOR.'packages';
        $installed = array_change_key_case(self::json($folder.DIRECTORY_SEPARATOR.'installed.json'));
        $missing = [];
        foreach ($packages as $package) {
            $version = $installed[strtolower($package)]['version'] ?? null;
            if (! is_string($version) || ! is_dir($folder.DIRECTORY_SEPARATOR.$package.DIRECTORY_SEPARATOR.$version)) {
                $missing[] = $package;
                continue;
            }
            $needed = $minimum[$package] ?? null;
            if (is_string($needed) && version_compare($version, $needed, '<')) $missing[] = $package.' '.$version.' → '.$needed;
        }
        return $missing;
    }

    /** The desktop launcher's cover for a game, if it has one. */
    public static function coverFile(string $id): ?string
    {
        if (! preg_match('/^[a-z0-9_-]{1,40}$/', $id)) return null;
        foreach (['jpg', 'png', 'jpeg'] as $ext) {
            $file = config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'covers'.DIRECTORY_SEPARATOR.$id.'.'.$ext;
            if (is_file($file)) return $file;
        }
        return null;
    }

    /** The online ID set for a game in the desktop launcher (NHL 17's "online_id"), if any. */
    public static function onlineId(string $id): ?string
    {
        $settings = self::json(config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'games'.DIRECTORY_SEPARATOR.$id.DIRECTORY_SEPARATOR.'settings.json');
        $value = $settings['online_id'] ?? null;
        return is_string($value) && preg_match('/^[a-zA-Z0-9_-]{3,16}$/', $value) ? $value : null;
    }

    private static function json(string $file): array
    {
        if (! is_file($file)) return [];
        $text = (string) @file_get_contents($file);
        $text = preg_replace('/^\xEF\xBB\xBF/', '', $text);
        $data = json_decode($text, true);
        return is_array($data) ? $data : [];
    }
}
