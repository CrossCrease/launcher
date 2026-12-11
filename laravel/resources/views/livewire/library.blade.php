@php use App\Support\Fmt; @endphp
<div class="library" style="--accent: {{ $spot['accent'] ?? '#27C9B3' }}" wire:poll.30s.visible>
    @if ($spot)
        @php $server = $spot['server']; @endphp
        {{-- The spotlight: the selected game, everything about it in one place. --}}
        <section class="spotlight" wire:key="spot-{{ $spot['id'] }}">
            <div class="spotlight-backdrop" style="background-image: url('{{ route('cover', $spot['id']) }}')" aria-hidden="true"></div>
            <div class="spotlight-cover" x-data="tilt" @pointermove="move" @pointerleave="reset">
                <img src="{{ route('cover', $spot['id']) }}" alt="{{ $spot['name'] }} cover">
                @if ($spot['badge'])
                    <img class="game-badge" src="{{ route('profile-asset', explode('/', $spot['badge'])) }}" alt="">
                @endif
                <span class="game-sheen" aria-hidden="true"></span>
            </div>
            <div class="spotlight-info">
                <p class="eyebrow">
                    <span>{{ $spot['system'] }}</span>
                    @if ($spot['season'])<span>{{ $spot['season'] }} season</span>@endif
                    @if ($spot['early'])<span class="tag">Early support</span>@endif
                    @if ($spot['websiteState'])<span class="tag is-accent">{{ $spot['websiteState'] }}</span>@endif
                </p>
                <h1 class="spotlight-title">{{ $spot['name'] }}</h1>
                <p class="state-line is-{{ $spot['state'] }}">
                    <i></i>{{ $spot['stateLabel'] }}
                    @if ($spot['location'])<span class="path" title="{{ $spot['location'] }}">{{ $spot['location'] }}</span>@endif
                    @if ($spot['missing'])<span class="path">CrossCrease downloads {{ implode(', ', $spot['missing']) }} first</span>@endif
                </p>
                @if ($spot['partner'])<p class="partner">{{ $spot['partner'] }}</p>@endif

                <div class="actions">
                    @if ($spot['state'] === 'ready')
                        <button class="button is-primary is-big" wire:click="play('{{ $spot['id'] }}')" wire:loading.attr="disabled" wire:target="play" @if (! $launcherFound) disabled title="Choose CrossCrease.exe in Settings first" @endif>
                            <svg viewBox="0 0 20 20" aria-hidden="true"><path d="M6 4.5v11l9-5.5z"/></svg>{{ $spot['playLabel'] }}
                        </button>
                    @elseif ($spot['state'] === 'planned')
                        <button class="button is-big" disabled>Coming later</button>
                    @else
                        <button class="button is-primary is-big" wire:click="play('{{ $spot['id'] }}')" @if (! $launcherFound) disabled title="Choose CrossCrease.exe in Settings first" @endif>
                            {{ $spot['state'] !== 'download' ? 'Set up in CrossCrease' : (str_contains(implode(' ', $spot['missing']), '→') ? 'Update and play' : 'Download and play') }}
                        </button>
                    @endif
                    @if ($server)
                        <a class="button" href="{{ route('online', ['game' => $spot['id']]) }}" wire:navigate>Online now</a>
                        <a class="button" href="{{ route('leaderboards', ['game' => $spot['id']]) }}" wire:navigate>Leaderboards</a>
                    @endif
                    @if ($spot['state'] !== 'planned')
                        <button class="button" type="button" wire:click="$dispatch('game-settings', { id: '{{ $spot['id'] }}' })" title="Game settings">
                            <svg viewBox="0 0 24 24" aria-hidden="true" class="stroke-icon"><circle cx="12" cy="12" r="3"/><path d="M12 2.8v2.4M12 18.8v2.4M2.8 12h2.4M18.8 12h2.4M5.5 5.5l1.7 1.7M16.8 16.8l1.7 1.7M5.5 18.5l1.7-1.7M16.8 7.2l1.7-1.7"/></svg>Game settings
                        </button>
                    @endif
                    @if (! $launcherFound)
                        <a class="button is-quiet" href="{{ route('settings') }}" wire:navigate>Find CrossCrease.exe</a>
                    @endif
                </div>

                <p class="about">{{ $spot['about'] ?? $spot['description'] }}</p>

                @if ($server)
                    <dl class="live-strip">
                        <div class="{{ $server['playersOnline'] ? 'is-live' : '' }}"><dt>Online now</dt><dd>@if ($server['playersOnline'])<i class="pulse"></i>@endif{{ Fmt::n($server['playersOnline']) }}</dd></div>
                        <div><dt>Games on</dt><dd>{{ Fmt::n($server['activeGames']) }}</dd></div>
                        <div><dt>Games played</dt><dd>{{ Fmt::n($server['gamesPlayed']) }}</dd></div>
                        <div><dt>Players</dt><dd>{{ Fmt::n($server['playersSeen']) }}</dd></div>
                        <div><dt>Most at once</dt><dd>{{ Fmt::n($server['peakPlayers']) }}</dd></div>
                        @if ($server['ranked'])<div><dt>Ranked</dt><dd>{{ Fmt::n($server['ranked']) }}</dd></div>@endif
                    </dl>
                @endif
            </div>

            <div class="spotlight-side">
                @if ($spot['modes'])
                    <h2 class="side-title">What works</h2>
                    <ul class="modes">
                        @foreach ($spot['modes'] as $mode)
                            <li class="mode is-{{ $mode['status'] }}" x-data="{ open: false }">
                                <button type="button" @click="open = !open" :aria-expanded="open">
                                    <span class="mode-icon" title="{{ $mode['online'] ? 'Online' : 'Offline' }}">
                                        @if ($mode['online'])
                                            <svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="10" cy="10" r="7"/><path d="M3 10h14M10 3c2.2 2 2.2 12 0 14M10 3c-2.2 2-2.2 12 0 14"/></svg>
                                        @else
                                            <svg viewBox="0 0 20 20" aria-hidden="true"><rect x="3" y="5" width="14" height="10" rx="3"/><path d="M7 10h2M8 9v2M12.5 9.5h.01M14 11h.01"/></svg>
                                        @endif
                                    </span>
                                    <span class="mode-name">{{ $mode['name'] }}</span>
                                    <span class="mode-status">{{ ['works' => 'Works', 'partly' => 'Partly', 'untested' => 'Untested', 'not-yet' => 'Not yet'][$mode['status']] }}</span>
                                </button>
                                @if ($mode['note'])
                                    <p class="mode-note" x-show="open" x-collapse>{{ $mode['note'] }}</p>
                                @endif
                            </li>
                        @endforeach
                    </ul>
                @elseif ($spot['creditLines'])
                    <h2 class="side-title">Who makes it</h2>
                    <ul class="credits">
                        @foreach ($spot['creditLines'] as $line)
                            <li><strong>{{ $line['label'] ?? '' }}</strong><span>{{ $line['text'] ?? '' }}</span></li>
                        @endforeach
                    </ul>
                @else
                    <h2 class="side-title">About</h2>
                    <p class="side-text">{{ $spot['description'] }}</p>
                @endif

                @if ($server && array_sum($server['week']))
                    <div class="week" x-data="week(@js($server['week']), @js($server['historyEnd']), {{ $server['stepMinutes'] }})">
                        <div class="side-title-row"><h2 class="side-title">Players online, last 7 days</h2><span class="muted" x-text="busiest"></span></div>
                        <svg class="week-chart" viewBox="0 0 336 64" preserveAspectRatio="none" aria-hidden="true">
                            @php
                                $w = $server['week']; $max = max(1, max($w)); $n = count($w);
                                $pts = []; foreach ($w as $i => $v) { $pts[] = round($i * 336 / max(1, $n - 1), 1).','.round(60 - $v * 54 / $max, 1); }
                            @endphp
                            <polygon points="0,64 {{ implode(' ', $pts) }} 336,64" class="week-fill"/>
                            <polyline points="{{ implode(' ', $pts) }}" class="week-line"/>
                        </svg>
                        <div class="week-days"><template x-for="d in days"><span x-text="d"></span></template></div>
                    </div>
                @endif
            </div>
        </section>

        {{-- Right now in this game, and you in it. --}}
        @if ($server || $ownName || $friendsHere)
            <section class="now-row">
                @if ($own && isset($own['record']))
                    @php $rec = $own['record']; $vs = $own['player']['versus'] ?? null; @endphp
                    <a class="now-card is-you" href="{{ route('stats', ['game' => $spot['id'], 'player' => $ownName]) }}" wire:navigate>
                        <x-avatar :name="$ownName" size="40" />
                        <span><strong>You as {{ $ownName }}</strong>
                            <small>{{ $vs ? ($vs['tier']['name'] ?? 'Unranked').' · '.$vs['rating'].' · ' : '' }}{{ $rec['wins'] ?? 0 }}–{{ $rec['losses'] ?? 0 }}–{{ $rec['overtimeLosses'] ?? 0 }} in {{ $rec['games'] ?? 0 }} games</small></span>
                        <span class="chev">›</span>
                    </a>
                @elseif ($ownName)
                    <a class="now-card is-you" href="{{ route('stats', ['game' => $spot['id'], 'player' => $ownName]) }}" wire:navigate>
                        <x-avatar :name="$ownName" size="40" /><span><strong>You as {{ $ownName }}</strong><small>No online games yet</small></span>
                    </a>
                @endif
                @foreach ($live['live'] as $m)
                    @php $s = $m['sides'] ?? []; @endphp
                    <a class="now-card is-live" href="{{ route('online', ['game' => $spot['id']]) }}" wire:navigate>
                        <span class="live-dot"></span>
                        <span><strong>{{ $s[0]['team'] ?? 'Home' }} {{ $s[0]['score'] ?? '' }} : {{ $s[1]['score'] ?? '' }} {{ $s[1]['team'] ?? 'Away' }}</strong>
                            <small>{{ $m['mode'] ?? 'Online' }} · {{ isset($m['period']) ? Fmt::period((int) $m['period']).' · ' : '' }}playing {{ Fmt::since($m['startedAt'] ?? null) }}</small></span>
                    </a>
                @endforeach
                @foreach ($live['searching'] as $l)
                    <a class="now-card" href="{{ route('online', ['game' => $spot['id']]) }}" wire:navigate>
                        <span class="search-dot"></span>
                        <span><strong>{{ implode(', ', array_filter($l['players'] ?? [], 'is_string')) ?: 'A player' }} wants a game</strong><small>{{ $l['mode'] ?? 'Online Versus' }} · waiting {{ Fmt::since($l['since'] ?? null) }}</small></span>
                    </a>
                @endforeach
                @if ($friendsHere)
                    <div class="now-card">
                        <span class="stack">@foreach (array_slice($friendsHere, 0, 4) as $f)<x-avatar :id="$f['id']" :name="$f['name']" size="30" />@endforeach</span>
                        <span><strong>{{ count($friendsHere) === 1 ? $friendsHere[0]['name'].' is' : count($friendsHere).' friends are' }} playing</strong><small>{{ \App\Support\CrossCreaseNet::statusText($friendsHere[0]) }}</small></span>
                    </div>
                @endif
                @foreach ($results as $r)
                    @php [$mark, $kind, $score, $a, $b] = Fmt::outcome($r, null); @endphp
                    <a class="now-card is-result" href="{{ route('online', ['game' => $spot['id']]) }}" wire:navigate>
                        <span class="score-box">{{ ($a['score'] ?? '–').'–'.($b['score'] ?? '–') }}</span>
                        <span><strong>{{ $a['team'] ?? '?' }} v {{ $b['team'] ?? '?' }}</strong><small>{{ $r['mode'] ?? '' }}{{ ! empty($r['shootout']) ? ' · shootout' : (! empty($r['overtime']) ? ' · overtime' : '') }} · {{ Fmt::ago($r['endedAt'] ?? $r['startedAt'] ?? null) }}</small></span>
                    </a>
                @endforeach
            </section>
        @endif
    @endif

    {{-- Organisation: find, filter, sort and lay out the whole collection. --}}
    <section class="collection" x-data="collection" @keydown="nav($event)">
        <div class="toolbar">
            <label class="search">
                <svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="9" cy="9" r="5.5"/><path d="m13 13 4 4"/></svg>
                <input type="search" placeholder="Find a game" wire:model.live.debounce.150ms="q" data-search-input aria-label="Find a game">
                <kbd>/</kbd>
            </label>
            <div class="segmented" role="tablist" aria-label="Show">
                @foreach (\App\Livewire\Library::FILTERS as $key => $label)
                    <button type="button" role="tab" class="{{ $show === $key ? 'is-on' : '' }}" wire:click="$set('show', '{{ $key }}')" aria-selected="{{ $show === $key ? 'true' : 'false' }}">
                        {{ $label }} <span class="count">{{ $counts[$key] }}</span>
                    </button>
                @endforeach
            </div>
            <div class="toolbar-end">
                <label class="select">
                    <span>Sort</span>
                    <select wire:model.live="sort">
                        <option value="year">Newest first</option>
                        <option value="name">Name</option>
                        <option value="active">Most active online</option>
                    </select>
                </label>
                <div class="view-switch" role="group" aria-label="Layout">
                    <button type="button" class="{{ $view === 'shelves' ? 'is-on' : '' }}" wire:click="$set('view', 'shelves')" title="Shelves">
                        <svg viewBox="0 0 20 20" aria-hidden="true"><rect x="3" y="3" width="4" height="5" rx="1"/><rect x="8" y="3" width="4" height="5" rx="1"/><rect x="3" y="12" width="4" height="5" rx="1"/><path d="M14 4.5h3M14 13.5h3"/></svg>
                    </button>
                    <button type="button" class="{{ $view === 'grid' ? 'is-on' : '' }}" wire:click="$set('view', 'grid')" title="Grid">
                        <svg viewBox="0 0 20 20" aria-hidden="true"><rect x="3" y="3" width="6" height="6" rx="1.2"/><rect x="11" y="3" width="6" height="6" rx="1.2"/><rect x="3" y="11" width="6" height="6" rx="1.2"/><rect x="11" y="11" width="6" height="6" rx="1.2"/></svg>
                    </button>
                    <button type="button" class="{{ $view === 'timeline' ? 'is-on' : '' }}" wire:click="$set('view', 'timeline')" title="Timeline">
                        <svg viewBox="0 0 20 20" aria-hidden="true"><path d="M2 14h16"/><circle cx="5" cy="14" r="1.6"/><circle cx="10" cy="14" r="1.6"/><circle cx="15" cy="14" r="1.6"/><path d="M5 11V5M10 11V7M15 11V4"/></svg>
                    </button>
                </div>
            </div>
        </div>

        @if (! $shown)
            <div class="empty">
                <p>No game matches{{ $q !== '' ? ' "'.$q.'"' : '' }}.</p>
                <button class="button" wire:click="$set('q', ''); $set('show', 'all')">Show every game</button>
            </div>
        @elseif ($view === 'grid')
            <div class="card-grid">
                @foreach ($shown as $game)
                    @include('partials.game-card', ['game' => $game, 'selected' => $game['id'] === $selected])
                @endforeach
            </div>
        @elseif ($view === 'timeline')
            @php
                $years = range($family['first'] ?: 2014, $family['last'] ?: 2026);
                $byYear = [];
                foreach ($shown as $g) $byYear[$g['year']][] = $g;
            @endphp
            <div class="timeline" style="--years: {{ count($years) }}">
                <div class="timeline-track" aria-hidden="true"></div>
                @foreach ($years as $year)
                    <div class="timeline-year">
                        <div class="timeline-games">
                            @foreach ($byYear[$year] ?? [] as $game)
                                @include('partials.game-card', ['game' => $game, 'selected' => $game['id'] === $selected, 'size' => 'is-small'])
                            @endforeach
                        </div>
                        <span class="timeline-dot {{ isset($byYear[$year]) ? 'is-'.$byYear[$year][0]['state'] : '' }}"></span>
                        <span class="timeline-label">{{ $year }}</span>
                    </div>
                @endforeach
            </div>
            <p class="legend">
                <span class="is-ready">Ready to play</span><span class="is-setup">Set up to play</span><span class="is-planned">Coming later</span>
                <span class="muted">Each game sits at the year it came out.</span>
            </p>
        @else
            @foreach ($shelves as $shelf)
                @if ($shelf['games'])
                    <div class="shelf" wire:key="shelf-{{ $shelf['id'] }}">
                        <div class="shelf-head">
                            <h2>{{ $shelf['title'] }} <span class="count">{{ count($shelf['games']) }}</span></h2>
                            <p>{{ $shelf['text'] }}</p>
                        </div>
                        <div class="card-grid {{ $shelf['id'] === 'planned' ? 'is-compact' : '' }}">
                            @foreach ($shelf['games'] as $game)
                                @include('partials.game-card', ['game' => $game, 'selected' => $game['id'] === $selected, 'size' => $shelf['id'] === 'planned' ? 'is-small' : ''])
                            @endforeach
                        </div>
                    </div>
                @endif
            @endforeach
        @endif

        <p class="hint">
            <kbd>←</kbd><kbd>→</kbd> move · <kbd>Enter</kbd> show in the spotlight · double-click to play · <kbd>/</kbd> find · <kbd>Ctrl K</kbd> search everything
        </p>
    </section>

    {{-- The whole CrossCrease family at a glance. --}}
    <section class="family">
        <div><strong>{{ $family['games'] }}</strong><span>NHL games in CrossCrease, {{ $family['first'] }} to {{ $family['last'] }}</span></div>
        <div><strong>{{ $family['ready'] }}</strong><span>ready to play on this PC</span></div>
        <div><strong>{{ $family['servers'] }}</strong><span>with a CrossCrease online server</span></div>
        <div><strong>{{ Fmt::n($family['online']) }}</strong><span>players online right now</span></div>
        <div><strong>{{ Fmt::n($family['played']) }}</strong><span>online games played</span></div>
        <div><strong>{{ Fmt::n($family['players']) }}</strong><span>players have joined</span></div>
    </section>

    <livewire:game-settings-dialog />
</div>
