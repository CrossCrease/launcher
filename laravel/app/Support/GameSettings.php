<?php

namespace App\Support;

/**
 * A game's settings, kept where the desktop launcher keeps them: %LOCALAPPDATA%\CrossCrease\games\<id>\settings.json,
 * one string per key. The keys are the launcher's own:
 *
 *   toggle:<id>, toggle:<id>:revision   a Play toggle ("true" or "false")
 *   choice:<id>, choice:<id>:revision   a Play choice (the option's value)
 *   <setting id>                        a Player setting (NHL 17's online_id, server_address, ...)
 *
 * Secret settings (the password) are encrypted for the Windows user by CrossCrease.exe ("dpapi:..."). This app never
 * reads or writes them: they keep their stored value and are changed in CrossCrease. Every other key is left as it
 * was, so the two launchers can share the file.
 */
class GameSettings
{
    public function __construct(public readonly string $id, public readonly array $profile) {}

    public static function for(string $id): ?self
    {
        if (! preg_match('/^[a-z0-9_-]{1,40}$/', $id)) return null;
        $file = config('crosscrease.profiles').DIRECTORY_SEPARATOR.$id.'.json';
        $profile = self::json($file);
        if (($profile['id'] ?? null) !== $id || strcasecmp($profile['status'] ?? '', 'planned') === 0) return null;
        return new self($id, $profile);
    }

    public function file(): string
    {
        return config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'games'.DIRECTORY_SEPARATOR.$this->id.DIRECTORY_SEPARATOR.'settings.json';
    }

    /** The stored values, keys as written (the launcher compares them ignoring case). */
    public function values(): array
    {
        return array_filter(self::json($this->file()), fn ($v, $k) => is_string($k) && is_string($v), ARRAY_FILTER_USE_BOTH);
    }

    private function value(string $key, ?array $values = null): ?string
    {
        foreach ($values ?? $this->values() as $k => $v) if (strcasecmp($k, $key) === 0) return $v;
        return null;
    }

    /** Writes the given keys (null removes one) and keeps every other key as it is. */
    public function put(array $changes): void
    {
        $values = $this->values();
        foreach ($changes as $key => $value) {
            foreach (array_keys($values) as $k) if (strcasecmp($k, $key) === 0) unset($values[$k]);
            if ($value !== null) $values[$key] = (string) $value;
        }
        $file = $this->file();
        if (! is_dir(dirname($file)) && ! @mkdir(dirname($file), 0777, true)) throw new \RuntimeException('Could not create '.dirname($file).'.');
        $temporary = $file.'.'.bin2hex(random_bytes(6)).'.tmp';
        if (@file_put_contents($temporary, json_encode((object) $values, JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE)) === false) {
            throw new \RuntimeException('Could not write '.$file.'.');
        }
        if (! @rename($temporary, $file)) {
            @unlink($temporary);
            throw new \RuntimeException('Could not save '.$file.': is it open in another program?');
        }
    }

    // ----- Play: toggles and choices ----------------------------------------------------------

    /** @return array<int, array> the toggles, each with its current value and whether it applies on this PC */
    public function toggles(?string $root): array
    {
        $values = $this->values();
        $out = [];
        foreach ($this->profile['toggles'] ?? [] as $t) {
            if (! is_array($t) || ! is_string($t['id'] ?? null) || $t['id'] === '') continue;
            $revision = (int) ($t['revision'] ?? 0);
            $saved = $this->value('toggle:'.$t['id'], $values);
            $on = (int) $this->value('toggle:'.$t['id'].':revision', $values) === $revision && in_array(strtolower((string) $saved), ['true', 'false'], true)
                ? strtolower($saved) === 'true' : (bool) ($t['default'] ?? false);
            $available = true;
            $note = null;
            if (strcasecmp($t['requires'] ?? '', 'game_update') === 0) {
                $update = self::gameUpdateVersion($root);
                $available = $update !== null;
                $note = $update !== null ? 'Update '.$update.' found next to the game.' : 'No game update next to the game, so the base game starts.';
            }
            $out[] = ['id' => $t['id'], 'label' => $t['label'] ?? $t['id'], 'description' => $t['description'] ?? '', 'on' => $on, 'available' => $available, 'note' => $note];
        }
        return $out;
    }

    public function setToggle(string $id, bool $on): bool
    {
        foreach ($this->profile['toggles'] ?? [] as $t) {
            if (! is_array($t) || ($t['id'] ?? null) !== $id) continue;
            $revision = (int) ($t['revision'] ?? 0);
            $this->put(['toggle:'.$id => $on ? 'true' : 'false', 'toggle:'.$id.':revision' => $revision !== 0 ? (string) $revision : null]);
            return true;
        }
        return false;
    }

    /** @return array<int, array> the choices, each with its options, the saved and the effective option */
    public function choices(): array
    {
        $values = $this->values();
        $out = [];
        foreach ($this->profile['choices'] ?? [] as $c) {
            if (! is_array($c) || ! is_string($c['id'] ?? null) || empty($c['options']) || ! is_array($c['options'])) continue;
            $options = array_values(array_filter($c['options'], fn ($o) => is_array($o) && is_string($o['value'] ?? null) && $o['value'] !== ''));
            if (! $options) continue;
            $find = fn (?string $v) => $v === null ? null : collect($options)->first(fn ($o) => strcasecmp($o['value'], $v) === 0);
            $default = $find($c['default'] ?? null) ?? $options[0];
            $revision = (int) ($c['revision'] ?? 0);
            $saved = (int) $this->value('choice:'.$c['id'].':revision', $values) === $revision ? $find($this->value('choice:'.$c['id'], $values)) : null;
            $problem = $this->versionProblem($c['minimum_versions'] ?? null, 'Needs');
            $list = [];
            foreach ($options as $o) {
                $list[] = ['value' => $o['value'], 'label' => $o['label'] ?? $o['value'], 'problem' => $this->versionProblem($o['minimum_versions'] ?? null, ($o['label'] ?? $o['value']).' needs')];
            }
            $current = $saved ?? $default;
            // What the next launch uses: the saved option when the installed downloads understand it.
            $effective = $problem !== null || $this->versionProblem($current['minimum_versions'] ?? null, '') !== null ? $default : $current;
            $out[] = [
                'id' => $c['id'], 'label' => $c['label'] ?? $c['id'], 'description' => $c['description'] ?? '',
                'options' => $list, 'value' => $effective['value'], 'default' => $default['value'], 'problem' => $problem,
            ];
        }
        return $out;
    }

    public function setChoice(string $id, string $value): ?string
    {
        foreach ($this->choices() as $c) {
            if ($c['id'] !== $id) continue;
            if ($c['problem']) return $c['problem'];
            $option = collect($c['options'])->first(fn ($o) => strcasecmp($o['value'], $value) === 0);
            if (! $option) return 'Unknown option.';
            if ($option['problem']) return $option['problem'];
            $revision = (int) (collect($this->profile['choices'])->first(fn ($x) => ($x['id'] ?? null) === $id)['revision'] ?? 0);
            $this->put(['choice:'.$id => $option['value'], 'choice:'.$id.':revision' => $revision !== 0 ? (string) $revision : null]);
            return null;
        }
        return 'Unknown setting.';
    }

    // ----- Player settings --------------------------------------------------------------------

    /** @return array<int, array> the profile's settings; secret ones show only whether they are set */
    public function playerSettings(): array
    {
        $values = $this->values();
        $out = [];
        foreach ($this->profile['settings'] ?? [] as $s) {
            if (! is_array($s) || ! is_string($s['id'] ?? null) || $s['id'] === '') continue;
            $secret = (bool) ($s['secret'] ?? false);
            $saved = $this->value($s['id'], $values);
            $out[] = [
                'id' => $s['id'],
                'label' => $s['label'] ?? $s['id'],
                'description' => $s['description'] ?? '',
                'secret' => $secret,
                'set' => $saved !== null && $saved !== '',
                'value' => $secret ? '' : ($saved !== null && self::valid($s, $saved) ? $saved : (string) ($s['default'] ?? '')),
                'saved' => $secret ? null : $saved,
                'pattern' => $s['pattern'] ?? null,
                'change' => is_array($s['on_change'] ?? null) ? $s['on_change'] : null,
            ];
        }
        return $out;
    }

    /**
     * Saves plain (not secret) settings. Returns problems by setting id; nothing is saved when there are any.
     *
     * @param  array<string, string>  $typed
     * @return array<string, string>
     */
    public function savePlayer(array $typed): array
    {
        $problems = [];
        $changes = [];
        foreach ($this->profile['settings'] ?? [] as $s) {
            $id = $s['id'] ?? null;
            if (! is_string($id) || ! array_key_exists($id, $typed) || ! empty($s['secret'])) continue;
            $value = trim((string) $typed[$id]);
            if ($value === '') { $changes[$id] = null; continue; }
            if (! self::valid($s, $value)) { $problems[$id] = $s['description'] ?? 'Not a valid value.'; continue; }
            $changes[$id] = $value;
        }
        if (! $problems && $changes) $this->put($changes);
        return $problems;
    }

    public function setting(string $id): ?array
    {
        foreach ($this->profile['settings'] ?? [] as $s) if (is_array($s) && strcasecmp($s['id'] ?? '', $id) === 0) return $s;
        return null;
    }

    public static function valid(array $setting, string $value): bool
    {
        if ($value === '' || str_contains($value, '"')) return false;
        $pattern = $setting['pattern'] ?? '';
        if (! is_string($pattern) || $pattern === '') return true;
        // .NET and PCRE agree on the simple patterns profiles use; anchored, without delimiters.
        return @preg_match('~'.str_replace('~', '\~', $pattern).'~u', $value) === 1;
    }

    // ----- Downloads and game files -----------------------------------------------------------

    /** @return array<string, ?string> installed version of each of the profile's packages */
    public function installed(): array
    {
        $folder = config('crosscrease.data_dir').DIRECTORY_SEPARATOR.'games'.DIRECTORY_SEPARATOR.$this->id.DIRECTORY_SEPARATOR.'packages';
        $registry = array_change_key_case(self::json($folder.DIRECTORY_SEPARATOR.'installed.json'));
        $out = [];
        foreach ($this->profile['packages'] ?? [] as $package) {
            if (! is_string($package)) continue;
            $version = $registry[strtolower($package)]['version'] ?? null;
            $out[$package] = is_string($version) && is_dir($folder.DIRECTORY_SEPARATOR.$package.DIRECTORY_SEPARATOR.$version) ? $version : null;
        }
        return $out;
    }

    private function versionProblem(mixed $minimum, string $lead): ?string
    {
        if (! is_array($minimum)) return null;
        $installed = $this->installed();
        foreach ($minimum as $package => $needed) {
            $have = $installed[$package] ?? null;
            if ($have === null || ! is_string($needed) || $needed === '') continue;
            if (version_compare($have, $needed, '<')) {
                return trim($lead.' CrossCrease '.$package.' '.$needed.' or newer (installed: '.$have.'). Update it in CrossCrease.');
            }
        }
        return null;
    }

    /** The version of the game update beside the game folder (<game>-UPDATE or <game>-patch), as the launcher finds it. */
    public static function gameUpdateVersion(?string $root): ?string
    {
        if (! $root) return null;
        $root = rtrim($root, '\\/');
        foreach (['-UPDATE', '-patch'] as $suffix) {
            $sfo = $root.$suffix.DIRECTORY_SEPARATOR.'sce_sys'.DIRECTORY_SEPARATOR.'param.sfo';
            $version = self::paramSfo($sfo)['APP_VER'] ?? null;
            if (is_string($version) && trim($version) !== '') return trim($version);
        }
        return null;
    }

    /** The text entries of a PlayStation param.sfo. */
    public static function paramSfo(string $file): array
    {
        if (! is_file($file) || filesize($file) > 65536) return [];
        $data = (string) @file_get_contents($file);
        if (strlen($data) < 20 || substr($data, 0, 4) !== "\0PSF") return [];
        ['k' => $keys, 'd' => $values, 'n' => $count] = unpack('Vk/Vd/Vn', substr($data, 8, 12));
        $out = [];
        for ($i = 0; $i < min($count, 256); $i++) {
            $entry = substr($data, 20 + $i * 16, 16);
            if (strlen($entry) < 16) break;
            $e = unpack('vkey/vformat/Vlength/Vmax/Voffset', $entry);
            $nameEnd = strpos($data, "\0", $keys + $e['key']);
            if ($nameEnd === false) break;
            $name = substr($data, $keys + $e['key'], $nameEnd - $keys - $e['key']);
            if ($e['format'] === 0x0204 || $e['format'] === 0x0004) $out[$name] = rtrim(substr($data, $values + $e['offset'], $e['length']), "\0");
        }
        return $out;
    }

    private static function json(string $file): array
    {
        if (! is_file($file)) return [];
        $text = preg_replace('/^\xEF\xBB\xBF/', '', (string) @file_get_contents($file));
        $data = json_decode($text, true);
        return is_array($data) ? $data : [];
    }
}
