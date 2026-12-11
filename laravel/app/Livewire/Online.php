<?php

namespace App\Livewire;

use App\Support\Hub;
use App\Support\Library;
use App\Support\WebApi;
use Livewire\Attributes\Title;
use Livewire\Attributes\Url;
use Livewire\Component;

#[Title('Online')]
class Online extends Component
{
    #[Url(except: '')]
    public string $game = '';

    public int $pages = 1;

    public function more(): void { $this->pages = min($this->pages + 1, 20); }

    public function render(WebApi $web, Hub $hub)
    {
        $servers = $hub->servers();
        $filter = fn ($id) => $this->game === '' || $id === $this->game;
        $live = $searching = [];
        $first = $web->matches();
        foreach ($first['games'] ?? [] as $entry) {
            if (! $filter($entry['game'])) continue;
            foreach ($entry['live'] ?? [] as $m) $live[] = $m + ['game' => $entry['game']];
            foreach ($entry['searching'] ?? [] as $s) $searching[] = $s + ['game' => $entry['game']];
        }
        // Results: the website's list, page by page, for one game or all of them.
        $results = [];
        $more = false;
        for ($page = 0; $page < $this->pages; $page++) {
            $answer = $this->game === '' && $page === 0 ? $first : $web->matches($this->game ?: null, null, $page);
            foreach ($answer['results'] ?? [] as $r) {
                if ($filter($r['game'] ?? '') && ($r['outcome'] ?? '') !== 'no result') $results[] = $r;
            }
            $more = (bool) ($answer['more'] ?? false);
            if (! $more) break;
        }
        return view('livewire.online', [
            'servers' => array_filter($servers, fn ($s) => $filter($s['game'])),
            'allServers' => $servers,
            'live' => $live,
            'searching' => $searching,
            'results' => $results,
            'more' => $more,
            'error' => $first === null ? ($web->error ?? 'crosscrease.com could not be reached.') : null,
        ]);
    }

    public static function gameName(string $id): string
    {
        return Library::game($id)['name'] ?? strtoupper($id);
    }
}
