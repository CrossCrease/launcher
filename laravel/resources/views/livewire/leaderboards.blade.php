@php use App\Support\Fmt; use App\Support\Library; @endphp
<div class="page-wrap leaderboards" style="--accent: {{ $accent }}" wire:poll.60s.visible>
    <header class="band">
        <div>
            <h1>Leaderboards</h1>
            <p>Synced with crosscrease.com</p>
        </div>
        <div class="chips">
            @foreach ($servers as $id => $s)
                <button class="chip {{ $game === $id ? 'is-on' : '' }}" style="--accent: {{ Library::game($id)['accent'] ?? '#27C9B3' }}" wire:click="$set('game', '{{ $id }}')">{{ Library::game($id)['name'] ?? strtoupper($id) }}</button>
            @endforeach
        </div>
    </header>

    @if (! $server)
        <p class="notice">No leaderboards yet: crosscrease.com could not be reached.</p>
    @else
        @php
            $t = $server['totals'] ?? [];
            $reported = max(0, (int) ($t['gamesReported'] ?? 0));
            $tiles = array_filter([
                ['Finished games', Fmt::n($server['gamesPlayed'] ?? 0), $reported.' with a full result'],
                isset($t['goals']) && $reported ? ['Goals a game', Fmt::n($t['goals'] / $reported, 2), Fmt::n($t['goals']).' goals in all'] : null,
                isset($t['overtimeGames']) ? ['Went to overtime', Fmt::n($t['overtimeGames']), $reported ? Fmt::pct(100 * $t['overtimeGames'] / $reported).' of games' : ''] : null,
                isset($t['shootouts']) ? ['Shootouts', Fmt::n($t['shootouts']), 'decided after overtime'] : null,
                isset($t['shots']) && $reported ? ['Shots a game', Fmt::n($t['shots'] / $reported, 1), Fmt::n($t['shots']).' in all'] : null,
                isset($t['saves'], $t['shots']) && $t['shots'] ? ['Save percentage', Fmt::pct(100 * $t['saves'] / $t['shots']), Fmt::n($t['saves']).' saves'] : null,
                isset($t['hits']) && $reported ? ['Hits a game', Fmt::n($t['hits'] / $reported, 1), Fmt::n($t['hits']).' in all'] : null,
                isset($t['passes']) ? ['Passes', Fmt::n($t['passes']), $reported ? Fmt::n($t['passes'] / $reported, 0).' a game' : ''] : null,
                ['Players seen', Fmt::n($server['playersSeen'] ?? 0), 'have played online'],
                ['Most online at once', Fmt::n($server['peakPlayers'] ?? 0), Fmt::ago($server['peakAt'] ?? null)],
            ]);
        @endphp
        <h2 class="section-title">All time <span class="muted">every finished online game of {{ $name }}</span></h2>
        <div class="tiles is-wide">
            @foreach ($tiles as [$label, $value, $sub])
                <div class="tile"><span>{{ $label }}</span><strong>{{ $value }}</strong><small>{{ $sub }}</small></div>
            @endforeach
        </div>

        @if ($versus)
            @php
                $tiers = $versus['ladder']['tiers'] ?? [];
                usort($tiers, fn ($a, $b) => ($a['min'] ?? 0) <=> ($b['min'] ?? 0));
                // The lowest rank has no real floor (Beer League starts at 0): draw it as wide as a usual rank.
                $step = count($tiers) > 2 ? ($tiers[2]['min'] - $tiers[1]['min']) : 100;
                $low = count($tiers) > 1 ? max($tiers[0]['min'] ?? 0, $tiers[1]['min'] - $step) : ($tiers[0]['min'] ?? 900);
                $low = min($low, min(array_column($versus['leaderboard'] ?? [], 'rating') ?: [$low]) - 20);
                $high = (end($tiers)['min'] ?? 1700) + $step;
                $span = max(1, $high - $low);
                $ranked = $versus['leaderboard'] ?? [];
            @endphp
            <h2 class="section-title">{{ $versus['title'] ?? 'Online Versus' }}
                <span class="muted">{{ $versus['rankedPlayers'] ?? 0 }} ranked of {{ $versus['players'] ?? 0 }} players · {{ Fmt::n($versus['ratedGames'] ?? 0) }} competitive games</span></h2>
            <p class="section-text">Every player starts at {{ $versus['ladder']['start'] ?? 1000 }}. A competitive game moves the rating by up to {{ $versus['ladder']['k'] ?? 16 }} points, more for beating a stronger player; the rank shows after {{ $versus['ladder']['placementGames'] ?? 5 }} competitive games.</p>
            <div class="ladder" x-data="{ tip: null }">
                <div class="ladder-bar">
                    @foreach ($tiers as $i => $tier)
                        @php
                            $next = $tiers[$i + 1]['min'] ?? $high;
                            $from = max($low, $tier['min']);
                            $count = count(array_filter($ranked, fn ($r) => ($r['tier']['id'] ?? '') === $tier['id']));
                        @endphp
                        <div class="ladder-tier" style="flex: {{ max(1, $next - $from) }}; --i: {{ $i }}; --n: {{ count($tiers) }}" title="{{ $tier['name'] }}: {{ $tier['text'] ?? '' }}">
                            <span class="ladder-name">{{ $tier['name'] }}</span>
                            <span class="ladder-min">{{ $tier['min'] }}</span>
                            @if ($count)<span class="ladder-count">{{ $count }}</span>@endif
                        </div>
                    @endforeach
                </div>
                <div class="ladder-markers">
                    @foreach ($ranked as $r)
                        @php $pos = max(0, min(100, 100 * (($r['rating'] ?? $low) - $low) / $span)); @endphp
                        <a class="ladder-marker" style="left: {{ round($pos, 2) }}%; --row: {{ $loop->index % 3 }}" href="{{ route('stats', ['game' => $game, 'player' => $r['player']]) }}" wire:navigate
                           title="{{ $r['player'] }} · {{ $r['tier']['name'] ?? '' }} · {{ $r['rating'] }}">
                            <x-avatar :name="$r['player']" size="28" />
                            <span>{{ $r['player'] }} <b>{{ $r['rating'] }}</b></span>
                        </a>
                    @endforeach
                </div>
            </div>
        @endif

        @if ($cards)
            <h2 class="section-title">{{ $versus ? 'Leaders' : 'Online games' }} <span class="muted">{{ $versus ? 'Online Versus, all games' : count($rows).' players with results' }}</span></h2>
            <div class="leader-cards">
                @foreach ($cards as $card)
                    <div class="leader-card">
                        <h3>{{ $card['title'] }}</h3>
                        <ol>
                            @foreach ($card['rows'] as $i => $r)
                                @php
                                    $v = $r['value'];
                                    $shown = in_array($card['stat'], ['winPercent', 'winPct', 'faceoffPercent'], true) ? Fmt::pct((float) $v)
                                        : (in_array($card['stat'], ['goalDifference', 'diff'], true) ? Fmt::signed((int) $v)
                                        : (is_float($v) ? Fmt::n($v, 2) : Fmt::n($v)));
                                @endphp
                                <li class="{{ $i < 3 ? 'medal-'.($i + 1) : '' }}">
                                    <span class="place">{{ $i + 1 }}</span>
                                    <x-avatar :name="$r['player']" size="30" />
                                    <a href="{{ route('stats', ['game' => $game, 'player' => $r['player']]) }}" wire:navigate class="who"><strong>{{ $r['player'] }}</strong><small>{{ $r['games'] ?? 0 }} games{{ isset($r['tier']['name']) ? ' · '.$r['tier']['name'] : '' }}</small></a>
                                    <span class="value">{{ $shown }}</span>
                                </li>
                            @endforeach
                        </ol>
                    </div>
                @endforeach
            </div>
        @endif

        @if ($rows)
            @php
                $columns = $versus
                    ? [['tier', 'Rank', 'text'], ['rating', 'Rating'], ['best', 'Best'], ['gp', 'GP'], ['w', 'W'], ['l', 'L'], ['otl', 'OTL'], ['winPct', 'Win%', 'pct'], ['gf', 'GF'], ['ga', 'GA'], ['diff', '+/-', 'signed'], ['gfpg', 'GF/G', 'dec'], ['gapg', 'GA/G', 'dec', 'low'], ['so', 'SO'], ['run', 'Best run'], ['streak', 'Streak', 'streak']]
                    : [['gp', 'GP'], ['w', 'W'], ['l', 'L'], ['otl', 'OTL'], ['winPct', 'Win%', 'pct'], ['gf', 'GF'], ['ga', 'GA'], ['diff', '+/-', 'signed'], ['gfpg', 'GF/G', 'dec'], ['gapg', 'GA/G', 'dec', 'low'], ['forfeits', 'Forfeits']];
            @endphp
            <div class="table-head">
                <h2 class="section-title">{{ $versus ? 'Every Online Versus player' : 'Every player with results' }} <span class="count">{{ count($rows) }}</span></h2>
                <span class="muted">Click a column to sort</span>
            </div>
            <div class="board" x-data="board(@js($rows), @js($columns), '{{ $versus ? 'order' : 'w' }}')">
                <table>
                    <thead>
                        <tr>
                            <th class="num">#</th><th class="left">Player</th>
                            <template x-for="c in columns" :key="c[0]">
                                <th :class="{ 'is-sorted': key === c[0] || (c[0] === 'tier' && key === 'order') }" @click="sortBy(c[0] === 'tier' ? 'order' : c[0], c[3] === 'low')">
                                    <span x-text="c[1]"></span><i x-text="(key === c[0] || (c[0] === 'tier' && key === 'order')) ? (desc ? '▾' : '▴') : ''"></i>
                                </th>
                            </template>
                        </tr>
                    </thead>
                    <tbody>
                        <template x-for="(r, i) in sorted" :key="r.player">
                            <tr>
                                <td class="num" x-text="i + 1"></td>
                                <td class="left"><a :href="'{{ route('stats', ['game' => $game]) }}&player=' + encodeURIComponent(r.player)" wire:navigate x-text="r.player"></a></td>
                                <template x-for="c in columns" :key="c[0]">
                                    <td :class="{ 'is-sorted': key === c[0] || (c[0] === 'tier' && key === 'order'), 'left': c[2] === 'text' }" x-text="show(r, c)"></td>
                                </template>
                            </tr>
                        </template>
                    </tbody>
                </table>
            </div>
        @endif

        @foreach ($clubs as $club)
            <h2 class="section-title">{{ $club['title'] }} <span class="muted">{{ $club['players'] }} players · {{ $club['games'] }} finished games</span></h2>
            <div class="leader-cards">
                @foreach ($club['cards'] as $card)
                    <div class="leader-card">
                        <h3>{{ $card['title'] }}</h3>
                        <ol>
                            @foreach ($card['rows'] as $i => $r)
                                <li class="{{ $i < 3 ? 'medal-'.($i + 1) : '' }}">
                                    <span class="place">{{ $i + 1 }}</span><x-avatar :name="$r['player']" size="30" />
                                    <span class="who"><strong>{{ $r['player'] }}</strong><small>{{ $r['games'] }} games</small></span>
                                    <span class="value">{{ Fmt::n($r['value']) }}</span>
                                </li>
                            @endforeach
                        </ol>
                    </div>
                @endforeach
                @if ($club['clubs'])
                    <div class="leader-card">
                        <h3>Clubs</h3>
                        <ol>
                            @foreach (array_slice($club['clubs'], 0, 5) as $i => $c)
                                <li><span class="place">{{ $i + 1 }}</span><span class="who"><strong>{{ $c['club'] ?? $c['name'] ?? '?' }}</strong><small>{{ $c['members'] ?? 0 }} members</small></span><span class="value">{{ $c['games'] ?? 0 }} GP</span></li>
                            @endforeach
                        </ol>
                    </div>
                @endif
            </div>
        @endforeach

        <h2 class="section-title">Players <span class="muted">{{ $rosterCount }} on the server</span></h2>
        <div class="leader-cards">
            @foreach ($activity as $title => $list)
                <div class="leader-card">
                    <h3>{{ $title }}</h3>
                    <ol>
                        @foreach ($list as $i => $p)
                            <li class="{{ $title === 'Most online games' && $i < 3 ? 'medal-'.($i + 1) : '' }}">
                                <span class="place">{{ $i + 1 }}</span><x-avatar :name="$p['name']" size="30" :dot="! empty($p['online']) ? 'online' : null" />
                                <a class="who" href="{{ route('stats', ['game' => $game, 'player' => $p['name']]) }}" wire:navigate><strong>{{ $p['name'] }}</strong>
                                    <small>{{ $title === 'Most online games' ? 'last on '.Fmt::ago($p['lastSeen'] ?? null) : ($p['games'] ?? 0).' games' }}</small></a>
                                <span class="value">{{ $title === 'Most online games' ? $p['games'] : Fmt::ago($title === 'Newest players' ? ($p['joined'] ?? null) : ($p['lastSeen'] ?? null)) }}</span>
                            </li>
                        @endforeach
                    </ol>
                </div>
            @endforeach
        </div>

        <p class="footer-link"><a href="https://crosscrease.com/leaderboards/?game={{ $game }}" target="_blank" rel="noopener">These leaderboards on crosscrease.com ↗</a></p>
    @endif
</div>
