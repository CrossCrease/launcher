<?php

namespace App\Support;

use Illuminate\Support\Facades\Cache;
use Illuminate\Support\Facades\Http;
use Throwable;

/**
 * CrossCreaseNet, read only: this PC's CrossCrease ID (the file the desktop launcher and the games
 * share) and its friends, with where each one is. Joining, signing in and changing friends stay in
 * the desktop launcher and the games' F3 panel.
 */
class CrossCreaseNet
{
    /** @return array{id: string, name: string, secret: string}|null */
    public static function id(): ?array
    {
        $file = config('crosscrease.id_file');
        if (! is_file($file)) return null;
        $doc = json_decode((string) @file_get_contents($file), true);
        if (! is_array($doc)) return null;
        $id = ['id' => (string) ($doc['id'] ?? ''), 'name' => (string) ($doc['name'] ?? ''), 'secret' => (string) ($doc['secret'] ?? '')];
        if (! preg_match('/^[0-9a-f]{32}$/', $id['id']) || ! preg_match('/^[0-9a-f]{64}$/', $id['secret']) || $id['name'] === '') return null;
        return $id;
    }

    /**
     * The ID's friends, requests and its names in each game (op "state"), kept 15 seconds.
     *
     * @return array{self: array, friends: array, incoming: array, outgoing: array, error: ?string}|null
     */
    public static function state(): ?array
    {
        $id = self::id();
        if (! $id) return null;
        return Cache::remember('crosscrease:net:'.$id['id'], 15, function () use ($id) {
            [$status, $answer] = self::call($id, ['op' => 'state']);
            if ($status !== 200) {
                return ['self' => [], 'friends' => [], 'incoming' => [], 'outgoing' => [],
                    'error' => $status === 0 ? 'CrossCreaseNet could not be reached.' : ($answer['error'] ?? 'CrossCreaseNet answered '.$status.'.')];
            }
            $friends = array_map([self::class, 'person'], $answer['friends'] ?? []);
            usort($friends, fn ($a, $b) => [$a['online'] ? 0 : 1, strtolower($a['name'])] <=> [$b['online'] ? 0 : 1, strtolower($b['name'])]);
            $links = [];
            foreach ($answer['self']['links'] ?? [] as $link) {
                if (isset($link['game'], $link['name'])) $links[$link['game']] = $link['name'];
            }
            return [
                'self' => ['name' => $id['name'], 'id' => $id['id'], 'links' => $links],
                'friends' => $friends,
                'incoming' => array_map([self::class, 'person'], $answer['incoming'] ?? []),
                'outgoing' => array_map([self::class, 'person'], $answer['outgoing'] ?? []),
                'error' => null,
            ];
        });
    }

    /** This player's name in each game: CrossCreaseNet links, else the game's online ID. */
    public static function ownNames(): array
    {
        $names = self::state()['self']['links'] ?? [];
        foreach (Library::games() as $id => $game) {
            if (! isset($names[$id]) && ($online = Library::onlineId($id))) $names[$id] = $online;
        }
        return $names;
    }

    private static function person(array $item): array
    {
        $status = (string) ($item['status'] ?? 'offline');
        $links = [];
        foreach ($item['links'] ?? [] as $link) {
            if (isset($link['game'], $link['name'])) $links[$link['game']] = $link['name'];
        }
        return [
            'id' => (string) ($item['id'] ?? ''),
            'name' => (string) ($item['name'] ?? ''),
            'status' => $status,
            'online' => $status !== 'offline' && $status !== '',
            'game' => (string) ($item['game'] ?? ''),
            'gameName' => (string) ($item['gameName'] ?? ''),
            'where' => self::where($item['where'] ?? null),
            'links' => $links,
        ];
    }

    /** "Online Versus · Canadiens 2-1 Leafs · 2nd 12:59", as the desktop launcher writes it. */
    private static function where(mixed $where): string
    {
        if (! is_array($where)) return '';
        $label = is_string($where['label'] ?? null) ? $where['label'] : '';
        if (is_int($where['homeScore'] ?? null) && is_int($where['awayScore'] ?? null)) {
            $home = ($where['home'] ?? '') ?: 'Home';
            $away = ($where['away'] ?? '') ?: 'Away';
            $label .= ($label === '' ? '' : ' · ').$home.' '.$where['homeScore'].'-'.$where['awayScore'].' '.$away;
            $time = trim(($where['period'] ?? '').' '.($where['clock'] ?? ''));
            if ($time !== '') $label .= ' · '.$time;
        }
        return $label;
    }

    /** What a friend is doing, in the desktop launcher's words. */
    public static function statusText(array $p): string
    {
        if (! $p['online']) return 'Offline';
        if ($p['status'] === 'launcher') return 'In the launcher';
        $activity = $p['where'] !== '' ? $p['where'] : match ($p['status']) {
            'match' => 'In a match',
            'searching' => 'Searching Online Versus',
            'versus' => 'In Online Versus',
            'chel' => $p['game'] === 'nhl27' ? 'In World of CHEL' : 'In EASHL',
            default => 'Online',
        };
        $text = $p['game'] !== '' ? (Library::game($p['game'])['name'] ?? strtoupper($p['game'])) : '';
        if ($p['gameName'] !== '' && $p['gameName'] !== $p['name']) $text .= ($text === '' ? 'As ' : ' as ').$p['gameName'];
        return $text === '' ? $activity : $text.' · '.$activity;
    }

    /** A request signed with this PC's secret, as the desktop launcher signs it. */
    private static function call(array $id, array $data): array
    {
        $data['rid'] = bin2hex(random_bytes(16)); // the service refuses a signature it has seen
        $payload = json_encode($data, JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE);
        $stamp = time();
        $signature = hash_hmac('sha256', "crosscrease-id-v1\n".$stamp."\n".$payload, $id['secret']);
        try {
            $response = Http::withHeaders(['User-Agent' => 'CrossCrease-Launcher-Web/'.Launcher::VERSION])
                ->timeout(10)->post(config('crosscrease.id_url'), ['id' => $id['id'], 'time' => $stamp, 'payload' => $payload, 'signature' => $signature]);
            return [$response->status(), $response->json() ?? []];
        } catch (Throwable) {
            return [0, []];
        }
    }
}
