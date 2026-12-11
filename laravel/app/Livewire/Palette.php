<?php

namespace App\Livewire;

use App\Support\Library;
use App\Support\WebApi;
use Livewire\Component;

/** Ctrl K: find any game, player or page. The list is filtered in the browser as you type. */
class Palette extends Component
{
    public function render(WebApi $web)
    {
        $items = [
            ['kind' => 'Page', 'label' => 'Library', 'sub' => 'Every CrossCrease game', 'url' => route('library')],
            ['kind' => 'Page', 'label' => 'Online', 'sub' => 'Running games and open lobbies', 'url' => route('online')],
            ['kind' => 'Page', 'label' => 'Stats', 'sub' => 'Your stats and every player\'s', 'url' => route('stats')],
            ['kind' => 'Page', 'label' => 'Leaderboards', 'sub' => 'Ranks, leaders and records', 'url' => route('leaderboards')],
            ['kind' => 'Page', 'label' => 'Settings', 'sub' => 'Where CrossCrease.exe is', 'url' => route('settings')],
        ];
        foreach (Library::games() as $game) {
            $items[] = ['kind' => 'Game', 'label' => $game['name'], 'sub' => $game['stateLabel'].' · '.$game['system'], 'url' => route('library', ['game' => $game['id']]), 'accent' => $game['accent']];
        }
        foreach ($web->players()['games'] ?? [] as $entry) {
            $name = Library::game($entry['game'])['name'] ?? strtoupper($entry['game']);
            foreach ($entry['players'] ?? [] as $p) {
                $items[] = ['kind' => 'Player', 'label' => $p['name'], 'sub' => $name.' · '.($p['games'] ?? 0).' online games', 'url' => route('stats', ['game' => $entry['game'], 'player' => $p['name']])];
            }
        }
        return view('livewire.palette', ['items' => $items]);
    }
}
