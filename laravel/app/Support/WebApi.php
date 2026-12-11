<?php

namespace App\Support;

use Illuminate\Http\Client\Pool;
use Illuminate\Support\Facades\Cache;
use Illuminate\Support\Facades\Http;
use Throwable;

/**
 * The website's public answers (crosscrease.com/dashboard/api/public/), the same ones the
 * website's Stats pages and the desktop launcher read. Answers are cached for a short while.
 */
class WebApi
{
    public ?string $error = null;

    public function stats(): ?array { return $this->get('stats', 'stats'); }

    public function players(): ?array { return $this->get('players', 'players'); }

    public function player(string $game, string $name): ?array
    {
        return $this->get('player?game='.rawurlencode($game).'&name='.rawurlencode($name), 'player');
    }

    public function matches(?string $game = null, ?string $player = null, int $page = 0): ?array
    {
        $query = http_build_query(array_filter(['game' => $game, 'player' => $player, 'page' => $page], fn ($v) => $v !== null));
        return $this->get('matches?'.$query, 'player');
    }

    /** Each game's name, colour, modes and what works, as crosscrease.com shows them. */
    public function gamesList(): array
    {
        $answer = Cache::remember('crosscrease:games-list', config('crosscrease.cache.games'), function () {
            try {
                $response = $this->client()->get(config('crosscrease.games_list'));
                return $response->ok() ? $response->json() : null;
            } catch (Throwable) {
                return null;
            }
        });
        $games = [];
        foreach ($answer['games'] ?? [] as $game) {
            if (isset($game['id'])) $games[$game['id']] = $game;
        }
        return $games;
    }

    /**
     * Several players' answers at once (for games whose server rates no Online Versus games:
     * their leaders come from each player's record). Cached per player like player().
     *
     * @param  string[]  $names
     * @return array<string, array>
     */
    public function playersOf(string $game, array $names): array
    {
        $found = [];
        $missing = [];
        foreach ($names as $name) {
            $kept = Cache::get($this->key('player?game='.rawurlencode($game).'&name='.rawurlencode($name)));
            if ($kept !== null) $found[$name] = $kept;
            else $missing[] = $name;
        }
        if ($missing) {
            try {
                $responses = Http::pool(fn (Pool $pool) => array_map(
                    fn ($name) => $pool->as($name)->withHeaders(['User-Agent' => $this->agent()])->timeout(8)
                        ->get($this->base().'player?game='.rawurlencode($game).'&name='.rawurlencode($name)),
                    $missing
                ));
                foreach ($responses as $name => $response) {
                    if ($response instanceof \Illuminate\Http\Client\Response && $response->ok()) {
                        $found[$name] = $response->json();
                        Cache::put($this->key('player?game='.rawurlencode($game).'&name='.rawurlencode($name)), $found[$name], config('crosscrease.cache.player'));
                    }
                }
            } catch (Throwable) {
                // Leaves out who could not be read; the next look tries again.
            }
        }
        return $found;
    }

    public function get(string $path, string $kind): ?array
    {
        $key = $this->key($path);
        $kept = Cache::get($key);
        if ($kept !== null) return $kept;
        try {
            $response = $this->client()->get($this->base().$path);
        } catch (Throwable) {
            $this->error = 'crosscrease.com could not be reached.';
            return null;
        }
        if ($response->status() === 404) { $this->error = 'Not found.'; return null; }
        if (! $response->ok()) { $this->error = 'crosscrease.com answered '.$response->status().'.'; return null; }
        $answer = $response->json();
        if (! is_array($answer)) { $this->error = 'crosscrease.com sent an answer this version cannot read.'; return null; }
        Cache::put($key, $answer, config('crosscrease.cache.'.$kind, 30));
        return $answer;
    }

    private function key(string $path): string { return 'crosscrease:web:'.sha1($this->base().$path); }

    private function base(): string { return config('crosscrease.web_api'); }

    private function agent(): string { return 'CrossCrease-Launcher-Web/'.Launcher::VERSION.' (https://github.com/CrossCrease/launcher)'; }

    private function client()
    {
        return Http::withHeaders(['User-Agent' => $this->agent(), 'Accept' => 'application/json'])->timeout(8)->connectTimeout(5);
    }
}
