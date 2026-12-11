<?php

namespace App\Support;

/**
 * The live side of every game, joined with the library: who is online, what is being played,
 * what works (from crosscrease.com's games list) and how busy each game has been this week.
 */
class Hub
{
    public function __construct(private WebApi $web) {}

    /** Per game id: the server's numbers, or null for a game without a CrossCrease server. */
    public function servers(): array
    {
        $servers = [];
        foreach ($this->web->stats()['servers'] ?? [] as $server) {
            if (isset($server['game'])) $servers[$server['game']] = $server;
        }
        return $servers;
    }

    /** Running games and open lobbies, per game id: ['live' => [...], 'searching' => [...]]. */
    public function now(): array
    {
        $now = [];
        $answer = $this->web->matches();
        foreach ($answer['games'] ?? [] as $game) {
            $now[$game['game']] = ['live' => $game['live'] ?? [], 'searching' => $game['searching'] ?? []];
        }
        return $now + ['_results' => $answer['results'] ?? []];
    }

    /**
     * One game's card in the library and its spotlight: the profile, the website's text and
     * modes, and the server's numbers.
     */
    public function enrich(array $game, array $servers, array $list): array
    {
        $info = $list[$game['id']] ?? null;
        $server = $servers[$game['id']] ?? null;
        $modes = [];
        foreach ($info['modes'] ?? [] as $mode) {
            $status = match ($mode['status'] ?? '') {
                'works', 'playable' => 'works',
                'partly', 'partial' => 'partly',
                'untested' => 'untested',
                default => 'not-yet',
            };
            $modes[] = ['name' => $mode['name'] ?? '', 'status' => $status, 'online' => (bool) ($mode['online'] ?? false), 'note' => $mode['note'] ?? ''];
        }
        $count = fn ($s) => count(array_filter($modes, fn ($m) => $m['status'] === $s));
        $peaks = $server['history']['peaks'] ?? [];
        return $game + [
            'about' => $info['about'] ?? null,
            'websiteState' => $info['stateLabel'] ?? null,
            'platform' => $info['platform'] ?? null,
            'modes' => $modes,
            'coverage' => ['works' => $count('works'), 'partly' => $count('partly'), 'untested' => $count('untested'), 'not-yet' => $count('not-yet')],
            'server' => $server ? [
                'online' => (bool) ($server['online'] ?? false),
                'playersOnline' => (int) ($server['playersOnline'] ?? 0),
                'activeGames' => (int) ($server['activeGames'] ?? 0),
                'gamesPlayed' => (int) ($server['gamesPlayed'] ?? 0),
                'playersSeen' => (int) ($server['playersSeen'] ?? 0),
                'peakPlayers' => (int) ($server['peakPlayers'] ?? 0),
                'peakAt' => $server['peakAt'] ?? null,
                'goals' => (int) ($server['totals']['goals'] ?? 0),
                'reported' => (int) ($server['totals']['gamesReported'] ?? 0),
                'ranked' => (int) ($server['versus']['rankedPlayers'] ?? 0),
                'facts' => $server['facts'] ?? [],
                'country' => $server['location']['country'] ?? null,
                'week' => array_slice(array_map('intval', $peaks), -168),
                'historyEnd' => $server['history']['end'] ?? null,
                'stepMinutes' => (int) ($server['history']['stepMinutes'] ?? 60),
            ] : null,
        ];
    }
}
