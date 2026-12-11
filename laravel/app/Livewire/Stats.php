<?php

namespace App\Livewire;

use App\Support\CrossCreaseNet;
use App\Support\Library;
use App\Support\WebApi;
use Livewire\Attributes\Title;
use Livewire\Attributes\Url;
use Livewire\Component;

#[Title('Stats')]
class Stats extends Component
{
    #[Url(except: '')]
    public string $game = '';

    #[Url(except: '')]
    public string $player = '';

    /** Pages of the player's games shown (ten a page here, the website's pages behind it). */
    public int $shown = 10;

    public function choose(string $name): void
    {
        $this->player = $name;
        $this->shown = 10;
    }

    public function chooseGame(string $id): void
    {
        $this->game = $id;
        $this->player = '';
        $this->shown = 10;
    }

    public function showMore(): void { $this->shown += 20; }

    public function render(WebApi $web)
    {
        $answer = $web->players();
        $entries = [];
        foreach ($answer['games'] ?? [] as $entry) $entries[$entry['game']] = $entry['players'] ?? [];
        $own = CrossCreaseNet::ownNames();
        $has = fn ($id, $name) => $name !== null && collect($entries[$id] ?? [])->contains(fn ($p) => strcasecmp($p['name'] ?? '', $name) === 0);

        // Opening Stats: your own profile, in a game where you have played, else the first game.
        if (! isset($entries[$this->game])) {
            $this->game = collect(array_keys($entries))->first(fn ($id) => $has($id, $own[$id] ?? null)) ?? (array_key_first($entries) ?? '');
        }
        $mine = $own[$this->game] ?? null;
        if ($this->player === '') $this->player = $has($this->game, $mine) ? $mine : (($entries[$this->game][0]['name'] ?? '') ?: '');

        // You first, then online players, then the most games.
        $players = $entries[$this->game] ?? [];
        usort($players, fn ($a, $b) => [
            $mine !== null && strcasecmp($b['name'], $mine) === 0, ! empty($b['online']), $b['games'] ?? 0,
        ] <=> [
            $mine !== null && strcasecmp($a['name'], $mine) === 0, ! empty($a['online']), $a['games'] ?? 0,
        ]);

        $profile = $this->player !== '' ? $web->player($this->game, $this->player) : null;
        $profileError = $profile === null && $this->player !== '' ? ($web->error === 'Not found.' ? 'No stats for '.$this->player.' in '.(Library::game($this->game)['name'] ?? $this->game).' yet.' : $web->error) : null;

        // Every game of the player, from the website's match list, as many pages as are shown.
        $games = [];
        $total = 0;
        $more = false;
        if ($profile) {
            for ($page = 0; count($games) < $this->shown; $page++) {
                $list = $web->matches($this->game, $this->player, $page);
                if (! $list) break;
                foreach ($list['results'] ?? [] as $r) if (($r['game'] ?? '') === $this->game) $games[] = $r;
                $total = (int) ($list['total'] ?? count($games));
                $more = (bool) ($list['more'] ?? false);
                if (! $more || $page > 20) break;
            }
            if (! $games) $games = $profile['recent'] ?? [];
        }
        $hidden = max(0, max($total, count($games)) - min(count($games), $this->shown));

        return view('livewire.stats', [
            'games' => array_keys($entries),
            'players' => $players,
            'mine' => $mine,
            'profile' => $profile,
            'profileError' => $profileError,
            'matches' => array_slice($games, 0, $this->shown),
            'total' => max($total, count($games)),
            'hidden' => $hidden,
        ]);
    }
}
