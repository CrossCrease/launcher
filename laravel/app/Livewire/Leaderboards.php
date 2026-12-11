<?php

namespace App\Livewire;

use App\Support\Hub;
use App\Support\Library;
use App\Support\WebApi;
use Livewire\Attributes\Title;
use Livewire\Attributes\Url;
use Livewire\Component;

#[Title('Leaderboards')]
class Leaderboards extends Component
{
    #[Url(except: '')]
    public string $game = '';

    public function render(WebApi $web, Hub $hub)
    {
        $servers = $hub->servers();
        if (! isset($servers[$this->game])) {
            // The first game that rates Online Versus games, else the first server.
            $this->game = (string) (collect($servers)->keys()->first(fn ($id) => ! empty($servers[$id]['versus'])) ?? array_key_first($servers) ?? '');
        }
        $server = $servers[$this->game] ?? null;

        $roster = [];
        foreach ($web->players()['games'] ?? [] as $entry) {
            if ($entry['game'] === $this->game) $roster = $entry['players'] ?? [];
        }

        // Every player with online games: their record and Online Versus line (fetched together, cached).
        $names = array_slice(array_column(array_filter($roster, fn ($p) => ($p['games'] ?? 0) > 0), 'name'), 0, 80);
        $answers = $names ? $web->playersOf($this->game, $names) : [];
        $rows = [];
        foreach ($answers as $name => $answer) {
            $v = $answer['player']['versus'] ?? null;
            $r = $answer['record'] ?? [];
            if ($v && ($v['games'] ?? 0) > 0) {
                $rated = ($v['ratedGames'] ?? 0) >= ($server['versus']['ladder']['placementGames'] ?? 5);
                $rows[] = [
                    'player' => $name, 'tier' => $rated ? ($v['tier']['name'] ?? '') : 'Unranked', 'tierId' => $rated ? ($v['tier']['id'] ?? '') : 'unranked',
                    'order' => $rated ? $v['rating'] : $v['rating'] - 100000,
                    'rating' => $rated ? $v['rating'] : null, 'best' => $v['peakRating'] ?? null,
                    'gp' => $v['games'], 'w' => $v['wins'], 'l' => $v['losses'], 'otl' => $v['overtimeLosses'],
                    'winPct' => $v['winPercent'], 'gf' => $v['goalsFor'], 'ga' => $v['goalsAgainst'], 'diff' => $v['goalDifference'],
                    'gfpg' => $v['goalsPerGame'], 'gapg' => $v['goalsAgainstPerGame'], 'so' => $v['shutouts'], 'run' => $v['bestWinStreak'], 'streak' => $v['streak'],
                ];
            } elseif (($r['games'] ?? 0) > 0) {
                $g = $r['games'];
                $rows[] = [
                    'player' => $name, 'gp' => $g, 'w' => $r['wins'] ?? 0, 'l' => $r['losses'] ?? 0, 'otl' => $r['overtimeLosses'] ?? 0,
                    'winPct' => round(100 * ($r['wins'] ?? 0) / $g, 1), 'gf' => $r['goalsFor'] ?? 0, 'ga' => $r['goalsAgainst'] ?? 0,
                    'diff' => ($r['goalsFor'] ?? 0) - ($r['goalsAgainst'] ?? 0),
                    'gfpg' => round(($r['goalsFor'] ?? 0) / $g, 2), 'gapg' => round(($r['goalsAgainst'] ?? 0) / $g, 2), 'forfeits' => $r['forfeits'] ?? 0,
                ];
            }
        }

        $versus = $server['versus'] ?? null;
        // Leader cards: the server's own lists where it rates games, else drawn from the records.
        $cards = [];
        if ($versus) {
            foreach ($versus['top'] ?? [] as $top) {
                if (! empty($top['players'])) $cards[] = ['title' => $top['title'], 'stat' => $top['stat'], 'rows' => array_slice($top['players'], 0, 5)];
            }
        } elseif ($rows) {
            $card = function (string $title, string $key, bool $high = true, int $min = 1) use ($rows) {
                $list = array_values(array_filter($rows, fn ($r) => $r['gp'] >= $min));
                usort($list, fn ($a, $b) => $high ? $b[$key] <=> $a[$key] : $a[$key] <=> $b[$key]);
                return ['title' => $title, 'stat' => $key, 'rows' => array_map(fn ($r) => ['player' => $r['player'], 'value' => $r[$key], 'games' => $r['gp']], array_slice($list, 0, 5))];
            };
            $cards = array_values(array_filter([
                $card('Most wins', 'w'), $card('Most goals', 'gf'), $card('Best goal difference', 'diff'),
                $card('Best win percentage', 'winPct', true, 3), $card('Most goals per game', 'gfpg', true, 3), $card('Fewest goals against per game', 'gapg', false, 3),
            ], fn ($c) => $c['rows']));
        }

        // Club hockey (EASHL / World of CHEL) and Online Team Play.
        $clubs = [];
        foreach (['chel', 'otp'] as $key) {
            $block = $server[$key] ?? null;
            if (! $block || empty($block['leaders'])) continue;
            $leaders = $block['leaders'];
            $top = function (string $title, string $stat) use ($leaders) {
                $list = array_values(array_filter($leaders, fn ($l) => ($l[$stat] ?? 0) > 0));
                usort($list, fn ($a, $b) => ($b[$stat] ?? 0) <=> ($a[$stat] ?? 0));
                return ['title' => $title, 'stat' => $stat, 'rows' => array_map(fn ($l) => ['player' => $l['player'], 'value' => $l[$stat], 'games' => $l['games'] ?? 0], array_slice($list, 0, 5))];
            };
            $clubs[] = [
                'title' => $block['title'] ?? strtoupper($key),
                'players' => $block['players'] ?? count($leaders),
                'games' => $block['gamesFinished'] ?? $block['gamesPlayed'] ?? 0,
                'cards' => array_values(array_filter([
                    $top('Points', 'points'), $top('Goals', 'goals'), $top('Assists', 'assists'), $top('Hits', 'hits'),
                    $top('Takeaways', 'takeaways'), $top('Saves', 'saves'),
                ], fn ($c) => $c['rows'])),
                'leaders' => $leaders,
                'clubs' => $block['clubs'] ?? [],
            ];
        }

        // Activity: the most online games, the latest seen, the newest players.
        $byGames = $roster; usort($byGames, fn ($a, $b) => ($b['games'] ?? 0) <=> ($a['games'] ?? 0));
        $bySeen = $roster; usort($bySeen, fn ($a, $b) => strcmp($b['lastSeen'] ?? '', $a['lastSeen'] ?? ''));
        $byJoined = $roster; usort($byJoined, fn ($a, $b) => strcmp($b['joined'] ?? '', $a['joined'] ?? ''));

        return view('livewire.leaderboards', [
            'servers' => $servers,
            'server' => $server,
            'versus' => $versus,
            'cards' => $cards,
            'rows' => $rows,
            'clubs' => $clubs,
            'activity' => [
                'Most online games' => array_slice(array_filter($byGames, fn ($p) => ($p['games'] ?? 0) > 0), 0, 5),
                'Seen most recently' => array_slice($bySeen, 0, 5),
                'Newest players' => array_slice($byJoined, 0, 5),
            ],
            'rosterCount' => count($roster),
            'accent' => Library::game($this->game)['accent'] ?? '#27C9B3',
            'name' => Library::game($this->game)['name'] ?? strtoupper($this->game),
        ]);
    }
}
