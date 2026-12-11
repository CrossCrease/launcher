@php use App\Support\Fmt; use App\Support\Library; @endphp
<div class="page-wrap stats-page" style="--accent: {{ Library::game($game)['accent'] ?? '#27C9B3' }}">
    <header class="band">
        <div>
            <h1>Stats</h1>
            <p>Synced with crosscrease.com</p>
        </div>
        <div class="chips">
            @foreach ($games as $id)
                <button class="chip {{ $game === $id ? 'is-on' : '' }}" style="--accent: {{ Library::game($id)['accent'] ?? '#27C9B3' }}" wire:click="chooseGame('{{ $id }}')">{{ Library::game($id)['name'] ?? strtoupper($id) }}</button>
            @endforeach
        </div>
    </header>

    <div class="stats-layout">
        <aside class="player-list" x-data="{ find: '' }">
            <label class="search is-small">
                <svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="9" cy="9" r="5.5"/><path d="m13 13 4 4"/></svg>
                <input type="search" placeholder="Search players" x-model="find" aria-label="Search players">
            </label>
            <ul>
                @foreach ($players as $p)
                    @php $you = $mine !== null && strcasecmp($p['name'], $mine) === 0; @endphp
                    <li wire:key="p-{{ $game }}-{{ $p['name'] }}" x-show="!find || @js(strtolower($p['name'])).includes(find.toLowerCase())">
                        <button type="button" class="player-item {{ strcasecmp($p['name'], $player) === 0 ? 'is-on' : '' }}" wire:click="choose(@js($p['name']))">
                            <x-avatar :name="$p['name']" size="34" :dot="! empty($p['online']) ? 'online' : null" />
                            <span><strong>{{ $p['name'] }}@if ($you) <em class="you">you</em>@endif</strong>
                                <small>{{ ! empty($p['online']) ? 'Online now' : 'Last on '.Fmt::ago($p['lastSeen'] ?? null) }} · {{ $p['games'] ?? 0 }} {{ ($p['games'] ?? 0) === 1 ? 'game' : 'games' }}</small></span>
                        </button>
                    </li>
                @endforeach
            </ul>
        </aside>

        <section class="profile" wire:loading.class="is-loading" wire:target="choose, chooseGame">
            @if ($profileError)
                <p class="notice">{{ $profileError }}</p>
            @elseif ($profile)
                @php
                    $p = $profile['player'] ?? [];
                    $vs = $p['versus'] ?? null;
                    $rec = $profile['record'] ?? null;
                    $you = $mine !== null && strcasecmp($player, $mine) === 0;
                @endphp
                <div class="profile-head">
                    <x-avatar :name="$player" size="72" :dot="! empty($p['online']) ? 'online' : null" />
                    <div>
                        <h2>{{ $player }} @if ($you)<em class="you">you</em>@endif</h2>
                        <p class="muted">{{ Library::game($game)['name'] ?? $game }} · {{ ! empty($p['online']) ? 'Online now' : 'Last on '.Fmt::ago($p['lastSeen'] ?? null) }} · joined {{ Fmt::ago($p['joined'] ?? null) }}</p>
                    </div>
                    <a class="button is-small" href="https://crosscrease.com/players/?game={{ $game }}&name={{ rawurlencode($player) }}" target="_blank" rel="noopener">crosscrease.com ↗</a>
                </div>

                @if ($vs)
                    @php $ranked = ($vs['ratedGames'] ?? 0) >= 5; @endphp
                    <h3 class="section-title">Online Versus</h3>
                    <div class="tiles">
                        <div class="tile is-rank"><span>Rank</span><strong>{{ $vs['tier']['name'] ?? 'Unranked' }}</strong>
                            <small>{{ $ranked ? 'rating '.$vs['rating'].' · best '.$vs['peakRating'] : ($vs['ratedGames'] ?? 0).' of 5 Competitive games played' }}</small></div>
                        <div class="tile"><span>All games</span><strong>{{ $vs['games'] ?? 0 }}</strong><small>{{ $vs['wins'] ?? 0 }}–{{ $vs['losses'] ?? 0 }}–{{ $vs['overtimeLosses'] ?? 0 }} · {{ Fmt::pct($vs['winPercent'] ?? null) }} wins</small></div>
                        <div class="tile"><span>Competitive</span><strong>{{ $vs['ratedGames'] ?? 0 }}</strong><small>{{ $vs['ratedWins'] ?? 0 }}–{{ $vs['ratedLosses'] ?? 0 }}–{{ $vs['ratedOvertimeLosses'] ?? 0 }}</small></div>
                        <div class="tile"><span>Goals</span><strong>{{ $vs['goalsFor'] ?? 0 }}–{{ $vs['goalsAgainst'] ?? 0 }}</strong><small>{{ Fmt::n($vs['goalsPerGame'] ?? null, 2) }} a game · {{ Fmt::n($vs['goalsAgainstPerGame'] ?? null, 2) }} against</small></div>
                        <div class="tile"><span>Goal difference</span><strong class="{{ ($vs['goalDifference'] ?? 0) >= 0 ? 'is-good' : 'is-bad' }}">{{ Fmt::signed((int) ($vs['goalDifference'] ?? 0)) }}</strong><small>for minus against</small></div>
                        <div class="tile"><span>Shutouts</span><strong>{{ $vs['shutouts'] ?? 0 }}</strong><small>games without a goal against</small></div>
                        <div class="tile"><span>Best win streak</span><strong>{{ $vs['bestWinStreak'] ?? 0 }}</strong>
                            <small>now {{ ($vs['streak'] ?? 0) > 0 ? $vs['streak'].' won in a row' : (($vs['streak'] ?? 0) < 0 ? abs($vs['streak']).' lost in a row' : 'no streak') }}</small></div>
                        @if (($vs['detailedGames'] ?? 0) > 0)
                            <div class="tile"><span>Shots</span><strong>{{ $vs['shots'] }}</strong><small>{{ Fmt::pct($vs['shotPercent']) }} scored · {{ $vs['shotsAgainst'] }} against</small></div>
                            <div class="tile"><span>Hits</span><strong>{{ $vs['hits'] }}</strong><small>{{ $vs['blockedShots'] }} blocked shots</small></div>
                            <div class="tile"><span>Faceoffs</span><strong>{{ Fmt::pct($vs['faceoffPercent']) }}</strong><small>{{ $vs['faceoffsWon'] }} won</small></div>
                            <div class="tile"><span>Power play</span><strong>{{ Fmt::pct($vs['powerPlayPercent']) }}</strong><small>{{ $vs['powerPlayGoals'] }} of {{ $vs['powerPlays'] }}</small></div>
                            <div class="tile"><span>Penalty minutes</span><strong>{{ $vs['penaltyMinutes'] }}</strong><small>in {{ $vs['detailedGames'] }} games with team stats</small></div>
                        @else
                            <p class="tiles-note">Shots, hits, faceoffs, power plays and penalty minutes appear here once games send team stats.</p>
                        @endif
                    </div>
                @elseif ($rec && ($rec['games'] ?? 0) > 0)
                    @php $gd = ($rec['goalsFor'] ?? 0) - ($rec['goalsAgainst'] ?? 0); @endphp
                    <h3 class="section-title">Online games</h3>
                    <div class="tiles">
                        <div class="tile"><span>Games</span><strong>{{ $rec['games'] }}</strong><small>{{ $rec['forfeits'] ?? 0 }} forfeits</small></div>
                        <div class="tile"><span>Record</span><strong>{{ $rec['wins'] ?? 0 }}–{{ $rec['losses'] ?? 0 }}–{{ $rec['overtimeLosses'] ?? 0 }}</strong><small>W–L–OTL · {{ Fmt::pct(100 * ($rec['wins'] ?? 0) / max(1, $rec['games'])) }} wins</small></div>
                        <div class="tile"><span>Goals</span><strong>{{ $rec['goalsFor'] ?? 0 }}–{{ $rec['goalsAgainst'] ?? 0 }}</strong><small>for – against · {{ Fmt::n(($rec['goalsFor'] ?? 0) / max(1, $rec['games']), 2) }} a game</small></div>
                        <div class="tile"><span>Goal difference</span><strong class="{{ $gd >= 0 ? 'is-good' : 'is-bad' }}">{{ Fmt::signed($gd) }}</strong><small>for minus against</small></div>
                    </div>
                @endif

                @if ($matches)
                    <h3 class="section-title">Latest games <span class="count">{{ $total }}</span></h3>
                    <div class="game-list">
                        @foreach ($matches as $m)
                            @php
                                [$mark, $kind, $score, $mineSide, $them] = Fmt::outcome($m, $player);
                                $saved = $m['teamStats'] ?? null;
                                $values = $saved['values'] ?? [];
                                $goals = $saved['goals'] ?? [];
                                $hasStats = $values || $goals;
                                $sides = $m['sides'] ?? [];
                            @endphp
                            <div class="game-row" x-data="{ open: false }" wire:key="m-{{ $m['id'] ?? $loop->index }}">
                                <div class="game-row-head">
                                    <span class="result-badge is-{{ $kind }}">{{ $mark }}</span>
                                    <span class="game-row-text">
                                        <strong>{{ $score }} <span class="muted">vs {{ $them['team'] ?? '?' }}@if (array_filter($them['players'] ?? [], 'is_string')) ({{ implode(', ', array_filter($them['players'], 'is_string')) }})@endif</span></strong>
                                        <small>{{ ($mineSide['team'] ?? '') !== '' ? 'as '.$mineSide['team'].' · ' : '' }}{{ $m['mode'] ?? '' }}{{ ! empty($m['shootout']) ? ' · shootout' : (! empty($m['overtime']) ? ' · overtime' : '') }}{{ ($m['outcome'] ?? '') === 'no result' && ($m['note'] ?? '') !== '' ? ' · '.$m['note'] : '' }}</small>
                                    </span>
                                    <span class="muted">{{ Fmt::ago($m['endedAt'] ?? $m['startedAt'] ?? null) }}</span>
                                    @if ($hasStats)
                                        <button type="button" class="button is-small" @click="open = !open" x-text="open ? 'Hide stats' : 'All stats'">All stats</button>
                                    @endif
                                </div>
                                @if ($hasStats)
                                    <div class="box-score" x-show="open" x-collapse>
                                        @php
                                            $home = ($sides[0]['team'] ?? '') ?: 'Home';
                                            $away = ($sides[1]['team'] ?? '') ?: 'Away';
                                            $rows = [];
                                            $pair = fn ($k) => isset($values[$k]) && is_array($values[$k]) && count($values[$k]) === 2 ? $values[$k] : null;
                                            foreach (['shots' => 'Shots', 'hits' => 'Hits', 'blocked' => 'Blocked shots'] as $k => $label) if ($v = $pair($k)) $rows[] = [$label, $v[0], $v[1], $v];
                                            if (($pa = $pair('passes')) && ($pd = $pair('passesDone'))) $rows[] = ['Passing', Fmt::pct($pa[0] ? 100 * $pd[0] / $pa[0] : null), Fmt::pct($pa[1] ? 100 * $pd[1] / $pa[1] : null), null];
                                            if ($v = $pair('faceoffs')) $rows[] = ['Faceoffs won', $v[0], $v[1], $v];
                                            $mmss = fn ($s) => intdiv((int) round($s), 60).':'.str_pad((string) ((int) round($s) % 60), 2, '0', STR_PAD_LEFT);
                                            if ($v = $pair('attack')) $rows[] = ['Time on attack', $mmss($v[0]), $mmss($v[1]), $v];
                                            if ($v = $pair('pim')) $rows[] = ['Penalty minutes', $v[0] % 60 ? $mmss($v[0]) : intdiv($v[0], 60), $v[1] % 60 ? $mmss($v[1]) : intdiv($v[1], 60), null];
                                            if (($pg = $pair('ppGoals')) && ($pc = $pair('ppChances'))) $rows[] = ['Power plays', $pg[0].'/'.$pc[0], $pg[1].'/'.$pc[1], null];
                                        @endphp
                                        @if ($rows)
                                            <table class="team-stats">
                                                <thead><tr><th>{{ $home }}</th><th></th><th>{{ $away }}</th></tr></thead>
                                                <tbody>
                                                    @foreach ($rows as [$label, $a, $b, $raw])
                                                        <tr>
                                                            <td>{{ $a }}</td>
                                                            <td class="label">{{ $label }}
                                                                @if ($raw && $raw[0] + $raw[1] > 0)<span class="share"><i style="width: {{ round(100 * $raw[0] / ($raw[0] + $raw[1])) }}%"></i></span>@endif
                                                            </td>
                                                            <td>{{ $b }}</td>
                                                        </tr>
                                                    @endforeach
                                                </tbody>
                                            </table>
                                        @endif
                                        @if ($goals)
                                            <ol class="goal-list">
                                                <li class="goal-head">Goals</li>
                                                @foreach ($goals as $g)
                                                    @if (is_array($g) && count($g) >= 2)
                                                        <li><span class="muted">{{ Fmt::period((int) $g[0]) }} · {{ Fmt::clock((int) $g[1]) }}</span>
                                                            <span>{{ ($g[2] ?? null) === 'home' ? $home : ((($g[2] ?? null) === 'away') ? $away : 'Team not known') }}</span></li>
                                                    @endif
                                                @endforeach
                                            </ol>
                                        @endif
                                    </div>
                                @endif
                            </div>
                        @endforeach
                    </div>
                    @if ($hidden > 0)
                        <button class="button is-wide" wire:click="showMore" wire:loading.attr="disabled">Show more games · {{ $hidden }} more</button>
                    @endif
                @endif
            @else
                <p class="empty-line">Choose a player.</p>
            @endif
        </section>
    </div>
</div>
