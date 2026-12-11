<?php

namespace App\Livewire;

use App\Support\CrossCreaseNet;
use App\Support\Hub;
use App\Support\Launcher;
use App\Support\Library as Games;
use App\Support\WebApi;
use Livewire\Attributes\Title;
use Livewire\Attributes\Url;
use Livewire\Component;

#[Title('Library')]
class Library extends Component
{
    /** The game in the spotlight. */
    #[Url(as: 'game', except: '')]
    public string $selected = '';

    #[Url(except: '')]
    public string $q = '';

    /** all, ready, setup, online, planned */
    #[Url(except: 'all')]
    public string $show = 'all';

    /** shelves, grid, timeline */
    #[Url(except: 'shelves')]
    public string $view = 'shelves';

    /** year, name, active */
    #[Url(except: 'year')]
    public string $sort = 'year';

    public const FILTERS = [
        'all' => 'All games',
        'ready' => 'Ready to play',
        'setup' => 'Needs setup',
        'online' => 'Online play',
        'planned' => 'Coming later',
    ];

    public function select(string $id): void
    {
        if (Games::game($id)) $this->selected = $id;
    }

    public function play(string $id): void
    {
        $game = Games::game($id);
        if (! $game || $game['state'] === Games::PLANNED) return;
        $problem = Launcher::open($id);
        $this->dispatch('toast', kind: $problem ? 'error' : 'ok', text: $problem ?? match ($game['state']) {
            Games::READY => $game['name'].' is starting in CrossCrease.',
            Games::DOWNLOAD => 'CrossCrease downloads what '.$game['name'].' needs, then starts it.',
            default => 'CrossCrease opens with '.$game['name'].' selected: choose Set up there.',
        });
    }

    public function updatedShow(string $value): void
    {
        if (! isset(self::FILTERS[$value])) $this->show = 'all';
    }

    public function render(WebApi $web, Hub $hub)
    {
        $servers = $hub->servers();
        $list = $web->gamesList();
        $now = $hub->now();
        $games = array_map(fn ($g) => $hub->enrich($g, $servers, $list), Games::games());

        if (! isset($games[$this->selected])) {
            $ready = array_filter($games, fn ($g) => $g['state'] === Games::READY);
            // The newest game ready to play, else the newest one that can be set up.
            $pick = $ready ?: array_filter($games, fn ($g) => $g['state'] !== Games::PLANNED) ?: $games;
            $this->selected = (string) array_key_last($pick);
        }
        $spot = $games[$this->selected] ?? null;

        $counts = [
            'all' => count($games),
            'ready' => count(array_filter($games, fn ($g) => $g['state'] === Games::READY)),
            'setup' => count(array_filter($games, fn ($g) => in_array($g['state'], [Games::SETUP, Games::DOWNLOAD], true))),
            'online' => count(array_filter($games, fn ($g) => $g['server'] !== null)),
            'planned' => count(array_filter($games, fn ($g) => $g['state'] === Games::PLANNED)),
        ];

        $shown = array_filter($games, function ($g) {
            if ($this->q !== '' && stripos($g['name'].' '.$g['system'].' '.($g['partner'] ?? ''), $this->q) === false) return false;
            return match ($this->show) {
                'ready' => $g['state'] === Games::READY,
                'setup' => in_array($g['state'], [Games::SETUP, Games::DOWNLOAD], true),
                'online' => $g['server'] !== null,
                'planned' => $g['state'] === Games::PLANNED,
                default => true,
            };
        });
        uasort($shown, match ($this->sort) {
            'name' => fn ($a, $b) => strnatcasecmp($a['name'], $b['name']),
            // Most players online first, then most games played; games without a server last.
            'active' => fn ($a, $b) => [$b['server']['playersOnline'] ?? -1, $b['server']['gamesPlayed'] ?? -1, $b['year']] <=> [$a['server']['playersOnline'] ?? -1, $a['server']['gamesPlayed'] ?? -1, $a['year']],
            default => fn ($a, $b) => $b['year'] <=> $a['year'],
        });

        $shelves = [
            ['id' => 'ready', 'title' => 'Ready to play', 'text' => 'Set up on this PC. Play starts the game through CrossCrease.', 'games' => array_filter($shown, fn ($g) => $g['state'] === Games::READY)],
            ['id' => 'setup', 'title' => 'Set up to play', 'text' => 'Supported by CrossCrease. Set up finds your copy of the game or installs it from your own files.', 'games' => array_filter($shown, fn ($g) => in_array($g['state'], [Games::SETUP, Games::DOWNLOAD], true))],
            ['id' => 'planned', 'title' => 'Coming to CrossCrease', 'text' => 'Planned for a future release.', 'games' => array_filter($shown, fn ($g) => $g['state'] === Games::PLANNED)],
        ];

        // The spotlight's live side: this game's running games, lobbies, latest results, friends in it and your name.
        $live = $spot ? ($now[$spot['id']] ?? ['live' => [], 'searching' => []]) : ['live' => [], 'searching' => []];
        $results = $spot ? array_slice(array_values(array_filter($now['_results'] ?? [], fn ($r) => ($r['game'] ?? '') === $spot['id'] && ($r['outcome'] ?? '') !== 'no result')), 0, 4) : [];
        $net = CrossCreaseNet::state();
        $friendsHere = $spot ? array_values(array_filter($net['friends'] ?? [], fn ($f) => $f['online'] && $f['game'] === $spot['id'])) : [];
        $ownName = $spot ? (CrossCreaseNet::ownNames()[$spot['id']] ?? null) : null;
        $own = $ownName && $spot['server'] ? $web->player($spot['id'], $ownName) : null;

        $family = [
            'games' => count($games),
            'ready' => $counts['ready'],
            'servers' => $counts['online'],
            'online' => array_sum(array_map(fn ($g) => $g['server']['playersOnline'] ?? 0, $games)),
            'played' => array_sum(array_map(fn ($g) => $g['server']['gamesPlayed'] ?? 0, $games)),
            'players' => array_sum(array_map(fn ($g) => $g['server']['playersSeen'] ?? 0, $games)),
            'first' => min(array_filter(array_column($games, 'year')) ?: [0]),
            'last' => max(array_column($games, 'year') ?: [0]),
        ];

        return view('livewire.library', [
            'games' => $games,
            'shown' => $shown,
            'shelves' => $shelves,
            'spot' => $spot,
            'counts' => $counts,
            'live' => $live,
            'results' => $results,
            'friendsHere' => $friendsHere,
            'ownName' => $ownName,
            'own' => $own,
            'family' => $family,
            'launcherFound' => Launcher::find()['path'] !== null,
        ]);
    }
}
